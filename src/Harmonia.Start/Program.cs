using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Harmonia.Canvas;
using Harmonia.Project;
using Harmonia.RapidScada;
using Harmonia.Start;

const string help = """
Harmonia puts a diagram to work on Rapid SCADA and keeps it running.

  Harmonia.Start                              a pretend water and solar plant, to try things on
  Harmonia.Start leach-tank                   another example, or the path of a diagram of your own
  Harmonia.Start site.json --controller 192.168.1.20
                                              a real controller, over Modbus TCP
  Harmonia.Start watch app.xml site.json --host 192.168.1.10
                                              only watches a site that runs on another computer
  Harmonia.Start check site.json              only checks a diagram, and says what must change
  Harmonia.Start project site.json folder     only writes the Rapid SCADA project

  --site folder      where its data, history and passwords are kept (default: ./site/<name>)
  --speed 20         how many times faster than real time a pretend plant runs (default 1)
  --port 10000       the port of Rapid SCADA's server
  --tell "command"   run this when something is wrong, with the message in HARMONIA_MESSAGE
  --no-window        don't open the window
""";
var plain = new List<string>(); var flags = new Dictionary<string, string>(); for (var i = 0; i < args.Length; i++) if (!args[i].StartsWith("--")) plain.Add(args[i]); else if (args[i] is "--no-window" or "--help") flags[args[i]] = ""; else if (i + 1 < args.Length) flags[args[i]] = args[++i]; else { Console.Error.WriteLine(args[i] + " needs a value."); return 2; }
if (flags.ContainsKey("--help") || flags.Keys.FirstOrDefault(f => f is not ("--no-window" or "--site" or "--controller" or "--speed" or "--port" or "--tell" or "--host")) is { } odd) { Console.WriteLine(help); return flags.ContainsKey("--help") ? 0 : 2; }
// Everything said here is kept in the site's folder too, because a console that closes takes its words along.
var gate = new object(); string? diary = null; void Say(string s) { lock (gate) { Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {s}"); if (diary != null) try { if (File.Exists(diary) && new FileInfo(diary).Length > 2_000_000) File.Move(diary, diary + ".old", true); File.AppendAllText(diary, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {s}\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } }
double Num(string f, double d) => flags.TryGetValue(f, out var v) ? double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : throw new FormatException($"{f} needs a number.") : d;
var home = AppContext.BaseDirectory; var cat = Catalog.Load(); string Find(string name) => File.Exists(name) ? name : Path.Combine(home, "examples", name + ".json") is var e && File.Exists(e) ? e : throw new FileNotFoundException($"There is no diagram called {name}.");
var done = new ManualResetEventSlim(); using var a = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; done.Set(); }); using var b = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; done.Set(); });
// Closing the console's window leaves a few seconds to stop in good order.
var ended = new ManualResetEventSlim(); using var h = PosixSignalRegistration.Create(PosixSignal.SIGHUP, c => { c.Cancel = true; done.Set(); ended.Wait(4500); });
void Report(List<Finding> all) { foreach (var f in all) Say((f.Refuse ? "Must change: " : "To know: ") + f.Text); }
try
{
    if (plain is ["check", var one]) { var all = Safety.Inspect(Diagram.Read(File.ReadAllText(Find(one)), cat), cat); Report(all); Say(all.Exists(f => f.Refuse) ? "This diagram can't be put to work yet." : "This diagram can be put to work."); return all.Exists(f => f.Refuse) ? 1 : 0; }
    if (plain is ["project", var from, var to]) { Site.WriteProject(to, Diagram.Read(File.ReadAllText(Find(from)), cat), cat, new() { ControllerHost = flags.GetValueOrDefault("--controller", "127.0.0.1"), ServerPort = (int)Num("--port", 10000) }, SiteKeys.Fresh()); Say("The project is in " + to); return 0; }
    if (plain is ["watch", var app, var diagram])
    {
        var where = flags.GetValueOrDefault("--site", "watch"); Directory.CreateDirectory(where); using var w = new Watcher(ServerLink.Options(app, flags.GetValueOrDefault("--host")), Diagram.Read(File.ReadAllText(diagram), cat), cat, where, flags.GetValueOrDefault("--tell"), Say); Say("Watching. Press Ctrl+C to stop."); while (!done.Wait(1000)) w.Step(); return 0;
    }
    if (plain.Count > 1) { Console.WriteLine(help); return 2; }

    var file = Find(plain.FirstOrDefault("water-power")); var folder = Path.GetFullPath(flags.GetValueOrDefault("--site", Path.Combine("site", Path.GetFileNameWithoutExtension(file)))); var real = flags.TryGetValue("--controller", out var address); var at = (address ?? "127.0.0.1").Split(':');
    // A site goes on with the diagram that it ran last, which may have been changed in the window since. A file that you name yourself comes first.
    var ran = Path.Combine(folder, "Views", "Harmonia", "site.json"); var text = !File.Exists(plain.FirstOrDefault("")) && File.Exists(ran) ? Whole(ran, Path.Combine(folder, "project", "Views", "Harmonia", "site.json")) ?? throw new InvalidDataException($"The diagram of this site can't be read any more: {ran}. Start it again with the path of a good one. Earlier ones are in {Path.Combine(folder, "earlier")}.") : File.ReadAllText(file);
    if (real && plain.Count == 0 && !File.Exists(ran)) { Say("Say which diagram this controller belongs to: Harmonia.Start site.json --controller " + address + ". The example is only for a pretend plant."); return 2; }
    // The first of these files that is a whole diagram.
    string? Whole(params string[] files) { foreach (var f in files) try { var t = File.ReadAllText(f); Diagram.Read(t, cat); return t; } catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { Say($"{f} can't be used: {e.Message}"); } return null; }
    Directory.CreateDirectory(folder); diary = Path.Combine(folder, "starter.log"); using var run = new Runner(folder, Path.Combine(home, "programs"), cat, new() { Practice = !real, ControllerHost = at[0], ControllerPort = at.Length > 1 ? int.Parse(at[1]) : real ? 502 : 5020, Speed = real ? 1 : Num("--speed", 1), ServerPort = (int)Num("--port", 10000) }, flags.GetValueOrDefault("--tell"), Say);
    Report(run.Start(text)); if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected) try { Console.Title = $"{Path.GetFileName(folder)} runs in Rapid SCADA. Closing this window stops it."; } catch (IOException) { } Say(real ? $"Runs with the controller at {address}. It only watches until an administrator lets the rules switch machines." : "Runs a pretend plant. Nothing real is connected."); Say($"Names and passwords for the window: {Path.Combine(folder, "passwords.txt")}"); if (flags.GetValueOrDefault("--tell") == null) Say("When something is wrong, only this console and status.json say so. Add --tell to send a message to a person.");
    var window = Path.Combine(home, "programs", "window"); Process? open = null; if (!flags.ContainsKey("--no-window") && Directory.Exists(window)) { open = Open(); Say("Close the window whenever you like. The plant goes on without it. Press Ctrl+C here to stop everything."); } else Say("Press Ctrl+C to stop.");
    Process? Open() { try { var i = new ProcessStartInfo(Path.Combine(window, OperatingSystem.IsWindows() ? "Harmonia.exe" : "Harmonia")) { WorkingDirectory = window, UseShellExecute = false }; i.ArgumentList.Add("--site"); i.ArgumentList.Add(folder); return Process.Start(i); } catch (Exception e) { Say("The window can't be opened: " + e.Message); return null; } }
    var odd2 = ""; while (!done.Wait(1000)) { try { run.Step(); Life.Sign(); odd2 = ""; } catch (Exception e) { if (e.Message != odd2) Say("A fault while watching over the programs. It goes on: " + e); odd2 = e.Message; } if (open is { HasExited: true }) { if (open.ExitCode != 0) Say($"The window closed with code {open.ExitCode}. The plant goes on."); open.Dispose(); open = null; } }
    Life.Sign("STOPPING=1"); Say("Stopping. The controller takes every machine to its safe side."); return 0;
}
catch (UnsafeDiagramException e) { Say(e.Message); return 1; }
catch (Exception e) when (e is InvalidOperationException or FileNotFoundException or FormatException or InvalidDataException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException) { Say(e.Message); return 1; }
finally { ended.Set(); }
