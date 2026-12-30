using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Harmonia.Canvas;
using Harmonia.Controller;
using Harmonia.Project;
using Harmonia.RapidScada;
using Harmonia.Start;

/// <summary>A cable between Rapid SCADA and the controller that can be cut, or that can swallow everything without a word.</summary>
sealed class Cable : IDisposable
{
    readonly TcpListener listener; readonly int to; volatile bool swallow, cut; readonly List<Socket> open = [];
    public Cable(int from, int to) { this.to = to; listener = new(IPAddress.Loopback, from); listener.Start(); new Thread(Listen) { IsBackground = true }.Start(); }
    /// <summary>Nothing gets through, and nobody is told: the way a dead radio link looks.</summary>
    public bool Swallow { set => swallow = value; }
    /// <summary>Connections break and new ones are refused.</summary>
    public bool Cut { set { cut = value; if (value) lock (open) { foreach (var s in open) s.Close(); open.Clear(); } } }
    void Listen()
    {
        while (true)
        {
            Socket a; try { a = listener.AcceptSocket(); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } if (cut) { a.Close(); continue; }
            var b = new Socket(SocketType.Stream, ProtocolType.Tcp); try { b.Connect(IPAddress.Loopback, to); } catch (SocketException) { a.Close(); continue; } lock (open) { open.Add(a); open.Add(b); } Pump(a, b); Pump(b, a);
        }
    }
    void Pump(Socket a, Socket b) => new Thread(() => { var buf = new byte[4096]; try { while (a.Receive(buf) is > 0 and var n) { while (swallow) Thread.Sleep(20); b.Send(buf, n, SocketFlags.None); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } a.Close(); b.Close(); }) { IsBackground = true }.Start();
    public void Dispose() { Cut = true; listener.Stop(); }
}

/// <summary>One site with a real Rapid SCADA server, in a folder and on ports of its own.</summary>
sealed class LiveSite : IDisposable
{
    public static readonly Catalog Cat = Catalog.Load(); readonly Thread loop; volatile bool ended; readonly List<string> said = []; readonly List<IDisposable> extra = [];
    static readonly string[] Names = ["whole", "server", "hang", "cable", "sensor", "history", "disk", "swap", "soak"];
    public string Name { get; } public Runner Run { get; } public ServerLink Link { get; private set; } = null!; public ServerMirror Mirror { get; private set; } = null!; public Diagram Doc { get; private set; } = null!; public Engine Screen { get; private set; } = null!; public PretendController? Box { get; } public Cable? Wire { get; } public string Folder { get; } public SiteKeys Keys => Site.Keys(Folder);
    public List<(DateTime At, Health H, string Text)> Told { get; } = []; Exception? broke;

    /// <param name="here">Runs the pretend controller inside this program, behind a cable, so that the check can see each machine for itself.</param>
    public LiveSite(string name, string file, double speed, bool here, string? root = null, string? diagram = null)
    {
        Name = name; Folder = Path.Combine(root ?? Path.Combine(Path.GetTempPath(), "harmonia-live"), name); if (root == null && Directory.Exists(Folder)) Directory.Delete(Folder, true); var k = Array.IndexOf(Names, name); int port = 21000 + k * 10, line = 22000 + k * 10; diagram ??= Catalog.Text(file);
        if (here)
        {
            var doc = Diagram.Read(diagram, Cat); Site.Ready(doc, Cat); Box = new(doc, Cat, speed, 9 * 3600); var server = new ModbusServer(Box, IPAddress.Loopback, line + 1); extra.Add(server); Wire = new(line, line + 1); extra.Add(Wire);
            new Thread(() => { var c = Stopwatch.StartNew(); var t = 0.0; while (!ended) { Thread.Sleep(50); var n = c.Elapsed.TotalSeconds; Box.Step(n - t); t = n; } }) { IsBackground = true }.Start();
        }
        Run = new(Folder, Path.Combine(AppContext.BaseDirectory, "programs"), Cat, new() { Practice = true, Speed = speed, StartHour = 9, ServerPort = port, ControllerPort = line }, null, s => { lock (said) said.Add($"{DateTime.Now:HH:mm:ss} {s}"); }) { OwnController = !here };
        Run.Start(diagram); Open(); loop = new Thread(() => { try { while (!ended) { Run.Step(); Thread.Sleep(250); } } catch (Exception e) { broke = e; } }) { IsBackground = true }; loop.Start();
    }
    /// <summary>Opens the diagram that the server runs, the way the window does.</summary>
    public void Open()
    {
        Link?.Dispose(); Link = new(ServerLink.Options(Path.Combine(Folder, "app.xml"))); string? text = null; Until(() => { try { text = Link.Diagram().Result; return true; } catch (AggregateException) { return false; } }, 30); Doc = Diagram.Read(text ?? throw new InvalidOperationException(Name + ": the server gave no diagram"), Cat);
        Mirror = new(Link, Doc, Cat); Screen = Mirror.Show(Doc, Cat); Run.Watch.Told += (h, t) => { lock (Told) Told.Add((DateTime.UtcNow, h, t)); };
    }
    public double? Get(string key) => Mirror.Get(key);
    public bool Alarm(string key) => Get("a:" + key) is { } v && ((AlarmBits)(int)v).HasFlag(AlarmBits.Active);
    public string? Ask(string key, double value) => Mirror.Order(key, value).Result;
    public string? SignIn(string who) => Link.SignIn(who, who switch { SiteKeys.Admin => Keys.AdminPassword, SiteKeys.Operator => Keys.OperatorPassword, _ => Keys.ViewerPassword }).Result;
    /// <summary>Waits until something is so. Answers after how many seconds, or -1.</summary>
    public double Until(Func<bool> so, double seconds) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < seconds) { if (broke != null) throw broke; if (so()) return Math.Round(c.Elapsed.TotalSeconds, 1); Thread.Sleep(50); } return -1; }
    public bool Heard(Health h, DateTime since, string part = "") { lock (Told) return Told.Exists(t => t.At >= since && t.H == h && t.Text.Contains(part)); }
    /// <summary>Does what a person does each morning: both hand tests, and Start.</summary>
    public string? Morning() { Until(() => Get("o:lvl.0") != null && Get("a:sys.link") != null && !Alarm("sys.link"), 40); var a = Ask("o:tntu.0", 0.5) ?? Ask("o:tcl.0", 0.35); if (a != null) return a; Until(() => Get("o:rdy.0") == 1, 10); return Ask("o:go.0", 1); }
    public string Said() { lock (said) return string.Join("\n    ", said); }

    [DllImport("libc")] static extern int kill(int pid, int signal);
    public static void Freeze(int pid) => kill(pid, 19); public static void Wake(int pid) => kill(pid, 18); public static void Kill(int pid) => kill(pid, 9);
    public void Dispose() { ended = true; loop.Join(30000); Link.Dispose(); Run.Dispose(); foreach (var e in extra) e.Dispose(); }
}
