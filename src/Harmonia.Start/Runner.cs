using System.Net;
using System.Net.Sockets;
using Harmonia.Canvas;
using Harmonia.Project;
using Harmonia.RapidScada;

namespace Harmonia.Start;

/// <summary>Everything one site needs, as programs that are kept running: Rapid SCADA's server with the rules in it, Rapid SCADA's communicator, and for a practice plant the pretend controller.</summary>
public sealed class Runner : IDisposable
{
    readonly string folder, programs; readonly Catalog cat; readonly Action<string> say; SiteOptions options; readonly FileStream held; readonly string? tell; DateTime commKilled, serverKilled, trialUntil, failedSince; string? before;
    public Kept Server { get; } public Kept Comm { get; } public Kept? Controller { get; private set; } public Watcher Watch { get; private set; } = null!; public string Folder => folder; public SiteOptions Options => options;
    /// <summary>Whether to start a pretend controller for a practice plant. Off when another one is already there.</summary>
    public bool OwnController { get; init; } = true;
    /// <summary>A diagram that is put here, by the window or by hand, is checked and put to work.</summary>
    public string Next => Path.Combine(folder, "next.json"); string Now => Path.Combine(folder, "Views", "Harmonia", "site.json"); string Answer => Path.Combine(folder, "next-answer.txt");

    public Runner(string folder, string programs, Catalog cat, SiteOptions options, string? tell, Action<string> say)
    {
        this.folder = folder; this.programs = programs; this.cat = cat; this.options = options; this.tell = tell; this.say = say; Directory.CreateDirectory(folder);
        try { held = new FileStream(Path.Combine(folder, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { throw new InvalidOperationException($"The folder {folder} is already in use by another Harmonia. Two of them would give the same machines orders."); }
        Server = new("Server", Path.Combine(folder, "ScadaServer"), "Harmonia.Service.dll", ["server"], say); Comm = new("Link with the controller", Path.Combine(folder, "ScadaComm"), "Harmonia.Service.dll", ["comm"], say);
    }
    static bool Free(int port, IPAddress at) { try { using var l = new TcpListener(at, port); l.Start(); return true; } catch (SocketException) { return false; } }

    /// <summary>Checks a diagram, puts it to work and starts everything.</summary>
    public List<Finding> Start(string diagram)
    {
        var doc = Diagram.Read(diagram, cat); while (options.Practice && !Free(options.ServerPort, IPAddress.Any)) options = options with { ServerPort = options.ServerPort + 1 }; if (!Free(options.ServerPort, IPAddress.Any)) throw new InvalidOperationException($"Port {options.ServerPort} is taken. Is Rapid SCADA already running on this computer? Choose another one with --port.");
        if (options.Practice && OwnController) while (!Free(options.ControllerPort, IPAddress.Loopback)) options = options with { ControllerPort = options.ControllerPort + 1 };
        var found = Site.Deploy(folder, Path.Combine(programs, "service"), doc, cat, options); Go(doc); return found;
    }
    void Go(Diagram doc)
    {
        running = doc;
        if (options.Practice && OwnController) { Controller = new("Pretend controller", Path.Combine(programs, "controller"), "Harmonia.Controller.dll", [Now, options.ControllerPort.ToString(), options.Speed.ToString(System.Globalization.CultureInfo.InvariantCulture), options.StartHour.ToString(System.Globalization.CultureInfo.InvariantCulture)], say); Controller.Start(); }
        Server.Start(); for (var i = 0; i < 400 && Server.Up && !Server.Ready; i++) Thread.Sleep(50); Comm.Start(); Watch = new Watcher(ServerLink.Options(Path.Combine(folder, "app.xml")), doc, cat, folder, tell, say);
    }
    void Halt() { Watch.Dispose(); Comm.Dispose(); Server.Dispose(); Controller?.Dispose(); }

    /// <summary>Call it about once a second.</summary>
    public void Step()
    {
        Server.Look(); Comm.Look(); Controller?.Look(); Watch.Step(); var now = DateTime.UtcNow;
        // A server that runs but gives no sign of life for a minute is stuck. The same goes for a link that has lost the controller for long: starting it afresh costs nothing then.
        if (Server.Up && Watch.Health == Health.Down && Watch.Silent > 60 && Watch.Link.Read(StateChannel) is not ((int)RuleState.Refused or (int)RuleState.Failed) && now - serverKilled > TimeSpan.FromMinutes(2)) { serverKilled = now; Server.Kill("it gives no sign of life."); }
        // Rules that gave up after several faults get a fresh start every ten minutes. Nobody may be near to give them one.
        if (Watch.Link.Read(StateChannel) is not (int)RuleState.Failed) failedSince = now; else if (Server.Up && now - failedSince > TimeSpan.FromMinutes(10)) { failedSince = now; Server.Kill("its rules gave up. They get a fresh start."); }
        if (Comm.Up && Watch.Health == Health.Trouble && LinkLost && now - commKilled > TimeSpan.FromMinutes(5)) { if (commKilled != default) Comm.Kill("it hasn't reached the controller for a while."); commKilled = now; }
        if (before != null && (Watch.Health is Health.Good or Health.Trouble)) { before = null; Say("Done. The new diagram is running."); }
        if (before is { } old && now > trialUntil) { before = null; Halt(); Back(old); Say("The new diagram didn't come up, so the one before it is running again. The server's log says more."); }
        if (File.Exists(Next)) TakeNext();
    }
    int StateChannel => running?.Points.Numbers.GetValueOrDefault(PointMap.Sys.State) ?? 0; Diagram? running;
    bool LinkLost => Watch.Text.Contains("No contact with the site's controller");
    void Say(string answer) { say(answer); try { File.WriteAllText(Answer, answer); } catch (IOException e) { say("The answer can't be written: " + e.Message); } }
    void TakeNext()
    {
        string text; try { text = File.ReadAllText(Next); File.Delete(Next); } catch (IOException) { return; } // still being written
        try
        {
            var doc = Diagram.Read(text, cat); var bad = Safety.Inspect(doc, cat).Where(f => f.Refuse).ToList(); if (bad.Count > 0) { Say("Refused. The diagram that was running still runs.\n- " + string.Join("\n- ", bad.Select(f => f.Text))); return; }
            var old = File.ReadAllText(Now); Directory.CreateDirectory(Path.Combine(folder, "earlier")); File.WriteAllText(Path.Combine(folder, "earlier", DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".json"), old);
            say("A new diagram goes to work. The machines go to their safe side for a moment."); Halt(); try { Site.Deploy(folder, Path.Combine(programs, "service"), doc, cat, options); } catch (Exception e) { Back(old); Say("The new diagram couldn't be put to work, so the one before it is running again. " + e.Message); return; }
            before = old; trialUntil = DateTime.UtcNow.AddSeconds(90); Go(doc);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The new diagram couldn't be put to work, so nothing changed: " + e.Message); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or FormatException) { Say("That file isn't a diagram, so nothing changed: " + e.Message); }
    }
    // Whatever goes wrong here, something must run again afterwards. If the old files can't be written, those that are there have to do, and the rules check whether they fit.
    void Back(string old)
    {
        var doc = Diagram.Read(old, cat); try { Site.Deploy(folder, Path.Combine(programs, "service"), doc, cat, options); } catch (Exception e) { say("The files of the diagram before it couldn't all be written: " + e.Message); } Go(doc);
    }
    public void Dispose() { if (Watch != null) Halt(); held.Dispose(); }
}
