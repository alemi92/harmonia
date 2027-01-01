namespace Harmonia.Canvas;

/// <summary>What a machine is doing, in words. Key is on, off, bad, lost (no signal) or none (nothing to report).</summary>
public record MachineState(bool On, string Key, string Text, bool Held = false);
public enum PlantHitKind { None, Item, Side, Button, Pipe }
public record PlantHit(PlantHitKind What, PlantItem? Item = null, char Side = ' ', PlantPipe? Pipe = null);

/// <summary>The plant view: equipment, pipes and gauges, tied to the same signals as the diagram. Mirrors web/plant.js, and needs no window.</summary>
public partial class PlantView(Engine engine)
{
    /// <summary>Width and height of each symbol.</summary>
    public static readonly IReadOnlyDictionary<string, (double W, double H)> Sizes = new Dictionary<string, (double, double)>
    {
        ["solar"] = (190, 122), ["inverter"] = (100, 108), ["battery"] = (124, 104), ["homes"] = (156, 108), ["shops"] = (140, 108), ["river"] = (170, 104), ["pump"] = (120, 108), ["blower"] = (112, 108), ["valve"] = (84, 92), ["vessel"] = (170, 168), ["tank"] = (180, 216), ["hopper"] = (110, 132),
        ["drain"] = (88, 62), ["taps"] = (150, 112), ["end"] = (152, 44), ["beacon"] = (64, 88), ["gauge"] = (190, 84), ["start"] = (178, 92), ["test"] = (206, 104), ["trend"] = (300, 176), ["meter"] = (104, 92), ["box"] = (128, 92)
    };
    // How far down a pipe joins on the left and the right, where that isn't half way.
    static double Joint(string shape, bool right) => (shape, right) switch { ("tank", false) => 65, ("tank", true) => 177, ("valve", _) => 60, ("vessel", _) => 84, ("hopper", false) => 66, ("hopper", true) => 114, ("drain", _) => 18, ("taps", false) => 47, ("taps", true) => 56, ("meter", _) => 46, ("pump" or "blower", _) => 54, _ => Sizes.GetValueOrDefault(shape, Sizes["box"]).H / 2 };
    // Width, height and left joint before the drawings of December 2026.
    static readonly Dictionary<string, (double W, double H, double Left)> old = new() { ["solar"] = (150, 92, 46), ["inverter"] = (92, 76, 38), ["battery"] = (108, 88, 44), ["homes"] = (128, 92, 46), ["shops"] = (118, 92, 46), ["river"] = (150, 88, 44), ["pump"] = (68, 68, 34), ["blower"] = (68, 68, 34), ["valve"] = (64, 56, 34.72), ["vessel"] = (150, 126, 63), ["tank"] = (160, 190, 57), ["hopper"] = (96, 116, 58), ["drain"] = (70, 40, 20), ["taps"] = (118, 92, 46), ["beacon"] = (56, 72, 36), ["meter"] = (96, 72, 36), ["box"] = (120, 80, 40) };
    /// <summary>Moves a symbol of an older diagram so that its left pipe stays where it was, and its middle too.</summary>
    public static void Regrow(PlantItem it, string shape) { if (!old.TryGetValue(shape, out var o)) return; it.X = Math.Floor(it.X + (o.W - Sizes[shape].W) / 2 + 0.5); it.Y = Math.Floor(it.Y + o.Left - Joint(shape, false) + 0.5); }
    /// <summary>The symbols a person can add, by group.</summary>
    public static readonly (string Group, (string Type, string Name)[] Items)[] Symbols =
    [
        ("Machines", [("pump", "Pump"), ("blower", "Fan or motor"), ("valve", "Valve"), ("beacon", "Beacon")]), ("Tanks and vessels", [("tank", "Tank"), ("vessel", "Treatment vessel"), ("hopper", "Hopper")]),
        ("Power", [("solar", "Solar panels"), ("inverter", "Inverter"), ("battery", "Battery"), ("homes", "Homes line"), ("shops", "Shops line")]), ("Water and ends", [("river", "River"), ("taps", "Taps"), ("drain", "Drain"), ("end", "Arrow to elsewhere")]), ("Readings", [("gauge", "Gauge"), ("trend", "Plot")])
    ];
    readonly Scene plotter = new(engine);
    public Engine Engine { get; } = engine;
    Diagram Doc => Engine.Doc;
    PlantScreen Screen => Doc.View;
    public string? Selected { get; set; }
    public PlantPipe? SelectedPipe { get; set; }
    public bool Arranging { get; set; }
    public (string From, double X, double Y)? Pull { get; set; }

    public (Node Node, OwnKind Kind)? OwnOf(PlantItem it) => it.Type == "own" && Engine.Find(it.Node) is { } n && Engine.KindOf(n).Own is { } k ? (n, k) : null;
    public string Shape(PlantItem it) => it.Type == "own" ? OwnOf(it)?.Kind.Shape ?? "box" : it.Type;
    public (double W, double H) Size(PlantItem it) => Sizes.GetValueOrDefault(Shape(it), Sizes["box"]);
    public static bool IsMachine(string shape) => shape is "pump" or "blower" or "valve" or "homes" or "shops" or "beacon";
    static bool IsCard(PlantItem it) => it.Type is "gauge" or "start" or "test" or "trend";
    public (double X, double Y) Side(PlantItem it, char s)
    {
        var (w, h) = Size(it); var t = Shape(it); return s switch { 'l' => (it.X, it.Y + Joint(t, false)), 'r' => (it.X + w, it.Y + Joint(t, true)), 't' => t == "tank" && it.Stir ? (it.X + 44, it.Y + 12) : (it.X + w / 2, it.Y), _ => (it.X + w / 2, it.Y + h) };
    }
    double? Read(End? r) => r is { } e && Engine.Out(e.Node) is var o && e.Port < o.Count ? o[e.Port] : null;
    public double? ValueOf(PlantItem it) => Read(it.Value);
    // Which of someone's own tank's readings is its level: the first percentage. -1 when it has none.
    int OwnLevel(PlantItem it) => it.Value == null && Shape(it) == "tank" && OwnOf(it) is { } own ? Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.Number && r.Unit == "%") : -1;
    /// <summary>The level that a symbol shows: its reading, or that of someone's own tank.</summary>
    public double? LevelOf(PlantItem it) => it.Value != null ? ValueOf(it) : OwnLevel(it) is >= 0 and var j ? Engine.Out(it.Node!).ElementAtOrDefault(j) : null;
    /// <summary>True for someone's own tank when nothing says how full it is.</summary>
    bool Blank(PlantItem it) => it.Type == "own" && it.Value == null && Shape(it) == "tank" && OwnLevel(it) < 0;

    public MachineState StateOf(PlantItem it)
    {
        var w = Engine.WatchOf(it); var t = Shape(it);
        if (OwnOf(it) is { } own)
        {
            var j = Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.OnOff); if (j < 0) return new(false, "none", "");
            var v = Engine.Out(own.Node.Id).ElementAtOrDefault(j); return new(v == 1, v == null ? "lost" : v != 0 ? "on" : "off", v == null ? "No signal" : own.Kind.Reads[j].Label + ": " + (v != 0 ? "on" : "off"));
        }
        if (it.Run is not > 0 && it.Command == null) return new(true, "none", "");
        if (it.Run is > 0 && w.Ran == null || Engine.Following && it.Run is not > 0 && w.Asked == null) return new(false, "lost", t == "tank" ? "Stirrer: no signal" : "No signal"); var on = it.Run is > 0 ? w.Ran == 1 : w.Asked == true;
        if (w.Bad != "") return new(on, "bad", char.ToUpperInvariant(w.Bad[0]) + w.Bad[1..]); var held = it.Command != null && Engine.Find(it.Command) != null && Engine.State(it.Command).Held;
        return new(on, on ? "on" : "off", held ? "Held off by hand" : t switch { "valve" => on ? "Open" : "Closed", "homes" or "shops" => on ? "Power on" : "Power off", "beacon" => on ? "Ringing" : "Quiet", "tank" => on ? "Stirrer running" : "Stirrer stopped", _ => on ? "Running" : "Stopped" }, held);
    }
    // Whether anything is known now about what stands at one end of a pipe.
    bool Known(string end) => PlantPipe.Side(end) is not { } s || Screen.Find(s.Item) is not { } it || (it.Value == null || ValueOf(it) != null) && StateOf(it).Key != "lost";
    // How much of its full speed a reading stands for, from -1 to 1. Null when it isn't known.
    double? Share(End? rate, double? full) => Read(rate) is { } v ? Math.Clamp(v / (full is null or 0 ? 1 : full.Value), -1, 1) : null;
    // Units that say how fast something runs now. A total, such as m³, doesn't.
    [System.Text.RegularExpressions.GeneratedRegex(@"/\s?(s|min|h|d)$|^[kM]?W$|^A$")] private static partial System.Text.RegularExpressions.Regex Pace();
    /// <summary>Whether a machine itself reports that it runs, or a reading shows that it does. Being asked to run is no proof.</summary>
    public bool Proof(PlantItem it)
    {
        var t = Shape(it); if (OwnOf(it) is { } own) { var o = Engine.Out(own.Node.Id); var j = Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.OnOff); var k = Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.Number && Pace().IsMatch(r.Unit)); return j >= 0 ? o.ElementAtOrDefault(j) == 1 : t == "meter" && k >= 0 && o.ElementAtOrDefault(k) > 0; }
        if (it.Run is not (null or 0)) return Engine.WatchOf(it).Ran == 1; return t is "solar" or "inverter" && ValueOf(it) > 0.05;
    }
    /// <summary>How fast it goes while it runs. One steady speed, unless a reading tells more.</summary>
    public double SpeedOf(PlantItem it) { var r = Shape(it) == "solar" ? Math.Clamp((ValueOf(it) ?? 0) / (it.Full is null or 0 ? 30 : it.Full.Value), 0, 1) : Share(it.Rate, it.Full); return r is { } q ? 0.3 + 0.7 * Math.Abs(q) : 1; }
    /// <summary>What is known about a pipe. flow: something runs through it, and that is proven. still: nothing does. full: nobody can tell, because the diagram names no proof. lost: the proof isn't known now.</summary>
    public (string Key, double Share) Runs(PlantPipe p)
    {
        var r = Share(p.Rate, p.Full); if (p.Rate != null && r == null) return ("lost", 0); bool sure = true, all = true;
        foreach (var f in p.Flow)
        {
            var off = f.StartsWith('!'); if (Screen.Find(off ? f[1..] : f) is not { } it) return ("still", 0); var none = it.Run is null or 0; var by = it.Value != null && none; var v = ValueOf(it); var st = by ? null : StateOf(it);
            if (by ? v == null : st!.Key == "lost") return ("lost", 0); if ((by ? v > 0.05 : st!.On) == off) all = false; if (!by && none && OwnOf(it) == null) sure = false;
        }
        if (!all) return ("still", 0); if (r is not { } share) return p.Flow.Count == 0 ? Known(p.From) && Known(p.To) ? ("full", 0) : ("lost", 0) : sure ? ("flow", 1) : ("full", 0);
        return Math.Abs(share) < 0.01 ? ("still", 0) : sure ? ("flow", share) : ("full", 0);
    }
    public bool Flows(PlantPipe p) => Runs(p).Key == "flow";
    public double Long(PlantPipe p) { var r = Route(p); double n = 0; if (r != null) for (var k = 1; k < r.Count; k++) n += Math.Abs(r[k].X - r[k - 1].X) + Math.Abs(r[k].Y - r[k - 1].Y); return n; }
    public List<(double X, double Y)>? Route(PlantPipe p)
    {
        if (PlantPipe.Side(p.From) is not { } a || PlantPipe.Side(p.To) is not { } b || Screen.Find(a.Item) is not { } i || Screen.Find(b.Item) is not { } j) return null;
        var (x1, y1) = Side(i, a.Side); var (x2, y2) = Side(j, b.Side); bool h1 = a.Side is 'l' or 'r', h2 = b.Side is 'l' or 'r'; double mx = Math.Floor((x1 + x2) / 2 + 0.5), my = Math.Floor((y1 + y2) / 2 + 0.5);
        if (h1 && h2 && Math.Abs(y1 - y2) <= 5) return [(x1, y1), (x2, y1)]; if (!h1 && !h2 && Math.Abs(x1 - x2) <= 5) return [(x1, y1), (x1, y2)];
        (double, double)[] q = (h1, h2) switch { (true, true) => [(x1, y1), (mx, y1), (mx, y2), (x2, y2)], (true, false) => [(x1, y1), (x2, y1), (x2, y2)], (false, true) => [(x1, y1), (x1, y2), (x2, y2)], _ => [(x1, y1), (x1, my), (x2, my), (x2, y2)] };
        return q.Where((c, k) => k == 0 || c != q[k - 1]).ToList();
    }
    /// <summary>The most urgent live alarm that belongs to a piece of equipment.</summary>
    public AlarmLine? AlarmOf(PlantItem it) => Engine.Live().FirstOrDefault(a => a.Active && (a.Key == "eq." + it.Id || it.Alarms.Contains(a.From) || it.Node != null && a.From == it.Node || it.Band == a.From));
    public (double X, double Y, double W, double H) Bounds() { if (Screen.Items.Count == 0) return (0, 0, 100, 100); double a = Screen.Items.Min(i => i.X), b = Screen.Items.Min(i => i.Y); return (a, b, Screen.Items.Max(i => i.X + Size(i).W) - a, Screen.Items.Max(i => i.Y + Size(i).H + 38) - b); }

    public (double X, double Y) Place(double cx, double cy, string shape) { var (w, h) = Sizes.GetValueOrDefault(shape, Sizes["box"]); return Room.Near(cx, cy, w, h + 40, Screen.Items.Select(i => (i.X, i.Y, Size(i).W, Size(i).H + 40)).ToList()); }

    public PlantHit HitTest(double x, double y)
    {
        for (var q = Screen.Items.Count - 1; q >= 0; q--)
        {
            var it = Screen.Items[q]; var (w, h) = Size(it);
            if (Arranging && !IsCard(it)) foreach (var s in "lrtb") { var (a, c) = Side(it, s); if (Math.Sqrt((a - x) * (a - x) + (c - y) * (c - y)) < 10) return new(PlantHitKind.Side, it, s); }
            if (!Arranging && ButtonOf(it) is { } b && x >= b.X && x <= b.X + b.W && y >= b.Y && y <= b.Y + b.H) return new(PlantHitKind.Button, it);
            if (x >= it.X - 4 && x <= it.X + w + 4 && y >= it.Y - 4 && y <= it.Y + h + 36) return new(PlantHitKind.Item, it);
        }
        if (Arranging) foreach (var p in Screen.Pipes) if (Route(p) is { } r) for (var k = 1; k < r.Count; k++) if (x > Math.Min(r[k - 1].X, r[k].X) - 7 && x < Math.Max(r[k - 1].X, r[k].X) + 7 && y > Math.Min(r[k - 1].Y, r[k].Y) - 7 && y < Math.Max(r[k - 1].Y, r[k].Y) + 7) return new(PlantHitKind.Pipe, Pipe: p);
        return new(PlantHitKind.None);
    }
    /// <summary>The button on an operator or hand test card. It can be pressed only when Ready is true.</summary>
    public PartButton? ButtonOf(PlantItem it)
    {
        if (Engine.Find(it.Node) is not { } n) return null;
        return it.Type switch { "start" => new(it.X + 12, it.Y + 56, 74, 26, Engine.State(n.Id).Running ? "Stop" : "Start"), "test" => new(it.X + 12, it.Y + 70, 108, 26, !Engine.SimulateOperator ? "Enter test" : n.Num("auto") != 0 ? "Miss the tests" : "Test now"), _ => null };
    }
    public bool Ready(PlantItem it) => it.Type != "start" || it.Node != null && Engine.Find(it.Node) != null && (Engine.State(it.Node).Running || Engine.In(it.Node).ElementAtOrDefault(0) == 1);
    (double Lo, double Hi) Band(PlantItem it) => Engine.Find(it.Band) is { } n ? (n.Num("lo"), n.Num("hi")) : (it.Low ?? double.NegativeInfinity, it.High ?? double.PositiveInfinity);

    /// <summary>What moves. A window sets it going; without one, Draw shows how things stand.</summary>
    public Motion? Motion { get; set; }
    /// <summary>The whole picture at once, back to front: what never moves, pipes, equipment, words, and alarms. The window keeps these apart, and paints only what changed.</summary>
    public void Draw(ILightPainter p, Palette C, double now = 0)
    {
        var m = Motion; if (m == null) { m = new(this); m.Tick(0, now > 0); }
        Back(p, C); foreach (var q in Screen.Pipes) PipeLive(p, C, q, m); foreach (var it in Screen.Items) Live(p, C, it, m); foreach (var it in Screen.Items) Words(p, C, it); foreach (var it in Screen.Items) Marks(p, C, it, m, now);
    }
    sealed record Bent(List<(double X, double Y)> Way, Outline Mid, Outline Up, Outline Down, double Long);
    readonly Dictionary<PlantPipe, Bent> bends = [];
    Bent? BentOf(PlantPipe q)
    {
        if (Route(q) is not { } r) return null; if (bends.TryGetValue(q, out var kept) && kept.Way.SequenceEqual(r)) return kept; if (bends.Count > 2 * Screen.Pipes.Count + 20) bends.Clear();
        return bends[q] = new(r, Bend(r, 0), Bend(r, -2.6), Bend(r, 2.6), Long(q));
    }
    /// <summary>What never moves: the metal of pipes and equipment. It changes only when somebody arranges the plant.</summary>
    public void Back(ILightPainter p, Palette C)
    {
        var S = Skin.Of(C); foreach (var q in Screen.Pipes) { if (BentOf(q) is not { } b) continue; if (SelectedPipe == q) p.Stroke(b.Mid, C.Pick, 24); PipeStill(p, S, q, b); }
        foreach (var it in Screen.Items) if (Screen.Find(it.At) is { } o) { var (w, h) = Size(it); var (ow, oh) = Size(o); var up = it.Y + h < o.Y; p.Line([(it.X + w / 2, up ? it.Y + h : it.Y), (Math.Clamp(it.X + w / 2, o.X + ow * 0.32, o.X + ow * 0.68), up ? o.Y + 14 : o.Y + oh - 14)], C.Mute, 1.2, LineStyle.Dotted); }
        foreach (var it in Screen.Items)
        {
            var (w, h) = Size(it); var t = Shape(it); var card = IsCard(it); if (Selected == it.Id) ((IPainter)p).Rect(it.X - 7, it.Y - 7, w + 14, h + (card ? 14 : 48), 8, null, C.Pick, 3); p.Push(it.X, it.Y);
            if (card) { p.Rect(1.5, 3, w, h, 7, (Paint)Looks.Veil(Looks.Black, C.Night ? 0.35 : 0.12)); p.Rect(0, 0, w, h, 6, C.Face, C.Edge, 1); } else if (t == "end") p.Poly([(0, 0), (w - 22, 0), (w, h / 2), (w - 22, h), (0, h)], Hue.Of(C.Face), C.Night ? Hue.Of(C.Edge) : S.Edge, 1.4); else Looks.Still(t, p, S, new(it, rest, idle, false)); p.Pop();
        }
        if (Pull is { } u && PlantPipe.Side(u.From) is { } from && Screen.Find(from.Item) is { } i) p.Line([Side(i, from.Side), (u.X, u.Y)], C.Pick, 4, LineStyle.Dotted); if (Arranging) foreach (var it in Screen.Items) if (!IsCard(it)) foreach (var s in "lrtb") { var (q, r) = Side(it, s); p.Dot(q, r, 5, C.Face, C.Pick); }
    }
    /// <summary>A piece of equipment that isn't on the plant yet, while somebody carries it there.</summary>
    public void Carried(ILightPainter p, Palette C, string shape)
    {
        var (w, h) = Sizes.GetValueOrDefault(shape, Sizes["box"]); if (shape is "gauge" or "trend" or "end") { p.Rect(0, 0, w, h, 6, C.Face, C.Pick, 2); return; }
        var o = new About(new PlantItem { Id = "x", Type = shape }, rest, idle, false); Looks.Still(shape, p, Skin.Of(C), o); Looks.Live(shape, p, Skin.Of(C), o);
    }
    static readonly Pose rest = new(); static readonly MachineState idle = new(false, "none", "");
    public void PipeLive(ILightPainter p, Palette C, PlantPipe q, Motion m) { if (BentOf(q) is { } b) PipeFlow(p, Skin.Of(C), q, b, m.FlowOf(q), m.Hush); }
    // The pipe that brings something to an item's left side.
    PlantPipe? Into(PlantItem it) => Screen.Pipes.Find(q => q.To == it.Id + ".l"); PlantPipe? AirOf(PlantItem blower) => Screen.Pipes.Find(q => PlantPipe.Side(q.From)?.Item == blower.Id);
    About AboutOf(PlantItem it, Motion m)
    {
        var t = Shape(it); var q = m.PoseOf(it); Flowing? falls = null; (double, double)? blows = null; var digits = "";
        if (t is "tank" or "taps" or "drain" && Into(it) is { } into && m.FlowOf(into) is { Fall: > 0 } f) falls = f;
        if (t == "tank" && Screen.Find(it.Bubbles) is { } b) { var z = m.PoseOf(b); blows = (Proof(b) || z.Pace > 0 ? Math.Min(1, z.Pace * 2) : 0, (AirOf(b) is { } air ? m.FlowOf(air).Phase : 0) * 0.012); }
        if (t == "meter" && OwnOf(it) is { } own && Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.Number) is >= 0 and var j) digits = Engine.Out(own.Node.Id).ElementAtOrDefault(j) is { } v ? Scene.Fmt(v, own.Kind.Reads[j].Digits) : "--";
        return new(it, q, StateOf(it), Engine.WatchOf(it).Asked == true, Blank(it), t == "battery" ? Share(it.Rate, it.Full) ?? 0 : 0, falls, blows, digits);
    }
    // For the stage: short signs of what each layer shows, so that it's painted again when it would look different.
    internal readonly record struct Seen(double X, double Y, string Shape, MachineState St, bool Asked, bool Blank, bool Falls, bool Blows, string Digits, bool Known, double Lo, double Hi, double? Min, double? Max, double? Full, bool Stir, bool Slurry, bool Back);
    internal Seen SeenOf(PlantItem it, Motion m) { var o = AboutOf(it, m); var (lo, hi) = it.Type == "gauge" ? Band(it) : (0, 0); var v = it.Type == "gauge" ? ValueOf(it) : null; return new(it.X, it.Y, Shape(it), o.St, o.Asked, o.Blank, o.Falls != null, o.Blows != null, o.Digits, v != null && !(v >= lo && v <= hi), lo, hi, it.Min, it.Max, it.Full, it.Stir, it.Slurry, o.Share < 0 || v == null); }
    internal bool LiveMoved(PlantItem it, Motion m) => m.PoseOf(it).Moved || Shape(it) is "tank" or "taps" or "drain" && Into(it) is { } p && m.FlowOf(p).Moved || Screen.Find(it.Bubbles) is { } b && (m.PoseOf(b).Moved || AirOf(b) is { } air && m.FlowOf(air).Moved);
    internal int WayKey(PlantPipe p) { var h = new HashCode(); if (Route(p) is { } r) foreach (var q in r) h.Add(q); return h.ToHashCode(); }
    internal int BackKey()
    {
        var h = new HashCode(); h.Add(Selected); h.Add(Arranging); h.Add(Pull); h.Add(Screen.Pipes.IndexOf(SelectedPipe!)); foreach (var i in Screen.Items) { h.Add(i.Id); h.Add(i.X); h.Add(i.Y); h.Add(Shape(i)); h.Add(i.At); h.Add(i.Stir); h.Add(i.Bubbles); }
        foreach (var p in Screen.Pipes) { h.Add(p.From); h.Add(p.To); h.Add(p.Kind); } var k = h.ToHashCode(); return k == 0 ? 1 : k;
    }
    /// <summary>The moving part of one symbol.</summary>
    public void Live(ILightPainter p, Palette C, PlantItem it, Motion m)
    {
        var t = Shape(it); var S = Skin.Of(C); var T = S.Colours; if (t == "end") return; p.Push(it.X, it.Y); if (!IsCard(it)) Looks.Live(t, p, S, AboutOf(it, m));
        if (t == "gauge")
        {
            var (w, _) = Size(it); var (lo, hi) = Band(it); double min = it.Min ?? 0, max = it.Max is null or 0 ? 1 : it.Max.Value, span = max - min == 0 ? 1 : max - min; double At(double z) => 12 + Math.Clamp((z - min) / span, 0, 1) * (w - 24); var v = ValueOf(it); var q = m.PoseOf(it); var ok = v >= lo && v <= hi; var wide = Math.Max(2, At(hi) - At(lo));
            p.Rect(12, 60, w - 24, 9, 4.5, (Paint)Looks.Along(0, 60, 0, 69, (0, Looks.Mix(T.Pipe, Looks.Black, 0.22)), (1, Looks.Mix(T.Pipe, Looks.White, 0.12)))); p.Fill(Outline.Box(At(lo), 60, wide, 9, Math.Min(4.5, wide / 2)), Looks.Along(0, 60, 0, 69, (0, Looks.Mix(T.Good, Looks.White, 0.25)), (1, Looks.Mix(T.Good, Looks.Black, 0.12))));
            if (q.Level is { } level && v != null) { var x = At(level); p.Poly([(x, 61), (x - 7.5, 77), (x + 7.5, 77)], ok ? T.Ink : T.Bad, T.Face, 1.4); }
            // The dot beats once when a new reading comes in. When it stops, the sensor has nothing new to say.
            double u = q.Beat, dx = w - 17; if (u < 1) p.Dot(dx, 41, 3.5 + 7 * u, (Paint)Looks.Veil(Looks.Mix(T.Good, T.Run, 0.6), 0.55 * (1 - u))); p.Dot(dx, 41, 3.5, (Paint)Looks.Mix(v != null ? T.Good : T.Bad, C.Night ? Looks.White : Looks.Black, 0.18));
        }
        p.Pop();
    }
    /// <summary>The words and numbers of one symbol, and the buttons on a card.</summary>
    public void Words(ILightPainter p, Palette C, PlantItem it)
    {
        double x = it.X, y = it.Y; var (w, h) = Size(it); var t = Shape(it); var st = StateOf(it); var v = LevelOf(it); var a = AlarmOf(it); var card = IsCard(it);
        if (card) { if (a != null) ((IPainter)p).Rect(x, y, w, h, 6, null, C.Bad, 2); p.Text(x + 12, y + 20, Scene.Fit(it.Label, w - 50, 13), 13, true, C.Ink); }
        switch (t)
        {
            case "tank": if (!Blank(it)) p.Text(x + (it.Stir ? 128 : 90), y + (it.Stir ? 143 : 130), v == null ? "No data" : Scene.Fmt(v, 0) + " %", it.Stir ? 17 : 26, true, v == null ? C.Bad : "#ffffff", 0); break;
            case "end": p.Text(x + (w - 14) / 2, y + h / 2 + 5, Scene.Fit(it.Label, w - 26, 13), 13, true, C.Ink, 0); break;
            case "gauge":
            {
                var (lo, hi) = Band(it); var (unit, digits) = it.Value is { } e ? Engine.UnitOf(e) : ("", 1); var ok = v >= lo && v <= hi; var text = Scene.Fmt(v, digits); p.Text(x + 12, y + 46, text, 20, true, ok ? C.Ink : C.Bad); if (v != null) p.Text(x + 18 + Scene.Wide(text, 20), y + 46, unit, 13, false, C.Mute); break;
            }
            case "start": p.Text(x + 12, y + 44, Engine.Find(it.Node) is not { } go ? "Not set up" : Engine.State(go.Id).Running ? "Running the plant" : Ready(it) ? "Ready to start" : "Not ready yet", 14, false, C.Mute); break;
            case "test":
            {
                if (Engine.Find(it.Node) is not { } n) break; var o = Engine.Out(n.Id); double? got = o.ElementAtOrDefault(0); var (lo, hi) = Band(it); var (unit, digits) = Engine.UnitOf(new End(n.Id, 0)); var ok = got >= lo && got <= hi; var due = o.ElementAtOrDefault(1) == 1;
                p.Text(x + 12, y + 44, got == null ? "No test yet" : Scene.Fmt(got, digits) + " " + unit, 18, true, ok ? C.Ink : C.Bad); p.Text(x + 12, y + 61, due ? "Next in " + Scene.Span(Engine.State(n.Id).Due) : "No test in date", 12, false, due ? C.Mute : C.Plant.Warn); break;
            }
            case "trend": if (Doc.Find(it.Node) is { Kind: "plot" } plot) plotter.Plot(p, C, plot, Engine.State(plot.Id), x + 40, y + 34, w - 54, h - 72); break;
        }
        if (ButtonOf(it) is { } b) { var dim = !Ready(it); p.Rect(b.X, b.Y, b.W, b.H, 4, dim ? C.Ground : C.Button, C.Edge, 1); p.Text(b.X + b.W / 2, b.Y + 17, b.Label, 13, true, dim ? C.Mute : C.Ink, 0); }
        if (card || t == "end") return;
        var below = Screen.Pipes.Exists(q => q.From == it.Id + ".b" || q.To == it.Id + ".b"); var lx = below ? x + w / 2 + 18 : x + w / 2; var la = below ? -1 : 0; // step aside for a pipe that leaves below
        p.Text(lx, y + h + 18, it.Label, 13, true, C.Ink, la); var reads = it.Value != null && t != "tank"; var r = t == "battery" ? Share(it.Rate, it.Full) : null;
        string say; var bad = st.Key is "bad" or "lost" || reads && v == null;
        if (OwnOf(it) is { } own) { var two = own.Kind.Reads.Select((r, j) => (r, v: Engine.Out(own.Node.Id).ElementAtOrDefault(j))).Where(q => q.r.Type == PortType.Number).Take(2).ToList(); say = two.Count == 0 ? st.Text : string.Join(", ", two.Select(q => q.r.Label + " " + (q.v == null ? "no data" : Scene.Fmt(q.v, q.r.Digits) + " " + q.r.Unit))); bad |= two.Exists(q => q.v == null); }
        else if (reads) { var (unit, digits) = Engine.UnitOf(it.Value!.Value); say = v == null ? "No data" : Scene.Fmt(v, digits) + " " + unit + (r is not { } s || Math.Abs(s) < 0.01 ? "" : s > 0 ? ", charging" : ", supplying"); }
        else say = st.Text;
        p.Text(lx, y + h + 34, say, 12, false, bad ? C.Bad : st.Held ? C.Plant.Warn : C.Mute, la);
    }
    /// <summary>The alarm mark of one symbol, and the ring that spreads from it when the alarm comes up.</summary>
    public void Marks(ILightPainter p, Palette C, PlantItem it, Motion m, double now)
    {
        if (AlarmOf(it) is not { } a) return; var (w, h) = Size(it); var card = IsCard(it); double x = card ? it.X + w - 16 : it.X + w - 6, y = card ? it.Y + 15 : it.Y + 6, u = m.PoseOf(it).Ring; Hue fill = a.Level == 1 ? C.Bad : a.Level == 2 ? C.Plant.Warn : C.Plant.Note;
        if (!card && u < 1) p.Stroke(Outline.Oval(it.X + w / 2, it.Y + h / 2, w * (0.42 + 0.42 * u), h * (0.42 + 0.42 * u)), fill.Veil(0.85 * (1 - u)), 5 * (1 - u) + 1);
        // Colour, shape and a number together, so that it reads without colour too. Until someone accepts it, a ring swells and fades around it once a second, which is slow enough for everyone's eyes.
        if (!a.Seen) { var z = m.Less ? 0.45 : 0.5 - 0.5 * Math.Cos(now / 1000 * Math.PI * 2); p.Dot(x, y, 19 + 5 * z, (Paint)fill.Veil(0.12 + 0.2 * z)); p.Dot(x, y, 17, (Paint)C.Face, fill, 1.6 + 1.6 * z); }
        if (a.Level == 1) p.Rect(x - 11, y - 11, 22, 22, 3, (Paint)fill, C.Face, 1.6); else if (a.Level == 2) p.Poly([(x, y - 13), (x + 13, y + 10), (x - 13, y + 10)], fill, C.Face, 1.6); else p.Dot(x, y, 11, (Paint)fill, C.Face);
        p.Text(x, y + (a.Level == 2 ? 7 : 5), a.Level.ToString(), 13, true, a.Level == 2 ? "#1d2422" : "#ffffff", 0);
    }

    // A pipe's way as an outline with round corners, or beside it: aside is how far to its right.
    static Outline Bend(List<(double X, double Y)> r, double aside)
    {
        var o = new Outline(); var n = r.Count; var dirs = new List<(double X, double Y, double L)>(); for (var k = 1; k < n; k++) { double dx = r[k].X - r[k - 1].X, dy = r[k].Y - r[k - 1].Y, l = Math.Abs(dx) + Math.Abs(dy); if (l == 0) l = 1; dirs.Add((dx / l, dy / l, l)); }
        if (dirs.Count == 0) return o.M(r[0].X, r[0].Y); (double X, double Y) Off(double x, double y, (double X, double Y, double L) d) => (x - d.Y * aside, y + d.X * aside); var (sx, sy) = Off(r[0].X, r[0].Y, dirs[0]); o.M(sx, sy);
        for (var k = 1; k < n - 1; k++)
        {
            var a = dirs[k - 1]; var b = dirs[k]; var c = Math.Min(13, Math.Min(a.L / 2, b.L / 2)); var (x, y) = r[k]; var p1 = Off(x - a.X * c, y - a.Y * c, a); var p2 = Off(x + b.X * c, y + b.Y * c, b); var q = 0.5523 * (c - (a.X * b.Y - a.Y * b.X) * aside);
            o.L(p1.X, p1.Y).C(p1.X + a.X * q, p1.Y + a.Y * q, p2.X - b.X * q, p2.Y - b.Y * q, p2.X, p2.Y);
        }
        var (ex, ey) = Off(r[n - 1].X, r[n - 1].Y, dirs[n - 2]); return o.L(ex, ey);
    }
    static void PipeStill(ILightPainter p, Skin S, PlantPipe q, Bent b)
    {
        if (q.Kind == "power") { p.Stroke(b.Mid, Looks.Black.Veil(S.Shadow * 0.6), 9); p.Stroke(b.Mid, S.Dark.Edge, 7); p.Stroke(b.Mid, S.Dark.Mid, 5); return; }
        p.Push(1, 3); p.Stroke(b.Mid, Looks.Black.Veil(S.Shadow * 0.55), 17, null, 0, false); p.Pop(); p.Stroke(b.Mid, S.Edge, 17, null, 0, false); p.Stroke(b.Mid, S.Lo, 14.6, null, 0, false); p.Stroke(b.Mid, S.Mid, 12.6, null, 0, false); p.Stroke(b.Up, S.Hi, 4.6, null, 0, false); p.Stroke(b.Mid, S.Well, 9, null, 0, false); p.Stroke(b.Mid, S.Colours.Pipe, 7.4, null, 0, false);
    }
    // What runs through a pipe. Its front moves along when the flow starts, and it fades when the flow stops.
    static void PipeFlow(ILightPainter p, Skin S, PlantPipe pipe, Bent b, Flowing f, double hush)
    {
        var T = S.Colours; Hue white = Looks.White, black = Looks.Black; var power = pipe.Kind == "power"; if (f.Key == "lost") { p.Stroke(b.Mid, power ? T.Pipe : T.Face, power ? 2 : 3, [2, 9], 0, false); return; }
        if (f.Fill <= 0 || f.Tone <= 0) return; double L = b.Long, len = L * f.Fill, from = f.Dir < 0 ? L - len : 0, quiet = f.Tone * (1 - 0.5 * hush), k = f.Phase; double[]? part = f.Fill < 1 ? [len, L + 20] : null; var go = f.Pace != 0 && part == null; p.Fade(f.Tone);
        if (power)
        {
            p.Stroke(b.Mid, T.Power.Veil(0.28), 8, part, from, false); p.Stroke(b.Mid, T.Power, 3, part, from, false); if (go) { var s = k * 2.2; p.Stroke(b.Mid, S.Lamp.Veil(0.55 * quiet), 5, [20, 34], s, true); p.Stroke(b.Mid, white.Veil(0.95 * quiet), 2.4, [9, 45], s + (f.Pace > 0 ? -1 : 12), true); }
        }
        else
        {
            var c = T.Of(pipe.Kind); p.Stroke(b.Mid, c.Mix(black, 0.2), 7.4, part, from, false); p.Stroke(b.Mid, c, 5.6, part, from, false); p.Stroke(b.Up, white.Veil(0.3), 1.6, part, from, false);
            if (go && pipe.Kind == "air") { p.Stroke(b.Mid, white.Veil(0.95 * quiet), 4.6, [0.1, 19], k * 2.4, true); p.Stroke(b.Down, white.Veil(0.7 * quiet), 2.6, [0.1, 13], k * 2.9, true); }
            else if (go && pipe.Kind is "lime" or "slurry") { if (go) { Hue g = c.Mix(white, pipe.Kind == "lime" ? 0.75 : 0.55), e = c.Mix(black, 0.45); p.Stroke(b.Up, g.Veil(0.9 * quiet), 2.4, [0.1, 11], k * 2, true); p.Stroke(b.Down, e.Veil(0.75 * quiet), 2.4, [0.1, 14], k * 1.7, true); p.Stroke(b.Mid, g.Veil(0.8 * quiet), 3, [0.1, 23], k * 1.85, true); } }
            else if (go) { p.Stroke(b.Up, white.Veil(0.55 * quiet), 1.6, [16, 12, 7, 17], k * 2.2, true); p.Stroke(b.Down, white.Veil(0.38 * quiet), 1.5, [9, 21, 15, 11], k * 1.9, true); }
        }
        // Arrows show which way it goes, also in a still picture. They stand on the pipe, come up as the water reaches them, and never move.
        if (f.Key == "flow" || f.Tone < 1)
        {
            double gone = 0; for (var i = 1; i < b.Way.Count; i++)
            {
                var (ax, ay) = b.Way[i - 1]; double dx = b.Way[i].X - ax, dy = b.Way[i].Y - ay, l = Math.Abs(dx) + Math.Abs(dy); gone += l; var s = gone - l / 2; if (l <= 44) continue; var u = Math.Clamp((len - (f.Dir < 0 ? L - s : s)) / 14, 0, 1); if (u <= 0) continue;
                var c = T.Of(pipe.Kind); p.Push((ax + b.Way[i].X) / 2, (ay + b.Way[i].Y) / 2, Math.Atan2(dy, dx) + (f.Dir < 0 ? Math.PI : 0), u); p.Poly([(7, 0), (-5, -7.5), (-5, 7.5)], c.Mix(white, 0.78), c.Mix(black, 0.4), 1.2); p.Pop();
            }
        }
        p.Pop();
    }
}
