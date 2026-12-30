using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Harmonia.Canvas;
using Harmonia.RapidScada;
using Scada.Client;

namespace Harmonia.Start;

public enum Health { Starting, Good, Trouble, Down }

/// <summary>Looks at the whole thing from outside, the way a person at a screen would: does the server answer, do the rules move, does the controller hear them, is there an alarm?
/// A program that has stopped can't say so itself, so this one says it: in the console, in status.json and watch.log, and through a command of your choice, such as one that sends a text message.
/// Run it on another computer as well, because a computer without power tells nobody.</summary>
public sealed class Watcher : IDisposable
{
    readonly ServerLink link; readonly List<Signal> points; readonly Dictionary<string, int> channel; readonly string folder; readonly string? tell; readonly Action<string> say; readonly Stopwatch clock = Stopwatch.StartNew();
    double? beat; double beatAt, since, toldAt = -1e9, wroteAt = -1e9; string text = ""; Health health = Health.Starting; (Health H, string T) told = (Health.Starting, ""); int tellFailures;
    /// <summary>Real seconds without a sign of life from the rules before this counts as down.</summary>
    public double Patience { get; init; } = 15;
    public Health Health => health; public string Text => text; public ServerLink Link => link;
    /// <summary>For how many seconds the rules have shown no sign of life.</summary>
    public double Silent => clock.Elapsed.TotalSeconds - beatAt;
    public event Action<Health, string>? Told;

    public Watcher(ConnectionOptions options, Diagram doc, Catalog cat, string folder, string? tell, Action<string> say)
    {
        this.folder = folder; this.tell = tell; this.say = say; points = doc.Points.Build(doc, cat); channel = points.ToDictionary(p => p.Key, p => p.Channel);
        link = new ServerLink(options) { AlarmChannels = points.Where(p => p.Use == PointUse.Alarm).Select(p => p.Channel).ToHashSet() }; link.Follow(points.Where(p => p.Use is PointUse.Alarm or PointUse.System).Select(p => p.Channel));
    }

    (Health, string) Look()
    {
        var now = clock.Elapsed.TotalSeconds; double? Get(string key) => link.Read(channel[key]); if (Get(PointMap.Sys.Beat) is { } b && b != beat) { beat = b; beatAt = now; }
        var state = Get(PointMap.Sys.State); if (link.Up && state is (int)RuleState.Refused or (int)RuleState.Failed) return (Health.Down, "The rules aren't running. " + (points.Where(p => p.Key is "a:sys.diagram" or "a:sys.rules").Select(p => link.AlarmEvent(p.Channel)).Where(e => e != null).MaxBy(e => e!.Timestamp)?.Text ?? "The server's log says why."));
        if (beat == null || now - beatAt > Patience) return beat == null && now < 60 ? (Health.Starting, "Starting") : (Health.Down, !link.Up ? $"{link.Problem}. Without it no rule runs, and the controller takes every machine to its safe side by itself." : "The server answers, but the rules in it have stopped. The controller takes every machine to its safe side by itself.");
        var alarms = points.Where(p => p.Use == PointUse.Alarm && link.Read(p.Channel) is { } v && ((int)v & (int)AlarmBits.Active) != 0).OrderBy(p => p.Level).ThenBy(p => p.Channel).ToList();
        return alarms.Count == 0 ? (Health.Good, "All is well") : (Health.Trouble, (alarms.Count == 1 ? "1 alarm: " : alarms.Count + " alarms: ") + string.Join("; ", alarms.Take(5).Select(p => link.AlarmEvent(p.Channel)?.Text ?? p.Name)) + (alarms.Count > 5 ? "; and more" : ""));
    }

    /// <summary>Call it about once a second.</summary>
    public void Step()
    {
        var now = clock.Elapsed.TotalSeconds; var (h, t) = Look(); if (h != health || t != text) { (health, text) = (h, t); since = now; }
        // It says a thing once it has stood for a few seconds, and says it again every quarter of an hour while the rules are down.
        if (now - since >= 3 && health != Health.Starting && ((health, text) != told || health == Health.Down && now - toldAt > 900)) Say(now); if (now - wroteAt >= 5) Write(now);
    }
    void Say(double now)
    {
        var good = told.H is Health.Down or Health.Trouble && health == Health.Good; told = (health, text); toldAt = now; var line = health switch { Health.Good => good ? "All is well again" : "All is well", Health.Trouble => text, _ => "DOWN: " + text }; say((health == Health.Down ? "\a" : "") + line); Told?.Invoke(health, text); Write(now);
        try { File.AppendAllText(Path.Combine(folder, "watch.log"), $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {health}: {text}\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("watch.log can't be written: " + e.Message); }
        if (tell != null && !(health == Health.Good && !good)) Task.Run(() => Tell(line));
    }
    // Runs the command that you chose, with the message in HARMONIA_MESSAGE. If that fails, it says so here, because a silent messenger is worse than none.
    void Tell(string line)
    {
        try
        {
            var i = OperatingSystem.IsWindows() ? new ProcessStartInfo("cmd.exe", "/c " + tell) : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", tell! } }; i.UseShellExecute = false; i.Environment["HARMONIA_MESSAGE"] = "Harmonia: " + line; i.Environment["HARMONIA_HEALTH"] = health.ToString();
            using var p = Process.Start(i) ?? throw new InvalidOperationException("it didn't start"); if (!p.WaitForExit(60000)) { p.Kill(true); throw new TimeoutException("it didn't finish within a minute"); } if (p.ExitCode != 0) throw new InvalidOperationException("it ended with code " + p.ExitCode); tellFailures = 0;
        }
        catch (Exception e) { say($"NOBODY WAS TOLD. The command that sends messages failed: {e.Message}"); if (++tellFailures < 5) { Thread.Sleep(30000 * tellFailures); Tell(line); } }
    }
    void Write(double now)
    {
        wroteAt = now; try { var f = Path.Combine(folder, "status.json"); File.WriteAllText(f + ".new", JsonSerializer.Serialize(new { at = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), health = health.ToString(), text })); File.Move(f + ".new", f, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say("status.json can't be written: " + e.Message); }
    }
    public void Dispose() => link.Dispose();
}
