// A plain test program, so that it needs no packages. Run it with: dotnet run --project tests/Harmonia.Checks
// "dotnet run --project tests/Harmonia.Checks -- pictures out" also draws both diagrams as SVG files into the folder "out".
using System.Text.Json;
using Harmonia.Canvas;

var cat = Catalog.Load(); var failed = 0;
void Ok(string name, bool good, string why = "") { Console.WriteLine((good ? "ok    " : "FAIL  ") + name + (good || why == "" ? "" : "  " + why)); if (!good) failed++; }
Diagram Load(string file) => Diagram.Read(Catalog.Text(file), cat);

// 1. The C# engine gives the same answers as the web page, value by value.
foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "expected"), "*.json").Order())
{
    using var x = JsonDocument.Parse(File.ReadAllText(path)); var r = x.RootElement; var d = Load(r.GetProperty("file").GetString()!); var e = new Engine(d, cat); var sim = (ISimulated)e.Plant;
    var faults = r.GetProperty("faults").EnumerateArray().ToDictionary(f => f[0].GetInt32(), f => f[1].GetString()!); var rows = r.GetProperty("rows"); var looks = r.GetProperty("looks"); var view = new PlantView(e); var look = 0; string? strange = null; var row = 0; var worst = 0.0; string? odd = null;
    for (var k = 1; k <= r.GetProperty("steps").GetInt32(); k++)
    {
        if (faults.TryGetValue(k, out var f)) { if (f.Split(' ') is [var act, var id]) { if (act == "press") e.Press(id); else if (act == "accept") e.Accept(id); else if (act == "aside") e.SetAside(id, 1); else d.Find(id)!.Set["held"] = act == "hold" ? "1" : "0"; } else sim.Fault = f == "ok" ? "" : f; }
        e.Step(d.Step); if (k % 60 != 0) continue;
        var want = rows[row++]; var c = 1;
        foreach (var n in d.Nodes) foreach (var got in e.Out(n.Id))
        {
            var w = want[c++]; double? v = w.ValueKind == JsonValueKind.Null ? null : w.GetDouble();
            if (v == null != (got == null)) odd ??= $"{n.Id} at step {k}: web {v}, C# {got}"; else if (v != null) { var gap = Math.Abs(v.Value - got!.Value); worst = Math.Max(worst, gap); if (gap > 1e-6) odd ??= $"{n.Id} at step {k}: web {v}, C# {got}"; }
        }
        if (k % 600 != 0) continue; var l = looks[look++]; string Same(string what, IEnumerable<string> web, IEnumerable<string> ours) { var (a, b) = (web.ToList(), ours.ToList()); if (!a.SequenceEqual(b)) strange ??= $"{what} at step {k}: web {a.Except(b).FirstOrDefault()}, C# {b.Except(a).FirstOrDefault()}"; return ""; }
        static IEnumerable<string> Texts(JsonElement q) => q.EnumerateArray().Select(t => t.GetString()!);
        Same("alarms", Texts(l.GetProperty("alarms")), e.Live().Select(a => $"{a.Key}|{a.Text}|{a.Level}|{(a.Active ? "true" : "false")}|{(a.Seen ? "true" : "false")}")); Same("pipes", [l.GetProperty("flows").GetString()!], [string.Concat(d.View.Pipes.Select(q => view.Flows(q) ? 1 : 0))]);
        Same("equipment", Texts(l.GetProperty("items")), d.View.Items.Select(i => string.Join("|", new[] { i.Id, view.StateOf(i).Text, view.AlarmOf(i)?.Key ?? "" }.Concat(view.StateOf(i).Held || i.Command != null && d.Find(i.Command)!.Num("held") != 0 ? [] : e.WhyOf(i).Select(q => (q.Ok ? "+" : "-") + q.Text)))));
    }
    Ok($"same as the web page: {Path.GetFileNameWithoutExtension(path)} ({row} snapshots, largest gap {worst:0.0e+0})", odd == null, odd ?? "");
    Ok($"  and the same equipment states, pipes, alarms and reasons ({look} looks at {d.View.Items.Count} items)", strange == null && look > 0, strange ?? "");
    Ok($"  and the same event list", r.GetProperty("log").EnumerateArray().Select(l => l.GetString()).SequenceEqual(e.Log.Select(l => l.Text)));
}

// 2. Rules that must hold whatever goes wrong. Faults, presses and missed tests are thrown in at random.
static bool Between(double? v, double lo, double hi) => v >= lo && v <= hi;
const int trials = 40, steps = 6000;
(string? Broke, int Fills, int Airs, int Limes, int Holds) Trouble(Action<Diagram>? spoil)
{
    var random = new Random(2026); int fills = 0, airs = 0, limes = 0, holds = 0; string? broke = null;
    for (var trial = 0; trial < trials; trial++)
    {
        var water = trial % 2 == 0; var d = Load(water ? "water-power.json" : "leach-tank.json"); spoil?.Invoke(d); var sim = Engine.Simulated(d.Plant); var spy = new Spy(sim); var e = new Engine(d, cat, spy) { SimulateOperator = true };
        for (var k = 0; k < steps; k++)
        {
            if (random.Next(400) == 0) sim.Fault = random.Next(10) switch { < 4 => "", < 7 when water => "mud", _ => sim.Faults[random.Next(sim.Faults.Count)].Id };
            if (random.Next(60) == 0) e.Press(water ? "go" : "lime"); if (water && random.Next(700) == 0) { var t = d.Find(random.Next(2) == 0 ? "tntu" : "tcl")!; t.Set["auto"] = t["auto"] == "1" ? "0" : "1"; }
            spy.Dark = spy.Dark ? random.Next(40) != 0 : random.Next(600) == 0; // every reading lost at once, for a while
            if (random.Next(300) == 0) { var c = d.Find(water ? random.Next(2) == 0 ? "cpump" : "cfill" : random.Next(2) == 0 ? "cl" : "cb")!; c.Set["held"] = c["held"] == "1" ? "0" : "1"; } // a person holds a machine off, or lets go
            e.Step(d.Step);
            foreach (var c in d.Nodes) if (c.Kind == "command" && c["held"] == "1") { holds++; if (spy.On((int)c.Num("channel"))) broke ??= $"a held machine ran, trial {trial} step {k}"; }
            if (water)
            {
                var (ntu, cl) = (e.State("tntu"), e.State("tcl"));
                if (spy.On(304)) { fills++; if (!((spy.On(303) || d.Find("cpump")!["held"] == "1") && Between(spy.Read(115), 0, 2) && Between(ntu.Tested, 0, 1) && Between(cl.Tested, 0.2, 0.5) && e.Time - ntu.TestedAt <= 7800 && e.Time - cl.TestedAt <= 7800)) broke ??= $"the tank filled wrongly, trial {trial} step {k}"; }
                if (spy.On(303) && !(spy.On(302) && spy.On(301))) broke ??= $"the pump ran while homes or shops were off, trial {trial} step {k}";
                if (spy.On(302) && !spy.On(301)) broke ??= $"shops had power while homes did not, trial {trial} step {k}";
            }
            else
            {
                if (spy.On(202)) { airs++; if (!Between(spy.Read(101), 10.3, 11.8)) broke ??= $"air ran with pH {spy.Read(101)}, trial {trial} step {k}"; }
                if (spy.On(201)) { limes++; if (spy.Read(101) is not { } ph || ph > 11.8) broke ??= $"lime ran with pH {spy.Read(101)}, trial {trial} step {k}"; }
            }
        }
    }
    return (broke, fills, airs, limes, holds);
}
var (whole, noClear, noPh) = (Task.Run(() => Trouble(null)), Task.Run(() => Trouble(d => d.Wires.RemoveAll(w => w.To == new End("fill", 2)))), Task.Run(() => Trouble(d => d.Wires.RemoveAll(w => w.To == new End("air", 0)))));
var all = whole.Result; Ok($"safety rules hold in {trials * steps:N0} steps of random trouble (valve open in {all.Fills:N0}, air on in {all.Airs:N0}, lime on in {all.Limes:N0}, machines held off {all.Holds:N0} times)", all.Broke == null && all.Holds > 1000 && all.Fills > 1000 && all.Airs > 1000 && all.Limes > 1000, all.Broke ?? "a case hardly came up");
Ok("  and the test notices when the cloudiness rule is unplugged", noClear.Result.Broke != null);
Ok("  and when the pH rule for air is unplugged", noPh.Result.Broke != null);

// 3. Files, wiring and the pointer.
var doc = Load("water-power.json"); var again = Diagram.Read(doc.Write(), cat); Ok("a saved diagram opens the same", again.Write() == doc.Write() && again.Nodes.Count == doc.Nodes.Count && again.Wires.Count == doc.Wires.Count);
Ok("refuses a number into an on and off input", doc.WhyNot(new("sun", 0), new("run", 2), cat)?.Contains("on or off") == true); Ok("refuses a loop", doc.WhyNot(new("run", 0), new("go", 0), cat)?.Contains("loop") == true); Ok("allows a good wire", doc.WhyNot(new("need", 0), new("rdy", 4), cat) == null);
foreach (var (name, text) in new[] { ("broken text", "{oops"), ("another kind of file", "{\"a\":1}"), ("a list", "[1]"), ("an unknown plant", "{\"format\":\"harmonia-canvas/1\",\"plant\":\"x\"}") }) { string? said = null; try { Diagram.Read(text, cat); } catch (FormatException f) { said = f.Message; } Ok($"says no to {name}", said != null); }
var odd2 = Diagram.Read("""{"format":"harmonia-canvas/1","plant":"leach","speed":"x","nodes":[{"id":"a","kind":"not","x":"z"},{"id":"b","kind":"not"},{"id":"b","kind":"not"},{"id":"c","kind":"magic"},null],"wires":[["a.0","b.0"],["b.0","a.0"],["c.0","a.0"],["a.9","b.0"],5]}""", cat); Ok("drops loops, repeats and unknown parts", odd2.Nodes.Count == 2 && odd2.Wires.Count == 1);
var eng = new Engine(doc, cat); eng.WarmUp(); var scene = new Scene(eng); var go = doc.Find("go")!; var b = scene.ButtonOf(go)!;
Ok("finds a button under the pointer", scene.HitTest(b.X + 5, b.Y + 5) is { What: HitKind.Button, Node.Id: "go" }); Ok("finds an output", scene.HitTest(doc.Find("sun")!.X + 176, 43) is { What: HitKind.Output, Node.Id: "sun" }); Ok("finds empty canvas", scene.HitTest(-500, -500).What == HitKind.None);
Ok("the pump runs mid-morning, and stops when the operator presses Stop", eng.State("go").Running && Press("go") && !eng.State("go").Running); bool Press(string id) { eng.Press(id); eng.Step(20); return true; }
var live = Load("leach-tank.json"); var real = new Engine(live, cat, new Silent()); for (var k = 0; k < 600; k++) real.Step(1); Ok("with no readings at all, nothing is switched on and the alarm rings", real.State("cl").Sent == false && real.State("cb").Sent == false && real.Out("alm")[0] == 1);

var hands = Load("water-power.json"); var site = new Engine(hands, cat, new Spy(new WaterPlant())); var ran = false; for (var k = 0; k < 8640; k++) { site.Step(20); ran |= site.State("go").Running || site.State("tntu").Tested != null; } Ok("on a real plant the diagram never plays the operator", !ran);
site = new Engine(hands, cat, new Spy(new WaterPlant()), 9 * 3600); site.Step(20); site.EnterTest("tntu", 0.5); site.EnterTest("tcl", 0.3); site.Step(20); site.Press("go"); site.Step(20); site.Step(20); Ok("  and it runs once a person has typed both tests and pressed Start", site.State("cfill").Sent == true);

// 4. The plant view.
{
    var d = Load("water-power.json"); var e = new Engine(d, cat); e.WarmUp(); var v = new PlantView(e); var pump = d.View.Find("pump")!;
    Ok("the pump on the plant view says Running, and its pipes flow", v.StateOf(pump) is { On: true, Text: "Running" } && v.Flows(d.View.Pipes.Find(p => p.To == "pump.l")!));
    ((ISimulated)e.Plant).Fault = "pump"; e.Step(20); var early = e.Live().Any(a => a.From == "pump"); for (var k = 0; k < 4; k++) e.Step(20);
    Ok("a pump that won't start raises an urgent alarm, and not at once", !early && v.StateOf(pump).Text == "Failed to start" && v.AlarmOf(pump) is { Level: 1, Active: true });
    e.SetAside("eq.pump", 1); var hidden = v.AlarmOf(pump) == null; for (var k = 0; k < 181; k++) e.Step(20); Ok("an alarm set aside comes back after its hour", hidden && v.AlarmOf(pump) != null);
    e.Accept("eq.pump"); ((ISimulated)e.Plant).Fault = ""; for (var k = 0; k < 4; k++) e.Step(20); Ok("an accepted alarm leaves the list once it's over", e.Alarms.All(a => a.Key != "eq.pump"));
    Ok("finds the pump under the pointer, and its side while arranging", v.HitTest(284, 516) is { What: PlantHitKind.Item, Item.Id: "pump" } && Arranging(v).HitTest(250, 516) is { What: PlantHitKind.Side, Side: 'l' }); static PlantView Arranging(PlantView v) { v.Arranging = true; return v; }
    d.View.Remove(i => i.Id == "valve"); Ok("removing a valve takes its pipes with it", d.View.Pipes.All(p => !p.Touches("valve") && p.Flow.All(f => f.TrimStart('!') != "valve"))); e.Step(20);
    var bare = System.Text.Json.Nodes.JsonNode.Parse(Catalog.Text("leach-tank.json"))!.AsObject(); bare.Remove("view"); bare.Remove("types"); Ok("a diagram saved before the plant view opens with one", Diagram.Read(bare.ToJsonString(), cat).View.Items.Count == Load("leach-tank.json").View.Items.Count);
}
// 5. Your own equipment, against a plant that knows it.
{
    var d = Load("water-power.json"); var kind = d.Define("Borehole pump", "pump", [new("Flow", PortType.Number, "L/s", 1), new("Running", PortType.OnOff)], ["Run"]); var n = d.Add(kind.AsKind(), 0, 900); n.Set["c0"] = "501"; n.Set["c1"] = "502"; n.Set["w0"] = "503"; d.View.Add("own", "Borehole pump", 0, 700, n.Id);
    var by = new Dictionary<int, double?> { [501] = 4.2, [502] = 1 }; var asked = new Dictionary<int, bool>(); var e = new Engine(d, cat, new Table(by, asked)); d.Join(new("shed", 0), new(n.Id, 0)); e.Compile(); e.Step(1); var v = new PlantView(e); var it = d.View.Items[^1];
    Ok("own equipment reads its channels and switches its own", e.Out(n.Id).SequenceEqual([4.2, 1.0]) && asked.ContainsKey(503) && v.StateOf(it) is { On: true, Text: "Running: on" } && v.Shape(it) == "pump");
    by[501] = null; e.Step(1); Ok("  and a lost reading shows as lost", e.Out(n.Id)[0] == null && Scene.ReadingText(kind.Reads[0], null) == "Flow: no data"); var copy = Diagram.Read(d.Write(), cat);
    Ok("  and it survives saving", copy.Write() == d.Write() && copy.Types.Count == 1 && copy.Find(n.Id)?["c0"] == "501"); Ok("  and a rule can use it", d.WhyNot(new(n.Id, 0), new("rsen", 0), cat) == null && d.WhyNot(new(n.Id, 0), new("run", 2), cat) != null); d.Remove(n.Id); e.Compile(); e.Step(1); Ok("  and removing it clears both screens", d.View.Items.All(i => i.Type != "own"));
}
// 6. Past readings. A stand-in for Rapid SCADA's history answers late, and has a hole in it.
{
    var d = Load("water-power.json"); var store = new Store(); var e = new Engine(d, cat, store, 200000); foreach (var _ in Enumerable.Range(0, 5)) e.Step(1); var plot = e.State("ppc"); var before = plot.History.Count; store.Here = true; e.Step(1);
    var rows = plot.History; double hours = d.Find("ppc")!.Num("hours"); var gone = e.Time - 5 * 3600;
    Ok("a plot opens with stored readings once they arrive", before <= 1 && rows.Count > 200 && rows[0].T <= e.Time - (hours - 0.2) * 3600 && rows.Zip(rows.Skip(1)).All(q => q.Second.T > q.First.T));
    Ok("  with the right values", rows.Where(r => r.V[0] != null && r.T < e.Time - 60).All(r => Math.Abs(r.V[0]!.Value - Store.At(e.Time - r.T)) < 0.5)); Ok("  and a hole where nothing was stored", rows.Any(r => Math.Abs(r.T - gone) < 1200 && r.V[0] == null) && rows.Count(r => r.V[0] == null) is >= 3 and < 10);
    var had = rows.Count; for (var k = 0; k < 900; k++) e.Step(1); Ok("  and goes on with live ones", rows[^1].T > e.Time - 400 && rows.Count <= 241 && had <= 241);
}

// 7. Pictures.
if (args is ["pictures", var folder, ..])
{
    Directory.CreateDirectory(folder);
    foreach (var (file, fault) in new[] { ("water-power", ""), ("water-power", "mud"), ("leach-tank", ""), ("leach-tank", "empty") })
        foreach (var (mode, colours) in new[] { ("light", Palette.Light), ("dark", Palette.Dark) })
        {
            var d = Load(file + ".json"); var e = new Engine(d, cat); e.WarmUp(); if (fault != "") { ((ISimulated)e.Plant).Fault = fault; for (var k = 0; k < 5400 / d.Step; k++) e.Step(d.Step); }
            var s = new Scene(e); var p = new SvgPainter(); s.Draw(p, colours); File.WriteAllText(Path.Combine(folder, $"{file}{(fault == "" ? "" : "-" + fault)}-{mode}.svg"), p.Finish(s.Bounds(), colours.Canvas));
            foreach (var (look, paint) in new[] { ("", colours), ("-calm", mode == "light" ? Palette.LightCalm : Palette.DarkCalm) }) { var v = new PlantView(e); p = new SvgPainter(); v.Draw(p, paint); File.WriteAllText(Path.Combine(folder, $"plant-{file}{(fault == "" ? "" : "-" + fault)}-{mode}{look}.svg"), p.Finish(v.Bounds(), paint.Canvas)); }
        }
    { var d = Load("water-power.json"); var e = new Engine(d, cat); e.WarmUp(); ((ISimulated)e.Plant).Fault = "mud"; for (var k = 0; k < 200; k++) e.Step(20); var p = new SvgPainter(); new Scene(e).DrawScreen(p, Palette.Light, d.Find("scr")!, 1280, 720); File.WriteAllText(Path.Combine(folder, "operator-screen.svg"), p.Finish((0, 0, 1280, 720), Palette.Light.Canvas, 0)); }
    Console.WriteLine("Pictures are in " + folder);
}
Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed."); return failed == 0 ? 0 : 1;

/// <summary>Watches what the diagram asks for, and can hide every reading.</summary>
sealed class Spy(IPlant real) : IPlant
{
    readonly Dictionary<int, bool> last = []; public bool Dark; public bool On(int channel) => last.GetValueOrDefault(channel);
    public double? Read(int channel) => Dark ? null : real.Read(channel); public double? HandTest(int channel) => real.HandTest(channel);
    public void Command(int channel, bool on) { last[channel] = on; real.Command(channel, on); } public void Step(double seconds, double time) => real.Step(seconds, time);
}
/// <summary>A plant that is only a table of channels.</summary>
sealed class Table(Dictionary<int, double?> values, Dictionary<int, bool> asked) : IPlant { public double? Read(int channel) => values.GetValueOrDefault(channel); public double? HandTest(int channel) => null; public void Command(int channel, bool on) => asked[channel] = on; public void Step(double seconds, double time) { } }
/// <summary>A plant with a day of stored minutes, except for half an hour five hours ago.</summary>
sealed class Store : IPlant, IHistorian
{
    public bool Here; public static double At(double ago) => 50 + 20 * Math.Sin(ago / 9000);
    public IReadOnlyList<PastPoint>? Past(int channel, double hours) => !Here ? null : Enumerable.Range(0, (int)(hours * 60) + 1).Reverse().Where(m => m is < 285 or > 315).Select(m => new PastPoint(m * 60, At(m * 60), 120)).ToList();
    public double? Read(int channel) => At(0); public double? HandTest(int channel) => null; public void Command(int channel, bool on) { } public void Step(double seconds, double time) { }
}
sealed class Silent : IPlant { public double? Read(int channel) => null; public double? HandTest(int channel) => null; public void Command(int channel, bool on) { } public void Step(double seconds, double time) { } }
