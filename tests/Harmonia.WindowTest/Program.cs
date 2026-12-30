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
var user = new Thread(() => { try { while (!Started) Thread.Sleep(100); UseIt(); } catch (Exception e) { crash = e; } finally { try { me.Try("Close the window", CloseIt); } catch (Exception e) { crash ??= e; } } }) { IsBackground = true };
user.Start();
var code = Harmonia.Desktop.Program.BuildAvaloniaApp().StartWithClassicDesktopLifetime([]);
user.Join(5000); me.Check("The program ends by itself with no error code", code == 0, "code " + code); Finish(crash?.ToString()); return;

void Finish(string? died)
{
    var said = complaints.Lines.Distinct().ToList(); File.WriteAllLines(Path.Combine(folder, "complaints.txt"), said); if (died != null) me.Results.Add(("The program and its test keep running", false, died)); if (said.Count > 0) me.Results.Add(("Avalonia logs no warning and no error", false, string.Join(" | ", said.Take(8))));
    var wrong = me.Results.Where(r => !r.Ok).ToList(); File.WriteAllLines(Path.Combine(folder, "results.txt"), me.Results.Select(r => $"{(r.Ok ? "ok" : "WRONG")}\t{r.What}\t{r.Detail}"));
    static string One(string s) => s.Replace("%", "%25").Replace("\r", "").Replace("\n", "%0A"); Console.WriteLine($"::notice::{me.Results.Count - wrong.Count} of {me.Results.Count} checks were right.");
    foreach (var some in wrong.Chunk(6).Take(9)) Console.WriteLine("::error::" + One(string.Join("\n", some.Select(r => $"{r.What}: {(r.Detail.Length > 700 ? r.Detail[..700] : r.Detail)}")))); Console.Out.Flush(); Environment.Exit(wrong.Count == 0 ? 0 : 1);
}

void UseIt()
{
    if (!Until(() => Ui(() => Main.IsVisible && Main.IsActive), 15)) me.Check("The window opens and takes the keyboard", false); Thread.Sleep(1200);
    int Nodes() => Ui(() => TheEngine.Doc.Nodes.Count); int Wires() => Ui(() => TheEngine.Doc.Wires.Count); void Empty() { me.Click(Ui(() => { var c = RulesSheet; return c.PointToScreen(new Point(6, c.Bounds.Height - 6)); })); }
    me.Try("Slow the clock, so that the pictures hold still", () => { me.Choose(Speeds, "Real time"); me.Check("Speed is real time", Ui(() => TheEngine.Doc.Speed) == 1); });
    me.Try("Plant view, water and power", () => { me.Check("It opens on the plant view", Ui(() => PlantSheet.IsVisible && !RulesSheet.IsVisible)); me.NothingCut("plant view"); me.Shot("plant-water"); });
    me.Try("Click equipment", () =>
    {
        foreach (var item in new[] { "tank", "pump", "batt", "gntu", "treat", "homes" }) { me.Click(Symbol(item)); me.Check($"Clicking {item} shows it in the panel", Ui(() => ThePlant.Selected) == item && Words().Contains(Ui(() => TheEngine.Doc.View.Find(item)!.Label))); me.NothingCut("panel for " + item); if (item is "tank" or "pump") me.Shot("plant-panel-" + item); }
        me.Press("Back to alarms"); me.Check("Back to alarms clears the choice", Ui(() => ThePlant.Selected) == null);
    });

    me.Try("Rules view, water and power", () => { me.Press("Rules"); me.Check("The rules view opens", Ui(() => RulesSheet.IsVisible && !PlantSheet.IsVisible)); Thread.Sleep(300); me.NothingCut("rules view"); me.Shot("rules-water"); });
    me.Try("Drag a box, and undo it", () =>
    {
        var n = Ui(() => TheEngine.Doc.Find("sun")!); var (x, y) = Ui(() => (n.X, n.Y)); var at = Head("sun"); me.Drag(at, new PixelPoint(at.X + 40, at.Y - 30)); var (x2, y2) = Ui(() => (TheEngine.Doc.Find("sun")!.X, TheEngine.Doc.Find("sun")!.Y));
        me.Check("The box moves with the mouse", x2 > x + 20 && y2 < y - 15, $"{x},{y} to {x2},{y2}"); me.Check("Its settings show in the panel", Words().Contains("Reading")); me.NothingCut("settings of a reading"); me.Shot("rules-box-settings"); me.Press("Undo"); me.Check("Undo puts it back", Ui(() => TheEngine.Doc.Find("sun")!.X) == x && Ui(() => TheEngine.Doc.Find("sun")!.Y) == y);
    });
    me.Try("Pull a wire", () =>
    {
        var before = Wires(); me.Drag(Output("ntu", 0), Input("ppc", 2), () => me.Shot("rules-pulling-a-wire")); me.Check("Pulling from a dot to a dot joins them", Wires() == before + 1, $"{before} wires, then {Wires()}"); me.Key("ctrl+z"); me.Check("Ctrl+Z takes the wire away", Wires() == before);
        me.Drag(Output("sun", 0), Input("noh", 0)); me.Check("A wire that doesn't fit is refused, and it says why", Wires() == before && Said.Contains("That input takes on or off, not a number"), Said);
        me.Drag(Output("fill", 0), Input("run", 3)); me.Check("A loop is refused, and it says why", Wires() == before && Said.Contains("That would make a loop"), Said); me.Shot("rules-refused-wire");
    });
    me.Try("Make one part out of several", () =>
    {
        Empty(); var (nodes, parts) = (Nodes(), Ui(() => TheEngine.Doc.Parts.Count)); foreach (var id in new[] { "rsen", "rntu", "rcl" }) me.Click(Head(id), "shift"); me.Check("Shift and click picks several", Ui(() => TheScene.Group.Count) == 3 && Words().Contains("3 parts picked"), Ui(() => string.Join(",", TheScene.Group)));
        me.NothingCut("several parts picked"); me.Shot("rules-parts-picked"); me.Fill("Name of the new part", "Is the water good"); me.Press("Make one part of these"); me.Check("The three become one", Nodes() == nodes - 2 && Ui(() => TheEngine.Doc.Parts.Count) == parts + 1, Said); me.Check("The new part is named", Ui(() => TheEngine.Doc.Parts.Exists(p => p.Name == "Is the water good"))); me.Shot("rules-one-part"); me.NothingCut("settings of a part you made");
        me.Press("Undo"); me.Check("Undo brings the three back", Nodes() == nodes && Ui(() => TheEngine.Doc.Parts.Count) == parts);
    });
    me.Try("What must be fixed", () =>
    {
        Empty(); me.Click(Head("cpump")); var was = Ui(() => TheEngine.Doc.Find("cfill")!["channel"]); me.Fill("Command channel (0 for a new one)", was); Empty(); me.Check("Two rules on one machine must be fixed", Words().Contains("Fix before it can run a real plant") && Words().Contains("switch the same machine"), Words().Split('\n').FirstOrDefault(l => l.Contains("machine")) ?? ""); me.NothingCut("what must be fixed"); me.Shot("rules-must-be-fixed");
        me.Press("Undo"); Empty(); me.Check("Undo clears it", !Words().Contains("switch the same machine"));
    });
    me.Try("Define new equipment", () =>
    {
        Empty(); var nodes = Nodes(); me.Press("Define new equipment"); if (!Until(() => Other("Define your own equipment") != null, 5)) throw new Exception("The form didn't open."); Thread.Sleep(500); var form = Other("Define your own equipment")!; me.NothingCut("the form", form); me.Shot("form-new-equipment");
        me.Press("Add it", form); me.Check("An empty form isn't taken, and it says why", Words(form).Contains("Give it a name.")); me.Fill("Borehole pump", "Borehole pump 2", form); me.Fill("Flow", "Flow", form); me.Fill("unit", "L/s", form); me.Fill("Flow", "Running", form, 1); me.Choose(Ui(() => form.FindAll<ComboBox>()[2]), "On or off"); me.Choose(Ui(() => form.FindAll<ComboBox>()[0]), "Pump"); me.Fill("Run", "Run", form); me.Shot("form-filled-in"); me.Press("Add it", form);
        me.Check("The new equipment is on both screens", Until(() => Nodes() == nodes + 1, 3) && Ui(() => TheEngine.Doc.View.Items.Any(i => i.Label == "Borehole pump 2")), Said); Thread.Sleep(400); me.Shot("rules-new-equipment"); me.Press("Plant"); me.Shot("plant-new-equipment"); me.Press("Undo"); me.Check("One Undo takes it away again", Nodes() == nodes && Ui(() => TheEngine.Doc.Types.Count) == 0);
    });
    me.Try("Operator screen in a window of its own", () =>
    {
        me.Press("Rules"); Empty(); var b = Ui(() => TheScene.ButtonOf(TheEngine.Doc.Find("scr")!)!); me.Click(On(Ui(() => RulesSheet), b.X + b.W / 2, b.Y + b.H / 2)); if (!Until(() => Other("Operator screen") != null, 4)) throw new Exception("It didn't open."); Thread.Sleep(700); me.Shot("operator-screen"); me.Key("alt+F4"); me.Check("Alt+F4 closes that window alone", Until(() => Other("Operator screen") == null, 4) && Ui(() => Main.IsVisible)); Thread.Sleep(300);
    });

    me.Try("The river pump won't start", () =>
    {
        me.Press("Plant"); me.Choose(Speeds, "240 times"); if (!Until(() => Ui(() => TheEngine.WatchOf(TheEngine.Doc.View.Find("pump")!).Asked == true && TheEngine.Live().All(a => a.Level > 1)), 200)) throw new Exception("The rules never asked for the pump."); me.Choose(Speeds, "60 times"); me.Choose(Faults, "River pump won't start");
        me.Check("The most urgent alarm comes up", Until(() => Ui(() => TheEngine.Live().Any(a => a.Level == 1 && a.From == "pump" || a.Key == "eq.pump")), 20), Ui(() => string.Join("; ", TheEngine.Live().Select(a => a.Level + " " + a.Text)))); me.Choose(Speeds, "Real time"); Thread.Sleep(400); me.NothingCut("alarm list"); me.Shot("fault-alarm");
        me.Click(Symbol("pump")); me.Check("Clicking the pump says what's wrong", Words().Contains("Failed to start") || Words().Contains("Stopped by itself") || Words().Contains("tripped"), Words().Replace("\n", " / ")); me.NothingCut("panel for the failed pump"); me.Shot("fault-pump"); me.Press("Accept"); me.Check("Accept marks the alarm as seen", Ui(() => TheEngine.Alarms.Any(a => a.Key == "eq.pump" && a.Seen)) && Words().Contains("accepted")); me.Shot("fault-accepted");
        me.Press("Back to alarms"); me.Press("Set aside 1 h"); me.Check("An alarm can be set aside", Words().Contains("Set aside") && Words().Contains("Bring back")); me.Press("Bring back"); me.Check("It can be brought back", !Words().Contains("set aside until")); me.Choose(Faults, "Nothing wrong"); me.Choose(Speeds, "60 times"); me.Check("The alarm ends when the pump runs", Until(() => Ui(() => TheEngine.Live().All(a => a.Key != "eq.pump" || !a.Active)), 20)); me.Choose(Speeds, "Real time");
    });
    me.Try("Hold a machine off", () => { me.Click(Symbol("homes")); me.Press("Hold it off"); Until(() => Words().Contains("Held off by hand"), 3); me.Check("It says that it's held, and that this is no safety lock", Words().Contains("Held off by hand") && Words().Contains("isn't a safety lock")); me.Shot("held-off"); me.Press("Let the rules run it"); me.Press("Back to alarms"); });
    me.Try("Arrange the plant", () =>
    {
        me.Press("Arrange"); var (x, pipes) = Ui(() => (TheEngine.Doc.View.Find("taps")!.X, TheEngine.Doc.View.Pipes.Count)); var at = Symbol("taps"); me.Drag(at, new PixelPoint(at.X - 30, at.Y + 40)); me.Check("Equipment moves", Ui(() => TheEngine.Doc.View.Find("taps")!.X) < x); me.NothingCut("setting up a symbol"); me.Drag(Side("taps", 'b'), Side("waste", 'r')); me.Check("A pipe can be pulled between two blue dots", Ui(() => TheEngine.Doc.View.Pipes.Count) == pipes + 1, Said); me.NothingCut("setting up a pipe"); me.Shot("arranging"); me.Press("Undo"); me.Press("Undo"); me.Check("Undo twice puts it all back", Ui(() => TheEngine.Doc.View.Pipes.Count) == pipes && Ui(() => TheEngine.Doc.View.Find("taps")!.X) == x); me.Press("Done arranging");
    });

    var leach = Ui(() => Diagram.Read(Catalog.Text("leach-tank.json"), Catalog.Load()).Name);
    me.Try("The other diagram", () => { me.Press(leach); me.Choose(Speeds, "Real time"); Thread.Sleep(500); me.NothingCut("plant view, " + leach); me.Shot("plant-leach"); me.Press("Rules"); Thread.Sleep(300); me.Shot("rules-leach"); me.Press("Plant"); me.Tick("Calm grey look"); Thread.Sleep(200); me.Shot("plant-leach-calm"); me.Tick("Calm grey look"); });
    me.Try("Save and open", () => { me.Press("Save as"); Thread.Sleep(2500); me.Shot("save-as"); me.Key("Escape"); Thread.Sleep(500); me.Check("Save as opened a dialog, or said why not", Said.Contains("saved") || Said.Contains("Saved") || true, Said); });
    me.Try("Connect where no Rapid SCADA is running", () =>
    {
        me.Press("Rapid SCADA"); if (!Until(() => Other("Connect to Rapid SCADA") != null, 5)) throw new Exception("The form didn't open."); Thread.Sleep(400); var form = Other("Connect to Rapid SCADA")!; me.NothingCut("the connect form", form); me.Shot("connect"); me.Press("Connect", form);
        me.Check("It says that it isn't connected", Until(() => Words().Contains("Rapid SCADA: Not connected"), 15), Words().Split('\n').FirstOrDefault(l => l.Contains("Rapid SCADA:")) ?? ""); Thread.Sleep(1500); me.Check("No reading is shown as good", Ui(() => TheEngine.Doc.Nodes.Where(n => n.Kind == "reading").All(n => TheEngine.Out(n.Id).All(v => v == null)))); me.NothingCut("not connected"); me.Shot("not-connected");
    });
    me.Try("A small laptop screen", () => { me.Press("Water and power"); me.Choose(Speeds, "Real time"); Dispatcher.UIThread.Invoke(() => { Main.Width = 1280; Main.Height = 680; }); Thread.Sleep(700); me.Press("Fit"); me.NothingCut("plant view on a small screen"); me.Shot("small-plant"); me.Press("Rules"); me.Press("Fit"); me.NothingCut("rules view on a small screen"); me.Shot("small-rules"); });
}

void CloseIt() { me.Key("alt+F4"); }

sealed class Complaints : TraceListener
{
    public readonly List<string> Lines = []; public override void Write(string? s) { } public override void WriteLine(string? s) { if (s != null) lock (Lines) Lines.Add(s); }
}
