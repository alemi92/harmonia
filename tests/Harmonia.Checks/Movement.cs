using System.Text.Json.Nodes;
using Harmonia.Canvas;

/// <summary>Movement on the plant view is a claim about the plant. These checks hold it to that.</summary>
static class Movement
{
    // What counts as proof, written down here once more and apart from the program, so that a mistake there shows.
    static bool Says(Engine e, PlantItem it)
    {
        double? Of(End? end) => end is { } q ? e.Out(q.Node).ElementAtOrDefault(q.Port) : null;
        if (it.Type == "own" && it.Node is { } id && e.Find(id) is { } n) { var reads = e.KindOf(n).Own!.Reads; var o = e.Out(id); var k = Array.FindIndex(reads, r => r.Type == PortType.OnOff); return k >= 0 ? o.ElementAtOrDefault(k) == 1 : Enumerable.Range(0, reads.Length).Any(j => o.ElementAtOrDefault(j) > 0 && (reads[j].Unit.EndsWith("W") || reads[j].Unit == "A" || reads[j].Unit.Contains('/'))); }
        return it.Run is > 0 ? e.WatchOf(it).Ran == 1 : it.Type is "solar" or "inverter" && Of(it.Value) > 0;
    }
    static bool Proven(Engine e, PlantPipe p)
    {
        double? Of(End end) => e.Out(end.Node).ElementAtOrDefault(end.Port); if (p.Rate is { } rate && Of(rate) is null or 0) return false; if (p.Flow.Count == 0) return p.Rate != null;
        return p.Flow.All(f => { var it = e.Doc.View.Find(f.TrimStart('!'))!; var no = f[0] == '!'; return it.Run is null or 0 && it.Value is { } by ? Of(by) is { } v && v > 0 != no : no ? it.Run is > 0 && e.WatchOf(it).Ran == 0 : Says(e, it); });
    }
    // The same plant as someone might draw it who doesn't know, or doesn't say, which reading proves what.
    static Diagram Unproven(Diagram d, Catalog cat, Random random)
    {
        var j = JsonNode.Parse(d.Write())!; foreach (var i in j["view"]!["items"]!.AsArray()) if (i!["run"] != null && random.Next(3) == 0) i.AsObject().Remove("run");
        foreach (var p in j["view"]!["pipes"]!.AsArray()) if (random.Next(3) == 0) { p!.AsObject().Remove("rate"); p["flow"] = new JsonArray(); } return Diagram.Read(j.ToJsonString(), cat);
    }

    public static void Run(Catalog cat, Func<string, Diagram> load, Action<string, bool, string> ok)
    {
        // 1. Trouble at random, on every example, at an uneven pace: what moves without proof?
        var broke = new System.Collections.Concurrent.ConcurrentBag<string>(); int turned = 0, flowed = 0, stale = 0, dark = 0, asked = 0, layers = 0, bare = 0;
        Parallel.For(0, 12, trial =>
        {
            var file = new[] { "water-power.json", "leach-tank.json", "own-equipment.json" }[trial % 3]; var random = new Random(900 + trial); var d = trial % 4 == 1 ? Unproven(load(file), cat, random) : load(file); var sim = Simulations.For(d.Plant); var spy = new Spy(sim); var e = new Engine(d, cat, spy) { SimulateOperator = true }; if (trial > 5) e.WarmUp();
            var v = new PlantView(e); var stage = new Stage(v); var m = stage.Motion; double now = 0, clockAt = 0, clock = e.Time; bool running = true, stopped = false; var last = new Dictionary<string, string>(); var proofAt = new Dictionary<string, double>(); var was = new Dictionary<string, (double Spin, double Pace)>(); var ran = new Dictionary<PlantPipe, (double Phase, double At, double Pace)>();
            for (var k = 0; k < 2600; k++)
            {
                if (random.Next(150) == 0) sim.Fault = random.Next(3) == 0 ? "" : sim.Faults[random.Next(sim.Faults.Count)].Id; if (random.Next(120) == 0) e.Press(d.Plant == "water" ? "go" : "lime"); spy.Dark = spy.Dark ? random.Next(60) != 0 : random.Next(500) == 0;
                if (random.Next(300) == 0) running = !running; if (random.Next(200) == 0) stopped = !stopped; if (random.Next(700) == 0) m.Less = !m.Less; if (e.Alarms.Find(a => !a.Seen) is { } alarm && random.Next(90) == 0) e.Accept(alarm.Key);
                now += random.Next(20) == 0 ? random.Next(80, 900) : random.Next(12, 60); var fed = k % 3 == 0 && !stopped; if (fed) for (var i = 0; i < 1 + trial % 4 * 3; i++) e.Step(d.Step); if (e.Time != clock) { clock = e.Time; clockAt = now; }
                stage.Look(now, running, k % 3 == 0, Films.Looks[trial % 4]); var fresh = running && now - clockAt < 4000; if (!fresh) Interlocked.Increment(ref stale); if (spy.Dark) Interlocked.Increment(ref dark);
                void Wrong(string what) => broke.Add($"{file}, trial {trial}, picture {k}: {what}");
                foreach (var it in d.View.Items)
                {
                    var q = m.PoseOf(it); var before = was.GetValueOrDefault(it.Id, (0, 0)); var spins = q.Spin != before.Item1; was[it.Id] = (q.Spin, q.Pace); var w = e.WatchOf(it); var proof = Says(e, it); if (proof) proofAt[it.Id] = now; if (spins) Interlocked.Increment(ref turned);
                    if (w.Asked == true && w.Ran == 0) Interlocked.Increment(ref asked);
                    if (spins && !fresh) Wrong($"{it.Id} turns while nobody knows whether anything still runs"); if (spins && v.StateOf(it).Key == "lost") Wrong($"{it.Id} turns while its signal is lost"); if (spins && m.Less) Wrong($"{it.Id} turns though less movement was asked for");
                    if (spins && !proof && now - proofAt.GetValueOrDefault(it.Id, -1e9) > 1000 + 900) Wrong($"{it.Id} turns, and it hasn't said for a while that it runs"); if (q.Pace > before.Item2 && !proof) Wrong($"{it.Id} speeds up without proof that it runs");
                    if (v.LevelOf(it) == null && q.Level != null) Wrong($"{it.Id} shows a level, and there is no reading");
                }
                foreach (var p in d.View.Pipes)
                {
                    var f = m.FlowOf(p); var key = v.Runs(p).Key; var (phase, provenAt, pace) = ran.GetValueOrDefault(p, (0, -1e9, 0)); var proven = Proven(e, p); if (proven) provenAt = now; var moves = f.Phase != phase; ran[p] = (f.Phase, provenAt, Math.Abs(f.Pace)); if (moves) Interlocked.Increment(ref flowed);
                    if (moves && !fresh) Wrong($"{p.From} flows while nobody knows whether anything still runs"); if (moves && m.Less) Wrong($"{p.From} flows though less movement was asked for"); if (Math.Abs(f.Pace) > pace && !proven) Wrong($"{p.From} flows, and nothing proves it"); if (key == "full") Interlocked.Increment(ref bare); if (f.Fill > 0 && key == "flow" && !proven) Wrong($"{p.From} says that something runs through it, and nothing proves it"); if (moves && now - provenAt > 1000 + 900) Wrong($"{p.From} still flows long after it stopped");
                    if (key == "lost" && f.Fill > 0) Wrong($"{p.From} looks full, and its signal is lost");
                }
                // 2. What the window doesn't paint again has to look just as it did when it was painted last. Looked at in every seventh picture, and in what was never painted since.
                var look = k % 7 == 0 || k < 40; var C = Films.Looks[trial % 4];
                void Layer(string name, bool again, Action<Tape> draw) { if (!look) { if (again) last.Remove(name); return; } var t = new Tape(); draw(t); if (!again && last.TryGetValue(name, out var old) && old != t.Hash) Wrong($"{name} looks different, and isn't painted again"); last[name] = t.Hash; Interlocked.Increment(ref layers); }
                Layer("the background", stage.Back, t => v.Back(t, C)); foreach (var p in d.View.Pipes) Layer($"the pipe from {p.From} to {p.To}", stage.Pipes.Contains(p), t => v.PipeLive(t, C, p, m));
                foreach (var it in d.View.Items) { Layer("the moving part of " + it.Id, stage.Live.Contains(it), t => v.Live(t, C, it, m)); if (it.Type != "trend" && k % 3 == 0) Layer("the words of " + it.Id, stage.Words.Contains(it), t => v.Words(t, C, it)); Layer("the alarm mark of " + it.Id, stage.Marks.Contains(it), t => v.Marks(t, C, it, m, now)); }
            }
        });
        ok($"nothing moves without proof: {turned} turns and {flowed} flows looked at, {asked} times a machine was asked and didn't run, {bare} times a pipe had nothing to prove it, {dark} pictures without any reading, {stale} with a stopped clock or on pause", broke.IsEmpty && turned > 2000 && flowed > 5000 && asked > 200 && bare > 200 && dark > 200 && stale > 2000, broke.Order().FirstOrDefault() ?? "too little happened to tell");
        ok($"and what isn't painted again looks as it did ({layers} layers compared)", broke.IsEmpty && layers > 20000, "");

        // 3. A clock that stops and a pause freeze everything, and a level ends exactly where the reading is.
        {
            var d = load("water-power.json"); var e = new Engine(d, cat); e.WarmUp(); var v = new PlantView(e); var m = new Motion(v); double now = 0; void Go(double ms, bool feed, bool running = true) { for (var t = 0.0; t < ms; t += 33) { now += 33; if (feed && (int)(now / 33) % 2 == 0) e.Step(20); m.Tick(now, running); } }
            double Turn() => d.View.Items.Sum(i => m.PoseOf(i).Spin + m.PoseOf(i).Wave) + d.View.Pipes.Sum(p => m.FlowOf(p).Phase);
            Go(3000, true); var a = Turn(); Go(1000, true); var b = Turn(); Go(4000, false); var c = Turn(); Go(3000, false); var f = Turn(); ok("a running plant moves, and it stands still once the readings stop coming", b > a && c > b && f == c && !m.Busy && !m.Fresh, $"{a} {b} {c} {f}, busy {m.Busy}");
            Go(500, true); var g = Turn(); Go(66, true, false); var h = Turn(); Go(2000, true, false); ok("it goes on with the readings, and a pause stops it at once", g > f && h == Turn(), $"{g} {h} {Turn()}");
            Go(1000, true); Go(3000, false); var off = d.View.Items.Where(i => v.LevelOf(i) is { } to && m.PoseOf(i).Level != to).Select(i => i.Id).ToList(); ok("every level and needle ends exactly on its reading", off.Count == 0, string.Join(", ", off));
            m.Less = true; Go(500, true); var j = Turn(); Go(3000, true); ok("with less movement nothing turns or flows, and levels still follow the readings", j == Turn() && !m.Busy && m.PoseOf(d.View.Find("tank")!).Level == v.LevelOf(d.View.Find("tank")!), $"{j} {Turn()}, busy {m.Busy}");
        }
        // 4. Nothing flashes fast enough to harm people whom flashing light makes ill: three times a second is the limit, and this keeps to one.
        {
            var d = load("water-power.json"); var e = new Engine(d, cat); e.WarmUp(); ((ISimulated)e.Plant).Fault = "pump"; for (var k = 0; k < 60; k++) e.Step(20); var v = new PlantView(e); var stage = new Stage(v); var strong = new Dictionary<string, List<double>>();
            for (var k = 0; k < 600; k++) { var now = k * 1000.0 / 60; if (k % 4 == 0) e.Step(20); stage.Look(now, true, k % 4 == 0, Palette.Light); foreach (var it in d.View.Items) { var g = new Glare(); v.Live(g, Palette.Light, it, stage.Motion); v.Marks(g, Palette.Light, it, stage.Motion, now); if (!strong.TryGetValue(it.Id, out var l)) strong[it.Id] = l = []; l.Add(g.Sum); } }
            static int Peaks(List<double> l) { double lo = l.Min(), hi = l.Max(), top = lo + (hi - lo) * 0.7, low = lo + (hi - lo) * 0.3; var up = false; var n = 0; foreach (var x in l) if (!up && x > top) { up = true; n++; } else if (up && x < low) up = false; return n; }
            var most = strong.Where(q => q.Key is "beacon" or "pump").Select(q => (q.Key, N: Peaks(q.Value))).ToList(); ok("alarms and the beacon swell and fade about once a second: " + string.Join(", ", most.Select(q => $"{q.Key} {q.N / 10.0:0.0}")), most.Count == 2 && most.All(q => q.N is >= 5 and <= 13), "");
        }
        // 5. However few pictures a slow computer makes, no blade goes so far between two of them that it would seem to run backwards.
        {
            var d = load("own-equipment.json"); var e = new Engine(d, cat); var v = new PlantView(e); var m = new Motion(v); var worst = 0.0; double now = 0; for (var k = 0; k < 200; k++) { e.Step(1); now += 250; var was = d.View.Items.ToDictionary(i => i.Id, i => m.PoseOf(i).Spin); m.Tick(now); foreach (var i in d.View.Items) if (v.Shape(i) is var t && t is "pump" or "blower" or "box" or "meter") worst = Math.Max(worst, (m.PoseOf(i).Spin - was[i.Id]) * (t is "pump" or "meter" ? 6 : t == "box" ? 5 : 4) / (Math.PI * 2)); }
            ok($"at 4 pictures a second a blade goes {worst:0.00} of the way to the next one, and half would look wrong", worst is > 0.05 and < 0.4, "");
        }
        // 6. Diagrams from before the symbols grew keep their straight pipes, and what is saved once more doesn't move again.
        {
            var old = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "old-look.json")))!.AsObject(); var bent = new List<string>(); var straight = 0;
            foreach (var (file, view) in old)
            {
                var text = JsonNode.Parse(Catalog.Text(file))!.AsObject(); text["view"] = view!.DeepClone(); var d = Diagram.Read(text.ToJsonString(), cat); var v = new PlantView(new Engine(d, cat)); var items = view["items"]!.AsArray().ToDictionary(i => (string)i!["id"]!, i => i!);
                foreach (var p in d.View.Pipes) { var (a, b) = (PlantPipe.Side(p.From)!.Value, PlantPipe.Side(p.To)!.Value); if (a.Side != 'r' || b.Side != 'l' || v.Route(p)!.Count > 2) { if (a.Side == 'r' && b.Side == 'l' && was.Contains(p.From + " " + p.To)) bent.Add(p.From + " " + p.To); continue; } straight++; }
                var again = Diagram.Read(d.Write(), cat); if (again.View.Items.Zip(d.View.Items).Any(q => q.First.X != q.Second.X || q.First.Y != q.Second.Y)) bent.Add(file + " moves again when it's saved and opened");
            }
            ok($"older diagrams keep their {straight} straight pipes, and move only once", bent.Count == 0 && straight >= 5, string.Join(", ", bent));
        }
        // 7. The rate of the pictures settles where the computer has room for it, whatever the computer is like.
        {
            (int Rate, int Changes, int Lowest) After(double seconds, Func<int, double, double> load) { var g = new Governor(); int changes = 0, low = 99; for (var t = 2.0; t <= seconds; t += 2) { var was = g.Rate; g.Heed(load(g.Rate, t), t); if (g.Rate != was) changes++; low = Math.Min(low, g.Rate); } return (g.Rate, changes, low); }
            var fast = After(60, (r, _) => 0.02 + r * 0.001); var usual = After(3600, (r, _) => 0.02 + r * 0.006); var slow = After(3600, (r, _) => 0.02 + r * 0.02); var once = After(3600, (r, t) => 0.02 + r * 0.006 + (t < 3 ? 0.6 : 0)); var start = After(60, (r, t) => 0.02 + r * 0.006 + (t < 12 ? 0.6 : 0)); var tricky = After(3600, (r, _) => r == 60 ? 0.5 : 0.1);
            ok($"the rate of the pictures suits the computer: {fast.Rate} on a fast one, {usual.Rate} on a usual one, {slow.Rate} on a slow one", fast.Rate == 60 && usual == (30, 0, 30) && slow == (12, 2, 12), $"{fast} {usual} {slow}");
            ok("one hard moment changes nothing, and after a hard start it comes back within a minute", once == (30, 0, 30) && start is { Rate: 30, Lowest: < 30 }, $"{once} {start}"); ok($"and it doesn't go up and down all day: {tricky.Changes} changes in an hour at worst", tricky.Changes is > 1 and < 30 && tricky.Rate is 30 or 60, tricky.ToString());
        }
    }
    // Pipes between two symbols side by side that were straight in the old picture.
    static readonly string[] was = ["solar.r inv.l", "river.r pump.l", "pump.r treat.l", "treat.r valve.l"];
    /// <summary>Adds up how much see-through glow a picture has.</summary>
    sealed class Glare : ILightPainter
    {
        public double Sum; void Take(Paint p, double size) { if (p.Shade is { R: > 0 } s) Sum += s.Stops.Max(q => q.Colour.Solid < 1 ? q.Colour.Solid : 0) * size; else if (p.Shade == null && p.Colour.Solid < 1) Sum += p.Colour.Solid * size; }
        public void Fill(Outline o, Paint paint) { } public void Stroke(Outline o, Paint paint, double w, double[]? dash = null, double off = 0, bool round = true) { } public void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null) { } public void Clip(Outline o) { } public void Fade(double a) { } public void Pop() { }
        public void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4) { if (r > 15) Take(fill, r); } public void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1) { } public void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1) { } public void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain) { }
        public void Text(double x, double y, string s, double size, bool bold, Hue fill, int align = -1) { } public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) { } public void Head(double x, double y, double w, double h, double r, string fill) { } public void Text(double x, double y, string s, double size, bool bold, string fill, int align = -1) { }
        public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) { } public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain) { } public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1) { } public void Curve(Curve c, string stroke, double w, WireStyle style) { }
    }
}
