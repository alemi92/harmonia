using System.Collections.Concurrent;
using System.Text;
using System.Xml;
using Harmonia.Canvas;
using Scada.Client;
using Scada.Data.Const;
using Scada.Data.Entities;
using Scada.Data.Models;
using Scada.Data.Tables;
using Scada.Protocol;
using Status = Harmonia.Canvas.Status;

namespace Harmonia.RapidScada;

/// <summary>Who is signed in, and what Rapid SCADA lets them do.</summary>
/// <param name="MayRun">May start, stop, hold, test and accept alarms.</param>
/// <param name="MayChange">May also decide whether the rules switch machines, and put another diagram to work.</param>
public sealed record Person(int Id, string Name, bool MayLook, bool MayRun, bool MayChange);

/// <summary>What a screen needs from Rapid SCADA's server: every value, every event, the past, the diagram that runs there, who may do what, and a way to pass on what a person does.
/// Nothing is worked out here. When there is no contact, every value is unknown, and Lost says since when.</summary>
/// <remarks>ScadaClient isn't thread-safe and can wait for seconds, so one background loop does all the talking. Everything else only reads what it found.</remarks>
public sealed class ServerLink : IPlant, IHistorian, IDisposable
{
    public const string DiagramPath = "Harmonia/site.json"; const int PlantObj = 1, SystemObj = 2;
    /// <summary>Values older than this count as unknown.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(6);
    readonly ScadaClient client; readonly ConcurrentQueue<Action> jobs = new(); readonly AutoResetEvent wake = new(false); readonly Thread loop; volatile bool ended;
    readonly ConcurrentDictionary<(int Channel, double Hours), (DateTime At, List<(DateTime Utc, double? Value)> Points, double Lasts)?> past = new(); // null while it's still on its way
    readonly ConcurrentDictionary<long, Event> events = new(); readonly ConcurrentDictionary<long, (bool Refused, string Text)> outcomes = new();
    volatile Snapshot? latest; volatile string problem = "Connecting", noEvents = ""; volatile int[] wanted = []; volatile Person? person; long listId; int[] listed = []; DateTime eventsFrom = DateTime.UtcNow.AddDays(-3), eventsAt, lostSince = DateTime.UtcNow;
    readonly HashSet<int> searched = [];
    sealed record Snapshot(DateTime At, Dictionary<int, (double Value, int Status)> Values);

    public ServerLink(ConnectionOptions options) { client = new ScadaClient(options); loop = new Thread(Loop) { IsBackground = true, Name = "Rapid SCADA" }; loop.Start(); }

    /// <summary>Reads how to reach the server from the app.xml of a site. Another computer can use the same file with the name of the site's computer in it.</summary>
    public static ConnectionOptions Options(string file, string? host = null)
    {
        var x = new XmlDocument(); x.Load(file); var o = new ConnectionOptions(); o.LoadFromXml(x.DocumentElement ?? throw new InvalidDataException(file + " is empty.")); if (host != null) o.Host = host; o.Timeout = 5000; return o;
    }

    /// <summary>The channels to follow.</summary>
    public void Follow(IEnumerable<int> channels) { wanted = [.. channels.Distinct().Order()]; wake.Set(); }
    public bool Up => latest is { } s && DateTime.UtcNow - s.At < Fresh;
    /// <summary>Since when there has been no contact, or null when all is well.</summary>
    public DateTime? Lost => Up ? null : latest?.At ?? lostSince;
    /// <summary>Why there is no contact, in words.</summary>
    public string Problem => Up ? "" : problem;
    /// <summary>What doesn't come although there is contact, or empty.</summary>
    public string Missing => Up ? noEvents : "";
    public Person? Who => person;

    /// <summary>The value of now, or null when it isn't a live and good one.</summary>
    public double? Read(int channel) => latest is { } s && DateTime.UtcNow - s.At < Fresh && s.Values.TryGetValue(channel, out var d) && Status.Live(d.Status) && double.IsFinite(d.Value) ? d.Value : null;
    double? IPlant.HandTest(int channel) => null;
    void IPlant.Command(int channel, bool on) { }
    void IPlant.Step(double seconds, double time) { }

    /// <summary>The latest events, newest first.</summary>
    public IReadOnlyList<Event> Events => [.. events.Values.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.EventID)];
    /// <summary>The event with which the alarm on a channel started, or null when it isn't known yet.</summary>
    public Event? AlarmEvent(int channel) => events.Values.Where(e => e.CnlNum == channel && e.AckRequired).MaxBy(e => e.Timestamp);

    /// <summary>What Rapid SCADA stored for one channel. The first ask starts the reading, and later asks get the answer.</summary>
    public IReadOnlyList<PastPoint>? Past(int channel, double hours)
    {
        var key = (channel, hours); if (!past.TryAdd(key, null) && past[key] is { } got)
        {
            if (DateTime.UtcNow - got.At > TimeSpan.FromMinutes(1)) { past[key] = null; wake.Set(); return null; } // too old to join on to live readings, so it's read again
            var now = DateTime.UtcNow; return got.Points.Select(p => new PastPoint((now - p.Utc).TotalSeconds, p.Value, got.Lasts)).ToList();
        }
        wake.Set(); return null;
    }
    // Tries the minute archive for up to three days, then the hourly one. Two missed points in a row show as a hole.
    void ReadPast()
    {
        foreach (var (key, had) in past)
        {
            if (had != null) continue; var to = DateTime.UtcNow; var span = new TimeRange(to.AddHours(-key.Hours), to, true); var points = new List<(DateTime, double?)>(); double lasts = 0;
            foreach (var (archive, seconds) in key.Hours > 72 ? new[] { (ArchiveBit.Hourly, 3600.0) } : new[] { (ArchiveBit.Minute, 60.0), (ArchiveBit.Hourly, 3600.0) })
            {
                try { points = client.GetTrend(archive, span, key.Channel).Points.Select(p => (p.Timestamp, Status.Past(p.Stat) && double.IsFinite(p.Val) ? p.Val : (double?)null)).ToList(); } catch (ProtocolException) { continue; } // the server is there, but refuses this archive
                lasts = seconds * 2; if (points.Count > 0) break;
            }
            past[key] = (DateTime.UtcNow, points, lasts); return; // one at a time, so that live values don't wait behind a pile of history
        }
    }

    void Loop()
    {
        while (!ended)
        {
            try
            {
                while (jobs.TryDequeue(out var job)) job();
                ReadNow();
                // Events and history may fail by themselves, when their archive is broken. Values go on then, and Missing says what doesn't come.
                if (DateTime.UtcNow - eventsAt > TimeSpan.FromSeconds(1)) try { ReadEvents(); noEvents = ""; } catch (ProtocolException e) { noEvents = "Events can't be read: " + e.Message; eventsAt = DateTime.UtcNow; }
                ReadPast();
            }
            catch (Exception e) { problem = Plain(e); listId = 0; }
            wake.WaitOne(problem != "" ? 1000 : 400);
        }
        while (jobs.TryDequeue(out var left)) left();
    }
    static string Plain(Exception e) => e is System.Net.Sockets.SocketException or IOException || e.InnerException is System.Net.Sockets.SocketException or IOException ? "Rapid SCADA's server doesn't answer" : e.Message;
    void ReadNow()
    {
        var channels = wanted; if (!ReferenceEquals(channels, listed)) { listed = channels; listId = 0; }
        var data = channels.Length == 0 ? [] : listId > 0 ? client.GetCurrentData(ref listId) : null; if (data == null || data.Length != channels.Length) data = client.GetCurrentData(channels, true, out listId);
        if (data.Length != channels.Length) throw new InvalidDataException("The server answered with other channels than were asked for."); var values = new Dictionary<int, (double, int)>(channels.Length); for (var i = 0; i < channels.Length; i++) values[channels[i]] = (data[i].Val, data[i].Stat);
        latest = new(DateTime.UtcNow, values); problem = "";
    }
    void ReadEvents()
    {
        var filter = new DataFilter(typeof(Event)) { Limit = 300, OriginBegin = false }; Add(client.GetEvents(ArchiveBit.Event, new TimeRange(eventsFrom, DateTime.UtcNow.AddDays(1), true), filter, false, out _)); eventsAt = DateTime.UtcNow;
        if (!events.IsEmpty) eventsFrom = events.Values.Max(e => e.Timestamp).AddSeconds(-30); if (events.Count > 1200) foreach (var e in events.Values.OrderByDescending(e => e.Timestamp).Skip(800).ToList()) if (!e.AckRequired || AlarmEvent(e.CnlNum) != e) events.TryRemove(e.EventID, out _);
        // An alarm that has stood for longer than the events that were read: look for its start.
        if (latest is { } s) foreach (var (channel, d) in s.Values) if (d.Status > 0 && AlarmChannels.Contains(channel) && ((int)d.Value & (int)AlarmBits.Listed) != 0 && AlarmEvent(channel) == null && searched.Add(channel))
        {
            var one = new DataFilter(typeof(Event)) { Limit = 5, OriginBegin = false }; one.AddCondition(nameof(Event.CnlNum), FilterOperator.Equals, channel); Add(client.GetEvents(ArchiveBit.Event, new TimeRange(DateTime.UtcNow.AddDays(-90), DateTime.UtcNow.AddDays(1), true), one, false, out _)); break;
        }
        // Who accepted it is written into the alarm's own event, which may be older than what is read again each second.
        if (latest is { } t) foreach (var (channel, d) in t.Values) if (d.Status > 0 && AlarmChannels.Contains(channel) && ((int)d.Value & (int)AlarmBits.Seen) != 0 && AlarmEvent(channel) is { Ack: false } old && old.Timestamp < eventsFrom) { if (client.GetEventByID(ArchiveBit.Event, old.EventID) is { } now) Add([now]); break; }
    }
    /// <summary>Which channels carry alarms, so that the start of an old one can be looked up.</summary>
    public IReadOnlySet<int> AlarmChannels { get; set; } = new HashSet<int>();
    void Add(List<Event> found)
    {
        foreach (var e in found) { events[e.EventID] = e; if (e.Data is { Length: 9 } d) outcomes[BitConverter.ToInt64(d, 1)] = (d[0] == 1, e.Text ?? ""); }
        if (outcomes.Count > 500) outcomes.Clear();
    }

    // Runs something on the loop, and answers what came of it.
    Task<T> Ask<T>(Func<T> what)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously); if (ended) { done.SetCanceled(); return done.Task; }
        jobs.Enqueue(() => { if (ended) { done.TrySetCanceled(); return; } try { done.SetResult(what()); } catch (Exception e) { done.SetException(e); listId = 0; } }); wake.Set(); return done.Task;
    }

    /// <summary>The diagram that the server runs.</summary>
    public Task<string> Diagram() => Ask(() => { using var m = new MemoryStream(); client.DownloadFile(new RelativePath(TopFolder.View, AppFolder.Root, DiagramPath), m, true); return Encoding.UTF8.GetString(m.ToArray()); });

    /// <summary>Checks that the server's channels are the ones that this diagram means. Answers what doesn't fit, or null.</summary>
    public Task<string?> Mismatch(IReadOnlyList<Signal> points) => Ask(() =>
    {
        var t = new ConfigDataset().CnlTable; if (!client.DownloadBaseTable(t)) throw new InvalidDataException("The server didn't give its list of channels.");
        foreach (var p in points) if (t.GetItem(p.Channel) is not { Active: true } c) return $"Channel {p.Channel} for \"{p.Name}\" isn't in Rapid SCADA."; else if (c.Code != p.Key) return $"Channel {p.Channel} is \"{c.Name}\" in Rapid SCADA, but \"{p.Name}\" in this diagram."; return null;
    });

    /// <summary>Signs a person in with their own name and password. Answers why not, or null.</summary>
    public async Task<string?> SignIn(string name, string password)
    {
        try
        {
            return await Ask(() =>
            {
                var r = client.ValidateUser(name, password); if (!r.IsValid) return r.ErrorMessage is { Length: > 0 } m ? m : "The name or the password is wrong.";
                var d = new ConfigDataset(); foreach (IBaseTable t in new IBaseTable[] { d.ObjTable, d.ObjRightTable, d.RoleTable, d.RoleRefTable }) if (!client.DownloadBaseTable(t)) return "The server didn't say what this person may do.";
                var rights = new RightMatrix(d); Right Of(int obj) => r.RoleID is RoleID.Administrator or RoleID.Dispatcher ? Right.Full : r.RoleID == RoleID.Guest ? new Right(true, false) : r.RoleID == RoleID.Application || r.RoleID == RoleID.Disabled ? Right.Empty : rights.GetRight(r.RoleID, obj);
                var who = new Person(r.UserID, name, Of(PlantObj).View, Of(PlantObj).Control, Of(SystemObj).Control); if (!who.MayLook) return "This person may not look at the plant."; person = who; return null;
            });
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return Plain(e); }
    }
    public void SignOut() => person = null;

    /// <summary>Passes on an order, and waits for what came of it. Rapid SCADA says "sent" before anyone has looked at the order, so its answer alone proves nothing.
    /// The rules answer with an event of their own. Without that answer, this says so.</summary>
    /// <returns>Why it wasn't done, or null when the rules say that it is.</returns>
    public async Task<string?> Send(int channel, double value, double patience = 8)
    {
        if (person is not { } who) return "Sign in first."; if (!Up) return "There is no contact with Rapid SCADA, so nothing was sent.";
        try
        {
            var command = new TeleCommand(channel, value, who.Id); var asked = DateTime.UtcNow; var r = await Ask(() => client.SendCommand(command, WriteCommandFlags.Default)); if (!r.IsSuccessful) return r.ErrorMessage is { Length: > 0 } m ? m : "Rapid SCADA refused it.";
            while ((DateTime.UtcNow - asked).TotalSeconds < patience) { if (outcomes.TryGetValue(command.CommandID, out var o)) return o.Refused ? Reason(o.Text) : null; eventsAt = default; wake.Set(); await Task.Delay(150); }
            return "The rules didn't answer, so it isn't known whether this was done. Look at the plant before you try again.";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return Plain(e) + ". It isn't known whether this was done."; }
    }
    static string Reason(string text) => text.IndexOf(": ", StringComparison.Ordinal) is >= 0 and var i ? text[(i + 2)..] : text;

    public void Dispose() { ended = true; wake.Set(); loop.Join(6000); client.Close(); }
}
