namespace Harmonia.Canvas;

/// <summary>Small pictures for the ribbon: one for everything that can be dragged onto the plant or into the rules, and plain signs for the other buttons. All are our own drawings.</summary>
public static class Icons
{
    /// <summary>The size of a picture of something to drag, and of a sign.</summary>
    public const double Wide = 52, High = 42, Sign = 24;
    static readonly Pose shown = new() { Level = 64, Glow = 0.55, Open = 1, Pace = 0 }; static readonly MachineState still = new(true, "none", "");
    const double Tau = Math.PI * 2;

    /// <summary>A piece of equipment, as it will look on the plant.</summary>
    public static void Equipment(ILightPainter p, Palette C, string shape)
    {
        switch (shape)
        {
            case "gauge":
                p.Rect(4, 8, 44, 26, 4, C.Face, C.Edge, 1); p.Text(9, 20, "7.2", 10, true, C.Ink); p.Rect(9, 25, 34, 4, 2, Skin.Of(C).Colours.Pipe); p.Rect(19, 25, 14, 4, 0, Skin.Of(C).Colours.Good); p.Poly([(28.0, 25.5), (24.5, 32), (31.5, 32)], C.Ink, C.Face, 0.8); return;
            case "trend": Chart(p, C, 4, 6, 44, 30); return;
            case "end": p.Poly([(5.0, 14), (36, 14), (47, 21), (36, 28), (5, 28)], Hue.Of(C.Face), C.Night ? Hue.Of(C.Edge) : Skin.Of(C).Edge, 1.4); return;
        }
        var (w, h) = PlantView.Sizes.GetValueOrDefault(shape, PlantView.Sizes["box"]); var k = Math.Min((Wide - 4) / w, (High - 2) / h); var about = new About(new PlantItem { Id = "x", Type = shape, Full = 40 }, shown, still, false);
        p.Push((Wide - w * k) / 2, (High - h * k) / 2, 0, k); Looks.Still(shape, p, Skin.Of(C), about); Looks.Live(shape, p, Skin.Of(C), about); p.Pop();
    }

    /// <summary>A part for the rules: a small box with the colour of its group, and a sign for what it does.</summary>
    public static void Part(ILightPainter p, Palette C, string kind, string group)
    {
        Hue ink = C.Ink, on = C.On; p.Rect(3, 2, 46, 38, 4, C.Face, C.Edge, 1); p.Head(3, 2, 46, 8, 4, C.Group(group));
        void Ink(Outline o, double w = 1.8) => p.Stroke(o, ink, w); void Word(string s) => p.Text(26, 31, s, 14, true, C.Ink, 0);
        switch (kind)
        {
            case "reading": Ink(new Outline().Arc(26, 31, 12, 12, Math.PI, Tau)); p.Stroke(Outline.Way((26, 31), (32, 22.5)), on, 2.2); p.Dot(26, 31, 2.2, C.Ink, null); break;
            case "entry": p.Fill(Outline.Of((21.2, 28), (30.8, 28), (33.4, 34), (32.5, 35.5), (19.5, 35.5), (18.6, 34)), (Hue)C.Water); Ink(Outline.Way((22.5, 14), (22.5, 23), (17.6, 33.5), (19, 36), (33, 36), (34.4, 33.5), (29.5, 23), (29.5, 14))); Ink(Outline.Way((20.5, 14), (31.5, 14))); break;
            case "number": Ink(Outline.Way((11, 25), (41, 25)), 2.4); p.Dot(29, 25, 5, C.Face, C.Ink, 1.8); break;
            case "toggle": p.Rect(14, 18, 24, 14, 7, C.On); p.Dot(31, 25, 5, C.Face, null); break;
            case "alarms": Bell(p, 17, 25, 0.82, ink); foreach (var y in new[] { 19, 25, 31 }) Ink(Outline.Way((28, y), (41, y))); break;
            case "range": p.Rect(9, 22, 34, 6, 3, Skin.Of(C).Colours.Pipe); p.Rect(19, 22, 14, 6, 0, Skin.Of(C).Colours.Good); Ink(Outline.Way((19, 17), (19, 33))); Ink(Outline.Way((33, 17), (33, 33))); break;
            case "switch": Ink(Outline.Way((10, 33), (30, 33), (30, 18))); Ink(Outline.Way((22, 33), (22, 18), (42, 18))); break;
            case "dose": p.Stroke(Outline.Way((9, 33), (13, 33), (13, 18), (18, 18), (18, 33), (24, 33), (24, 18), (29, 18), (29, 33), (35, 33), (35, 18), (40, 18), (40, 33), (43, 33)), on, 2); break;
            case "hold": p.Dot(26, 25, 10, C.Face, C.Ink, 1.8); Ink(Outline.Way((26, 19), (26, 25), (30.5, 27.5))); break;
            case "all": Word("all"); break;
            case "any": Word("any"); break;
            case "not": Word("not"); break;
            case "maths": Ink(Outline.Way((11, 25), (21, 25)), 2.2); Ink(Outline.Way((16, 20), (16, 30)), 2.2); Ink(Outline.Way((31, 25), (41, 25)), 2.2); p.Dot(36, 20, 1.5, C.Ink, null); p.Dot(36, 30, 1.5, C.Ink, null); break;
            case "start": p.Dot(26, 25, 10.5, Skin.Of(C).Colours.Run.Rgb, null); p.Poly([(22.8, 19.5), (32, 25), (22.8, 30.5)], "#ffffff"); break;
            case "plot": Chart(p, C, 8, 13, 36, 23); break;
            case "tank": p.Rect(17, 15, 18, 21, 3, C.Ground, C.Ink, 1.6); p.Rect(18, 24, 16, 11, 2, C.Water); break;
            case "lamp": p.Dot(26, 25, 6, C.On, C.Ink, 1.4); for (var k = 0; k < 8; k++) { double a = k * Tau / 8 + Tau / 16, x = Math.Cos(a), y = Math.Sin(a); p.Stroke(Outline.Way((26 + 8.5 * x, 25 + 8.5 * y), (26 + 11.5 * x, 25 + 11.5 * y)), on, 1.8); } break;
            case "screen": p.Rect(11, 14, 30, 18, 2, C.Ground, C.Ink, 1.6); p.Rect(15, 18, 9, 4, 1, C.Water); p.Rect(15, 24, 9, 4, 1, C.On); p.Stroke(Outline.Way((28, 27), (31, 21), (34, 25), (37, 19)), ink, 1.4); Ink(Outline.Way((20, 36), (32, 36))); break;
            case "command": p.Stroke(new Outline().Arc(26, 26, 8.5, 8.5, -Math.PI / 2 + 0.7, Math.PI * 1.5 - 0.7), ink, 2.2); p.Stroke(Outline.Way((26, 15), (26, 25)), on, 2.6); break;
            case "alarm": Bell(p, 26, 25, 1, C.Bad); break;
            default: p.Rect(10, 15, 10, 8, 2, C.Ground, C.Ink, 1.4); p.Rect(10, 27, 10, 8, 2, C.Ground, C.Ink, 1.4); p.Rect(32, 21, 10, 8, 2, C.Group(group), C.Ink, 1.4); Ink(Outline.Way((20, 19), (26, 19), (26, 25), (32, 25)), 1.3); Ink(Outline.Way((20, 31), (26, 31), (26, 25)), 1.3); break;
        }
    }
    /// <summary>For making equipment that isn't there yet.</summary>
    public static void New(ILightPainter p, Palette C) { p.Stroke(Outline.Box(6, 4, 40, 34, 5), (Hue)C.Mute, 1.6, [4, 3]); p.Stroke(Outline.Way((26, 12), (26, 30)), (Hue)C.Pick, 3); p.Stroke(Outline.Way((17, 21), (35, 21)), (Hue)C.Pick, 3); }

    static void Chart(ILightPainter p, Palette C, double x, double y, double w, double h)
    {
        p.Rect(x, y, w, h, 3, C.Ground, C.Edge, 1); for (var k = 1; k < 3; k++) p.Line([(x + 2, y + h * k / 3), (x + w - 2, y + h * k / 3)], C.Grid, 1);
        p.Stroke(Outline.Way((x + 4, y + h * 0.72), (x + w * 0.27, y + h * 0.45), (x + w * 0.45, y + h * 0.6), (x + w * 0.68, y + h * 0.2), (x + w - 4, y + h * 0.36)), (Hue)C.Line1, 2);
    }
    static void Bell(ILightPainter p, double x, double y, double k, Hue c)
    {
        p.Push(x, y, 0, k); p.Fill(new Outline().M(-9, 6).C(-6.5, 3, -7, 0, -6.5, -3).C(-6, -7.5, -3, -9.5, 0, -9.5).C(3, -9.5, 6, -7.5, 6.5, -3).C(7, 0, 6.5, 3, 9, 6).Z(), c); p.Fill(new Outline().Arc(0, 8, 3, 2.6, 0, Math.PI).Z(), c); p.Pop();
    }

    /// <summary>A plain sign for a button, 24 wide and high.</summary>
    public static void Draw(ILightPainter p, string sign, Hue ink, Hue strong)
    {
        void Ink(Outline o, double w = 1.7) => p.Stroke(o, ink, w); void Page() { Ink(Outline.Of((5, 3), (14, 3), (19, 8), (19, 21), (5, 21))); Ink(Outline.Way((14, 3), (14, 8), (19, 8))); }
        void Disk() { Ink(Outline.Of((4, 4), (17, 4), (20, 7), (20, 20), (4, 20))); Ink(Outline.Way((8, 4), (8, 9), (15, 9), (15, 4))); Ink(Outline.Way((7.5, 20), (7.5, 14), (16.5, 14), (16.5, 20))); }
        void Tip(double x, double y, double dx, double dy, Hue c, double w = 1.7) => p.Stroke(Outline.Way((x - dx * 3.5 + dy * 3.5, y - dy * 3.5 + dx * 3.5), (x, y), (x - dx * 3.5 - dy * 3.5, y - dy * 3.5 - dx * 3.5)), c, w);
        switch (sign)
        {
            case "new": Page(); p.Stroke(Outline.Way((12, 11), (12, 18)), strong, 2); p.Stroke(Outline.Way((8.5, 14.5), (15.5, 14.5)), strong, 2); break;
            case "open": Ink(Outline.Way((3, 19), (3, 5), (9, 5), (11, 7.5), (19, 7.5), (19, 10.5))); Ink(Outline.Of((3, 19), (6.5, 10.5), (22, 10.5), (18.5, 19))); break;
            case "save": Disk(); break;
            case "save as": Disk(); p.Stroke(Outline.Way((13, 22), (21.5, 13.5)), strong, 2.6); break;
            case "undo": Ink(new Outline().M(4.5, 9).L(14, 9).C(18, 9, 20.5, 11.5, 20.5, 14.5).C(20.5, 17.5, 18, 20, 14, 20).L(9, 20), 2); Tip(4, 9, -1, 0, ink, 2); break;
            case "run": p.Fill(Outline.Of((7, 4), (20, 12), (7, 20)), strong); break;
            case "pause": p.Fill(Outline.Box(6, 4, 4.5, 16, 1), ink); p.Fill(Outline.Box(13.5, 4, 4.5, 16, 1), ink); break;
            case "fit": foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) Ink(Outline.Way((12 + x * 9, 12 + y * 4), (12 + x * 9, 12 + y * 9), (12 + x * 4, 12 + y * 9))); p.Stroke(Outline.Box(8.5, 9, 7, 6, 1), strong, 1.7); break;
            case "arrange": Ink(Outline.Way((12, 3), (12, 21))); Ink(Outline.Way((3, 12), (21, 12))); Tip(12, 2.5, 0, -1, strong); Tip(12, 21.5, 0, 1, strong); Tip(2.5, 12, -1, 0, strong); Tip(21.5, 12, 1, 0, strong); break;
            case "server": foreach (var y in new[] { 3.5, 9.75, 16.0 }) { Ink(Outline.Box(4, y, 16, 4.8, 1.2)); p.Dot(7.6, y + 2.4, 1.1, strong.Rgb, null); } break;
            case "connect": Ink(Outline.Way((3, 12), (7, 12))); Ink(new Outline().M(7, 7.5).L(10, 7.5).L(10, 16.5).L(7, 16.5).C(5.5, 16.5, 5.5, 7.5, 7, 7.5).Z()); p.Stroke(Outline.Way((10, 10), (14, 10)), strong, 1.9); p.Stroke(Outline.Way((10, 14), (14, 14)), strong, 1.9); Ink(new Outline().M(17, 7.5).L(14, 7.5).L(14, 16.5).L(17, 16.5).C(18.5, 16.5, 18.5, 7.5, 17, 7.5).Z()); Ink(Outline.Way((18, 12), (21, 12))); break;
            case "leave": Ink(Outline.Way((13, 4), (5, 4), (5, 20), (13, 20))); p.Stroke(Outline.Way((10, 12), (20, 12)), strong, 2); Tip(21, 12, 1, 0, strong, 2); break;
            case "about": Ink(Outline.Box(2.5, 2.5, 19, 19, 9.5)); p.Stroke(Outline.Way((12, 11), (12, 17)), strong, 2.4); p.Stroke(Outline.Way((12, 7), (12, 7.2)), strong, 2.8); break;
            case "export": Ink(Outline.Box(3, 4, 18, 16, 2)); Ink(Outline.Way((3, 9.5), (21, 9.5))); Ink(Outline.Way((3, 14.7), (9, 14.7))); Ink(Outline.Way((9, 4), (9, 20))); p.Stroke(Outline.Way((15, 11), (15, 22)), strong, 2.2); Tip(15, 22.5, 0, 1, strong, 2.2); break;
            case "work": p.Stroke(Outline.Way((12, 15), (12, 4)), strong, 2.2); Tip(12, 3.5, 0, -1, strong, 2.2); Ink(Outline.Way((4, 14), (4, 20), (20, 20), (20, 14))); break;
        }
    }
}
