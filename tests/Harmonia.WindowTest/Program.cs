using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Harmonia.Canvas;
using Harmonia.Desktop;
using Harmonia.WindowTest;
using static Harmonia.WindowTest.Person;

// Starts the real program, with its own start-up code, and uses its window from a second thread.
var folder = args.Length > 0 ? args[0] : "."; var complaints = new Complaints(); Trace.Listeners.Add(complaints); var me = new Person(folder); Exception? crash = null;
AppDomain.CurrentDomain.UnhandledException += (_, e) => Finish("The program crashed: " + e.ExceptionObject);
var user = new Thread(() => { try { while (!Started) Thread.Sleep(100); if (args.ElementAtOrDefault(1) == "film") FilmIt(); else UseIt(); } catch (Exception e) { crash = e; } finally { try { me.Try("Close the window", CloseIt); } catch (Exception e) { crash ??= e; } } }) { IsBackground = true };
user.Start();
var code = Harmonia.Desktop.Program.BuildAvaloniaApp().StartWithClassicDesktopLifetime([]);
user.Join(5000); me.Check("The program ends by itself with no error code", code == 0, "code " + code); Finish(crash?.ToString()); return;

void Finish(string? died)
{
    // What a computer without a desktop session, a graphics card or D-Bus always says. Anything else counts as wrong.
    string[] noDesktop = ["SESSION_MANAGER environment variable not defined", "is blacklisted by 'llvmpipe'", "[DBUS] Unable to connect to DBus", "Failed to resolve the accessibility bus address"]; File.WriteAllLines(Path.Combine(folder, "expected-here.txt"), complaints.Lines.Distinct().Where(l => noDesktop.Any(l.Contains)).Select(l => l.Replace("\0", "")));
    var said = complaints.Lines.Distinct().Where(l => !noDesktop.Any(l.Contains)).ToList(); File.WriteAllLines(Path.Combine(folder, "complaints.txt"), said); if (died != null) me.Results.Add(("The program and its test keep running", false, died)); if (said.Count > 0) me.Results.Add(("Avalonia logs no warning and no error", false, string.Join(" | ", said.Take(8))));
    var wrong = me.Results.Where(r => !r.Ok).ToList(); File.WriteAllLines(Path.Combine(folder, "results.txt"), me.Results.Select(r => $"{(r.Ok ? "ok" : "WRONG")}\t{r.What}\t{r.Detail}"));
    static string One(string s) => s.Replace("%", "%25").Replace("\r", "").Replace("\n", "%0A"); Console.WriteLine($"::notice::{me.Results.Count - wrong.Count} of {me.Results.Count} checks were right.");
    foreach (var some in wrong.Chunk(6).Take(9)) Console.WriteLine("::error::" + One(string.Join("\n", some.Select(r => $"{r.What}: {(r.Detail.Length > 700 ? r.Detail[..700] : r.Detail)}")))); Console.Out.Flush(); Environment.Exit(wrong.Count == 0 ? 0 : 1);
}

// Opens an example, and lets go of what was drawn before.
void Example(string name)
{
    me.Press(name); if (Until(() => Other("Save your changes?") != null, 1)) { Thread.Sleep(300); me.Press("Don't save", Other("Save your changes?")); } if (!Until(() => Ui(() => TheEngine.Doc.Name) == name && OpenTab == "Operate", 5)) throw new Exception($"The example \"{name}\" didn't open.");
}

void UseIt()
{
    if (!Until(() => Ui(() => Main.IsVisible && Main.IsActive), 15)) me.Check("The window opens and takes the keyboard", false); Thread.Sleep(1200);
    int Nodes() => Ui(() => TheEngine.Doc.Nodes.Count); int Wires() => Ui(() => TheEngine.Doc.Wires.Count); void Empty() { me.Click(Ui(() => { var c = RulesSheet; return c.PointToScreen(new Point(6, c.Bounds.Height - 6)); })); }
    FromNothing();
    me.Try("Slow the clock, so that the pictures hold still", () => { Example("Water and power");  me.Choose(Speeds, "Real time"); me.Check("Speed is real time", Ui(() => TheEngine.Doc.Speed) == 1); });
    me.Try("Plant view, water and power", () => { me.Check("An example opens ready to run", Ui(() => PlantSheet.IsVisible && !RulesSheet.IsVisible) && OpenTab == "Operate"); me.NothingCut("plant view"); me.Shot("plant-water"); });
    me.Try("Click equipment", () =>
    {
        foreach (var item in new[] { "tank", "pump", "batt", "gntu", "treat", "homes" }) { me.Click(Symbol(item)); me.Check($"Clicking {item} shows it in the panel", Ui(() => ThePlant.Selected) == item && Words().Contains(Ui(() => TheEngine.Doc.View.Find(item)!.Label))); me.NothingCut("panel for " + item); if (item is "tank" or "pump") me.Shot("plant-panel-" + item); }
        me.Press("Back to alarms"); me.Check("Back to alarms clears the choice", Ui(() => ThePlant.Selected) == null);
    });
    me.Try("Movement", () =>
    {
        // Everything that turns or flows, added up. It grows while something moves.
        double Turned() => Ui(() => { var m = PlantSheet.Stage!.Motion; return TheEngine.Doc.View.Items.Sum(i => m.PoseOf(i).Spin) + TheEngine.Doc.View.Pipes.Sum(p => Math.Abs(m.FlowOf(p).Phase)); }); long Painted() => Ui(() => PlantSheet.Pictures);
        (double Moved, double Pictures, double Core) In(double seconds) { var (a, n, cpu, clock) = (Turned(), Painted(), Environment.CpuUsage.TotalTime, Stopwatch.StartNew()); Thread.Sleep((int)(seconds * 1000)); var gone = clock.Elapsed.TotalSeconds; return (Turned() - a, (Painted() - n) / gone, (Environment.CpuUsage.TotalTime - cpu).TotalSeconds / gone); }
        static string Said3((double Moved, double Pictures, double Core) q) => $"{q.Pictures:0} pictures a second, {q.Core * 100:0} % of a core"; var costs = new List<string>();
        Until(() => Ui(() => PlantSheet.Rate) >= 30, 60); Thread.Sleep(3000); var full = In(5); me.Check("The running plant moves, and smoothly", full.Moved > 1 && full.Pictures > 17, Said3(full)); costs.Add("left to itself " + Said3(full)); me.Shot("moving");
        try { foreach (var rate in new[] { 60, 30, 20, 12 }) { Ui(() => PlantSheet.Fixed = rate); Thread.Sleep(600); costs.Add($"at {rate} " + Said3(In(4))); } } finally { Ui(() => PlantSheet.Fixed = null); }
        me.Choose(Moves, "Less"); Thread.Sleep(1500); var less = In(4); me.Check("With less movement nothing turns or flows", less.Moved == 0 && less.Pictures < 10, Said3(less)); costs.Add("less movement " + Said3(less)); me.Shot("moving-less"); me.Choose(Moves, "As the computer is set");
        me.Tab("Logic"); Thread.Sleep(1500); var rules = In(4); me.Check("Behind the rules view nothing is painted", rules.Pictures == 0, Said3(rules)); costs.Add("rules view " + Said3(rules)); me.Tab("Operate"); Thread.Sleep(1000);
        me.Press("Pause"); Thread.Sleep(2500); var one = me.Pixels(); var held = In(4); var two = me.Pixels(); me.Check("On pause it stands still, to the last dot", held.Moved == 0 && held.Pictures == 0 && one.SequenceEqual(two), Said3(held) + $", {one.Zip(two).Count(z => z.First != z.Second)} of {one.Length} differ"); costs.Add("on pause " + Said3(held)); me.Press("Run"); Thread.Sleep(1500);
        me.Choose(Speeds, "240 times"); Thread.Sleep(5000); costs.Add("at 240 times the speed " + Said3(In(4))); me.Choose(Speeds, "Real time");
        // A small computer: the whole program gets one processor core.
        static void Keep(string cores) { using var p = Process.Start(new ProcessStartInfo("taskset", $"-a -c -p {cores} {Environment.ProcessId}") { RedirectStandardOutput = true })!; p.StandardOutput.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("taskset ended with code " + p.ExitCode); }
        var cores = Environment.ProcessorCount; try
        {
            Keep("0"); Thread.Sleep(9000); var small = In(5); var clock = Stopwatch.StartNew(); me.Click(Symbol("tank")); var took = Until(() => Ui(() => ThePlant.Selected) == "tank", 5) ? clock.Elapsed.TotalSeconds : 99;
            me.Check("On one processor core it still moves, and a click still counts at once", small.Moved > 1 && small.Pictures > 5 && took < 1.5, Said3(small) + $", a click took {took:0.0} s with the mouse's own way there"); costs.Add("on one core " + Said3(small)); me.Press("Back to alarms");
        }
        finally { Keep("0-" + (cores - 1)); }
        Console.WriteLine("::notice::Movement: " + string.Join("; ", costs)); Example("Water and power"); me.Choose(Speeds, "Real time"); // from the start again, so that the day is still young for what comes next
    });
    me.Try("Rules view, water and power", () => { me.Tab("Logic"); me.Check("The rules view opens", Ui(() => RulesSheet.IsVisible && !PlantSheet.IsVisible)); Thread.Sleep(300); me.NothingCut("rules view"); me.Shot("rules-water"); });
    me.Try("Drag a box, and undo it", () =>
    {
        var n = Ui(() => TheEngine.Doc.Find("sun")!); var (x, y) = Ui(() => (n.X, n.Y)); var at = Head("sun"); me.Drag(at, new PixelPoint(at.X + 40, at.Y - 30)); var (x2, y2) = Ui(() => (TheEngine.Doc.Find("sun")!.X, TheEngine.Doc.Find("sun")!.Y));
        me.Check("The box moves with the mouse", x2 > x + 20 && y2 < y - 15, $"{x},{y} to {x2},{y2}"); me.Check("Its settings show in the panel", Words().Contains("Reading")); me.NothingCut("settings of a reading"); me.Shot("rules-box-settings"); me.Press("Undo"); me.Check("Undo puts it back", Ui(() => TheEngine.Doc.Find("sun")!.X) == x && Ui(() => TheEngine.Doc.Find("sun")!.Y) == y);
    });
    me.Try("Move and zoom the sheet", () =>
    {
        var a = ViewOf(RulesSheet); var corner = Ui(() => RulesSheet.PointToScreen(new Point(6, RulesSheet.Bounds.Height - 6))); me.Drag(corner, new PixelPoint(corner.X + 60, corner.Y - 40)); var b = ViewOf(RulesSheet); me.Check("Dragging the empty sheet moves it", Math.Abs(b.X - a.X - 60) < 3 && Math.Abs(b.Y - a.Y + 40) < 3, $"{a} to {b}");
        me.Wheel(Ui(() => RulesSheet.PointToScreen(new Point(300, 300))), -3); var c = ViewOf(RulesSheet); me.Check("The wheel zooms in", c.Zoom > b.Zoom); me.Shot("rules-zoomed-in"); me.Press("Fit"); me.Check("Fit shows it all again", Math.Abs(ViewOf(RulesSheet).Zoom - a.Zoom) < 0.01, $"{a.Zoom} then {ViewOf(RulesSheet).Zoom}");
    });
    me.Try("Keys", () =>
    {
        var nodes = Nodes(); me.Click(Head("tank")); var x = Ui(() => TheEngine.Doc.Find("tank")!.X); me.Key("Right"); me.Check("An arrow key moves the box", Ui(() => TheEngine.Doc.Find("tank")!.X) == x + 8); me.Key("Delete"); me.Check("Delete removes it", Nodes() == nodes - 1); me.Key("ctrl+z"); me.Key("ctrl+z"); me.Check("Ctrl+Z twice puts it all back", Nodes() == nodes && Ui(() => TheEngine.Doc.Find("tank")!.X) == x);
    });
    me.Try("Pull a wire", () =>
    {
        var before = Wires(); me.Drag(Output("ntu", 0), Input("ppc", 2), () => me.Shot("rules-pulling-a-wire")); me.Check("Pulling from a dot to a dot joins them", Wires() == before + 1, $"{before} wires, then {Wires()}"); me.Key("ctrl+z"); me.Check("Ctrl+Z takes the wire away", Wires() == before);
        me.Drag(Output("sun", 0), Input("noh", 0)); me.Check("A wire that doesn't fit is refused, and it says why", Wires() == before && Said.Contains("That input takes on or off, not a number"), Said);
        me.Drag(Output("fill", 0), Input("run", 2)); me.Check("A loop is refused, and it says why", Wires() == before && Said.Contains("That would make a loop"), Said); me.Shot("rules-refused-wire");
    });
    me.Try("A plot with an upside-down scale", () =>
    {
        Empty(); var nodes = Nodes(); me.Press("Plot"); me.Check("A new plot is on the sheet", Nodes() == nodes + 1); me.Check("And all of it is in sight", Ui(() => { var n = TheEngine.Doc.Nodes[^1]; var (vx, vy, z) = ViewOf(RulesSheet); return vx + n.X * z >= 0 && vy + n.Y * z >= 0 && vx + (n.X + 380) * z <= RulesSheet.Bounds.Width && vy + (n.Y + 212) * z <= RulesSheet.Bounds.Height; })); me.Fill("Bottom of the scale (blank for automatic)", "500"); Thread.Sleep(400); me.Check("Typing 500 for its bottom does no harm", !Words().Contains("Harmonia had an error"), Words().Split('\n').FirstOrDefault(l => l.Contains("had an error")) ?? ""); me.Shot("rules-new-plot"); me.Press("Remove"); me.Press("Undo"); me.Press("Undo"); me.Press("Undo"); me.Check("Undo takes it all back", Nodes() == nodes);
    });
    me.Try("Make one part out of several", () =>
    {
        Empty(); var (nodes, parts) = (Nodes(), Ui(() => TheEngine.Doc.Parts.Count)); foreach (var id in new[] { "rsen", "rntu", "rcl" }) me.Click(Head(id), "shift"); me.Check("Shift and click picks several", Ui(() => TheScene.Group.Count) == 3 && Words().Contains("3 parts picked"), Ui(() => string.Join(",", TheScene.Group)));
        me.NothingCut("several parts picked"); me.Shot("rules-parts-picked"); me.Fill("Name of the new part", "Is the water good"); me.Press("Make one part of these"); me.Check("The three become one", Nodes() == nodes - 2 && Ui(() => TheEngine.Doc.Parts.Count) == parts + 1, Said); me.Check("The new part is named", Ui(() => TheEngine.Doc.Parts.Exists(p => p.Name == "Is the water good"))); me.Check("The new part covers no other", Ui(() => { var m = TheEngine.Doc.Nodes[^1]; double w = TheScene.KindOf(m).Width, h = TheScene.Tall(m); return TheEngine.Doc.Nodes.All(n => n == m || n.X >= m.X + w || m.X >= n.X + TheScene.KindOf(n).Width || n.Y >= m.Y + h || m.Y >= n.Y + TheScene.Tall(n)); })); Thread.Sleep(1300); me.Check("It works within a second, also on a slow clock", Ui(() => TheEngine.Out(TheEngine.Doc.Nodes[^1].Id).All(v => v != null))); me.Shot("rules-one-part"); me.NothingCut("settings of a part you made");
        me.Press("Undo"); me.Check("Undo brings the three back", Nodes() == nodes && Ui(() => TheEngine.Doc.Parts.Count) == parts);
    });
    me.Try("What must be fixed", () =>
    {
        Empty(); me.Click(Head("cpump")); var was = Ui(() => TheEngine.Doc.Find("cfill")!["channel"]); me.Fill("Command channel (0 for a new one)", was); Empty(); me.Check("Two rules on one machine must be fixed", Words().Contains("Fix before it can run a real plant") && Words().Contains("switch the same machine"), Words().Split('\n').FirstOrDefault(l => l.Contains("machine")) ?? ""); me.NothingCut("what must be fixed"); me.Shot("rules-must-be-fixed");
        me.Press("Undo"); Empty(); me.Check("Undo clears it", !Words().Contains("switch the same machine"));
    });
    me.Try("Define new equipment", () =>
    {
        Empty(); var nodes = Nodes(); me.Press("New equipment"); if (!Until(() => Other("Define your own equipment") != null, 5)) throw new Exception("The form didn't open."); Thread.Sleep(500); var form = Other("Define your own equipment")!; me.NothingCut("the form", form); me.Shot("form-new-equipment");
        me.Press("Add it", form); me.Check("An empty form isn't taken, and it says why", Words(form).Contains("Give it a name.")); me.Fill("Borehole pump", "Borehole pump 2", form); me.Fill("Flow", "Flow", form); me.Fill("unit", "L/s", form); me.Fill("Flow", "Running", form, 1); me.Choose(Ui(() => form.FindAll<ComboBox>()[2]), "On or off"); me.Choose(Ui(() => form.FindAll<ComboBox>()[0]), "Pump"); me.Fill("Run", "Run", form); me.Shot("form-filled-in"); me.Press("Add it", form);
        me.Check("The new equipment is on both screens", Until(() => Nodes() == nodes + 1, 3) && Ui(() => TheEngine.Doc.View.Items.Any(i => i.Label == "Borehole pump 2")), Said); Thread.Sleep(400); me.Shot("rules-new-equipment"); me.Tab("Operate"); me.Check("And all of it is in sight there", Ui(() => { var i = TheEngine.Doc.View.Items[^1]; var (vx, vy, z) = ViewOf(PlantSheet); var (w, h) = ThePlant.Size(i); return vx + i.X * z >= 0 && vy + i.Y * z >= 0 && vx + (i.X + w) * z <= PlantSheet.Bounds.Width && vy + (i.Y + h + 40) * z <= PlantSheet.Bounds.Height; })); me.Shot("plant-new-equipment"); me.Press("Undo"); me.Check("One Undo takes it away again", Nodes() == nodes && Ui(() => TheEngine.Doc.Types.Count) == 0);
    });
    me.Try("Operator screen in a window of its own", () =>
    {
        me.Tab("Logic"); Empty(); var b = Ui(() => TheScene.ButtonOf(TheEngine.Doc.Find("scr")!)!); me.Click(On(Ui(() => RulesSheet), b.X + b.W / 2, b.Y + b.H / 2)); if (!Until(() => Other("Operator screen") != null, 4)) throw new Exception("It didn't open."); Thread.Sleep(700); me.Shot("operator-screen"); me.Key("alt+F4"); me.Check("Alt+F4 closes that window alone", Until(() => Other("Operator screen") == null, 4) && Ui(() => Main.IsVisible)); Thread.Sleep(300);
    });

    me.Try("The river pump won't start", () =>
    {
        me.Tab("Operate"); me.Choose(Speeds, "240 times"); if (!Until(() => Ui(() => TheEngine.WatchOf(TheEngine.Doc.View.Find("pump")!).Asked == true && TheEngine.Live().All(a => a.Level > 1)), 200)) throw new Exception("The rules never asked for the pump."); me.Choose(Speeds, "60 times"); me.Choose(Faults, "River pump won't start");
        me.Check("The most urgent alarm comes up", Until(() => Ui(() => TheEngine.Live().Any(a => a.Level == 1 && a.From == "pump" || a.Key == "eq.pump")), 20), Ui(() => string.Join("; ", TheEngine.Live().Select(a => a.Level + " " + a.Text)))); me.Choose(Speeds, "Real time"); Thread.Sleep(400); me.NothingCut("alarm list"); me.Shot("fault-alarm");
        me.Click(Symbol("pump")); me.Check("Clicking the pump says what's wrong", Words().Contains("Failed to start") || Words().Contains("Stopped by itself") || Words().Contains("tripped"), Words().Replace("\n", " / ")); me.NothingCut("panel for the failed pump"); me.Shot("fault-pump"); me.Tab("Alarms"); Thread.Sleep(300); me.Check("The alarms tab tells what happened, and when", Words().Contains("What happened") && Words().Contains("Alarm: River pump") && Ui(() => Main.FindAll<Button>().Any(b => b.Content as string is { } t && t.StartsWith("Alarms ("))), Words().Replace("\n", " / ")); me.NothingCut("the alarms tab"); me.Shot("alarms-tab"); me.Tab("Operate"); me.Click(Symbol("pump")); me.Press("Accept"); me.Check("Accept marks the alarm as seen", Ui(() => TheEngine.Alarms.Any(a => a.Key == "eq.pump" && a.Seen)) && Words().Contains("accepted")); me.Shot("fault-accepted");
        me.Press("Back to alarms"); me.Press("Set aside 1 h"); me.Check("An alarm can be set aside", Words().Contains("Set aside") && Words().Contains("Bring back")); me.Press("Bring back"); me.Check("It can be brought back", !Words().Contains("set aside until")); me.Choose(Faults, "Nothing wrong"); me.Choose(Speeds, "60 times"); me.Check("The alarm ends when the pump runs", Until(() => Ui(() => TheEngine.Live().All(a => a.Key != "eq.pump" || !a.Active)), 20)); me.Choose(Speeds, "Real time");
    });
    me.Try("Hold a machine off", () => { me.Press("Fit"); me.Click(Symbol("homes")); me.Press("Hold it off"); Until(() => Words().Contains("Held off by hand"), 3); me.Check("It says that it's held, and that this is no safety lock", Words().Contains("Held off by hand") && Words().Contains("isn't a safety lock")); me.Shot("held-off"); me.Press("Let the rules run it");
        // Something changes at the plant while the button is down. The press must count all the same, and the panel must show the change after it.
        Until(() => Words().Contains("Hold it off"), 3); Thread.Sleep(400); AlarmLine news = new() { Key = "test.0", Text = "Something new", Level = 3, From = "homes", Time = Ui(() => TheEngine.Time) };
        me.PressSlowly("Hold it off", () => { Ui(() => { TheEngine.Alarms.Add(news); return true; }); Thread.Sleep(700); });
        me.Check("A press counts, even when the plant changes while the button is down", Until(() => Ui(() => ThePlant.StateOf(TheEngine.Doc.View.Find("homes")!).Held), 3)); me.Check("The panel is made afresh after that", Until(() => Words().Contains("Held off by hand"), 3));
        Ui(() => TheEngine.Alarms.Remove(news)); me.Press("Let the rules run it"); me.Press("Back to alarms");
    });
    me.Try("A button slides under the mouse", () =>
    {
        AlarmLine Made(string key, string text, double later) => new() { Key = key, Text = text, Level = 1, From = "homes", Time = Ui(() => TheEngine.Time) + later }; AlarmLine one = Made("test.1", "The first one", 0), two = Made("test.2", "A newer one", 1); Until(() => Words().Contains("larms"), 3);
        Ui(() => { TheEngine.Alarms.Clear(); TheEngine.Alarms.Add(one); return true; }); Until(() => Words().Contains("The first one"), 3); var noticed = me.PressAsItMoves("Accept", () => Ui(() => { TheEngine.Alarms.Insert(0, two); return true; }));
        me.Check("A press never lands on what has just taken a button's place", noticed && Ui(() => !one.Seen && !two.Seen), $"noticed {noticed}, first {one.Seen}, newer {two.Seen}"); me.Check("And it says so", Until(() => Said.Contains("Press again"), 2), Said); me.Shot("press-again");
        Thread.Sleep(800); me.Press("Accept"); me.Check("Pressed again, it takes the one that stands there now", Until(() => Ui(() => two.Seen && !one.Seen), 3)); Ui(() => { TheEngine.Alarms.Clear(); return true; }); Thread.Sleep(700);
    });
    me.Try("Arrange the plant", () =>
    {
        me.Tab("Design"); var (x, pipes) = Ui(() => (TheEngine.Doc.View.Find("taps")!.X, TheEngine.Doc.View.Pipes.Count)); var at = Symbol("taps"); me.Drag(at, new PixelPoint(at.X - 30, at.Y + 40)); me.Check("Equipment moves", Ui(() => TheEngine.Doc.View.Find("taps")!.X) < x); me.NothingCut("setting up a symbol"); me.Drag(Side("taps", 'b'), Side("waste", 'r')); me.Check("A pipe can be pulled between two blue dots", Ui(() => TheEngine.Doc.View.Pipes.Count) == pipes + 1, Said); me.NothingCut("setting up a pipe"); me.Shot("arranging"); me.Press("Undo"); me.Press("Undo"); me.Check("Undo twice puts it all back", Ui(() => TheEngine.Doc.View.Pipes.Count) == pipes && Ui(() => TheEngine.Doc.View.Find("taps")!.X) == x); me.Tab("Operate");
    });

    var leach = Ui(() => Diagram.Read(Catalog.Text("leach-tank.json"), Catalog.Load()).Name);
    me.Try("The other diagram", () => { me.Press(leach); me.Choose(Speeds, "Real time"); Thread.Sleep(500); me.NothingCut("plant view, " + leach); me.Shot("plant-leach"); me.Tab("Logic"); Thread.Sleep(300); me.Shot("rules-leach"); me.Tab("Operate"); me.Tick("Calm grey look"); Thread.Sleep(200); me.Shot("plant-leach-calm"); me.Tick("Calm grey look"); });
    me.Try("Save, and open it again", () =>
    {
        var file = Path.Combine(Path.GetTempPath(), "harmonia-saved.json"); File.Delete(file); me.Tab("Logic"); var at = Head("ph"); me.Drag(at, new PixelPoint(at.X + 20, at.Y - 10)); var x = Ui(() => TheEngine.Doc.Find("ph")!.X);
        me.Press("Save as"); Thread.Sleep(2500); me.Shot("save-as"); me.Key("ctrl+a"); me.Type(file); me.Key("Return"); me.Check("Save as writes the file, and says so", Until(() => File.Exists(file) && Said.Contains("Saved"), 6), Said); if (!File.Exists(file)) { me.Key("Escape"); return; }
        me.Check("The file holds the diagram", Diagram.Read(File.ReadAllText(file), Catalog.Load()).Find("ph")?.X == x); me.Check("No half-written file is left behind", !File.Exists(file + ".saving")); me.Tab("Logic"); me.Click(Head("ph")); me.Key("Right"); var x3 = Ui(() => TheEngine.Doc.Find("ph")!.X); me.Press("Save"); me.Check("Save writes it again without asking", Until(() => Diagram.Read(File.ReadAllText(file), Catalog.Load()).Find("ph")?.X == x3, 4) && x3 == x + 8, Said); x = x3; Example("Water and power"); me.Check("After saving it leaves without asking", Until(() => Ui(() => TheEngine.Doc.Name) == "Water and power", 3)); 
        me.Press("Open"); Thread.Sleep(2500); me.Shot("open"); var asker = Person.Active(); if (Other("Open a diagram") is { } own) { me.Click(Ui(() => { var b = own.FindAll<TextBox>().First(b => Directory.Exists(b.Text)); return b.PointToScreen(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2)); })); me.Key("ctrl+a"); me.Type(file); } else { me.Key("ctrl+l"); Thread.Sleep(500); me.Key("ctrl+a"); me.Type(file); Thread.Sleep(700); me.Shot("open-typed"); } me.Key("Return"); me.Check("Open brings it back", Until(() => Ui(() => TheEngine.Doc.Name) == leach && Ui(() => TheEngine.Doc.Find("ph")?.X) == x, 6), $"the dialog was \"{asker}\", and now \"{Person.Active()}\" is in front"); if (!Person.Active().EndsWith("Harmonia")) { me.Key("Escape"); Thread.Sleep(500); }
        me.Press("Save as"); Thread.Sleep(2000); me.Key("ctrl+a"); me.Type("/usr/harmonia-saved.json"); me.Key("Return"); me.Check("Where it may not write, it says that nothing was saved", Until(() => Said.Contains("wasn't saved"), 5), $"{Said} \"{Person.Active()}\" is in front"); me.Shot("not-saved"); if (!Person.Active().EndsWith("Harmonia")) { me.Key("Escape"); Thread.Sleep(500); } me.Tab("Operate");
    });
    me.Try("Leave with unsaved changes", () =>
    {
        Example("Water and power"); me.Choose(Speeds, "Real time"); me.Tab("Logic"); me.Click(Head("sun")); me.Press("Leach tank"); me.Check("A click alone is no change to save", Until(() => Ui(() => TheEngine.Doc.Name) == leach, 3)); Example("Water and power"); me.Choose(Speeds, "Real time");
        me.Tab("Logic"); var at = Head("sun"); me.Drag(at, new PixelPoint(at.X + 30, at.Y)); me.Press("Leach tank"); if (!Until(() => Other("Save your changes?") != null, 4)) throw new Exception("It didn't ask."); Thread.Sleep(400); var ask = Other("Save your changes?")!; me.NothingCut("the question about saving", ask); me.Shot("save-your-changes"); me.Press("Keep working", ask); Thread.Sleep(300); me.Check("Keep working keeps the diagram", Ui(() => TheEngine.Doc.Name) == "Water and power");
        me.Key("alt+F4"); me.Check("Closing asks as well", Until(() => Other("Save your changes?") != null, 4) && Ui(() => Main.IsVisible)); me.Press("Keep working", Other("Save your changes?")); Thread.Sleep(300); me.Press("Leach tank"); Until(() => Other("Save your changes?") != null, 4); me.Press("Don't save", Other("Save your changes?")); me.Check("Don't save lets it go", Until(() => Ui(() => TheEngine.Doc.Name) == leach, 3));
    });
    // From here on with a real Rapid SCADA server, when tests/window/use.sh has started one.
    if (Environment.GetEnvironmentVariable("HARMONIA_SITE") is { Length: > 0 } site) LiveSite(site); else me.Check("A real Rapid SCADA server is there to connect to", false, "HARMONIA_SITE is empty");
    me.Try("A small laptop screen", () => { Example("Water and power"); me.Choose(Speeds, "Real time"); Dispatcher.UIThread.Invoke(() => { Main.Width = 1280; Main.Height = 680; }); Thread.Sleep(700); me.Press("Fit"); me.NothingCut("plant view on a small screen"); me.Shot("small-plant"); me.Tab("Design"); me.NothingCut("the ribbon on a small screen"); var far = me.Tile("New equipment"); me.Check("The end of a long ribbon can be reached", far.X > 0); me.Shot("small-design"); me.Tab("Logic"); me.Press("Fit"); me.NothingCut("rules view on a small screen"); me.Shot("small-rules"); });
    me.Try("In the dark", () => { Dispatcher.UIThread.Invoke(() => { Main.Width = 1500; Main.Height = 900; Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; }); Thread.Sleep(700); me.Tab("Logic"); me.Press("Fit"); me.Shot("dark-rules"); me.Tab("Design"); me.Shot("dark-design"); me.Tab("Historian"); Thread.Sleep(1200); me.Shot("dark-historian"); me.Tab("Examples"); me.Shot("dark-examples"); me.Tab("Operate"); me.Press("Fit"); me.Shot("dark-plant"); Dispatcher.UIThread.Invoke(() => { Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light; }); Thread.Sleep(300); });
    me.Try("An error that nobody foresaw", () =>
    {
        me.Check("There was no error until now", !Words().Contains("Harmonia had an error"), Words().Split('\n').FirstOrDefault(l => l.Contains("had an error")) ?? ""); Dispatcher.UIThread.Post(() => throw new InvalidOperationException("Thrown on purpose, by the window test"));
        me.Check("The window stays, and says so", Until(() => Words().Contains("Harmonia had an error"), 4)); me.NothingCut("the error line"); me.Shot("error-on-purpose"); me.Tab("Logic"); me.Check("It still works after that", Ui(() => RulesSheet.IsVisible));
    });
}

// From an empty window to a plant that runs: everything is dragged in from the ribbon with the real mouse.
void FromNothing()
{
    PixelPoint Spot(double x, double y) => Ui(() => PlantSheet.PointToScreen(new Point(PlantSheet.Bounds.Width * x, PlantSheet.Bounds.Height * y))); int Items() => Ui(() => TheEngine.Doc.View.Items.Count); PlantItem Last() => Ui(() => TheEngine.Doc.View.Items[^1]);
    string Put(string tile, PixelPoint at) { var was = Items(); me.Drag(me.Tile(tile), at, () => { if (was == 1) me.Shot("dragging-from-the-ribbon"); }); if (!Until(() => Items() == was + 1, 3)) throw new Exception(tile + " didn't land."); return Last().Id; }
    me.Try("It opens empty", () => { me.Check("Nothing is on the plant, and it's ready to draw", Ui(() => TheEngine.Doc.View.Items.Count + TheEngine.Doc.Nodes.Count) == 0 && OpenTab == "Design" && Words().Contains("Drag equipment here from the ribbon"), OpenTab); me.NothingCut("the empty window"); me.Shot("empty"); });
    me.Try("Every tab opens", () => { foreach (var tab in new[] { "File", "Operate", "Design", "Logic", "Alarms", "Historian", "Devices", "Examples" }) { me.Tab(tab); Thread.Sleep(300); me.Check(tab + " opens", OpenTab == tab); me.NothingCut("the tab " + tab + " of an empty plant"); me.Shot("tab-" + tab.ToLowerInvariant()); } });
    me.Try("Build a plant from nothing", () =>
    {
        me.Tab("Design"); var at = Spot(0.2, 0.45); var river = Put("River", at); var (cx, cy) = Ui(() => { var i = Last(); var (w, h) = ThePlant.Size(i); return (i.X + w / 2, i.Y + h / 2); }); var landed = On(Ui(() => PlantSheet), cx, cy); me.Check("It lands where it's let go", Math.Abs(landed.X - at.X) < 8 && Math.Abs(landed.Y - at.Y) < 8, $"{at} and {landed}");
        var pump = Put("Pump", Spot(0.47, 0.45)); var tank = Put("Tank", Spot(0.74, 0.45)); var second = Put("Pump", Spot(0.47, 0.8)); me.Check("A second pump gets a name of its own", Ui(() => TheEngine.Doc.View.Find(second)!.Label) == "Pump 2"); me.Press("Undo"); me.Check("Undo takes it away", Items() == 3); me.Press("Fit");
        me.Drag(Side(river, 'r'), Side(pump, 'l')); me.Drag(Side(pump, 'r'), Side(tank, 'l')); me.Check("Two pipes join the three", Ui(() => TheEngine.Doc.View.Pipes.Count) == 2, Said); me.Shot("three-joined");
        me.Click(Symbol(pump)); me.Choose(Person.List("Switched by this command"), "A new command"); me.Check("The pump has a command and a running signal", Ui(() => TheEngine.Doc.View.Find(pump)! is { Command: not null, Run: > 0 }), Said); me.NothingCut("setting up a new pump"); me.Shot("pump-set-up");
        me.Click(Symbol(tank)); me.Choose(Person.List("Shows this reading"), "A new reading"); me.Check("The tank has a reading, and shows its level", Until(() => Ui(() => ThePlant.LevelOf(TheEngine.Doc.View.Find(tank)!)) == 60, 4)); me.NothingCut("setting up a new tank"); me.Shot("tank-set-up");
        me.Tab("Logic"); me.Press("Fit"); var c = Ui(() => RulesSheet); var nodes = Ui(() => TheEngine.Doc.Nodes.Count); me.Drag(me.Tile("Switch by hand"), Ui(() => c.PointToScreen(new Point(c.Bounds.Width * 0.45, c.Bounds.Height * 0.7))), () => me.Shot("dragging-into-logic")); if (!Until(() => Ui(() => TheEngine.Doc.Nodes.Count) == nodes + 1, 3)) throw new Exception("The switch didn't land.");
        var hand = Ui(() => TheEngine.Doc.Nodes[^1].Id); var command = Ui(() => TheEngine.Doc.View.Find(pump)!.Command!); me.Drag(Output(hand, 0), Input(command, 0)); me.Check("The switch is wired to the pump's command", Ui(() => TheEngine.Doc.Wires.Count) == 1, Said); me.Shot("logic-wired");
        var b = Ui(() => TheScene.ButtonOf(TheEngine.Doc.Find(hand)!)!); me.Click(On(c, b.X + b.W / 2, b.Y + b.H / 2)); me.Tab("Operate"); me.Check("Turned on, the pump runs and the water flows", Until(() => Ui(() => TheEngine.WatchOf(TheEngine.Doc.View.Find(pump)!).Ran == 1 && TheEngine.Doc.View.Pipes.All(p => ThePlant.Flows(p))), 8)); Thread.Sleep(1500); me.Choose(Speeds, "60 times"); me.Check("The tank fills", Until(() => Ui(() => ThePlant.LevelOf(TheEngine.Doc.View.Find(tank)!)) > 64, 12)); me.Shot("it-runs"); me.NothingCut("a plant of one's own"); me.Choose(Speeds, "Real time");
    });
    me.Try("Let go in the wrong place", () =>
    {
        me.Tab("Design"); var was = Items(); me.Drag(me.Tile("Valve"), Ui(() => { var s = (ScrollViewer)Main.FindAll<ScrollViewer>().First(v => v.Width == 300); return s.PointToScreen(new Point(150, 400)); })); Thread.Sleep(300); me.Check("Outside the sheet nothing is added", Items() == was);
        me.Press("Valve"); me.Check("A plain click puts it in the middle", Until(() => Items() == was + 1, 3)); me.Press("Undo"); me.Check("And Undo takes it back", Items() == was);
    });
    me.Try("The historian, the devices and the examples", () =>
    {
        Example("Water and power"); me.Choose(Speeds, "Real time"); me.Tab("Historian"); Thread.Sleep(1300); int Lines() => Ui(() => ((ChartView)Main.FindAll<ChartView>().Single()).Chart.Lines.Count); me.Check("The chart opens with some readings", Lines() == 6 && Ui(() => Main.FindAll<ChartView>().Single().Chart.Lines.All(l => l.Points.Count > 100)), Lines().ToString()); me.NothingCut("the historian"); me.Shot("historian");
        me.Tick("Ready to run"); me.Check("A tick puts another one on it", Until(() => Lines() == 7, 3)); me.Choose(Ui(() => Main.FindAll<ComboBox>().First(b => b.Items.Contains("7 days"))), "8 hours"); me.Point(Ui(() => { var v = Main.FindAll<ChartView>().Single(); return v.PointToScreen(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2)); })); Thread.Sleep(300); me.Check("Pointing at it shows one moment", Ui(() => Main.FindAll<ChartView>().Single().Chart.At) != null); me.Shot("historian-one-moment");
        var file = Path.Combine(Path.GetTempPath(), "harmonia-history.csv"); File.Delete(file); me.Press("Export"); Thread.Sleep(2500); me.Key("ctrl+a"); me.Type(file); me.Key("Return"); me.Check("Export writes a table", Until(() => File.Exists(file) && File.ReadLines(file).Count() > 100, 8), Said); if (File.Exists(file)) me.Check("With a column for each line", File.ReadLines(file).First().Split(',').Length == 8, File.ReadLines(file).First()); if (!Person.Active().EndsWith("Harmonia")) { me.Key("Escape"); Thread.Sleep(500); }
        me.Tab("Devices"); Thread.Sleep(1200); me.Check("Every channel is listed with its value", Words().Contains("River pump") && Words().Contains("Coil 2") && !Words().Contains("no signal"), Words().Replace("\n", " / ")); me.NothingCut("the devices"); me.Shot("devices");
    });
}

// Plays three scenes for the camera. The mouse is the real one, and the plant is the simulated one.
// From an empty window to water that flows, at the pace of somebody who shows it to a friend.
void FilmBuilding() => me.Try("A plant is built from nothing", () =>
{
    PixelPoint Spot(Control c, double x, double y) => Ui(() => c.PointToScreen(new Point(c.Bounds.Width * x, c.Bounds.Height * y))); Diagram Doc() => TheEngine.Doc; PlantItem Last() => Ui(() => Doc().View.Items[^1]); string river = "", pump = "", tank = ""; var gear = Ui(() => PlantSheet); var rules = Ui(() => RulesSheet);
    string Put(string tile, double x, double y) { var was = Ui(() => Doc().View.Items.Count); me.Drag(me.Tile(tile), Spot(gear, x, y), () => Thread.Sleep(250)); if (!Until(() => Ui(() => Doc().View.Items.Count) == was + 1, 3)) throw new Exception(tile + " didn't land."); Thread.Sleep(350); return Last().Id; }
    me.Film("plant-from-nothing", 100, () =>
    {
        Thread.Sleep(1200); river = Put("River", 0.17, 0.5); pump = Put("Pump", 0.45, 0.5); tank = Put("Tank", 0.74, 0.42); me.Drag(Side(river, 'r'), Side(pump, 'l')); Thread.Sleep(300); me.Drag(Side(pump, 'r'), Side(tank, 'l')); Thread.Sleep(700);
        me.Click(Symbol(pump)); Thread.Sleep(700); me.Choose(Person.List("Switched by this command"), "A new command"); Thread.Sleep(700); me.Click(Symbol(tank)); Thread.Sleep(500); me.Choose(Person.List("Shows this reading"), "A new reading"); Thread.Sleep(900);
        me.Tab("Logic"); me.Press("Fit"); Thread.Sleep(700); me.Drag(me.Tile("Switch by hand"), Spot(rules, 0.3, 0.72), () => Thread.Sleep(250)); Thread.Sleep(600); var hand = Ui(() => Doc().Nodes[^1].Id); me.Drag(Output(hand, 0), Input(Ui(() => Doc().View.Find(pump)!.Command!), 0)); Thread.Sleep(900);
        var b = Ui(() => TheScene.ButtonOf(Doc().Find(hand)!)!); me.Click(On(rules, b.X + b.W / 2, b.Y + b.H / 2)); Thread.Sleep(900); me.Tab("Operate"); Thread.Sleep(900); me.Choose(Speeds, "60 times"); me.Point(Spot(gear, 0.6, 0.9)); Thread.Sleep(11000);
    }, true);
    me.Check("In the end the pump runs and the water flows", Ui(() => TheEngine.WatchOf(Doc().View.Find(pump)!).Ran == 1 && Doc().View.Pipes.Count == 2 && Doc().View.Pipes.All(p => ThePlant.Flows(p))));
});

void FilmIt()
{
    if (!Until(() => Ui(() => Main.IsVisible && Main.IsActive), 15)) me.Check("The window opens and takes the keyboard", false); Dispatcher.UIThread.Invoke(() => { Main.Width = 1440; Main.Height = 810; }); Thread.Sleep(1500); FilmBuilding(); Example("Water and power"); me.Choose(Moves, "Full"); me.Press("Fit"); PlantItem Of(string item) => TheEngine.Doc.View.Find(item)!; bool Runs(string item) => Ui(() => TheEngine.WatchOf(Of(item)).Ran == 1);
    // Goes closer the way a person does: the mouse on the spot, and the wheel, a little at a time.
    void Closer(PixelPoint at, int turns) { me.Point(at); for (var k = 0; k < Math.Abs(turns); k++) { me.Wheel(at, turns > 0 ? -1 : 1); Thread.Sleep(60); } }
    // From the start of the day. The rules stop the pump when the tank is full, and that would spoil a scene that begins late.
    void Fresh() { Example("Water and power"); me.Choose(Speeds, "60 times"); me.Press("Fit"); if (!Until(() => Runs("valve"), 20)) throw new Exception("The plant wasn't running."); }
    PixelPoint Aside() => Ui(() => PlantSheet.PointToScreen(new Point(PlantSheet.Bounds.Width * 0.52, PlantSheet.Bounds.Height - 24)));
    me.Try("A plant starts up and runs", () =>
    {
        me.Choose(Speeds, "60 times"); if (!Until(() => Runs("valve"), 20)) throw new Exception("The plant wasn't running."); Until(() => Ui(() => PlantSheet.Rate) >= 30, 40); var rate = Ui(() => PlantSheet.Rate); me.Check("It makes 20 pictures a second or more by itself", rate >= 20, rate.ToString()); Console.WriteLine($"::notice::Filmed at {rate} pictures a second, which it chose by itself."); Fresh(); me.Click(Symbol("pump")); me.Press("Stop the plant"); if (!Until(() => !Runs("pump"), 20)) throw new Exception("The pump didn't stop."); Thread.Sleep(2500);
        me.Film("plant-starts", 20, () => { Thread.Sleep(1000); me.Press("Start the plant"); me.Point(Aside()); Thread.Sleep(6500); Closer(Symbol("valve"), 4); me.Point(Aside()); Thread.Sleep(4500); }); me.Check("Then the pump runs and the valve is open", Runs("pump") && Runs("valve"));
    });
    me.Try("A pump fails", () =>
    {
        Fresh(); Thread.Sleep(1000);
        me.Film("pump-fails", 22, () => { Thread.Sleep(1200); me.Choose(Faults, "River pump won't start"); me.Point(Aside()); Until(() => Ui(() => TheEngine.Live().Any(a => a.Level == 1)), 8); Thread.Sleep(3500); Closer(Symbol("pump"), 5); Thread.Sleep(2000); me.Press("Accept"); Thread.Sleep(1500); me.Check("The pump stands still, and there is an alarm", !Runs("pump") && Ui(() => TheEngine.Live().Any(a => a.Level == 1))); me.Choose(Faults, "Nothing wrong"); me.Point(Aside()); }); me.Check("Then it runs again", Runs("pump"), string.Join(", ", new[] { "pump", "tank" }.Select(i => Ui(() => i + ": " + ThePlant.StateOf(Of(i)).Text + " " + ThePlant.LevelOf(Of(i))))));
    });
    me.Try("The leach tank", () => { me.Press(Ui(() => Diagram.Read(Catalog.Text("leach-tank.json"), Catalog.Load()).Name)); me.Press("Fit"); me.Choose(Speeds, "60 times"); Closer(Symbol("tank"), 2); me.Point(Aside()); Thread.Sleep(2000); me.Film("leach-tank", 12, () => { }); });
}

void LiveSite(string site)
{
    string Key(string who) => File.ReadLines(Path.Combine(site, "passwords.txt")).First(l => l.StartsWith(who + ": ")).Split(' ')[1]; Window Form() => Other("Connect to Rapid SCADA") ?? throw new Exception("The form isn't there.");
    void Connect(string who, string password) { me.Press("Connect"); if (!Until(() => Other("Connect to Rapid SCADA") != null, 5)) throw new Exception("The form didn't open."); Thread.Sleep(400); me.Fill("app.xml in the site's folder", Path.Combine(site, "app.xml"), Form()); me.Fill("operator", who, Form()); me.Fill("Your password (not saved)", password, Form()); me.Press("Connect", Form()); }
    double? Out(string id) => Ui(() => TheEngine.Out(id).ElementAtOrDefault(0)); bool Runs(string item) => Ui(() => TheEngine.WatchOf(TheEngine.Doc.View.Find(item)!).Ran == 1); bool Lists(string key) => Ui(() => TheEngine.Alarms.Exists(a => a.Key == key && a.Active));
    me.Try("Connect to a site", () =>
    {
        Example("Water and power"); me.Tab("Operate"); me.Press("Connect"); Until(() => Other("Connect to Rapid SCADA") != null, 5); Thread.Sleep(400); me.NothingCut("the connect form", Form()); me.Shot("connect"); me.Fill("app.xml in the site's folder", "/nowhere/app.xml", Form()); me.Press("Connect", Form()); me.Check("A file that isn't there: it says so", Until(() => Words(Form()).Contains("That file isn't there"), 5)); me.Key("Escape"); Dispatcher.UIThread.Invoke(() => Other("Connect to Rapid SCADA")?.Close()); Thread.Sleep(300);
        Connect("operator", "wrong"); me.Check("A wrong password: it says so, and stays", Until(() => Words(Form()).Contains("password", StringComparison.OrdinalIgnoreCase) && Words(Form()).Contains("wrong", StringComparison.OrdinalIgnoreCase) || Words(Form()).Contains("Invalid", StringComparison.OrdinalIgnoreCase), 15), Words(Form()).Replace("\n", " / ")); me.Shot("wrong-password"); me.Fill("Your password (not saved)", Key("operator"), Form()); me.Press("Connect", Form());
        me.Check("The right one opens the site", Until(() => Other("Connect to Rapid SCADA") == null && Words().Contains("signed in as operator"), 20), Words().Split('\n').FirstOrDefault(l => l.Contains("Rapid SCADA")) ?? ""); me.Check("Readings come from the server", Until(() => Out("lvl") is > 0 and <= 100 && Out("bat") is > 0, 20)); Thread.Sleep(600); me.Check("It shows the plant at once", OpenTab == "Operate"); me.NothingCut("a live site"); me.Check("A beacon that rings with nothing in the list is spoken of", !Ui(() => ThePlant.StateOf(TheEngine.Doc.View.Find("beacon")!).On && !TheEngine.Live().Any()) || Words().Contains("is on all the same")); me.Shot("live-plant");
    });
    me.Try("A morning at a live site", () =>
    {
        me.Click(Symbol("h1")); me.Fill("Test result", "0.5"); me.Press("Enter this test"); me.Check("The first hand test is taken by the server", Until(() => Out("tntu") == 0.5, 12), Said); me.Click(Symbol("h2")); me.Fill("Test result", "0.35"); me.Press("Enter this test"); me.Check("And the second", Until(() => Out("tcl") == 0.35, 12), Said);
        me.Click(Symbol("pump")); Until(() => Out("rdy") == 1, 10); me.Press("Start the plant"); me.Check("Start reaches the pump, and it reports that it runs", Until(() => Runs("pump"), 20), Said); Thread.Sleep(500); me.NothingCut("the panel of a live pump"); me.Shot("live-pump-runs");
        me.Press("Hold it off"); me.Check("Holding it off stops it", Until(() => !Runs("pump") && Ui(() => ThePlant.StateOf(TheEngine.Doc.View.Find("pump")!).Held), 20), Said); me.Shot("live-held"); me.Press("Let the rules run it"); me.Check("Letting go starts it again", Until(() => Runs("pump"), 20), Said); me.Check("An operator can't decide whether the rules switch machines", !Ui(() => Main.FindAll<CheckBox>().First(c => c.Content as string == "Rules may switch machines").IsEnabled));
    });
    me.Try("Start a server from the window", () =>
    {
        me.Press("Leave the site"); Until(() => OpenTab == "Design", 5); Example("Leach tank"); me.Press("Start server"); if (!Until(() => Other("Start a Rapid SCADA server") != null, 5)) throw new Exception("The form didn't open. " + Said); Thread.Sleep(400); var form = Other("Start a Rapid SCADA server")!; me.NothingCut("the form that starts a server", form); me.Shot("start-server");
        me.Press("Start", form); me.Check("It runs in a real Rapid SCADA server, and the window shows it", Until(() => Words().Contains("signed in as admin") && Out("ph") is > 5 and < 13, 100), Said + " / " + Words(Other("Start a Rapid SCADA server")).Replace("\n", " / ")); Thread.Sleep(800); me.Shot("started-here"); me.Tab("Devices"); Thread.Sleep(1300); me.Check("The devices tab shows the controller", Words().Contains("This is the pretend controller")); me.NothingCut("the devices of a live site"); me.Shot("devices-live"); me.Tab("Historian"); Thread.Sleep(2500); me.Shot("historian-live");
        me.Press("Leave the site"); Until(() => Words().Contains("Simulated readings"), 5); using var kill = Process.Start("pkill", ["-TERM", "-f", "from-the-window.json"]); kill!.WaitForExit();
    });
    me.Try("Trouble at a live site", () =>
    {
        Connect("admin", Key("admin")); Until(() => Words().Contains("signed in as admin") && Out("lvl") != null, 20); me.Choose(Faults, "River pump won't start"); me.Check("The pump's alarm comes from the server", Until(() => Lists("eq.pump"), 60), Said); me.Check("The alarm says in the same words as the plant view what is wrong", Ui(() => TheEngine.Alarms.Find(a => a.Key == "eq.pump")?.Text) == "River pump failed to start", Said); Thread.Sleep(500); me.NothingCut("a live alarm"); me.Shot("live-alarm");
        me.Click(Symbol("pump")); me.Press("Accept"); me.Check("Accepting it is taken by the server", Until(() => Ui(() => TheEngine.Alarms.Exists(a => a.Key == "eq.pump" && a.Seen)), 12), Said); me.Choose(Faults, "Nothing wrong");
    });
    me.Try("Drag a new node in, and put it to work", () =>
    {
        me.Tab("Logic"); var c = Ui(() => RulesSheet); me.Click(Ui(() => c.PointToScreen(new Point(6, c.Bounds.Height - 6)))); var nodes = Ui(() => TheEngine.Doc.Nodes.Count); me.Press("In range"); if (!Until(() => Ui(() => TheEngine.Doc.Nodes.Count) == nodes + 1, 3)) throw new Exception("No new part."); var id = Ui(() => TheEngine.Doc.Nodes[^1].Id); me.Press("Fit"); Thread.Sleep(300); me.Drag(Output("lvl", 0), Input(id, 0)); me.Check("A new node is wired to the tank", Ui(() => TheEngine.Doc.Wires.Exists(w => w.To == new End(id, 0))), Said);
        me.Check("It says that the plant doesn't run this yet", Until(() => Words().Contains("Changed here only"), 3)); me.NothingCut("a changed live site"); me.Shot("live-changed"); me.Press("Put to work"); Until(() => Other("Put this diagram to work?") != null, 5); me.NothingCut("the question before it goes to work", Other("Put this diagram to work?")); me.Press("Put it to work", Other("Put this diagram to work?"));
        me.Check("It goes to work, and the new node shows what the server works out", Until(() => Ui(() => TheEngine.Doc.Find(id) != null) && Out(id) != null && !Words().Contains("Changed here only"), 120), Said + " / " + Words().Split('\n').FirstOrDefault(l => l.Contains("CONTACT") || l.Contains("Live from"))); Thread.Sleep(500); me.Shot("live-new-node"); me.Tab("Operate");
    });
    me.Try("The server falls while a person types", () =>
    {
        Until(() => Out("lvl") != null, 60); me.Click(Symbol("h1")); me.Fill("Test result", "0.3");
        // Killed once, the server can be back before the last reading is too old to show, which is six seconds. So it's killed again each time it comes back, until the window says so.
        bool Down() { using (var kill = Process.Start("pkill", ["-9", "-f", site + "/ScadaServer/Harmonia.Service.dll"])) kill!.WaitForExit(); Thread.Sleep(400); return Lists("contact") && Out("lvl") == null; }
        me.Check("No old value stays on the screen, and it says that there is no contact", Until(Down, 30) && Words().Contains("NO CONTACT"), Words().Split('\n').FirstOrDefault(l => l.Contains("CONTACT") || l.Contains("Live from")) ?? ""); me.Shot("live-no-contact"); me.Check("And nothing on the plant view moves any more", Until(() => { Down(); return Ui(() => { var m = PlantSheet.Stage!.Motion; return TheEngine.Out("lvl").ElementAtOrDefault(0) == null && TheEngine.Doc.View.Items.All(i => m.PoseOf(i).Pace == 0) && TheEngine.Doc.View.Pipes.All(p => m.FlowOf(p).Pace == 0); }); }, 10));
        var typed = Ui(() => Main.FindAll<TextBox>().FirstOrDefault(b => b.PlaceholderText == "Test result")); me.Check("What the person was typing is still there", Ui(() => typed?.Text) == "0.3", Ui(() => typed?.Text) ?? "gone"); me.Check("The server comes back by itself, and so do the readings", Until(() => Out("lvl") != null && !Lists("contact"), 60)); me.Shot("live-back"); me.Press("Leave the site"); Until(() => Words().Contains("Simulated readings"), 5);
    });
}

void CloseIt() { me.Key("alt+F4"); Thread.Sleep(600); try { if (Other("Save your changes?") is { } ask) me.Press("Don't save", ask); } catch (TaskCanceledException) { } } // cancelled, because the window has closed already

sealed class Complaints : TraceListener
{
    public readonly List<string> Lines = []; public override void Write(string? s) { } public override void WriteLine(string? s) { if (s != null) lock (Lines) Lines.Add(s); }
}
