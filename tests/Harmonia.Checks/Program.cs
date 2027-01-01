// A plain test program, so that it needs no packages. Run it with: dotnet run --project tests/Harmonia.Checks
// "dotnet run --project tests/Harmonia.Checks -- pictures out" also draws both diagrams as SVG files into the folder "out".
using System.Text.Json;
using Harmonia.Canvas;

var cat = Catalog.Load(); var failed = 0;
void Ok(string name, bool good, string why = "") { Console.WriteLine((good ? "ok    " : "FAIL  ") + name + (good || why == "" ? "" : "  " + why)); if (!good) failed++; }
if (args is ["host"]) { HostChecks.Run(cat, Ok); Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed."); return failed == 0 ? 0 : 1; }
string Here(string file) => Path.Combine(AppContext.BaseDirectory, file);
Diagram Load(string file) => Diagram.Read(file == "own-equipment.json" ? File.ReadAllText(Here(file)) : Catalog.Text(file), cat);
// Alone, for work on the drawings: what differs from the page, and the first layer that does in words.
if (args is ["films", ..]) { foreach (var line in Films.Compare(File.ReadAllLines(Path.Combine("tests", "expected", "drawing.txt")), Load, cat, args.ElementAtOrDefault(1)).Take(40)) Ok(line, false); Console.WriteLine(failed == 0 ? "All the same." : failed + " and maybe more differ."); return failed == 0 ? 0 : 1; }

// 0. The plant view paints what the web page paints, stroke for stroke, and nothing on it moves without proof.
void Plant() { var odd = Films.Compare(File.ReadAllLines(Here("expected/drawing.txt")), Load, cat); Ok($"the plant view paints the same as the page: {Films.All.Length} films, {Films.Shots.Length} pictures from each, in all four looks", odd.Count == 0, string.Join("; ", odd.Take(3))); Movement.Run(cat, Load, Ok); }
if (args is ["movement"]) { Plant(); Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed."); return failed == 0 ? 0 : 1; }
if (args is ["past"]) { PastChecks.Run(cat, Ok); Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed."); return failed == 0 ? 0 : 1; }
Plant(); PastChecks.Run(cat, Ok);

// 1. The C# engine gives the same answers as the web page, value by value.
foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "expected"), "*.json").Order())
{
    using var x = JsonDocument.Parse(File.ReadAllText(path)); var r = x.RootElement; var d = Load(r.GetProperty("file").GetString()!); var e = new Engine(d, cat); var sim = (ISimulated)e.Plant;
    var faults = r.GetProperty("faults").EnumerateArray().ToDictionary(f => f[0].GetInt32(), f => f[1].GetString()!); var rows = r.GetProperty("rows"); var looks = r.GetProperty("looks"); var view = new PlantView(e); var look = 0; string? strange = null; var row = 0; var worst = 0.0; string? odd = null;
    for (var k = 1; k <= r.GetProperty("steps").GetInt32(); k++)
    {
        if (faults.TryGetValue(k, out var f)) { if (f.Split(' ') is [var act, var id]) { if (act == "press") e.Press(id); else if (act == "accept") e.Accept(id); else if (act == "aside") e.SetAside(id, 1); else e.Operate(new(act == "hold" ? Do.Hold : Do.Release, id)); } else sim.Fault = f == "ok" ? "" : f; }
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
        Same("equipment", Texts(l.GetProperty("items")), d.View.Items.Select(i => string.Join("|", new[] { i.Id, view.StateOf(i).Text, view.AlarmOf(i)?.Key ?? "" }.Concat(view.StateOf(i).Held || i.Command != null && e.State(i.Command).Held ? [] : e.WhyOf(i).Select(q => (q.Ok ? "+" : "-") + q.Text)))));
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
        var water = trial % 2 == 0; var d = Load(water ? "water-power.json" : "leach-tank.json"); spoil?.Invoke(d); var sim = Simulations.For(d.Plant); var spy = new Spy(sim); var e = new Engine(d, cat, spy) { SimulateOperator = true };
        for (var k = 0; k < steps; k++)
        {
            if (random.Next(400) == 0) sim.Fault = random.Next(10) switch { < 4 => "", < 7 when water => "mud", _ => sim.Faults[random.Next(sim.Faults.Count)].Id };
            if (random.Next(60) == 0) e.Press(water ? "go" : "lime"); if (water && random.Next(700) == 0) { var t = d.Find(random.Next(2) == 0 ? "tntu" : "tcl")!; t.Set["auto"] = t["auto"] == "1" ? "0" : "1"; }
            spy.Dark = spy.Dark ? random.Next(40) != 0 : random.Next(600) == 0; // every reading lost at once, for a while
            if (random.Next(300) == 0) { var c = d.Find(water ? random.Next(2) == 0 ? "cpump" : "cfill" : random.Next(2) == 0 ? "cl" : "cb")!; e.Operate(new(e.State(c.Id).Held ? Do.Release : Do.Hold, c.Id)); } // a person holds a machine off, or lets go
            e.Step(d.Step);
            foreach (var c in d.Nodes) if (c.Kind == "command" && e.State(c.Id).Held) { holds++; if (spy.On((int)c.Num("channel"))) broke ??= $"a held machine ran, trial {trial} step {k}"; }
            if (water)
            {
                var (ntu, cl) = (e.State("tntu"), e.State("tcl"));
                if (spy.On(304)) { fills++; if (!((spy.On(303) || e.State("cpump").Held) && Between(spy.Read(115), 0, 2) && Between(ntu.Tested, 0, 1) && Between(cl.Tested, 0.2, 0.5) && e.Time - ntu.TestedAt <= 7800 && e.Time - cl.TestedAt <= 7800)) broke ??= $"the tank filled wrongly, trial {trial} step {k}"; }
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
foreach (var (name, text) in new[] { ("broken text", "{oops"), ("another kind of file", "{\"a\":1}"), ("a list", "[1]"), ("a made part that holds itself", """{"format":"harmonia-canvas/2"}""") }) { string? said = null; try { Diagram.Read(text, cat); } catch (FormatException f) { said = f.Message; } Ok($"says no to {name}", said != null); }
var odd2 = Diagram.Read("""{"format":"harmonia-canvas/1","plant":"leach","speed":"x","nodes":[{"id":"a","kind":"not","x":"z"},{"id":"b","kind":"not"},{"id":"b","kind":"not"},{"id":"c","kind":"magic"},null],"wires":[["a.0","b.0"],["b.0","a.0"],["c.0","a.0"],["a.9","b.0"],5]}""", cat); Ok("drops loops, repeats and unknown parts", odd2.Nodes.Count == 2 && odd2.Wires.Count == 1);
var eng = new Engine(doc, cat); eng.WarmUp(); var scene = new Scene(eng); var go = doc.Find("go")!; var b = scene.ButtonOf(go)!;
Ok("finds a button under the pointer", scene.HitTest(b.X + 5, b.Y + 5) is { What: HitKind.Button, Node.Id: "go" }); Ok("finds an output", scene.HitTest(doc.Find("sun")!.X + 176, 43) is { What: HitKind.Output, Node.Id: "sun" }); Ok("finds empty canvas", scene.HitTest(-500, -500).What == HitKind.None);
Ok("the pump runs mid-morning, and stops when the operator presses Stop", eng.State("go").Running && Press("go") && !eng.State("go").Running); bool Press(string id) { eng.Press(id); eng.Step(20); return true; }
var live = Load("leach-tank.json"); var real = new Engine(live, cat, new Silent()); for (var k = 0; k < 600; k++) real.Step(1); Ok("with no readings at all, no lime and no air run, the beacon is on, and each dead sensor has its own alarm", real.State("cl").Sent == false && real.State("cb").Sent == false && real.State("ca").Sent == true && real.Live().Count(a => a.Key.StartsWith("rd.") && a.Text.EndsWith("no signal")) == 5);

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
    Ok("finds the pump under the pointer, and its side while arranging", v.HitTest(304, 526) is { What: PlantHitKind.Item, Item.Id: "pump" } && Arranging(v).HitTest(250, 526) is { What: PlantHitKind.Side, Side: 'l' }); static PlantView Arranging(PlantView v) { v.Arranging = true; return v; }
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

// 7. Safety: what's wrong with a diagram, before it runs.
string[] Lines(string file) => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "expected", file));
{
    var random = Lines("safety.txt").Select(l => JsonDocument.Parse(l).RootElement).ToList(); string? odd = null; var said = 0; var pairs = 0; var hazards = 0; string? missed = null;
    foreach (var m in random)
    {
        var d = Diagram.Read(m.GetProperty("doc").GetRawText(), cat); var ours = Safety.Inspect(d, cat).Select(f => $"{(f.Refuse ? "refuse" : "warn")}|{f.Node}|{f.Text}").ToList(); var web = m.GetProperty("says").EnumerateArray().Select(q => q.GetString()!).ToList(); said += web.Count;
        if (!ours.SequenceEqual(web)) odd ??= $"{d.Name}: web says {web.Except(ours).FirstOrDefault()}, C# says {ours.Except(web).FirstOrDefault()}";
        // The same diagram runs twice, once with a sensor that dies. Wherever only the dead one moves a machine to its unsafe side, the check must have said so beforehand.
        foreach (var dead in new[] { 101, 102, 103 }) for (var level = 0; level < 100; level += 9)
        {
            var values = new Dictionary<int, double?> { [101] = level, [102] = (level * 7 + 13) % 100, [103] = (level * 3 + 50) % 100 }; var gone = new Dictionary<int, double?>(values); Dictionary<int, bool> one = [], two = [];
            Engine Start(Dictionary<int, double?> v, Dictionary<int, bool> to) { var e = new Engine(Diagram.Read(d.Write(), cat), cat, new Table(v, to)); for (var k = 0; k < 6; k++) { e.Step(30); foreach (var n in e.Flat.Order) { if (n.Kind == "start") e.Operate(new(Do.Start, n.Id)); if (n.Kind == "entry") e.EnterTest(n.Id, 50); } } return e; }
            var alive = Start(values, one); var broken = Start(gone, two); gone[dead] = null; for (var k = 0; k < 8; k++) { alive.Step(30); broken.Step(30); } pairs++;
            foreach (var c in d.Nodes.Where(n => n.Kind == "command"))
            {
                var safe = c.Num("doubt") == 1; if (broken.State(c.Id).Sent != !safe || alive.State(c.Id).Sent != safe) continue; hazards++;
                var sensor = d.Nodes.First(n => n.Kind == "reading" && n.Num("channel") == dead); if (!ours.Exists(t => t.Contains($"|{c.Id}|If {sensor.Title} stops reading"))) missed ??= $"{d.Name}: {sensor.Title} at {values[dead]} died, and {c.Title} went to its unsafe side";
            }
        }
    }
    Ok($"finds the same faults as the web page in {random.Count} diagrams made at random ({said} findings)", odd == null && said > 300, odd ?? "");
    Ok($"  and every time a dying sensor really moved a machine to its unsafe side, it had said so ({hazards} times in {pairs:N0} runs)", missed == null && hazards > 20, missed ?? "too few cases");
    foreach (var file in Catalog.Examples) Ok($"  and it finds nothing to refuse in {file}", Safety.Inspect(Load(file), cat).All(f => !f.Refuse), string.Join(" ", Safety.Inspect(Load(file), cat).Select(f => f.Text)));
    var w = Load("water-power.json"); var before = w.Write(); var why = Safety.TryJoin(w, cat, new("tntu", 2), new("cpump", 0)); Ok("refuses a wire that lets a late test start the pump, says why, and leaves the diagram as it was", why?.Contains("Cloudiness by hand is late") == true && Diagram.Read(w.Write(), cat).Wires.Count == Diagram.Read(before, cat).Wires.Count && w.Wires.Exists(q => q == new Wire(new("run", 0), new("cpump", 0))), why ?? "it joined them");
    Ok("  and joins a safe one", Safety.TryJoin(w, cat, new("shed", 0), new("cpump", 0)) == null && w.Wires.Exists(q => q == new Wire(new("shed", 0), new("cpump", 0))));
}

// 8. Parts made of other parts.
{
    string? odd = null; var made = 0;
    foreach (var l in Lines("parts.txt"))
    {
        var m = JsonDocument.Parse(l).RootElement; var file = m.GetProperty("file").GetString()!; var d = Load(file); var (id, why) = Safety.MakePart(d, cat, m.GetProperty("ids").EnumerateArray().Select(q => q.GetString()!).ToList(), m.GetProperty("name").GetString()!);
        if (id != m.GetProperty("id").GetString() || why != m.GetProperty("why").GetString()) { odd ??= $"{file}: web {m.GetProperty("id")} {m.GetProperty("why")}, C# {id} {why}"; continue; } if (id == null) continue; made++;
        var web = Diagram.Read($$"""{"format":"harmonia-canvas/1","name":"{{d.Name}}","plant":"{{d.Plant}}","step":{{d.Step}},"speed":{{d.Speed}},"start":{{d.Start}},"warm":{{d.Warm}},"nodes":{{m.GetProperty("nodes")}},"wires":{{m.GetProperty("wires")}},"parts":{{m.GetProperty("parts")}},"view":{"look":2,"hours":{{d.View.Hours}},"items":{{m.GetProperty("items")}},"pipes":{{m.GetProperty("pipes")}} } }""", cat);
        string Shape(Diagram q) { var j = System.Text.Json.Nodes.JsonNode.Parse(q.Write())!.AsObject(); j.Remove("points"); return j.ToJsonString(); }
        if (Shape(web) != Shape(d)) odd ??= $"{file}: a different {id}, " + Shape(d)[Math.Max(0, Shape(web).Zip(Shape(d)).TakeWhile(z => z.First == z.Second).Count() - 120)..][..240] + " / web " + Shape(web)[Math.Max(0, Shape(web).Zip(Shape(d)).TakeWhile(z => z.First == z.Second).Count() - 20)..][..80]; if (Diagram.Read(d.Write(), cat).Write() != d.Write()) odd ??= $"{file}: {id} doesn't survive saving";
        // The new diagram must ask for exactly what the old one did, faults and all.
        var (old, now) = (new Engine(Load(file), cat), new Engine(d, cat)); var random = new Random(4); for (var k = 0; k < 12000 && odd == null; k++)
        {
            if (random.Next(500) == 0) { var fault = ((ISimulated)old.Plant).Faults[random.Next(((ISimulated)old.Plant).Faults.Count)].Id; ((ISimulated)old.Plant).Fault = fault; ((ISimulated)now.Plant).Fault = fault; } old.Step(d.Step); now.Step(d.Step);
            Dictionary<int, bool?> Orders(Engine e) => e.Flat.Order.Where(n => n.Kind == "command").ToDictionary(n => (int)n.Num("channel"), n => e.State(n.Id).Sent); var (p, q) = (Orders(old), Orders(now)); if (p.Any(x => q[x.Key] != x.Value)) odd = $"{file}: {id} asked for something else at step {k}";
        }
        if (old.Alarms.Count != now.Alarms.Count) odd ??= $"{file}: {id} has other alarms";
    }
    Ok($"makes the same part from the same wires as the web page, and it does exactly what they did ({made} parts, 12,000 steps each, with faults)", odd == null && made >= 4, odd ?? "");
    var outer = Load("water-power.json"); var (first, _) = Safety.MakePart(outer, cat, ["rntu", "rcl", "fill"], "Water passes"); var (second, no) = Safety.MakePart(outer, cat, [first!, "cfill"], "Filling"); var nest = new Engine(outer, cat); nest.WarmUp(); var inside = second + "/" + first + "/fill";
    Ok("  and a made part can go inside another", second != null && nest.Find(inside) != null && nest.State(second + "/cfill").Sent == true && new PlantView(nest).StateOf(outer.View.Find("valve")!).Text == "Open" && nest.WhyOf(outer.View.Find("valve")!).Count > 3, no ?? "");
    var twice = outer.Add(cat.With(outer).Kinds[outer.Parts[^1].Id], 0, 2000); Ok("  and a second one gets a machine channel of its own", twice.Set.Where(x => outer.Parts[^1].Settings.Find(q => q.Key == x.Key)!.Tag == "out").Select(x => x.Value).Single() is var own && own != "304" && Safety.Inspect(outer, cat).All(f => !f.Text.Contains("switch the same machine")), own);
    var self = outer.Write().Replace("\"kind\": \"" + outer.Parts[0].Id + "\"", "\"kind\": \"" + outer.Parts[^1].Id + "\""); Ok("  and a file where a part holds itself opens without it", new Engine(Diagram.Read(self, cat), cat) != null);
}

// 9. Channel numbers.
{
    var d = Load("water-power.json"); var one = d.Points.Build(d, cat); var saved = Diagram.Read(d.Write(), cat); var two = saved.Points.Build(saved, cat); Ok($"gives every signal a channel by itself ({one.Count} points), and the same ones next time", one.SequenceEqual(two) && one.Select(p => p.Channel).Distinct().Count() == one.Count && one.Select(p => p.Key).Distinct().Count() == one.Count);
    int Of(string key) => saved.Points.Numbers[key]; var (button, need) = (Of("o:go.0"), Of("o:need.0")); var most = saved.Points.Numbers.Values.Max(); saved.Remove("need"); var fresh = saved.Add(cat.Kinds["switch"], 0, 0); saved.Points.Build(saved, cat);
    Ok("  a removed part takes its number with it, and a new one never gets it", Of($"o:{fresh.Id}.0") > most && !saved.Points.Numbers.ContainsValue(need) && Of("o:go.0") == button); var fill = Of("o:fill.0"); var (id, _) = Safety.MakePart(saved, cat, ["rntu", "rcl", "fill"], "x"); saved.Points.Build(saved, cat); Ok("  and a part that moves inside another keeps its history", Of($"o:{id}/fill.0") == fill);
    var slots = one.Where(p => p.Slot >= 0).ToList(); Ok($"  and {slots.Count} of them have a place in the controller, each its own", slots.Select(p => (p.Use, p.Slot)).Distinct().Count() == slots.Count && slots.All(p => p.Use is PointUse.Sensor or PointUse.Machine));
}

// 10. The rules as they run in the server, with everything around them breaking.
HostChecks.Run(cat, Ok);

// Trouble must reach the people who stand at the plant, and not only the screens. Every machine in turn doesn't do as it's told, and every sensor in turn dies. The beacon once stayed quiet when the river pump wouldn't start.
foreach (var file in new[] { "water-power.json", "leach-tank.json" })
{
    var d = Load(file); var bell = d.View.Items.Find(i => i.Type == "beacon")!; var machines = d.View.Items.Where(i => i.Run is > 0 && i.Command != null && i != bell).ToList(); var sensors = d.Nodes.Where(n => n.Kind == "reading").ToList(); string? deaf = null; var worst = 0.0;
    foreach (var (what, run, sensor) in machines.Select(i => (i.Label, (int?)(int)i.Run!.Value, (int?)null)).Concat(sensors.Select(n => (n.Title, (int?)null, (int?)(int)n.Num("channel")))))
    {
        var stub = new Stubborn(Simulations.For(d.Plant), d.View.Items.Where(i => i.Run is > 0 && i.Command != null).ToDictionary(i => (int)i.Run!.Value, i => (int)d.Find(i.Command!)!.Num("channel"))); var e = new Engine(d, cat, stub, 9 * 3600) { SimulateOperator = true }; bool Rings() => e.State(bell.Command!).Sent == true;
        if (file.StartsWith("water")) { e.Step(20); e.EnterTest("tntu", 0.5); e.EnterTest("tcl", 0.35); e.Step(20); e.Operate(new(Do.Start, "go")); } bool Quiet() { for (var k = 0; k < 8000; k++) { e.Step(d.Step); if (!Rings()) return true; } return false; }
        if (!Quiet()) { deaf ??= $"{what}: the beacon was never quiet to begin with"; continue; } stub.Wrong = run; stub.Dead = sensor; var t0 = e.Time; while (!Rings() && e.Time - t0 < 600) e.Step(d.Step); worst = Math.Max(worst, e.Time - t0);
        bool Says() => e.WhyOf(bell).Any(q => q.Text.StartsWith(what)); while (Rings() && !Says() && e.Time - t0 < 600) e.Step(d.Step); // unknown rings at once, and is named when it has lasted a minute
        if (!Rings()) deaf ??= $"{what}: the beacon stayed quiet"; else if (!Says()) deaf ??= $"{what}: the beacon doesn't say why, only {string.Join(", ", e.WhyOf(bell).Select(q => q.Text))}"; stub.Wrong = stub.Dead = null; if (!Quiet()) deaf ??= $"{what}: the beacon never stopped";
    }
    Ok($"whichever of its {machines.Count} machines doesn't obey and whichever of its {sensors.Count} sensors dies, the beacon rings at the plant within {worst:0} s, says why, and stops when it's over: {file}", deaf == null, deaf ?? "");
    var cut = Load(file); Ok("  and the check on wiring finds nothing to say about that", !Safety.Inspect(cut, cat).Exists(f => f.Text.Contains("only the screens"))); cut.Wires.RemoveAll(w => w.From.Node == "als"); Ok("  but it does once the alarm list is unplugged", Safety.Inspect(cut, cat).Exists(f => !f.Refuse && f.Text.Contains("doesn't obey, only the screens say so")));
}
{
    var d = Load("water-power.json"); var e = new Engine(d, cat) { SimulateOperator = true }; ((ISimulated)e.Plant).Fault = "pump"; for (var k = 0; k < 8640 && !e.Alarms.Exists(a => a.Key == "eq.pump" && a.Active); k++) e.Step(20); e.Step(20); var fresh = (e.Out("als")[0], e.Out("als")[1]); foreach (var a in e.Alarms.ToList()) e.Accept(a.Key); e.Step(20);
    Ok("an alarm list tells what stands from what nobody has accepted yet", fresh == (1, 1) && (e.Out("als")[0], e.Out("als")[1]) == (1, 0), $"{fresh} {e.Out("als")[0]} {e.Out("als")[1]}");
    var loop = Load("water-power.json"); loop.Wires.Add(new(new("als", 0), new("alm", 3))); Ok("an alarm that would ring because of itself is refused", Safety.Inspect(loop, cat).Exists(f => f.Refuse && f.Text.Contains("it would never end")));
}
// Nothing on the example screens hides behind something else. The beacon once did, and nobody could see it ring.
foreach (var file in new[] { "water-power.json", "leach-tank.json" })
{
    var d = Load(file); var e = new Engine(d, cat); var plant = new PlantView(e); var rulesheet = new Scene(e); static bool Cover((double X, double Y, double W, double H) p, (double X, double Y, double W, double H) q) => p.X < q.X + q.W && q.X < p.X + p.W && p.Y < q.Y + q.H && q.Y < p.Y + p.H;
    static bool Card(string t) => t is "gauge" or "start" or "test" or "trend" or "end";
    (double, double, double, double) Box(PlantItem i) { var (w, h) = plant.Size(i); var wide = Card(i.Type) ? w : Math.Max(w, i.Label.Length * 7.0); return (i.X + w / 2 - wide / 2, i.Y, wide, Card(i.Type) ? h : h + 38); }
    var items = d.View.Items; var hidden = (from one in items from two in items where items.IndexOf(one) < items.IndexOf(two) && Cover(Box(one), Box(two)) select $"{one.Label} and {two.Label}").ToList(); Ok($"no equipment covers another on the plant view: {file}", hidden.Count == 0, string.Join("; ", hidden));
    var boxes = d.Nodes; var under = (from one in boxes from two in boxes where boxes.IndexOf(one) < boxes.IndexOf(two) && Cover((one.X, one.Y, rulesheet.KindOf(one).Width, rulesheet.Tall(one)), (two.X, two.Y, rulesheet.KindOf(two).Width, rulesheet.Tall(two))) select $"{one.Title} and {two.Title}").ToList(); Ok("  and no box covers another in the rules", under.Count == 0, string.Join("; ", under));
}
Ok("a clock before the first midnight reads like any other", Scene.Clock(-51960) == "09:34" && Scene.Clock(-1) == "23:59" && Scene.Clock(90000) == "01:00", Scene.Clock(-51960));
{
    var d = Load("water-power.json"); var e = new Engine(d, cat, new Silent()); e.Step(1); var v = new PlantView(e); Ok("with no readings at all, no pipe or cable shows flow", d.View.Pipes.All(p => !v.Flows(p)), string.Join("; ", d.View.Pipes.Where(v.Flows).Select(p => p.From + " to " + p.To)));
    d = Load("water-power.json"); var (id, _) = Safety.MakePart(d, cat, ["rsen", "rntu", "rcl"], "Is the water good"); var k = cat.With(d).Kinds[d.Find(id)!.Kind]; Ok("the words on a made part leave room for each other", k.Width > 300 && Enumerable.Range(0, Math.Min(k.In.Length, k.Out.Length)).All(r => k.Room(r).In + k.Room(r).Out <= k.Width - 30), $"{k.Width} wide");
}
// 11. Nothing that a person types may stop the screens from being drawn.
foreach (var file in new[] { "water-power.json", "leach-tank.json" }) { var odd = OddWords.Try(cat, Load(file)); Ok($"odd words typed into any box never stop the drawing: {file}", odd.Count == 0, $"{odd.Count} do:\n        " + string.Join("\n        ", odd.Take(40))); }


// 12. Pictures.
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
/// <summary>A simulated plant where one machine reports the opposite of what it was told, or one sensor is dead.</summary>
sealed class Stubborn(IPlant real, Dictionary<int, int> runs) : IPlant
{
    readonly Dictionary<int, bool> told = []; public int? Wrong, Dead; public double? Read(int channel) => channel == Dead ? null : runs.TryGetValue(channel, out var c) ? told.GetValueOrDefault(c) != (channel == Wrong) ? 1 : 0 : real.Read(channel); public double? HandTest(int channel) => real.HandTest(channel);
    public void Command(int channel, bool on) { told[channel] = on; real.Command(channel, on); } public void Step(double seconds, double time) => real.Step(seconds, time);
}
sealed class Silent : IPlant { public double? Read(int channel) => null; public double? HandTest(int channel) => null; public void Command(int channel, bool on) { } public void Step(double seconds, double time) { } }
