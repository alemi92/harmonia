// Runs real Rapid SCADA servers and breaks them. dotnet run --project tests/Harmonia.Live [name of one check]
// "soak 120" lets a plant run for 120 minutes with a person at it, and watches whether anything stops or swells. It isn't part of the usual run.
// The rest takes about five minutes, because Rapid SCADA's archives and time limits run in real time. It needs Linux: it freezes and kills programs with signals.
using System.Diagnostics;
using Harmonia.Canvas;
using Harmonia.Project;
using Harmonia.Start;

var gate = new object(); var failed = 0; var all = new Dictionary<string, Action<Action<string, bool, string>>>
{
    ["whole"] = Checks.Whole, ["server"] = Checks.Server, ["hang"] = Checks.Hang, ["cable"] = Checks.Line, ["sensor"] = Checks.Sensor, ["history"] = Checks.History, ["disk"] = Checks.Disk, ["swap"] = Checks.Swap, ["starter"] = Checks.Starter, ["administrator"] = Checks.Administrator
};
if (args is ["soak", ..]) all = new() { ["soak"] = ok => Checks.Soak(ok, args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 60) };
var chosen = args.Length == 0 || args[0] == "soak" ? all.Keys.ToList() : [.. args]; var clock = Stopwatch.StartNew();
Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = 12 }, name =>
{
    var lines = new List<string>(); void Ok(string what, bool good, string why) { lines.Add((good ? "ok    " : "FAIL  ") + what + (good || why == "" ? "" : "  " + why)); if (chosen.Count == 1) Console.WriteLine("  " + lines[^1]); if (!good) Interlocked.Increment(ref failed); }
    try { all[name](Ok); } catch (Exception e) { Ok("the check itself broke", false, e.ToString()); } lock (gate) Console.WriteLine($"{name} ({clock.Elapsed.TotalSeconds:0} s)" + (chosen.Count == 1 ? "" : "\n  " + string.Join("\n  ", lines)));
});
Console.WriteLine(failed == 0 ? "All checks on real servers passed." : failed + " checks failed."); return failed == 0 ? 0 : 1;

static class Checks
{
    static void Try(LiveSite s, Action<string, bool, string> ok, Action<Action<string, bool, string>> what) { var bad = false; what((n, g, w) => { bad |= !g; ok(n, g, w); }); if (bad) Console.WriteLine($"--- {s.Name} said:\n    {s.Said()}\n    alarms: {string.Join(", ", s.Mirror.Points.Where(p => p.Use == PointUse.Alarm && s.Link.Read(p.Channel) is > 0).Select(p => p.Key + "=" + s.Link.Read(p.Channel)))}"); }

    // Rapid SCADA's Administrator is a Windows program. This is its own code for opening and saving a project, without its windows.
    public static void Administrator(Action<string, bool, string> ok)
    {
        var cat = Catalog.Load(); var top = Path.Combine(Path.GetTempPath(), "harmonia-live", "administrator"); if (Directory.Exists(top)) Directory.Delete(top, true);
        foreach (var file in new[] { "water-power", "leach-tank" })
        {
            var folder = Path.Combine(top, file); var doc = Diagram.Read(Catalog.Text(file + ".json"), cat); Site.WriteProject(folder, doc, cat, new() { Practice = false, ControllerHost = "192.168.1.20" }, SiteKeys.Fresh()); var points = doc.Points.Build(doc, cat).Count;
            (string Why, int Channels, int Users, string All) Look()
            {
                var p = new Scada.Admin.Project.ScadaProject(); if (!p.Load(Directory.GetFiles(folder, "*.rsproj").Single(), out var why)) return (why, 0, 0, ""); if (!p.ConfigDatabase.Load(out why)) return (why, 0, 0, ""); if (p.Instances.Count != 1) return ($"{p.Instances.Count} instances", 0, 0, "");
                var i = p.Instances[0]; if (!i.LoadAppConfig(out why)) return (why, 0, 0, ""); if (!i.ServerApp.Enabled || !i.CommApp.Enabled || i.ServerApp.AppConfig.ModuleCodes.Count == 0 || i.CommApp.AppConfig.Lines.Count == 0) return ("the server or the link is empty", 0, 0, "");
                return ("", p.ConfigDatabase.CnlTable.ItemCount, p.ConfigDatabase.UserTable.ItemCount, string.Join("\n", p.ConfigDatabase.AllTables.Select(t => t.Name + " " + t.ItemCount)));
            }
            var first = Look(); ok($"Rapid SCADA's Administrator can open the project of {file}: {first.Channels} channels, {first.Users} users, its server and its link", first.Why == "" && first.Channels >= points && first.Users > 0, first.Why + $" {points} points");
            var q = new Scada.Admin.Project.ScadaProject(); q.Load(Directory.GetFiles(folder, "*.rsproj").Single()); q.ConfigDatabase.Load(out _); q.Instances[0].LoadAppConfig(out _); foreach (var t in q.ConfigDatabase.AllTables) t.Modified = true;
            var saved = q.Save(q.FileName, out var no) && q.ConfigDatabase.Save(out no) && q.Instances[0].ServerApp.SaveConfig(out no) && q.Instances[0].CommApp.SaveConfig(out no); var again = Look(); ok("  and saves it with nothing lost", saved && again == first, no + again.Why);
        }
    }
    public static void Soak(Action<string, bool, string> ok, double minutes)
    {
        // With small steps between clean-ups, what is still in memory is what is really kept.
        Environment.SetEnvironmentVariable("DOTNET_GCgen0size", "0x400000"); using var s = new LiveSite("soak", "water-power.json", 20, false); var c = Stopwatch.StartNew(); s.SignIn(SiteKeys.Operator); var start = DateTime.UtcNow; var sizes = new List<double>(); int turns = 0, refused = 0, ran = 0, lost = 0; var why = "";
        double Size() => Process.GetProcesses().Sum(p => { try { return File.ReadAllText($"/proc/{p.Id}/cmdline").Contains(s.Folder) && p.Id != Environment.ProcessId ? p.WorkingSet64 / 1048576.0 : 0; } catch (Exception) { return 0; } });
        while (c.Elapsed.TotalMinutes < minutes)
        {
            // A person does the tests, starts the pump, holds the shops off for a moment, and lets them go.
            turns++; if (s.Morning() is { } no && !no.Contains("already")) { refused++; why = no; } if (s.Until(() => s.Get("f:303") == 1 || s.Get("o:lvl.0") > 95 || s.Get("o:sun.0") < 1, 15) >= 0) ran++; foreach (var v in new[] { 1.0, 0 }) if (s.Ask("h:cshop", v) is { } n) { refused++; why = n; } if (!s.Link.Up) lost++;
            Thread.Sleep(20000); sizes.Add(Size()); if (turns % 6 == 0) Console.WriteLine($"  {c.Elapsed.TotalMinutes:0} min: {turns} turns, {refused} refused, {sizes[^1]:0} MB, {(s.Heard(Health.Down, start) ? "went DOWN" : "well")}");
        }
        var third = sizes.Count / 3; var (early, late) = (sizes.Skip(third).Take(third).Average(), sizes.Skip(2 * third).Average());
        ok($"{c.Elapsed.TotalMinutes:0} minutes, which is {c.Elapsed.TotalHours * 20:0.0} hours at the plant: it never went down, and the screen never lost it", !s.Heard(Health.Down, start) && lost == 0, $"lost {lost} times"); ok($"  every one of {turns * 5} orders was taken", refused == 0, $"{refused} weren't: {why}");
        ok($"  its programs stay the same size: {early:0} MB in the middle, {late:0} MB at the end", late < early * 1.08, string.Join(" ", sizes.Select(x => x.ToString("0"))));
    }
    public static void Whole(Action<string, bool, string> report)
    {
        using var s = new LiveSite("whole", "water-power.json", 20, false); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); Ok("the server's channels are the ones in the diagram", s.Link.Mismatch(s.Mirror.Points).Result is null); Ok("readings come from the controller, through Rapid SCADA", s.Until(() => s.Get("o:lvl.0") is > 0 and <= 100 && s.Get("o:bat.0") is > 0, 30) >= 0);
            var none = s.Ask("o:go.0", 1); var wrong = s.Link.SignIn("admin", "wrong").Result; Ok("nobody gives an order without signing in, and a wrong password doesn't", none == "Sign in first." && wrong != null && s.Link.Who == null, $"{none} / {wrong}");
            var viewer = s.SignIn(SiteKeys.Viewer); var no = s.Ask("o:go.0", 1); Ok("someone who may only look gets a no from Rapid SCADA itself", viewer == null && no != null && s.Link.Who is { MayRun: false }, $"{viewer} / {no}");
            var oper = s.SignIn(SiteKeys.Operator); var live = s.Ask(PointMap.Sys.Live, 0); Ok("an operator may run the plant, but not decide whether the rules switch machines", oper == null && live != null && s.Link.Who is { MayRun: true, MayChange: false } && s.Get(PointMap.Sys.Live) == 1, $"{oper} / {live}");
            var direct = s.Ask("f:303", 1); Ok("an order straight to a machine is refused, with the reason", direct?.Contains("Only the rules") == true, direct ?? "it was taken"); var early = s.Ask("o:go.0", 1); Ok("Start is refused while the tests are missing, with the reason", early?.Contains("can't start yet") == true, early ?? "it was taken");
            var start = s.Morning(); var ran = s.Until(() => s.Get("f:303") == 1 && s.Get("f:403") == 1, 15); Ok($"after both tests, Start works: the pump reports that it runs {ran} s later", start == null && ran >= 0, start ?? "");
            var held = s.Ask("h:cpump", 1); var off = s.Until(() => s.Get("f:303") == 0 && s.Get("f:403") == 0, 15); Ok($"holding the pump off stops it {off} s later", held == null && off >= 0, held ?? ""); s.Ask("h:cpump", 0);
            s.SignIn(SiteKeys.Admin); s.Ask(PointMap.Sys.Fault, 4); s.Morning(); var alarm = s.Until(() => s.Alarm("eq.pump"), 40); s.Screen.Follow(s.Mirror, 1); var line = s.Screen.Alarms.Find(a => a.Key == "eq.pump"); Ok($"a pump that won't start raises an alarm, and the screen shows it with its text", alarm >= 0 && s.Until(() => { s.Screen.Follow(s.Mirror, 0); return s.Screen.Alarms.Exists(a => a.Key == "eq.pump" && a.Text == "River pump failed to start" && a.Level == 1); }, 5) >= 0, $"{alarm} {line?.Text}");
            Ok("the beacon at the plant rings for it too", s.Until(() => s.Get("f:405") == 1, 10) >= 0);
            // One is accepted the moment it comes, when its event may still be on its way to the disk. The other has stood for longer than the events that a screen reads again.
            bool Marked(string key) => s.Until(() => s.Link.AlarmEvent(s.Mirror.Points.First(p => p.Key == key).Channel) is { Ack: true, AckUserID: Site.AdminId }, 6) >= 0; s.Ask("o:tntu.0", 5); var fast = s.Until(() => s.Alarm("alm.1"), 10) >= 0 ? s.Ask("a:alm.1", -1) : "no alarm came"; Ok("an alarm that is accepted at once is kept in Rapid SCADA's events with the person's number", fast == null && Marked("a:alm.1"), fast ?? "");
            Thread.Sleep(32000); var seen = s.Ask("a:eq.pump", -1); Ok("and so is one that has stood for half a minute", seen == null && Marked("a:eq.pump"), seen ?? ""); s.Ask(PointMap.Sys.Fault, 0);
            var draws = ""; for (var k = 0; k < 20; k++) { s.Screen.Follow(s.Mirror, 0.2); var p = new SvgPainter(); new PlantView(s.Screen).Draw(p, Palette.Light); draws = p.Finish((0, 0, 9, 9), "#fff"); Thread.Sleep(100); } Ok("the plant view draws from the server's values alone", draws.Contains("Clean tank") && !draws.Contains("No data"), draws.IndexOf("No data") is > 0 and var i ? draws[(i - 200)..(i + 20)] : string.Join("|", System.Text.RegularExpressions.Regex.Matches(draws, ">([^<>]+)</text>").Select(m => m.Groups[1].Value)));
            var pump = s.Mirror.Points.First(p => p.Key == "f:303").Channel; var past = s.Until(() => s.Link.Past(pump, 0.5) is { Count: > 0 } h && h.Any(q => q.Value != null), 100); Ok("history: the archive has minutes of it", past >= 0, ""); Ok("nothing was wrong with the system meanwhile", !s.Told.Exists(t => t.H == Health.Down), string.Join("; ", s.Told.Select(t => t.Text)));
        });
    }

    public static void Server(Action<string, bool, string> report)
    {
        using var s = new LiveSite("server", "water-power.json", 1, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.SignIn(SiteKeys.Admin); var start = s.Morning(); var ran = s.Until(() => s.Box!.IsOn(303), 15); Ok("the plant runs", start == null && ran >= 0, start ?? ""); var hold = s.Ask("h:cshop", 1); s.Until(() => !s.Box!.IsOn(302), 10);
            var at = DateTime.UtcNow; LiveSite.Kill(s.Run.Server.Id); var off = s.Until(() => !s.Box!.IsOn(303), 20); Ok($"server killed: the controller stops the pump by itself {off} s later, and the homes keep their power", off is >= 0 and <= 13.5 && s.Box!.IsOn(301), $"{off}");
            var dark = s.Until(() => { s.Screen.Follow(s.Mirror, 0); return s.Get("o:lvl.0") == null || s.Run.Server.Up; }, 10); var back = s.Until(() => s.Get("o:lvl.0") != null && s.Get(PointMap.Sys.State) == 1 && s.Run.Server.Falls == 1, 40); Ok($"it starts again by itself, and readings are back {back} s later", back >= 0, $"{dark}");
            s.Until(() => s.Get("h:cshop") != null, 5); Ok("the shops are still held off, as a person asked, and the pump waits for a person", hold == null && s.Get("h:cshop") == 1 && !s.Box!.IsOn(302) && s.Get("o:go.0") == 0 && !s.Box.IsOn(303)); var again = s.Ask("o:go.0", 1); s.SignIn(SiteKeys.Admin); again = s.Ask("o:go.0", 1); Ok("one press on Start and it runs again: the hand tests weren't forgotten", again == null && s.Until(() => s.Box!.IsOn(303), 15) >= 0, again ?? "");
            LiveSite.Kill(s.Run.Comm.Id); off = s.Until(() => !s.Box!.IsOn(303), 40); var link = s.Until(() => !s.Alarm("sys.link") && s.Get("o:lvl.0") != null, 40); Ok($"link program killed: it's back {link} s later with no harm done", link >= 0 && s.Run.Comm.Falls == 1, $"{off}");
            // Half a memory file, and a server that falls at the same moment.
            LiveSite.Freeze(s.Run.Server.Id); var memory = Path.Combine(s.Folder, "ScadaServer", "Storage", "ModHarmonia", "memory.json"); var text = File.ReadAllText(memory); File.WriteAllText(memory, text[..(text.Length / 2)]); LiveSite.Kill(s.Run.Server.Id); var told = s.Until(() => s.Alarm("sys.memory"), 40); Ok("half a memory file: the older copy is used, the shops are still held off, and an alarm says so", told >= 0 && s.Get("h:cshop") == 1, $"{told} {s.Get("h:cshop")}");
        });
    }

    public static void Hang(Action<string, bool, string> report)
    {
        using var s = new LiveSite("hang", "water-power.json", 1, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.SignIn(SiteKeys.Admin); var start = s.Morning(); s.Until(() => s.Box!.IsOn(303), 15); s.Until(() => s.Run.Watch.Health is Health.Good or Health.Trouble, 20);
            var at = DateTime.UtcNow; var pid = s.Run.Server.Id; LiveSite.Freeze(pid); var off = s.Until(() => !s.Box!.IsOn(303), 20); Ok($"server frozen, so that it runs but does nothing: the controller stops the pump {off} s later", start == null && off is >= 0 and <= 14, start ?? $"{off}");
            var blank = s.Until(() => s.Get("o:lvl.0") == null, 20); s.Screen.Follow(s.Mirror, 0); Ok($"the screen shows no old value any more after {blank} s, and says why", blank is >= 0 and <= 12 && s.Screen.Alarms is [{ Key: "contact" }], string.Join(";", s.Screen.Alarms.Select(a => a.Key)));
            var told = s.Until(() => s.Heard(Health.Down, at), 40); Ok("the watcher outside says that it's down", told >= 0); var fresh = s.Until(() => s.Run.Server.Id != 0 && s.Run.Server.Id != pid, 90); Ok($"it's stopped by force and started afresh after {told + fresh + off:0} s", fresh >= 0); Ok("and the watcher says that it's up again", s.Until(() => s.Told.Count > 0 && s.Told[^1].H is Health.Good or Health.Trouble, 40) >= 0);
        });
    }

    public static void Line(Action<string, bool, string> report)
    {
        using var s = new LiveSite("cable", "water-power.json", 1, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.SignIn(SiteKeys.Admin); foreach (var (how, set) in new (string, Action<bool>)[] { ("a line that swallows everything without a word", v => s.Wire!.Swallow = v), ("a cable that is cut", v => s.Wire!.Cut = v) })
            {
                var start = s.Morning(); var ran = s.Until(() => s.Box!.IsOn(303), 15) >= 0; var at = DateTime.UtcNow; set(true); var off = s.Until(() => !s.Box!.IsOn(303), 20); var alarm = s.Until(() => s.Alarm("sys.link"), 30); Ok($"{how}: the controller stops the pump {off} s later, and an alarm comes {off + alarm:0} s later", ran && off is >= 0 and <= 13.5 && alarm >= 0, $"{start} {off} {alarm}");
                Ok("  no reading counts, and a person hears of it", s.Until(() => s.Get("o:lvl.0") == null && s.Get("o:bat.0") == null, 10) >= 0 && s.Until(() => s.Heard(Health.Trouble, at, "No contact with the site's controller"), 15) >= 0); set(false); var blip = false; var back = s.Until(() => { blip |= s.Box!.IsOn(303); return !s.Alarm("sys.link") && s.Get("o:lvl.0") != null; }, 60); s.Until(() => { blip |= s.Box!.IsOn(303); return false; }, 6); Ok($"  back on the line after {back} s, and no order that was stuck on the way starts the pump", back >= 0 && !blip && !s.Box!.IsOn(303), $"{back} {s.Get("o:go.0")} {s.Get("o:rdy.0")} {s.Get("f:303")}");
            }
        });
    }

    public static void Sensor(Action<string, bool, string> report)
    {
        using var s = new LiveSite("sensor", "leach-tank.json", 20, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.SignIn(SiteKeys.Admin); var up = s.Until(() => s.Get("o:ph.0") != null && !s.Alarm("sys.link"), 40); var air = s.Until(() => s.Box!.IsOn(202), 90); Ok("a gold leach tank runs on the same programs, and its air comes on", up >= 0 && air >= 0, $"{up} {air}");
            var faults = s.Box!.Plant.Faults.Select(f => f.Id).ToList(); var ph = faults.FindIndex(f => f is "ph" or "sensor" or "probe"); if (ph < 0) ph = faults.FindIndex(f => f != "" && Dead(f)); bool Dead(string f) { var p = Simulations.For("leach"); p.Fault = f; p.Step(1, 0); return p.Read(101) == null; }
            var asked = s.Ask(PointMap.Sys.Fault, ph); var off = s.Until(() => !s.Box.IsOn(202) && !s.Box.IsOn(201), 15); Ok($"the pH probe dies: lime and air are off {off} s later", ph > 0 && asked == null && off >= 0, $"{asked} {ph}"); var told = s.Until(() => s.Alarm("rd.ph"), 20); Ok("an alarm says that it has no reading, and the last good value isn't shown", told >= 0 && s.Get("o:ph.0") == null && s.Get("f:101") == null, $"{told} {s.Get("o:ph.0")}");
            Ok("Rapid SCADA's history has a hole there and not a flat line", s.Until(() => s.Link.Past(101, 0.2) is { Count: > 0 } h && h[^1].Value == null, 130) >= 0, string.Join(",", s.Link.Past(101, 0.2)?.Select(q => q.Value?.ToString("0.0") ?? "none") ?? []));
            LiveSite.Kill(s.Run.Server.Id); s.Until(() => s.Run.Server.Falls == 1 && s.Run.Server.Up, 10); var seen = 0; var wrong = 0; s.Until(() => { if (s.Link.Up) { seen++; if (s.Get("o:ph.0") != null || s.Get("f:101") != null) wrong++; } return s.Get(PointMap.Sys.State) == 1 && s.Get("o:lvl.0") != null; }, 40); Ok("and a restart doesn't bring the old value back to life", seen > 0 && wrong == 0, $"{wrong} of {seen}");
        });
    }

    public static void History(Action<string, bool, string> report)
    {
        using var s = new LiveSite("history", "water-power.json", 1, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.Until(() => s.Get("o:lvl.0") != null, 40); var early = s.Until(() => s.Alarm("sys.store"), 262); Ok("history is saved, and no alarm says otherwise", early < 0, $"{early}");
            // The folder of the archive turns into something that nobody can write in.
            var day = Directory.GetDirectories(Path.Combine(s.Folder, "Archive", "Min"))[0]; Directory.Move(day, day + ".away"); File.WriteAllText(day, ""); var told = s.Until(() => s.Alarm("sys.store"), 270); Ok($"the archive can't be written any more: an alarm says so {told:0} s later, and the rules go on", told >= 0 && s.Get("o:lvl.0") != null && s.Get(PointMap.Sys.State) == 1, $"{told}");
        });
    }

    public static void Disk(Action<string, bool, string> report)
    {
        // A disk of its own, so small that it can be filled.
        var root = "/tmp/harmonia-disk"; Directory.CreateDirectory(root); if (Process.Start("mount", ["-t", "tmpfs", "-o", "size=220m", "tmpfs", root]) is not { } m) { report("a full disk: not tried, because no small disk could be made here", true, ""); return; } m.WaitForExit(); if (m.ExitCode != 0) { report("a full disk: NOT TRIED, because no small disk could be made here", true, ""); return; }
        try
        {
            using var s = new LiveSite("disk", "water-power.json", 1, true, root); Try(s, report, ok =>
            {
                void Ok(string n, bool g, string w = "") => ok(n, g, w); s.SignIn(SiteKeys.Admin); var low = s.Until(() => s.Alarm("sys.disk"), 60); Ok("little room left: an alarm says so", low >= 0); var start = s.Morning(); s.Until(() => s.Box!.IsOn(303), 15);
                using (var f = new FileStream(Path.Combine(root, "filler"), FileMode.Create, FileAccess.Write, FileShare.None, 0)) { var b = new byte[1 << 20]; try { while (true) f.Write(b); } catch (IOException) { } try { while (true) { f.Write(b, 0, 512); f.Flush(true); } } catch (IOException) { } try { f.Dispose(); } catch (IOException) { } }
                var told = s.Until(() => s.Alarm("sys.store"), 60); Thread.Sleep(20000); Ok("no room at all: an alarm says that nothing is kept, and the plant runs on", start == null && told >= 0 && s.Box!.IsOn(303) && s.Get(PointMap.Sys.State) == 1, $"{start} {told} {s.Get(PointMap.Sys.State)}"); var held = s.Ask("h:cshop", 1); Ok("orders are still taken", held == null && s.Until(() => !s.Box!.IsOn(302), 10) >= 0, held ?? "");
                File.Delete(Path.Combine(root, "filler")); Ok("with room again, saving goes on by itself", s.Until(() => !s.Alarm("sys.store"), 260) >= 0);
            });
        }
        finally { Process.Start("umount", ["-l", root])?.WaitForExit(); }
    }

    public static void Swap(Action<string, bool, string> report)
    {
        using var s = new LiveSite("swap", "water-power.json", 1, true); Try(s, report, ok =>
        {
            void Ok(string n, bool g, string w = "") => ok(n, g, w); s.Until(() => s.Get("o:lvl.0") != null, 40); var answer = Path.Combine(s.Folder, "next-answer.txt"); string Put(string text) { File.Delete(answer); File.WriteAllText(s.Run.Next + ".new", text); File.Move(s.Run.Next + ".new", s.Run.Next, true); s.Until(() => File.Exists(answer), 110); Thread.Sleep(100); return File.Exists(answer) ? File.ReadAllText(answer) : "no answer"; }
            var up = s.Run.Server.Id; Ok("a file that is no diagram changes nothing", Put("{\"hello\": 1}").Contains("isn't a diagram") && s.Run.Server.Id == up, File.Exists(answer) ? File.ReadAllText(answer) : ""); var bad = Diagram.Read(s.Doc.Write(), LiveSite.Cat); bad.Wires.RemoveAll(q => q.To == new End("cpump", 0)); bad.Wires.Add(new(new("tntu", 2), new("cpump", 0))); var no = Put(bad.Write()); Ok("a diagram that could be unsafe is refused with the reason, and the old one runs on", no.StartsWith("Refused") && s.Run.Server.Id == up, no);
            var good = Diagram.Read(s.Doc.Write(), LiveSite.Cat); var extra = good.Add(LiveSite.Cat.Kinds["range"], 0, 900); extra.Set["lo"] = "10"; extra.Set["hi"] = "90"; good.Wires.Add(new(new("lvl", 0), new(extra.Id, 0))); var before = s.Mirror.Points.ToDictionary(p => p.Key, p => p.Channel); var yes = Put(good.Write()); s.Open(); var came = s.Until(() => s.Get($"o:{extra.Id}.0") != null, 40);
            Ok("a new node goes to work without anyone typing a channel number, and every old channel keeps its own", yes.StartsWith("Done") && came >= 0 && before.All(q => s.Mirror.Points.First(p => p.Key == q.Key).Channel == q.Value), yes); Ok("the diagram before it is kept", Directory.GetFiles(Path.Combine(s.Folder, "earlier")).Length == 1);
            // The files can't all be written halfway through.
            var block = Path.Combine(s.Folder, "ScadaComm", "Config", "ScadaCommConfig.xml.new"); Directory.CreateDirectory(block); good.Find(extra.Id)!.Title = "Another name"; var half = Put(good.Write()); s.Open(); var old = s.Until(() => s.Get($"o:{extra.Id}.0") != null && s.Get(PointMap.Sys.State) == 1, 60); Ok("a new diagram whose files can't be written: the one before it runs again, and it says so", half.StartsWith("The new diagram couldn't") && old >= 0 && s.Doc.Find(extra.Id)!.Title != "Another name", half); Directory.Delete(block);
            // Someone changes the running diagram behind Rapid SCADA's back.
            var file = Path.Combine(s.Folder, "Views", "Harmonia", "site.json"); File.WriteAllText(file, File.ReadAllText(file).Replace("\"303\"", "\"304\"").Replace(": 303", ": 304")); var at = DateTime.UtcNow; LiveSite.Kill(s.Run.Server.Id); var down = s.Until(() => s.Heard(Health.Down, at, "changed after it was put to work"), 60); Ok("a diagram that was changed behind its back never runs: the controller stays safe, and a person hears why", down >= 0 && s.Until(() => s.Box!.Safe, 15) >= 0 && !s.Box!.IsOn(303), string.Join("; ", s.Told.Select(t => t.Text)));
        });
    }

    public static void Starter(Action<string, bool, string> ok)
    {
        var folder = Path.Combine(Path.GetTempPath(), "harmonia-live", "starter"); if (Directory.Exists(folder)) Directory.Delete(folder, true); var exe = Path.Combine(AppContext.BaseDirectory, "Harmonia.Start.dll"); var said = new List<string>();
        Process Go(params string[] more) { var i = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true }; i.ArgumentList.Add(exe); foreach (var a in more) i.ArgumentList.Add(a); var p = Process.Start(i)!; p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (said) said.Add(e.Data); }; p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (said) said.Add(e.Data); }; p.BeginOutputReadLine(); p.BeginErrorReadLine(); return p; } bool Said(string s) { lock (said) return said.Exists(l => l.Contains(s)); }
        bool Wait(Func<bool> so, double seconds) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < seconds) { if (so()) return true; Thread.Sleep(100); } return false; } int[] Ours() => Process.GetProcesses().Where(p => { try { return File.ReadAllText($"/proc/{p.Id}/cmdline").Replace('\0', ' ').Contains(folder); } catch (Exception) { return false; } }).Select(p => p.Id).ToArray();
        var note = Path.Combine(Path.GetTempPath(), "harmonia-live", "told.txt"); File.Delete(note); using var a = Go("water-power", "--site", folder, "--no-window", "--port", "21900", "--tell", $"echo \"$HARMONIA_MESSAGE\" >> {note}"); ok("one command starts everything", Wait(() => Said("All is well") || Said("alarm"), 60), string.Join("\n    ", said));
        using var b = Go("water-power", "--site", folder, "--no-window", "--port", "21950"); ok("a second one in the same folder refuses, because two would give the same machines orders", Wait(() => b.HasExited, 20) && b.ExitCode == 1 && Said("already in use"), string.Join("\n    ", said)); var running = Ours().Length;
        var server = Process.GetProcesses().First(p => { try { return File.ReadAllText($"/proc/{p.Id}/cmdline").Replace('\0', ' ').Contains(folder + "/ScadaServer/Harmonia.Service.dll"); } catch (Exception) { return false; } }); LiveSite.Freeze(server.Id); ok("a frozen server sends a message to a person, through the command that they chose", Wait(() => File.Exists(note) && File.ReadAllText(note).Contains("DOWN", StringComparison.Ordinal), 60), File.Exists(note) ? File.ReadAllText(note) : "no message"); LiveSite.Wake(server.Id);
        LiveSite.Kill(a.Id); ok($"the starter is killed: the {running - 1} programs that it watched over stop by themselves, so that none runs on unwatched", running >= 4 && Wait(() => Ours().Length == 0, 30), $"{running}, left: {string.Join("; ", Ours().Select(p => p + " " + File.ReadAllText($"/proc/{p}/cmdline").Replace('\0', ' ')))}");
        lock (said) said.Clear(); using var c = Go("--site", folder, "water-power", "--no-window", "--port", "21900"); ok("started again, it carries on in the same folder", Wait(() => Said("All is well") || Said("alarm"), 60), string.Join("\n    ", said)); LiveSiteStop(c.Id); ok("asked to stop, it stops everything in good order", Wait(() => c.HasExited && Ours().Length == 0, 40) && c.ExitCode == 0, string.Join("\n    ", said)); foreach (var p in Ours()) LiveSite.Kill(p);
    }
    [System.Runtime.InteropServices.DllImport("libc")] static extern int kill(int pid, int signal); static void LiveSiteStop(int pid) => kill(pid, 15);
}
