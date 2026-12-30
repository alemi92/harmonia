namespace Harmonia.Canvas;

/// <summary>What a machine is doing, in words. Key is on, off, bad, lost (no signal) or none (nothing to report).</summary>
public record MachineState(bool On, string Key, string Text, bool Held = false);
public enum PlantHitKind { None, Item, Side, Button, Pipe }
public record PlantHit(PlantHitKind What, PlantItem? Item = null, char Side = ' ', PlantPipe? Pipe = null);

/// <summary>The plant view: equipment, pipes and gauges, tied to the same signals as the diagram. Mirrors web/plant.js, and needs no window.</summary>
public class PlantView(Engine engine)
{
    /// <summary>Width and height of each symbol.</summary>
    public static readonly IReadOnlyDictionary<string, (double W, double H)> Sizes = new Dictionary<string, (double, double)>
    {
        ["solar"] = (150, 92), ["inverter"] = (92, 76), ["battery"] = (108, 88), ["homes"] = (128, 92), ["shops"] = (118, 92), ["river"] = (150, 88), ["pump"] = (68, 68), ["blower"] = (68, 68), ["valve"] = (64, 56), ["vessel"] = (150, 126), ["tank"] = (160, 190), ["hopper"] = (96, 116),
        ["drain"] = (70, 40), ["taps"] = (118, 92), ["end"] = (152, 44), ["beacon"] = (56, 72), ["gauge"] = (190, 84), ["start"] = (178, 92), ["test"] = (206, 104), ["trend"] = (300, 176), ["meter"] = (96, 72), ["box"] = (120, 80)
    };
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
        var (w, h) = Size(it); var low = (Shape(it), s) switch { ("tank", 'r') => 0.82, ("tank", 'l') => 0.3, ("valve", _) => 0.62, _ => 0.5 };
        return s switch { 'l' => (it.X, it.Y + h * low), 'r' => (it.X + w, it.Y + h * low), 't' => (it.X + w / 2, it.Y), _ => (it.X + w / 2, it.Y + h) };
    }
    public double? ValueOf(PlantItem it) => it.Value is { } e && Engine.Out(e.Node) is var o && e.Port < o.Count ? o[e.Port] : null;

    public MachineState StateOf(PlantItem it)
    {
        var w = Engine.WatchOf(it); var t = Shape(it);
        if (OwnOf(it) is { } own)
        {
            var j = Array.FindIndex(own.Kind.Reads, r => r.Type == PortType.OnOff); if (j < 0) return new(false, "none", "");
            var v = Engine.Out(own.Node.Id).ElementAtOrDefault(j); return new(v == 1, v == null ? "lost" : v != 0 ? "on" : "off", v == null ? "No signal" : own.Kind.Reads[j].Label + ": " + (v != 0 ? "on" : "off"));
        }
        if (it.Run is not > 0 && it.Command == null) return new(true, "none", "");
        if (it.Run is > 0 && w.Ran == null || Engine.Following && it.Run is not > 0 && w.Asked == null) return new(false, "lost", "No signal"); var on = it.Run is > 0 ? w.Ran == 1 : w.Asked == true;
        if (w.Bad != "") return new(on, "bad", char.ToUpperInvariant(w.Bad[0]) + w.Bad[1..]); var held = it.Command != null && Engine.Find(it.Command) != null && Engine.State(it.Command).Held;
        return new(on, on ? "on" : "off", held ? "Held off by hand" : t switch { "valve" => on ? "Open" : "Closed", "homes" or "shops" => on ? "Power on" : "Power off", "beacon" => on ? "Ringing" : "Quiet", _ => on ? "Running" : "Stopped" }, held);
    }
    // Whether anything is known now about what stands at one end of a pipe.
    bool Known(string end) => PlantPipe.Side(end) is not { } s || Screen.Find(s.Item) is not { } it || (it.Value == null || ValueOf(it) != null) && StateOf(it).Key != "lost";
    public bool Flows(PlantPipe p) => p.Flow.Count == 0 ? Known(p.From) && Known(p.To) : p.Flow.All(f => { var no = f.StartsWith('!'); if (Screen.Find(no ? f[1..] : f) is not { } it) return false; var on = it.Value != null && it.Run is not > 0 ? ValueOf(it) > 0.05 : StateOf(it).On; return on != no; });
    public List<(double X, double Y)>? Route(PlantPipe p)
    {
        if (PlantPipe.Side(p.From) is not { } a || PlantPipe.Side(p.To) is not { } b || Screen.Find(a.Item) is not { } i || Screen.Find(b.Item) is not { } j) return null;
        var (x1, y1) = Side(i, a.Side); var (x2, y2) = Side(j, b.Side); bool h1 = a.Side is 'l' or 'r', h2 = b.Side is 'l' or 'r'; double mx = Math.Floor((x1 + x2) / 2 + 0.5), my = Math.Floor((y1 + y2) / 2 + 0.5);
        if (h1 && h2 && Math.Abs(y1 - y2) <= 5) return [(x1, y1), (x2, y1)];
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

    /// <summary>Draws the plant. Now is a running count of milliseconds that moves fans, bubbles and unaccepted alarms.</summary>
    public void Draw(IPainter p, Palette C, double now = 0)
    {
        var M = C.Plant;
        foreach (var q in Screen.Pipes)
        {
            if (Route(q) is not { } r) continue; var f = Flows(q); var power = q.Kind == "power"; double w = power ? 4 : 9; var full = q.Kind switch { "power" => M.Power, "air" => M.Air, "lime" => M.Lime, "slurry" => M.Slurry, _ => C.Water };
            if (SelectedPipe == q) p.Line(r, C.Pick, w + 8); if (!power) p.Line(r, M.SteelDark, w + 3); p.Line(r, f ? full : M.Pipe, w); if (f) p.Line(r, power ? C.Ground : M.Shine, power ? 1.6 : 3, LineStyle.Moving);
        }
        foreach (var it in Screen.Items) if (Screen.Find(it.At) is { } o) { var (w, h) = Size(it); var (ow, oh) = Size(o); var up = it.Y + h < o.Y; p.Line([(it.X + w / 2, up ? it.Y + h : it.Y), (Math.Min(Math.Max(it.X + w / 2, o.X + 8), o.X + ow - 8), up ? o.Y : o.Y + oh)], C.Mute, 1.2, LineStyle.Dotted); }
        if (Pull is { } u && PlantPipe.Side(u.From) is { } from && Screen.Find(from.Item) is { } i) p.Line([Side(i, from.Side), (u.X, u.Y)], C.Pick, 4, LineStyle.Dotted);
        foreach (var it in Screen.Items) Symbol(p, C, it, now);
    }

    void Symbol(IPainter p, Palette C, PlantItem it, double now)
    {
        var M = C.Plant; double x = it.X, y = it.Y; var (w, h) = Size(it); var t = Shape(it); var st = StateOf(it); var on = st.On; var v = ValueOf(it); var a = AlarmOf(it); var card = IsCard(it); var wrong = st.Key is "bad" or "lost";
        string body = st.Key == "lost" ? C.Face : st.Key == "none" ? M.Steel : on ? M.Run : M.Stop, edge = wrong ? C.Bad : M.SteelDark; var spin = on && IsMachine(t) ? now / 160 : 0.5; var part = Math.Clamp((v ?? 0) / 100, 0, 1);
        if (Selected == it.Id) p.Rect(x - 7, y - 7, w + 14, h + (card ? 14 : 48), 8, null, C.Pick, 3);
        if (card) { p.Rect(x, y, w, h, 6, C.Face, a != null ? C.Bad : C.Edge, a != null ? 2 : 1); p.Text(x + 12, y + 20, Scene.Fit(it.Label, w - 50, 13), 13, true, C.Ink); }
        void Roof(params (double X, double Y)[] q) => p.Poly(q, M.Roof); void Dark(double rx, double ry, double rw, double rh, double r = 0) => p.Rect(rx, ry, rw, rh, r, M.SteelDark);
        switch (t)
        {
            case "solar":
                var sun = Math.Clamp((v ?? 0) / 28, 0, 1); p.Dot(x + w - 18, y + 14, 9 + 5 * sun, sun > 0.02 ? M.Power : M.Pipe, null); p.Line([(x + 44, y + 74), (x + 44, y + h)], M.SteelDark, 5); p.Line([(x + 106, y + 74), (x + 106, y + h)], M.SteelDark, 5);
                for (var r = 0; r < 2; r++) for (var c = 0; c < 4; c++) p.Poly(new[] { (0, 0), (1, 0), (1, 1), (0, 1) }.Select(q => (x + 26 - (r + q.Item2) * 11 + (c + q.Item1) * 29, y + 18 + (r + q.Item2) * 29.0)).ToArray(), M.Solar, M.Shine, 1.4); break;
            case "inverter": p.Rect(x, y, w, h, 5, M.Steel, M.SteelDark, 2); p.Rect(x + 14, y + 12, w - 28, 34, 2, C.Ground); if (v != null || it.Value == null) p.Line(Enumerable.Range(0, 25).Select(k => (x + 20 + k / 24.0 * (w - 40), y + 29 - 11 * Math.Sin(k / 24.0 * Math.PI * 2 + now / 300 % 6.283))).ToArray(), M.Power, 2.4); p.Dot(x + 20, y + 60, 4, v != null || it.Value == null ? M.Run : M.Stop, null); break;
            case "battery": Dark(x + 18, y, 18, 10, 2); Dark(x + w - 36, y, 18, 10, 2); p.Rect(x, y + 8, w, h - 8, 5, C.Ground, M.SteelDark, 3); for (var k = 0; k < 5; k++) p.Rect(x + 9 + k * (w - 14) / 5, y + 18, (w - 14) / 5 - 5, h - 28, 2, part * 5 > k + 0.25 ? part < 0.35 ? M.Warn : M.Run : M.Pipe); break;
            case "homes": for (var k = 0; k < 3; k++) { var q = x + 2 + k * 42; Roof((q, y + 46), (q + 20, y + 24 - (k == 1 ? 8 : 0)), (q + 40, y + 46)); p.Rect(q + 4, y + 45, 32, h - 46, 0, M.Wall, M.SteelDark); p.Rect(q + 9, y + 54, 9, 11, 0, on ? M.Power : M.Pipe, M.SteelDark, 0.8); Dark(q + 23, y + 62, 9, h - 63); } break;
            case "shops": p.Rect(x + 6, y + 30, w - 12, h - 31, 0, M.Wall, M.SteelDark); for (var k = 0; k < 6; k++) p.Poly([(x + k * w / 6 + 3, y + 14), (x + (k + 1) * w / 6 - 2, y + 14), (x + (k + 1) * w / 6, y + 36), (x + k * w / 6, y + 36)], k % 2 == 1 ? M.Wall : M.Roof, M.SteelDark, 0.8); p.Rect(x + 16, y + 46, 46, 26, 0, on ? M.Power : M.Pipe, M.SteelDark); Dark(x + 76, y + 46, 22, h - 47); break;
            case "river": p.Rect(x, y, w, h, 8, C.Water); for (var k = 0; k < 3; k++) p.Line(Enumerable.Range(0, 16).Select(q => (x + 10 + q * (w - 20) / 15, y + 22 + k * 22 + 4 * Math.Sin(q * 0.9 + k * 2 + now / 500))).ToArray(), M.Shine, 2.4); break;
            case "pump": case "blower":
                double cx = x + w / 2, cy = y + 30; p.Poly([(cx - 26, y + h), (cx - 14, y + 46), (cx + 14, y + 46), (cx + 26, y + h)], M.SteelDark); p.Line([(x, y + 34), (x + w, y + 34)], M.SteelDark, 11); p.Dot(cx, cy, 28, body, edge, 2.4); var blade = on ? M.Shine : C.Face;
                if (t == "pump") p.Poly([(cx - 11, cy - 16), (cx + 18, cy), (cx - 11, cy + 16)], blade); else for (var k = 0; k < 3; k++) { var q = spin + k * 2.094; p.Poly([(cx, cy), (cx + 21 * Math.Cos(q), cy + 21 * Math.Sin(q)), (cx + 19 * Math.Cos(q + 0.75), cy + 19 * Math.Sin(q + 0.75))], blade); } break;
            case "valve": double vy = y + h * 0.62, m = x + w / 2; p.Line([(m, vy), (m, y + 12)], M.SteelDark, 4); p.Rect(m - 16, y, 32, 15, 7, body, M.SteelDark, 1.6); p.Poly([(x + 2, vy - 17), (m, vy), (x + 2, vy + 17)], body, edge, 2.2); p.Poly([(x + w - 2, vy - 17), (m, vy), (x + w - 2, vy + 17)], body, edge, 2.2); break;
            case "vessel":
                Dark(x + 14, y + h - 8, 12, 14); Dark(x + w - 26, y + h - 8, 12, 14); p.Rect(x, y, w, h, 20, M.Steel, M.SteelDark, 2.4); p.Rect(x + 16, y + 18, w - 32, h - 36, 6, C.Ground, M.SteelDark, 1.2);
                foreach (var (c, q, d) in new[] { (C.Water, 0, 0.34), (M.Lime, 0.34, 0.3), (M.Slurry, 0.64, 0.36) }) p.Rect(x + 18, y + 20 + q * (h - 40), w - 36, d * (h - 40), 0, c); p.Rect(x + 5, y + 22, 5, h - 44, 2, M.Shine); break;
            case "tank":
                double th = h - 34, top = y + 24, ly = top + th - 4 - (th - 8) * part; p.Poly([(x, top + 4), (x + w * 0.2, y + 6), (x + w * 0.8, y + 6), (x + w, top + 4)], M.Steel, M.SteelDark, 2.4); p.Rect(x, top, w, th + 8, 5, M.Steel, M.SteelDark, 2.4); p.Rect(x + 16, top + 6, w - 32, th - 4, 3, C.Ground, M.SteelDark, 1.2);
                if (part > 0) p.Rect(x + 18, ly, w - 36, top + th - ly, 2, it.Slurry ? M.Slurry : C.Water); p.Rect(x + 5, top + 8, 5, th - 8, 2, M.Shine);
                if (Screen.Find(it.Bubbles) is { } blows && StateOf(blows).On) for (var k = 0; k < 9; k++) { var q = (now / 1800 + k * 0.37) % 1; p.Dot(x + 28 + k * 47 % (w - 56), top + th - 10 - q * (top + th - 20 - ly), 3 + k % 3, M.Shine, null); }
                if (it.Stir) { var q = Math.Cos(now / 260) * 30; p.Rect(x + w / 2 - 13, y - 10, 26, 16, 3, M.Run, M.SteelDark, 1.4); p.Line([(x + w / 2, y + 6), (x + w / 2, top + th - 24)], M.SteelDark, 4); p.Line([(x + w / 2 - q, top + th - 24), (x + w / 2 + q, top + th - 24)], M.SteelDark, 7); }
                p.Text(it.Stir ? x + w * 0.73 : x + w / 2, top + th / 2 + 8, v == null ? "No data" : Scene.Fmt(v, 0) + " %", it.Stir ? 16 : 24, true, v == null ? C.Bad : part > 0.45 ? "#ffffff" : C.Ink, 0); break;
            case "hopper": p.Poly([(x, y), (x + w, y), (x + w, y + h * 0.5), (x + w * 0.62, y + h), (x + w * 0.38, y + h), (x, y + h * 0.5)], M.Steel, M.SteelDark, 2.4); p.Poly([(x + 9, y + 18), (x + w - 9, y + 18), (x + w - 9, y + h * 0.48), (x + w * 0.58, y + h - 8), (x + w * 0.42, y + h - 8), (x + 9, y + h * 0.48)], M.Lime); break;
            case "drain": p.Poly([(x, y + 10), (x + 40, y + 10), (x + 40, y + 30), (x, y + 30)], M.Steel, M.SteelDark, 2); for (var k = 0; k < 3; k++) p.Line([(x + 46 + k * 8, y + 34 - k * 2), (x + 52 + k * 8, y + 40)], C.Water, 2.4); break;
            case "taps":
                p.Line([(x, y + 46), (x + 40, y + 46), (x + 40, y + 60)], M.SteelDark, 9); Dark(x + 30, y + 28, 20, 8, 3); p.Line([(x + 40, y + 32), (x + 40, y + 42)], M.SteelDark, 5); p.Poly([(x + 28, y + 70), (x + 54, y + 70), (x + 50, y + h), (x + 32, y + h)], C.Water, M.SteelDark, 1.6);
                Roof((x + 64, y + 48), (x + 90, y + 26), (x + 116, y + 48)); p.Rect(x + 69, y + 47, 42, h - 48, 0, M.Wall, M.SteelDark); Dark(x + 84, y + 62, 13, h - 63); break;
            case "end": p.Poly([(x, y), (x + w - 22, y), (x + w, y + h / 2), (x + w - 22, y + h), (x, y + h)], C.Face, M.SteelDark, 1.6); p.Text(x + (w - 14) / 2, y + h / 2 + 5, Scene.Fit(it.Label, w - 26, 13), 13, true, C.Ink, 0); break;
            case "beacon": Dark(x + 8, y + h - 16, w - 16, 16, 2); p.Poly([(x + 13, y + h - 16), (x + 13, y + 26), (x + 20, y + 12), (x + w - 20, y + 12), (x + w - 13, y + 26), (x + w - 13, y + h - 16)], on ? Math.Floor(now / 450) % 2 == 1 ? M.Warn : C.Bad : M.Stop, M.SteelDark, 2); break;
            case "meter": p.Rect(x, y, w, h, 8, M.Steel, M.SteelDark, 2.4); p.Rect(x + 12, y + 14, w - 24, 26, 2, C.Ground, M.SteelDark, 1.2); p.Dot(x + w / 2, y + 55, 7, on ? M.Run : M.Stop, M.SteelDark); break;
            case "box": p.Rect(x, y, w, h, 6, M.Steel, M.SteelDark, 2.4); p.Rect(x + 12, y + 12, w - 24, h - 24, 3, body, M.SteelDark, 1.2); break;
            case "gauge":
            {
                var (lo, hi) = Band(it); var (unit, digits) = it.Value is { } e ? Engine.UnitOf(e) : ("", 1); double min = it.Min ?? 0, max = it.Max is null or 0 ? 1 : it.Max.Value, span = max - min == 0 ? 1 : max - min; double At(double q) => x + 12 + Math.Clamp((q - min) / span, 0, 1) * (w - 24); var ok = v >= lo && v <= hi;
                var text = Scene.Fmt(v, digits); p.Text(x + 12, y + 46, text, 20, true, ok ? C.Ink : C.Bad); if (v != null) p.Text(x + 18 + Scene.Wide(text, 20), y + 46, unit, 13, false, C.Mute);
                p.Rect(x + 12, y + 60, w - 24, 9, 2, M.Pipe); p.Rect(At(lo), y + 60, Math.Max(2, At(hi) - At(lo)), 9, 0, M.Good); if (v is { } z) p.Poly([(At(z), y + 62), (At(z) - 7, y + 76), (At(z) + 7, y + 76)], ok ? C.Ink : C.Bad, C.Face, 1); break;
            }
            case "start": p.Text(x + 12, y + 44, Engine.Find(it.Node) is not { } go ? "Not set up" : Engine.State(go.Id).Running ? "Running the plant" : Ready(it) ? "Ready to start" : "Not ready yet", 14, false, C.Mute); break;
            case "test":
            {
                if (Engine.Find(it.Node) is not { } n) break; var o = Engine.Out(n.Id); double? got = o.ElementAtOrDefault(0); var (lo, hi) = Band(it); var (unit, digits) = Engine.UnitOf(new End(n.Id, 0)); var ok = got >= lo && got <= hi; var due = o.ElementAtOrDefault(1) == 1;
                p.Text(x + 12, y + 44, got == null ? "No test yet" : Scene.Fmt(got, digits) + " " + unit, 18, true, ok ? C.Ink : C.Bad); p.Text(x + 12, y + 61, due ? "Next in " + Scene.Span(Engine.State(n.Id).Due) : "No test in date", 12, false, due ? C.Mute : C.Line2); break;
            }
            case "trend": if (Doc.Find(it.Node) is { Kind: "plot" } plot) plotter.Plot(p, C, plot, Engine.State(plot.Id), x + 40, y + 34, w - 54, h - 72); break;
        }
        if (ButtonOf(it) is { } b) { var dim = !Ready(it); p.Rect(b.X, b.Y, b.W, b.H, 4, dim ? C.Ground : C.Button, C.Edge); p.Text(b.X + b.W / 2, b.Y + 17, b.Label, 13, true, dim ? C.Mute : C.Ink, 0); }
        if (!card && t != "end")
        {
            var below = Screen.Pipes.Any(q => q.From == it.Id + ".b" || q.To == it.Id + ".b"); var lx = below ? x + w / 2 + 14 : x + w / 2; var la = below ? -1 : 0; // step aside for a pipe that leaves below
            p.Text(lx, y + h + 18, it.Label, 13, true, C.Ink, la); var reads = it.Value != null && t != "tank"; var (unit, digits) = reads ? Engine.UnitOf(it.Value!.Value) : ("", 1);
            var say = OwnOf(it) is { } own ? OwnText(own.Node, own.Kind) is { Length: > 0 } words ? words : st.Text : reads ? v == null ? "No data" : Scene.Fmt(v, digits) + " " + unit : t == "tank" ? "" : st.Text;
            p.Text(lx, y + h + 34, say, 12, false, wrong || reads && v == null ? C.Bad : st.Held ? C.Line2 : C.Mute, la);
        }
        if (a != null) Mark(p, C, card ? x + w - 16 : x + w - 4, card ? y + 15 : y + 2, a, now);
        if (Arranging && !card) foreach (var s in "lrtb") { var (q, r) = Side(it, s); p.Dot(q, r, 5, C.Face, C.Pick); }
    }
    string OwnText(Node n, OwnKind k) => string.Join(", ", k.Reads.Select((r, j) => (r, v: Engine.Out(n.Id).ElementAtOrDefault(j))).Where(q => q.r.Type == PortType.Number).Take(2).Select(q => q.r.Label + " " + (q.v == null ? "no data" : Scene.Fmt(q.v, q.r.Digits) + " " + q.r.Unit)));
    // Colour, shape and a number together, so that it reads without colour too. It blinks until someone accepts it.
    static void Mark(IPainter p, Palette C, double x, double y, AlarmLine a, double now)
    {
        var fill = a.Level == 1 ? C.Bad : a.Level == 2 ? C.Plant.Warn : C.Plant.Note; if (!a.Seen && Math.Floor(now / 500) % 2 == 1) p.Dot(x, y, 17, C.Face, fill, 2.4);
        if (a.Level == 1) p.Rect(x - 11, y - 11, 22, 22, 2, fill, C.Face, 1.6); else if (a.Level == 2) p.Poly([(x, y - 13), (x + 13, y + 10), (x - 13, y + 10)], fill, C.Face, 1.6); else p.Dot(x, y, 11, fill, C.Face);
        p.Text(x, y + (a.Level == 2 ? 7 : 5), a.Level.ToString(), 13, true, a.Level == 2 ? "#1d2422" : "#ffffff", 0);
    }
}
