namespace Harmonia.Canvas;

/// <summary>The colours of a look, ready to mix.</summary>
public sealed class Tones(Palette c)
{
    public bool Dark { get; } = c.Night; public bool Calm { get; } = c.Calm;
    public Hue Steel { get; } = c.Plant.Steel; public Hue SteelDark { get; } = c.Plant.SteelDark; public Hue Run { get; } = c.Plant.Run; public Hue Stop { get; } = c.Plant.Stop; public Hue Power { get; } = c.Plant.Power; public Hue Lime { get; } = c.Plant.Lime; public Hue Air { get; } = c.Plant.Air; public Hue Slurry { get; } = c.Plant.Slurry; public Hue Pipe { get; } = c.Plant.Pipe;
    public Hue Solar { get; } = c.Plant.Solar; public Hue Roof { get; } = c.Plant.Roof; public Hue Wall { get; } = c.Plant.Wall; public Hue Good { get; } = c.Plant.Good; public Hue Warn { get; } = c.Plant.Warn; public Hue Note { get; } = c.Plant.Note; public Hue Water { get; } = c.Water; public Hue Bad { get; } = c.Bad; public Hue Face { get; } = c.Face; public Hue Ink { get; } = c.Ink;
    public Hue Edge { get; } = c.Edge; public Hue Mute { get; } = c.Mute; public Hue Pick { get; } = c.Pick; public Hue Ground { get; } = c.Ground; public Hue Button { get; } = c.Button;
    public Hue Of(string kind) => kind switch { "power" => Power, "air" => Air, "lime" => Lime, "slurry" => Slurry, _ => Water };
}
/// <summary>One material in light and shade.</summary>
public readonly record struct Shine(Hue Hi, Hue Mid, Hue Lo, Hue Edge);

/// <summary>Colours worked out from a palette: light from the upper left, on metal, glass, water and paint. Mirrors skin() in web/looks.js.</summary>
public sealed class Skin
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Palette, Skin> kept = [];
    public static Skin Of(Palette c) => kept.GetValue(c, p => new Skin(p));
    static readonly Hue Black = "#0b1216", White = "#ffffff"; static Hue Mix(Hue a, Hue b, double t) => a.Mix(b, t);
    public Tones Colours { get; }
    public Shine Metal { get; } public Shine Dark { get; } public Shine Cell { get; } public Hue Hi => Metal.Hi; public Hue Mid => Metal.Mid; public Hue Lo => Metal.Lo; public Hue Edge => Metal.Edge;
    public double Shadow { get; } public double Gleam { get; } public Hue Well { get; } public Hue Back { get; } public Hue Top { get; } public Hue Deep { get; } public Hue Murk { get; } public Hue Sand { get; } public Hue Gravel { get; } public Hue Lamp { get; } public Hue Glow { get; } public Hue Fluid { get; } public Hue Wood { get; } public Hue Leaf { get; }
    Skin(Palette palette)
    {
        var C = Colours = new Tones(palette); bool d = C.Dark, k = C.Calm; Metal = Paint(C.Steel); Dark = Paint(Mix(C.Steel, Black, d ? 0.28 : 0.46)); Shadow = d ? 0.5 : 0.24; Gleam = d ? 0.3 : 0.55; Well = Mix(C.Steel, Black, d ? 0.62 : 0.66); Back = Mix(C.Steel, Black, d ? 0.42 : 0.2); Top = Mix(C.Water, White, d ? 0.22 : 0.34); Deep = Mix(C.Water, Black, 0.28); Murk = Mix(C.Water, C.Slurry, 0.34);
        Sand = Mix(C.Lime, C.Slurry, 0.22); Gravel = Mix(C.SteelDark, C.Slurry, 0.25); Cell = Paint(C.Solar); Lamp = k ? Mix(C.Run, White, 0.4) : Mix(C.Power, White, 0.45); Glow = k ? C.Run : C.Power; Fluid = d ? Mix(C.Water, Black, 0.2) : C.Water; Wood = Mix(C.Slurry, Black, 0.35); Leaf = k ? Mix(C.Steel, Black, 0.12) : Mix(C.Run, C.Slurry, 0.45);
    }
    public Shine Paint(Hue c) { var d = Colours.Dark; return new(Mix(c, White, d ? 0.34 : 0.62), c, Mix(c, Black, d ? 0.42 : 0.3), Mix(c, Black, d ? 0.62 : 0.55)); }
}

/// <summary>What a drawing needs to know about its own equipment.</summary>
public readonly record struct About(PlantItem It, Pose Q, MachineState St, bool Asked, bool Blank = false, double Share = 0, Flowing? Falls = null, (double Glow, double Rise)? Blows = null, string Digits = "");

/// <summary>How equipment looks. Mirrors web/looks.js, call for call: tests/expected/drawing.txt holds both to the same picture.
/// Each symbol comes in two layers. "Still" never moves, so it's painted once and kept. "Live" is painted again whenever something in it moves.</summary>
public static class Looks
{
    delegate void Draws(ILightPainter p, Tones C, Skin S, About o);
    const double Tau = Math.PI * 2; internal static readonly Hue Black = "#0b1216", White = "#ffffff";
    // Grain for sand and gravel: numbers from 0 to 1 that look random and are the same every time, in both programs.
    static readonly double[] Grain = Grains(); static double[] Grains() { var g = new double[400]; long s = 20261230; for (var i = 0; i < 400; i++) { s = s * 48271 % 2147483647; g[i] = s / 2147483647.0; } return g; }
    static readonly Dictionary<string, (Draws Still, Draws Live)> all = new()
    {
        ["river"] = (RiverStill, RiverLive), ["pump"] = (PumpStill, PumpLive), ["blower"] = (BlowerStill, BlowerLive), ["valve"] = (ValveStill, ValveLive), ["tank"] = (TankStill, TankLive), ["vessel"] = (VesselStill, VesselLive), ["hopper"] = (HopperStill, HopperLive), ["solar"] = (SolarStill, SolarLive), ["inverter"] = (InverterStill, InverterLive),
        ["battery"] = (BatteryStill, BatteryLive), ["homes"] = (HomesStill, HomesLive), ["shops"] = (ShopsStill, ShopsLive), ["taps"] = (TapsStill, TapsLive), ["drain"] = (DrainStill, DrainLive), ["beacon"] = (BeaconStill, BeaconLive), ["meter"] = (MeterStill, MeterLive), ["box"] = (BoxStill, BoxLive)
    };
    public static void Still(string shape, ILightPainter p, Skin S, About o) { if (all.TryGetValue(shape, out var d)) d.Still(p, S.Colours, S, o); }
    public static void Live(string shape, ILightPainter p, Skin S, About o) { if (all.TryGetValue(shape, out var d)) d.Live(p, S.Colours, S, o); }

    internal static Hue Mix(Hue a, Hue b, double t) => a.Mix(b, t); internal static Hue Veil(Hue c, double a) => c.Veil(a); internal static double Soft(double u) => Motion.Soft(u);
    internal static Shade Along(double x1, double y1, double x2, double y2, params (double, Hue)[] stops) => Shade.Along(x1, y1, x2, y2, stops); internal static Shade Around(double x, double y, double r, params (double, Hue)[] stops) => Shade.Around(x, y, r, stops);
    // Metal that is round like a pipe, lying down or standing up.
    static Shade Lying(Skin s, double y0, double y1) => Lying(s.Metal, y0, y1); static Shade Standing(Skin s, double x0, double x1) => Standing(s.Metal, x0, x1);
    static Shade Lying(Shine m, double y0, double y1) => Along(0, y0, 0, y1, (0, Mix(m.Mid, m.Lo, 0.35)), (0.22, m.Hi), (0.5, m.Mid), (1, m.Lo)); static Shade Standing(Shine m, double x0, double x1) => Along(x0, 0, x1, 0, (0, Mix(m.Mid, m.Lo, 0.5)), (0.2, m.Hi), (0.5, m.Mid), (1, m.Lo));
    static void Both(ILightPainter p, Outline o, Paint paint, Hue edge, double w = 1.2) { p.Fill(o, paint); p.Stroke(o, edge, w); }
    static void Shadow(ILightPainter p, Skin S, double x, double y, double r, double flat = 0.15) { p.Push(x, y, 0, 1, flat); p.Fill(Outline.Oval(0, 0, r), Around(0, 0, r, (0, Veil(Black, S.Shadow)), (0.55, Veil(Black, S.Shadow * 0.55)), (1, Veil(Black, 0)))); p.Pop(); }
    // The ring at the end of a pipe, where it's bolted on. x, y is its middle.
    static void Flange(ILightPainter p, Skin S, double x, double y, double tall = 26, double wide = 7) => Both(p, Outline.Box(x - wide / 2, y - tall / 2, wide, tall, 2), Lying(S, y - tall / 2, y + tall / 2), S.Edge, 1);
    static void PipeEnd(ILightPainter p, Skin S, double x, double y, double w, double tall = 18) => PipeEnd(p, S.Metal, S.Edge, x, y, w, tall);
    static void PipeEnd(ILightPainter p, Shine m, Hue edge, double x, double y, double w, double tall) => Both(p, Outline.Box(x, y - tall / 2, w, tall), Lying(m, y - tall / 2, y + tall / 2), edge, 1);
    static void Bolts(ILightPainter p, Skin S, double x, double y, double r, int n, double size = 1.9, double turn = 0) { for (var i = 0; i < n; i++) { double a = turn + (double)i / n * Tau, bx = x + r * Math.Cos(a), by = y + r * Math.Sin(a); p.Dot(bx, by, size, S.Lo); p.Dot(bx - 0.4, by - 0.5, size * 0.6, S.Hi); } }
    // A small lamp. What it says: on, off, bad, lost, or asked (it should run, and hasn't said that it does).
    static void Lamp(ILightPainter p, Tones C, Skin S, double x, double y, double r, string says)
    {
        var c = says == "on" ? C.Run : says == "bad" ? C.Bad : C.Stop; if (says is "on" or "bad") p.Dot(x, y, r * 2.1, Around(x, y, r * 2.1, (0, Veil(c, 0.42)), (1, Veil(c, 0))));
        p.Dot(x, y, r, says is "lost" or "asked" ? C.Face : (Paint)Around(x - r * 0.3, y - r * 0.4, r * 1.5, (0, Mix(c, White, 0.6)), (0.6, c), (1, Mix(c, Black, 0.25))), says == "asked" ? C.Run : says == "lost" ? C.Bad : S.Edge, says is "asked" or "lost" ? 1.8 : 1);
    }
    static string Says(About o) => o.St.Key is "bad" or "lost" ? o.St.Key : o.St.On ? "on" : o.Asked && !o.St.Held ? "asked" : "off";
    // The colour of the part that works, from standing still to running.
    static Hue Working(Tones C, About o) => Mix(C.Stop, C.Run, o.Q.Glow); static Hue Rim(Tones C, Skin S, About o) => o.St.Key is "bad" or "lost" ? C.Bad : S.Edge;
    static void Unknown(ILightPainter p, Tones C, double x, double y, double size = 20) => p.Text(x, y + size * 0.36, "?", size, true, C.Bad, 0);
    // A window, with a light behind it or not.
    static void Pane(ILightPainter p, Tones C, Skin S, double x, double y, double w, double h, double lit, bool lost)
    {
        if (lit > 0) p.Fill(Outline.Oval(x + w / 2, y + h / 2, w * 0.9 + 4, h * 0.9 + 4), Around(x + w / 2, y + h / 2, w * 0.9 + 4, (0, Veil(S.Glow, 0.4 * lit)), (1, Veil(S.Glow, 0))));
        Both(p, Outline.Box(x, y, w, h, 1), lost ? C.Face : (Paint)Along(x, y, x + w, y + h, (0, Mix(Mix(S.Well, White, 0.25), S.Lamp, lit)), (1, Mix(S.Well, S.Glow, lit))), lost ? C.Bad : S.Edge, lost ? 1.8 : 1.1); if (w < 20) { p.Line([(x + w / 2, y), (x + w / 2, y + h)], S.Edge, 1); p.Line([(x, y + h / 2), (x + w, y + h / 2)], S.Edge, 1); } if (lost) Unknown(p, C, x + w / 2, y + h / 2, h * 0.8);
    }

    static void RiverStill(ILightPainter p, Tones C, Skin S, About o)
    {
      var bed = Outline.Box(0, 0, 170, 104, 12); Both(p, bed, Along(0, 0, 0, 104, (0, S.Top), (0.35, C.Water), (1, S.Deep)), Mix(C.Water, Black, 0.45), 1.4); p.Clip(bed);
      p.Fill(new Outline().M(0, 0).L(170, 0).L(170, 12).C(130, 20, 96, 8, 60, 15).C(34, 20, 14, 14, 0, 18).Z(), Along(0, 0, 0, 20, (0, S.Leaf), (1, Mix(S.Leaf, Black, 0.3)))); p.Fill(new Outline().M(0, 104).L(170, 104).L(170, 92).C(120, 86, 70, 98, 0, 88).Z(), Along(0, 86, 0, 104, (0, Mix(S.Sand, Black, 0.12)), (1, Mix(S.Sand, Black, 0.38))));
      p.Pop(); PipeEnd(p, S, 132, 52, 38); Both(p, Outline.Box(112, 34, 24, 36, 4), Standing(S.Dark, 112, 136), S.Edge); for (double i = 0; i < 4; i++) p.Line([(115, 40 + i * 8), (133, 40 + i * 8)], S.Edge, 2); Flange(p, S, 166, 52);
    }
    static void RiverLive(ILightPainter p, Tones C, Skin S, About o)
    {
      p.Clip(new Outline().M(0, 18).C(14, 14, 34, 20, 60, 15).C(96, 8, 130, 20, 170, 12).L(170, 92).C(120, 86, 70, 98, 0, 88).Z());
      for (double k = 0; k < 5; k++) { var y = 28 + k * 13; var w = 30 + k * 7; var move = (o.Q.Wave * (22 + k * 5) + k * 41) % 90; var ring = new Outline(); for (double i = -1; i < 3; i++) { var x = i * 90 + move - 20; ring.M(x, y).C(x + w * 0.3, y - 4, x + w * 0.35, y + 4, x + w * 0.62, y).C(x + w * 0.8, y - 3, x + w * 0.9, y + 2, x + w, y); } p.Stroke(ring, Veil(White, C.Calm ? 0.22 : 0.42), 1.8); }
      p.Pop(); Both(p, Outline.Box(112, 34, 24, 36, 4), Standing(S.Dark, 112, 136), S.Edge); for (double i = 0; i < 4; i++) p.Line([(115, 40 + i * 8), (133, 40 + i * 8)], S.Edge, 2);
      if (o.Q.Swell > 0) for (double i = 0; i < 5; i++) { var u = (o.Q.Wave * 0.9 + i * 0.21) % 1; var a = Math.Sin(u * Math.PI) * 0.7 * o.Q.Swell; p.Dot(88 + u * 24, 40 + (i * 17) % 27 + (0.5 - Math.Abs(0.5 - u)) * (i % 2 != 0 ? 5 : -5), 1.7, Veil(White, a)); }
    }

    // The casing is a snail: it widens on its way round to the outlet.
    static readonly Outline PumpSnail = Snail();
    static Outline Snail() { var o = new Outline(); for (double i = 0; i <= 48; i++) { var u = i / 48; var a = 0.42 + u * 5.55; var r = 35 + 8 * u; var x = 60 + r * Math.Cos(a); var y = 54 + r * Math.Sin(a); if (i != 0) o.L(x, y); else o.M(x, y); } return o.L(114, 41).L(114, 67).L(94, 67).Z(); }
    static readonly Outline PumpBlade = new Outline().M(4, -4).C(9, -12, 15, -17, 21.5, -10).C(17, -12, 12, -7, 6, 3).Z();
    static void PumpStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 62, 104, 56); Both(p, Outline.Of([(36, 97), (46, 78), (76, 78), (86, 97)]), Lying(S.Dark, 76, 98), S.Edge); Both(p, Outline.Box(20, 95, 84, 9, 2), Lying(S.Dark, 95, 104), S.Edge);
      PipeEnd(p, S, 3, 54, 30); Flange(p, S, 4, 54); Both(p, PumpSnail, Around(44, 32, 78, (0, S.Hi), (0.42, S.Mid), (1, S.Lo)), S.Edge, 1.4); Flange(p, S, 116, 54, 30);
      p.Stroke(new Outline().Arc(60, 54, 32, 32, 3.5, 5.3), Veil(White, S.Gleam), 2); Bolts(p, S, 60, 54, 31.5, 8, 2, 0.39);
    }
    static void PumpLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var c = Working(C, o); var gone = o.St.Key == "lost"; p.Dot(60, 54, 27, Along(40, 32, 80, 78, (0, S.Lo), (1, S.Hi)), Rim(C, S, o), o.St.Key == "bad" || gone ? 2.6 : 1.2);
      p.Dot(60, 54, 23.5, gone ? C.Face : Around(54, 46, 34, (0, Mix(c, Black, 0.12)), (1, Mix(c, Black, 0.55)))); if (gone) { Unknown(p, C, 60, 54, 26); }
      else { p.Push(60, 54, o.Q.Spin); for (double k = 0; k < 6; k++) { p.Push(0, 0, k * Tau / 6); p.Fill(PumpBlade, Along(4, -16, 20, 0, (0, White), (1, Mix(c, White, 0.55)))); p.Pop(); } p.Pop(); p.Dot(60, 54, 6.5, Around(58, 51, 9, (0, S.Hi), (1, S.Lo)), S.Edge, 1); p.Stroke(new Outline().Arc(60, 54, 20, 20, 3.6, 4.9), Veil(White, 0.35), 3); }
      Lamp(p, C, S, 95, 99.5, 3, Says(o));
    }

    static readonly Outline BlowerBlade = new Outline().M(0, -5).C(6, -17, 14, -27, 24, -21).C(27, -14, 18, -5, 5, 4).Z();
    static void BlowerStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 56, 104, 52); Both(p, Outline.Of([(28, 97), (36, 80), (72, 80), (80, 97)]), Lying(S.Dark, 78, 98), S.Edge); Both(p, Outline.Box(16, 95, 78, 9, 2), Lying(S.Dark, 95, 104), S.Edge);
      Both(p, Outline.Of([(54, 32), (106, 40), (106, 68), (54, 88)]), Lying(S, 34, 80), S.Edge); Flange(p, S, 109, 54, 36); p.Dot(54, 54, 43, Around(38, 32, 82, (0, S.Hi), (0.42, S.Mid), (1, S.Lo)), S.Edge, 1.4); p.Stroke(new Outline().Arc(54, 54, 39.5, 39.5, 3.4, 5.2), Veil(White, S.Gleam), 2); Bolts(p, S, 54, 54, 38, 10, 1.8);
    }
    static void BlowerLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var c = Working(C, o); var gone = o.St.Key == "lost"; p.Dot(54, 54, 33, Along(30, 28, 78, 82, (0, S.Lo), (1, S.Hi)), Rim(C, S, o), o.St.Key == "bad" || gone ? 2.6 : 1.2); p.Dot(54, 54, 30, gone ? C.Face : Around(48, 46, 42, (0, Mix(c, Black, 0.2)), (1, Mix(c, Black, 0.6)))); if (!gone) { p.Push(54, 54, o.Q.Spin); for (double k = 0; k < 4; k++) { p.Push(0, 0, k * Tau / 4); p.Fill(BlowerBlade, Along(2, -22, 20, 2, (0, White), (1, Mix(c, White, 0.4)))); p.Pop(); } p.Pop(); p.Dot(54, 54, 7.5, Around(52, 51, 10, (0, S.Hi), (1, S.Lo)), S.Edge, 1); }
      foreach (var r in (double[])[11, 18, 25]) p.Stroke(Outline.Oval(54, 54, r), Veil(S.Edge, 0.5), 1.1); for (double k = 0; k < 4; k++) { var a = 0.4 + k * Tau / 8; p.Line([(54 + 30 * Math.Cos(a), 54 + 30 * Math.Sin(a)), (54 - 30 * Math.Cos(a), 54 - 30 * Math.Sin(a))], Veil(S.Edge, 0.5), 1.1); } if (gone) { p.Dot(54, 54, 17, C.Face); Unknown(p, C, 54, 54, 28); } Lamp(p, C, S, 86, 99.5, 3, Says(o));
    }

    static void ValveStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 42, 86, 40); foreach (var s in (double[])[1, -1]) { p.Push(42, 60, 0, s, 1); Both(p, new Outline().M(-37, -15).C(-26, -15, -24, -10, -14, -10).L(-14, 10).C(-24, 10, -26, 15, -37, 15).Z(), Lying(S, -15, 15), S.Edge); p.Pop(); } Flange(p, S, 4, 60, 34); Flange(p, S, 80, 60, 34);
      Both(p, Outline.Box(38, 26, 8, 20), Standing(S, 38, 46), S.Edge, 1); p.Dot(42, 60, 20, Around(34, 50, 38, (0, S.Hi), (0.5, S.Mid), (1, S.Lo)), S.Edge, 1.3); Both(p, Outline.Box(33, 34, 18, 7, 2), Lying(S, 34, 41), S.Edge, 1);
    }
    static void ValveLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var c = Working(C, o); var gone = o.St.Key == "lost"; var u = Soft(o.Q.Open); var cap = gone ? C.Face : c; Both(p, new Outline().M(18, 25).L(18, 19).C(18, 7, 30, 3, 42, 3).C(54, 3, 66, 7, 66, 19).L(66, 25).Z(), Standing(S.Paint(cap), 18, 66), Rim(C, S, o), 1.3); Both(p, Outline.Box(15, 18, 54, 6, 2), Lying(S, 18, 24), S.Edge, 1);
      Both(p, Outline.Box(35, 39 - 9 * u, 14, 4, 1.5), S.Hi, S.Edge, 0.9); // the mark on the stem goes up as it opens
      p.Dot(42, 60, 14.5, Along(32, 48, 52, 72, (0, S.Lo), (1, S.Hi)), Rim(C, S, o), o.St.Key == "bad" || gone ? 2.6 : 1.1); p.Dot(42, 60, 12, gone ? C.Face : Around(38, 55, 18, (0, Mix(c, White, 0.12)), (1, Mix(c, Black, 0.42)))); if (gone) { Unknown(p, C, 42, 60, 17); return; }
      p.Push(42, 60, (1 - u) * Math.PI / 2); p.Clip(Outline.Oval(0, 0, 12)); p.Fill(Outline.Box(-13, -4, 26, 8), Along(0, -4, 0, 4, (0, Mix(S.Well, Black, 0.2)), (1, S.Well))); p.Fill(Outline.Box(-13, -2.8, 26, 5.6), Mix(C.Stop, White, 0.35 + 0.6 * u)); p.Pop(); p.Pop(); p.Stroke(new Outline().Arc(42, 60, 10, 10, 3.6, 4.8), Veil(White, 0.4), 2);
    }

    static readonly Outline TankGlass = new Outline().M(24, 46).C(60, 54, 120, 54, 156, 46).L(156, 184).C(120, 194, 60, 194, 24, 184).Z(); const double TankTop = 56, TankFoot = 186;
    static double TankLine(double u) => TankFoot - (TankFoot - TankTop) * u;
    static void TankStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 90, 208, 92, 0.12); var body = new Outline().M(8, 24).L(8, 196).C(8, 214, 172, 214, 172, 196).L(172, 24).Z(); Both(p, body, Standing(S, 8, 172), S.Edge, 1.4);
      foreach (var y in (double[])[70, 128]) p.Stroke(new Outline().M(8, y).C(8, y + 16, 172, y + 16, 172, y), Veil(S.Edge, 0.28), 1.2); Both(p, new Outline().M(5, 194).C(5, 215, 175, 215, 175, 194).L(175, 201).C(175, 222, 5, 222, 5, 201).Z(), Standing(S.Dark, 5, 175), S.Edge, 1);
      Both(p, new Outline().M(4, 25).C(24, 10, 66, 3, 90, 3).C(114, 3, 156, 10, 176, 25).C(176, 44, 4, 44, 4, 25).Z(), Along(20, 6, 140, 44, (0, S.Hi), (0.6, S.Mid), (1, S.Lo)), S.Edge, 1.4); if (!o.It.Stir) Both(p, new Outline().Arc(90, 12, 15, 5, 0, Tau).Z(), S.Mid, S.Edge, 1);
      Flange(p, S, 4, 65); Flange(p, S, 176, 177); p.Fill(TankGlass, Along(24, 0, 156, 0, (0, Mix(S.Back, Black, 0.3)), (0.4, S.Back), (1, Mix(S.Back, Black, 0.4)))); if (o.It.Bubbles != null) { PipeEnd(p, S.Dark, S.Dark.Edge, 36, 180, 108, 6); for (double i = 0; i < 7; i++) p.Dot(44 + i * 15.3, 178, 1.5, S.Edge); }
    }
    static void TankLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var q = o.Q; var liquid = o.It.Slurry ? C.Slurry : S.Fluid; var u = Math.Clamp((q.Level ?? 0) / 100, 0, 1); var y = TankLine(u); var rx = 66; var sway = 1.5 * q.Swell; if (o.Blank) { Both(p, TankGlass, Standing(S, 24, 156), S.Edge, 1.2); return; } p.Clip(TankGlass); // nobody said how full it is, so there's no window
      if (q.Level != null && u > 0) {
        var wave = new Outline().M(24, y); for (double i = 1; i <= 22; i++) { var x = 24 + i * 6; wave.L(x, y + 6 * Math.Sin((x - 24) / 132 * Math.PI) + sway * Math.Sin(x * 0.11 - q.Wave * 5)); } wave.L(156, 200).L(24, 200).Z();
        p.Fill(wave, Along(0, y, 0, 194, (0, Mix(liquid, White, 0.1)), (0.5, liquid), (1, Mix(liquid, Black, 0.34)))); p.Fill(wave, Along(24, 0, 156, 0, (0, Veil(Black, 0.3)), (0.28, Veil(Black, 0)), (0.62, Veil(Black, 0)), (1, Veil(Black, 0.34))));
        var face = Outline.Oval(90, y, rx, 6.5); p.Fill(face, Along(24, 0, 156, 0, (0, Mix(liquid, White, 0.18)), (0.45, Mix(liquid, White, 0.42)), (1, Mix(liquid, White, 0.14)))); p.Stroke(face, Veil(White, 0.4), 1);
        if (q.Swell > 0) { p.Clip(face); var cx = o.Falls != null ? 42 : 90; for (double i = 0; i < 3; i++) { var r = (q.Wave * 0.7 + i / 3) % 1; p.Stroke(Outline.Oval(cx, y, 6 + r * 46, 1 + r * 5), Veil(White, (1 - r) * 0.55 * q.Swell), 1.2); } p.Pop(); }
      }
      // Water falls in from the pipe on the left, down to the surface.
      if (o.Falls != null && y > 74) { var w = 3.5 * o.Falls.Tone; var end = y + 1; var len = (end - 66) * Soft(o.Falls.Fall); if (len > 0) { var jet = new Outline().M(24, 62).C(36, 62, 40 + w, 66, 40 + w, 78).L(40 + w * 0.8, 66 + len).L(40 - w * 0.8, 66 + len).L(40 - w, 80).C(38, 71, 32, 69, 24, 69).Z(); p.Fill(jet, Along(36, 0, 44, 0, (0, Mix(liquid, White, 0.25)), (0.4, Mix(liquid, White, 0.65)), (1, Mix(liquid, White, 0.15)))); p.Stroke(new Outline().M(40, 76).L(40, 66 + len), Veil(White, 0.6), 1.4, [7, 9], o.Falls.Phase * 3); if (o.Falls.Fall == 1) for (double i = 0; i < 4; i++) { var r = (q.Wave * 1.6 + i * 0.25) % 1; var s = i % 2 != 0 ? 1 : -1; p.Dot(40 + s * (3 + r * (8 + i * 2)), y - 9 * Math.Sin(r * Math.PI), 1.5, Veil(White, (1 - r) * 0.8 * q.Swell)); } } }
      if (o.Blows is { } air && q.Level != null) for (double k = 0; k < 14; k++) { var r = (air.Rise + k * 0.37) % 1; var bx = 40 + (k * 47) % (o.It.Stir ? 66 : 100) + 4 * Math.Sin(r * 9 + k); var by = 178 - r * (178 - y - 4); if (air.Glow > 0) p.Dot(bx, by, (1.6 + (k % 3)) * (0.7 + r * 0.6), Veil(White, 0.5 * air.Glow * Math.Min(1, (1 - r) * 6)), Veil(White, 0.55 * air.Glow), 0.8); }
      if (o.It.Stir) {
        for (double k = 0; k < 16 && q.Level != null; k++) { var a = k * 2.4 + q.Spin * 0.55; var r = 0.35 + (k % 5) * 0.14; var gy = y + 16 + (k * 31) % Math.Max(20, 176 - y); if (Math.Sin(a) > 0) p.Dot(90 + 62 * r * Math.Cos(a), gy, 1.3 + (k % 3) * 0.4, Veil(Mix(liquid, White, 0.5), 0.55 * Math.Sin(a))); }
        p.Fill(Outline.Box(87.5, 30, 5, 136), Standing(S, 87, 93)); foreach (var (yy, turn) in ((double, double)[])[(112, 0), (160, 1.2)]) foreach (var side in (double[])[0, Math.PI]) { var a = q.Spin + turn + side; var r = Math.Cos(a) * 34; var front = Math.Sin(a) > 0; var tilt = 5 * Math.Sin(a); p.Fill(Outline.Of([(90, yy - 4), (90 + r, yy - 5 + tilt * 0.5), (90 + r, yy + 5 + tilt * 0.5), (90, yy + 4)]), front ? S.Hi : S.Lo); p.Stroke(Outline.Of([(90, yy - 4), (90 + r, yy - 5 + tilt * 0.5), (90 + r, yy + 5 + tilt * 0.5), (90, yy + 4)]), S.Edge, 0.8); } p.Fill(Outline.Box(84, 107, 12, 10, 2), S.Mid); p.Fill(Outline.Box(84, 155, 12, 10, 2), S.Mid);
      }
      if (q.Level == null) for (double i = -10; i < 14; i++) p.Line([(24 + i * 14, 200), (24 + i * 14 + 160, 40)], Veil(C.Bad, 0.22), 2);
      for (double i = 0; i <= 4; i++) { var yy = TankLine(i / 4) + 2; p.Line([(146, yy), (156, yy - 1.5)], Veil(White, 0.7), i % 2 != 0 ? 1 : 1.8); } p.Fill(new Outline().M(31, 52).L(41, 54).L(41, 189).L(31, 187).Z(), Veil(White, 0.13)); p.Pop(); p.Stroke(TankGlass, S.Edge, 1.4);
      if (o.It.Stir) { var m = S.Paint(Working(C, o)); var lost = o.St.Key == "lost"; Both(p, Outline.Box(74, -13, 32, 19, 3), lost ? C.Face : Lying(o.St.Key == "none" ? S.Metal : m, -13, 6), lost ? C.Bad : S.Edge, 1.2); for (double i = 0; i < 5; i++) p.Line([(79 + i * 5.5, -10), (79 + i * 5.5, 3)], Veil(S.Edge, 0.45), 1); Both(p, Outline.Box(80, 6, 20, 6, 1), Lying(S.Dark, 6, 12), S.Edge, 1); if (lost) Unknown(p, C, 90, -4, 14); }
    }

    static readonly Outline VesselGlass = Outline.Box(38, 38, 94, 96, 8); static readonly (double X, double Y, double S)[] VesselSpecks = Enumerable.Range(0, 11).Select(i => (Grain[i + 370] * 84, Grain[i + 381] * 17, 0.6 + (i * 29 % 10) / 20.0)).ToArray();
    static void VesselStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 85, 162, 76); foreach (var x in (double[])[30, 128]) Both(p, Outline.Of([(x, 132), (x + 12, 132), (x + 10, 160), (x + 2, 160)]), Standing(S.Dark, x, x + 12), S.Edge, 1); Both(p, Outline.Box(76, 146, 18, 20), Standing(S, 76, 94), S.Edge, 1); Flange(p, S, 85, 165, 7, 26);
      PipeEnd(p, S, 3, 84, 18); PipeEnd(p, S, 149, 84, 18); Flange(p, S, 4, 84); Flange(p, S, 166, 84); var body = new Outline().M(16, 44).C(16, 18, 46, 8, 85, 8).C(124, 8, 154, 18, 154, 44).L(154, 124).C(154, 144, 124, 152, 85, 152).C(46, 152, 16, 144, 16, 124).Z(); Both(p, body, Standing(S, 16, 154), S.Edge, 1.4);
      p.Stroke(new Outline().M(16, 34).C(40, 44, 130, 44, 154, 34), Veil(S.Edge, 0.3), 1.2); Both(p, Outline.Box(72, 1, 26, 9, 3), Lying(S.Dark, 1, 10), S.Edge, 1);
      p.Clip(VesselGlass); foreach (var (y, h, c) in ((double, double, Hue)[])[(38, 30, S.Murk), (68, 26, S.Sand), (94, 18, S.Gravel), (112, 22, C.Water)]) p.Rect(38, y, 94, h, 0, Along(0, y, 0, y + h, (0, Mix(c, White, 0.12)), (1, Mix(c, Black, 0.12))));
      for (double i = 0; i < 110; i++) p.Dot(39 + Grain[(int)(i)] * 92, 69 + Grain[(int)(i + 110)] * 24, 0.6 + (i % 3) * 0.2, Veil(Mix(S.Sand, i % 4 != 0 ? Black : White, 0.45), 0.55)); for (double i = 0; i < 46; i++) p.Dot(39 + (i % 23) * 4.1 + Grain[(int)(i + 220)] * 3, 98 + (i > 22 ? 7 : 0) + Grain[(int)(i + 270)] * 5, 2 + Grain[(int)(i + 320)] * 1.5, Mix(S.Gravel, i % 2 != 0 ? White : Black, 0.12 + Grain[(int)(i + 340)] * 0.25), Veil(Black, 0.3), 0.5); p.Pop();
    }
    static void VesselLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var q = o.Q; p.Clip(VesselGlass);
      if (q.Swell > 0) {
        foreach (var (x, y, s) in VesselSpecks) { var u = (q.Wave * s * 0.55 + x / 84) % 1; var yy = 42 + y * 0.6 + u * (27 - y * 0.6); var a = Math.Min(1, u * 5) * Math.Min(1, (1 - u) * 5); p.Dot(40 + (x + u * 26) % 90, yy, 1.5 + s * 0.6, Veil(Mix(C.Slurry, Black, 0.25), a * 0.8 * q.Swell)); }
        for (double i = 0; i < 9; i++) { var u = (q.Wave * 0.8 + i * 0.31) % 1; var x = 46 + (i * 31) % 78; p.Stroke(new Outline().M(x, 70 + u * 46).L(x, 74 + u * 46), Veil(White, Math.Sin(u * Math.PI) * 0.5 * q.Swell), 1.5); }
        p.Stroke(new Outline().M(38, 124).C(60, 121, 100, 127, 132, 124), Veil(White, 0.35 * q.Swell), 1.6, [12, 14], q.Wave * 34);
      }
      p.Fill(Outline.Box(44, 38, 9, 96), Veil(White, 0.16)); p.Pop(); p.Stroke(VesselGlass, S.Edge, 1.4);
    }

    static readonly Outline HopperSlot = new Outline().M(38, 30).L(72, 30).L(72, 66).L(60, 98).L(50, 98).L(38, 66).Z();
    static void HopperStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 55, 126, 46); foreach (var x in (double[])[16, 86]) Both(p, Outline.Box(x, 62, 6, 62), Standing(S.Dark, x, x + 6), S.Edge, 1); PipeEnd(p, S, 55, 114, 48, 16); Flange(p, S, 106, 114, 24); Both(p, new Outline().M(8, 14).L(8, 66).L(44, 104).L(44, 122).L(66, 122).L(66, 104).L(102, 66).L(102, 14).Z(), Standing(S, 8, 102), S.Edge, 1.4);
      Both(p, new Outline().M(5, 15).C(20, 4, 90, 4, 105, 15).C(105, 25, 5, 25, 5, 15).Z(), Along(10, 4, 100, 24, (0, S.Hi), (1, S.Lo)), S.Edge, 1.3); p.Fill(HopperSlot, S.Back); p.Clip(HopperSlot); var heap = new Outline().M(36, 46).C(44, 40, 50, 37, 56, 37).C(62, 38, 68, 42, 74, 47).L(74, 100).L(36, 100).Z(); p.Fill(heap, Along(0, 36, 0, 98, (0, Mix(C.Lime, White, 0.45)), (1, Mix(C.Lime, Black, 0.1)))); p.Pop();
    }
    static void HopperLive(ILightPainter p, Tones C, Skin S, About o)
    {
        var q = o.Q; p.Clip(HopperSlot); if (q.Swell > 0) for (double i = 0; i < 14; i++) { var u = (q.Wave * 0.7 + i * 0.37) % 1; var y = 46 + u * 52; var half = y < 66 ? 15 : 15 - (y - 66) * 0.33; p.Dot(55 + (((i * 29) % 21) / 10 - 1) * half, y, 1.3, Veil(Mix(C.Lime, Black, 0.45), Math.Sin(u * Math.PI) * 0.75 * q.Swell)); } p.Pop(); p.Stroke(HopperSlot, S.Edge, 1.2); if (q.Swell > 0) p.Stroke(new Outline().M(66, 114).L(100, 114), Veil(White, 0.6 * q.Swell), 3, [4, 8], q.Wave * 26); 
    }

    static readonly Outline SolarPanel = Outline.Of([(40, 24), (172, 24), (146, 92), (14, 92)]);
    static void SolarStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 88, 116, 78, 0.1); foreach (var x in (double[])[46, 118]) { Both(p, Outline.Of([(x, 84), (x + 7, 84), (x + 7, 116), (x, 116)]), Standing(S.Dark, x, x + 7), S.Edge, 1); } p.Line([(146, 78), (160, 78), (160, 61), (190, 61)], S.Dark.Mid, 3);
      p.Push(3, 4); p.Fill(SolarPanel, Veil(Black, S.Shadow)); p.Pop(); Both(p, SolarPanel, Along(40, 20, 120, 100, (0, S.Cell.Hi), (0.35, S.Cell.Mid), (1, S.Cell.Lo)), S.Hi, 3); p.Stroke(SolarPanel, S.Edge, 1);
      static (double, double) At(double u, double v) => (40 - 26 * v + 132 * u, 24 + 68 * v); for (double i = 1; i < 6; i++) p.Line([At(i / 6, 0), At(i / 6, 1)], Veil(White, i == 3 ? 0.7 : 0.35), i == 3 ? 2 : 1); for (double i = 1; i < 4; i++) p.Line([At(0, i / 4), At(1, i / 4)], Veil(White, i == 2 ? 0.6 : 0.3), 1);
    }
    static void SolarLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var q = o.Q; var sun = Math.Clamp((q.Level ?? 0) / (o.It.Full is null or 0 ? 30 : o.It.Full.Value), 0, 1); var x = 24; var y = 18; if (sun > 0.004) {
        var c = C.Power; var r = 9 + 4 * sun; p.Dot(x, y, 30, Around(x, y, 30, (0, Veil(c, 0.25 + 0.3 * sun)), (1, Veil(c, 0)))); p.Push(x, y, q.Spin); for (double k = 0; k < 8; k++) { p.Push(0, 0, k * Tau / 8); p.Line([(r + 3.5, 0), (r + 5 + 6 * sun, 0)], c, 2.6); p.Pop(); } p.Pop(); p.Dot(x, y, r, Around(x - 3, y - 4, r * 1.6, (0, Mix(c, White, 0.6)), (1, c)), Mix(c, Black, 0.18), 1);
        var g = (q.Wave * 0.16) % 1.6; if (q.Pace > 0 && g < 1) { p.Clip(SolarPanel); var gx = -20 + g * 220; p.Fill(Outline.Of([(gx, 20), (gx + 26, 20), (gx, 96), (gx - 26, 96)]), Along(gx - 13, 0, gx + 13, 0, (0, Veil(White, 0)), (0.5, Veil(White, 0.34 * Math.Sin(g * Math.PI))), (1, Veil(White, 0)))); p.Pop(); }
      } else p.Dot(x, y, 9, C.Pipe, S.Edge, 1);
    }

    static void InverterStill(ILightPainter p, Tones C, Skin S, About o)
    {
      Shadow(p, S, 50, 106, 50); foreach (var x in (double[])[2, 90]) PipeEnd(p, S.Dark, S.Dark.Edge, x, 54, 8, 12); PipeEnd(p, S.Dark, S.Dark.Edge, 43, 101, 14, 14); Both(p, Outline.Box(7, 3, 86, 98, 8), Along(10, 4, 92, 100, (0, S.Hi), (0.45, S.Mid), (1, S.Lo)), S.Edge, 1.4); p.Stroke(Outline.Box(10, 6, 80, 92, 6), Veil(White, S.Gleam * 0.7), 1.2);
      Both(p, Outline.Box(18, 16, 64, 42, 4), Along(0, 16, 0, 58, (0, Mix(S.Well, Black, 0.35)), (1, S.Well)), S.Edge, 1.2); for (double i = 0; i < 4; i++) p.Line([(30, 80 + i * 5), (70, 80 + i * 5)], Veil(S.Edge, 0.55), 2);
    }
    static void InverterLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var q = o.Q; var on = q.Level != null || o.It.Value == null; var load = Math.Clamp((q.Level ?? 0) / (o.It.Full is null or 0 ? 10 : o.It.Full.Value), 0, 1); var high = on ? 5 + 9 * load : 0; var w = new Outline(); p.Clip(Outline.Box(19, 17, 62, 40, 3)); for (double i = 1; i < 4; i++) p.Line([(18, 16 + i * 10.5), (82, 16 + i * 10.5)], Veil(White, 0.09), 1);
      for (double i = 0; i <= 32; i++) { var x = 18 + i * 2; var y = 37 - high * Math.Sin(i / 32 * Tau * 1.5 - q.Wave * 5); if (i != 0) w.L(x, y); else w.M(x, y); } if (on) p.Stroke(w, Veil(C.Power, 0.3), 6); p.Stroke(w, on ? S.Lamp : C.Bad, 2); p.Pop(); p.Fill(Outline.Of([(20, 18), (52, 18), (34, 56), (20, 56)]), Veil(White, 0.07)); for (double i = 0; i < 3; i++) Lamp(p, C, S, 40 + i * 10, 69, 2.6, on && (i == 0 || i == 1 && load > 0.01) ? "on" : "off");
    }

    static void BatteryStill(ILightPainter p, Tones C, Skin S, About o)
    {
        Shadow(p, S, 62, 101, 60); foreach (var x in (double[])[30, 74]) Both(p, Outline.Box(x, 1, 20, 12, 3), Lying(S.Dark, 1, 13), S.Edge, 1); Both(p, Outline.Box(3, 10, 118, 90, 9), Along(6, 10, 118, 100, (0, S.Hi), (0.45, S.Mid), (1, S.Lo)), S.Edge, 1.4); p.Stroke(Outline.Box(6, 13, 112, 84, 7), Veil(White, S.Gleam * 0.7), 1.2); for (double k = 0; k < 5; k++) Both(p, Outline.Box(12 + k * 20.4, 20, 17.6, 70, 4), Along(0, 20, 0, 90, (0, Mix(S.Well, Black, 0.3)), (1, S.Well)), S.Edge, 1); 
    }
    static void BatteryLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var q = o.Q; var u = Math.Clamp((q.Level ?? 0) / 100, 0, 1); var c = u < 0.35 ? C.Warn : C.Run; var m = S.Paint(c); var way = o.Share < 0 ? -1 : 1; for (double k = 0; k < 5; k++) {
        var x = 14 + k * 20.4; var part = Math.Clamp(u * 5 - k, 0, 1); var h = 66 * part; if (q.Level == null) { p.Line([(x + 2, 84), (x + 11, 26)], Veil(C.Bad, 0.5), 2); continue; } if (h < 1) continue; var cell = Outline.Box(x, 88 - h, 13.6, h, Math.Min(2.5, h / 2)); p.Fill(cell, Along(x, 0, x + 14, 0, (0, m.Mid), (0.3, m.Hi), (0.6, m.Mid), (1, m.Lo)));
        if (q.Swell > 0) { p.Clip(cell); var g = ((way > 0 ? 1 : -1) * q.Wave * 0.55 + 10 - k * 0.08) % 1; var y = 100 - ((g + 1) % 1) * 96; p.Fill(Outline.Box(x, y - 13, 13.6, 26), Along(0, y - 13, 0, y + 13, (0, Veil(White, 0)), (0.5, Veil(White, 0.55 * q.Swell)), (1, Veil(White, 0)))); p.Pop(); }
      }
      p.Fill(Outline.Box(12, 22, 98, 20, 4), Veil(White, 0.06));
    }

    static readonly (double X, double Y)[] HomesAt = [(24, 0), (66, -10), (108, 0)];
    static void HomesStill(ILightPainter p, Tones C, Skin S, About o)
    {
      var W = S.Paint(C.Wall); var R = S.Paint(C.Roof); Shadow(p, S, 84, 105, 78, 0.09); Both(p, Outline.Box(5, 16, 5, 90), Standing(S.Paint(S.Wood), 5, 10), S.Edge, 1); p.Line([(-0.5, 26), (16, 26)], S.Wood, 3.5); foreach (var x in (double[])[1, 14]) p.Dot(x, 23, 2, S.Hi, S.Edge, 0.8); p.Line([(0, 54), (7, 54)], S.Dark.Mid, 3.4);
      foreach (var (x, y) in HomesAt) { p.Stroke(new Outline().M(14, 24).C(14 + (x - 4) * 0.4, 38 + y, x - 4, 44 + y, x + 10, 42 + y), Veil(S.Edge, 0.7), 1); p.Push(x, y); Both(p, Outline.Box(4, 50, 36, 55 - y, 0), Along(4, 0, 40, 0, (0, W.Hi), (0.5, W.Mid), (1, Mix(W.Mid, W.Lo, 0.6))), W.Edge, 1); p.Fill(Outline.Box(4, 50, 36, 6), Veil(Black, 0.18)); Both(p, Outline.Of([(-1, 52), (22, 28), (45, 52)]), Along(0, 28, 30, 56, (0, R.Hi), (0.4, R.Mid), (1, R.Lo)), R.Edge, 1.1); Both(p, Outline.Box(25, 76, 11, 29 - y), Standing(S.Paint(S.Wood), 25, 36), W.Edge, 0.9); p.Pop(); }
    }
    static void HomesLive(ILightPainter p, Tones C, Skin S, About o)
    {
        for (var k = 0; k < 3; k++) Pane(p, C, S, HomesAt[k].X + 9, HomesAt[k].Y + 62, 12, 12, Math.Clamp(o.Q.Glow * 3 - k, 0, 1), o.St.Key == "lost"); if (o.St.Key == "bad") p.Stroke(Outline.Box(20, 14, 134, 92, 6), C.Bad, 2.4); 
    }

    static void ShopsStill(ILightPainter p, Tones C, Skin S, About o)
    {
      var W = S.Paint(C.Wall); Shadow(p, S, 72, 105, 70, 0.09); p.Line([(0, 54), (12, 54)], S.Dark.Mid, 3.4); Both(p, Outline.Box(10, 26, 124, 79), Along(10, 0, 134, 0, (0, W.Hi), (0.5, W.Mid), (1, Mix(W.Mid, W.Lo, 0.6))), W.Edge, 1.1); Both(p, Outline.Box(24, 6, 96, 17, 3), Along(0, 6, 0, 23, (0, S.Dark.Hi), (1, S.Dark.Mid)), S.Edge, 1); for (double i = 0; i < 6; i++) p.Fill(Outline.Box(34 + i * 13, 13, 9 - (i % 3), 3, 1), Veil(White, 0.75));
      p.Fill(Outline.Box(10, 50, 124, 6), Veil(Black, 0.16)); for (double k = 0; k < 7; k++) { var x = 6 + k * 18.86; var c = S.Paint(k % 2 != 0 ? C.Wall : C.Roof); Both(p, new Outline().M(x + 3, 27).L(x + 18, 27).L(x + 18.86, 44).Arc(x + 9.43, 44, 9.43, 7, 0, Math.PI).Z(), Along(0, 26, 0, 52, (0, c.Hi), (0.5, c.Mid), (1, c.Lo)), c.Edge, 0.9); }
      Both(p, Outline.Box(102, 60, 22, 45), Standing(S.Paint(S.Wood), 102, 124), W.Edge, 1); p.Dot(106, 84, 1.6, S.Hi);
    }
    static void ShopsLive(ILightPainter p, Tones C, Skin S, About o)
    {
        Pane(p, C, S, 20, 61, 72, 30, o.Q.Glow, o.St.Key == "lost"); for (double i = 0; i < 5; i++) p.Fill(Outline.Box(26 + i * 13, 82 - (i * 7) % 9, 8, 9 + (i * 7) % 9, 1), Veil(S.Wood, 0.55)); if (o.St.Key == "bad") p.Stroke(Outline.Box(6, 2, 132, 104, 6), C.Bad, 2.4); 
    }

    static readonly Outline TapsCan = new Outline().M(36, 80).L(40, 74).L(58, 74).L(64, 80).L(64, 106).L(36, 106).Z();
    static void TapsStill(ILightPainter p, Tones C, Skin S, About o)
    {
      var W = S.Paint(C.Wall); var R = S.Paint(C.Roof); Shadow(p, S, 50, 107, 30); Shadow(p, S, 112, 107, 38, 0.1); PipeEnd(p, S, 3, 47, 36, 13); Flange(p, S, 4, 47, 22); Both(p, new Outline().M(36, 38).L(50, 38).C(58, 38, 60, 44, 60, 50).L(60, 60).L(48, 60).L(48, 54).L(36, 54).Z(), Lying(S, 38, 60), S.Edge, 1.1); Both(p, Outline.Box(41, 28, 5, 11), Standing(S, 41, 46), S.Edge, 1); Both(p, Outline.Box(32, 23, 24, 6, 3), Lying(S.Paint(C.Roof), 23, 29), S.Edge, 1);
      Both(p, Outline.Box(88, 52, 50, 54), Along(88, 0, 138, 0, (0, W.Hi), (0.5, W.Mid), (1, Mix(W.Mid, W.Lo, 0.6))), W.Edge, 1); p.Fill(Outline.Box(88, 52, 50, 6), Veil(Black, 0.18)); Both(p, Outline.Of([(81, 54), (113, 24), (145, 54)]), Along(84, 26, 128, 60, (0, R.Hi), (0.4, R.Mid), (1, R.Lo)), R.Edge, 1.1); Both(p, Outline.Box(117, 74, 14, 32), Standing(S.Paint(S.Wood), 117, 131), W.Edge, 1); Both(p, Outline.Box(95, 68, 14, 14), Along(95, 68, 109, 82, (0, S.Top), (1, C.Water)), W.Edge, 1); p.Line([(102, 68), (102, 82)], W.Edge, 1); p.Line([(95, 75), (109, 75)], W.Edge, 1);
    }
    static void TapsLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var f = o.Falls; var c = S.Paint(C.Power); if (f != null) { var len = 20 * Soft(f.Fall); p.Stroke(new Outline().M(54, 60).L(54, 60 + len), Veil(S.Top, f.Tone), 5); p.Stroke(new Outline().M(54, 60).L(54, 60 + len), Veil(White, 0.75 * f.Tone), 1.6, [5, 6], f.Phase * 3); }
      // A jerrycan, the way most people carry water home.
      Both(p, TapsCan, Along(36, 74, 66, 108, (0, c.Hi), (0.45, c.Mid), (1, c.Lo)), c.Edge, 1.2); p.Stroke(new Outline().M(41, 85).L(59, 101).M(59, 85).L(41, 101), Veil(c.Edge, 0.35), 2); Both(p, Outline.Box(48, 72, 12, 4, 1), c.Lo, c.Edge, 0.9); if (f != null && f.Fall == 1 && o.Q.Swell > 0) for (double i = 0; i < 4; i++) { var r = (o.Q.Wave * 1.7 + i * 0.25) % 1; p.Dot(54 + (i % 2 != 0 ? 1 : -1) * (2 + r * 7), 72 - 7 * Math.Sin(r * Math.PI), 1.3, Veil(S.Top, (1 - r) * o.Q.Swell)); }
    }

    static void DrainStill(ILightPainter p, Tones C, Skin S, About o)
    {
        Both(p, new Outline().M(28, 58).C(34, 46, 84, 46, 88, 56).C(80, 62, 40, 62, 28, 58).Z(), Along(0, 48, 0, 62, (0, C.Water), (1, S.Deep)), Mix(C.Water, Black, 0.4), 1); Both(p, new Outline().M(3, 9).L(46, 9).C(60, 9, 66, 16, 66, 28).L(48, 28).L(46, 27).L(3, 27).Z(), Lying(S, 9, 28), S.Edge, 1.2); Flange(p, S, 4, 18); Both(p, Outline.Box(45, 26, 24, 5, 2), Lying(S.Dark, 26, 31), S.Edge, 1); 
    }
    static void DrainLive(ILightPainter p, Tones C, Skin S, About o)
    {
      if (o.Falls is not { } f) return; var len = 22 * Soft(f.Fall); var jet = new Outline().M(50, 31).L(64, 31).L(62, 31 + len).L(52, 31 + len).Z(); p.Fill(jet, Along(50, 0, 64, 0, (0, Veil(C.Water, f.Tone)), (0.4, Veil(S.Top, f.Tone)), (1, Veil(C.Water, f.Tone)))); foreach (var x in (double[])[54, 59]) p.Stroke(new Outline().M(x, 32).L(x, 31 + len), Veil(White, 0.6 * f.Tone), 1.5, [6, 7], f.Phase * 3 + x);
      if (f.Fall == 1 && o.Q.Swell > 0) { for (double i = 0; i < 2; i++) { var r = (o.Q.Wave * 0.9 + i / 2) % 1; p.Stroke(Outline.Oval(57, 54, 6 + r * 20, 1.5 + r * 3.5), Veil(White, (1 - r) * 0.6 * o.Q.Swell), 1.3); } for (double i = 0; i < 4; i++) { var r = (o.Q.Wave * 1.5 + i * 0.25) % 1; p.Dot(57 + (i % 2 != 0 ? 1 : -1) * (5 + r * 9), 52 - 8 * Math.Sin(r * Math.PI), 1.4, Veil(S.Top, (1 - r) * o.Q.Swell)); } }
    }

    static readonly Outline BeaconDome = new Outline().M(12, 66).L(12, 38).C(12, 6, 52, 6, 52, 38).L(52, 66).Z();
    static void BeaconStill(ILightPainter p, Tones C, Skin S, About o)
    {
        Shadow(p, S, 32, 85, 32); Both(p, Outline.Box(5, 72, 54, 13, 3), Lying(S.Dark, 72, 85), S.Edge, 1.2); Both(p, Outline.Box(9, 64, 46, 9, 2), Lying(S, 64, 73), S.Edge, 1.1); 
    }
    static void BeaconLive(ILightPainter p, Tones C, Skin S, About o)
    {
      var g = o.Q.Glow; var lost = o.St.Key == "lost"; var c = Mix(C.Stop, C.Bad, g); var turn = o.Q.Spin; if (g > 0) {
        var near = 0.5 + 0.5 * Math.Cos(turn); p.Dot(32, 40, 58, Around(32, 40, 58, (0, Veil(C.Bad, (0.34 + 0.16 * near) * g)), (1, Veil(C.Bad, 0))));
        foreach (var s in (double[])[1, -1]) { var reach = Math.Max(0, s * Math.Sin(turn)) * g; if (reach > 0.02) p.Fill(Outline.Of([(32, 34), (32 + s * 78, 14), (32 + s * 78, 66), (32, 46)]), Along(32, 0, 32 + s * 78, 0, (0, Veil(C.Bad, 0.5 * reach)), (1, Veil(C.Bad, 0)))); }
      }
      p.Fill(BeaconDome, lost ? C.Face : Around(26, 26, 52, (0, Mix(c, White, 0.45)), (0.45, Veil(c, 0.94)), (1, Mix(c, Black, 0.4)))); if (g > 0) { var x = 32 + 13 * Math.Sin(turn); var w = 5 + 4 * Math.Abs(Math.Cos(turn)); p.Clip(BeaconDome); p.Fill(Outline.Oval(x, 42, w + 7, 17), Around(x, 42, 18, (0, Veil(White, 0.95 * g)), (0.5, Veil(Mix(C.Warn, White, 0.5), 0.6 * g)), (1, Veil(C.Warn, 0)))); p.Pop(); } else if (!lost) p.Fill(Outline.Box(28, 34, 8, 28, 3), Veil(Black, 0.18));
      foreach (var y in (double[])[50, 57]) p.Line([(13, y), (51, y)], Veil(White, 0.16), 1.4); p.Stroke(BeaconDome, Rim(C, S, o), o.St.Key == "bad" || lost ? 2.4 : 1.3); p.Stroke(new Outline().M(18, 54).L(18, 38).C(18, 26, 23, 19, 29, 16), Veil(White, 0.55), 2.6); if (lost) Unknown(p, C, 32, 42, 24);
    }

    static void MeterStill(ILightPainter p, Tones C, Skin S, About o)
    {
        Shadow(p, S, 52, 89, 40); PipeEnd(p, S, 3, 46, 98, 18); Flange(p, S, 4, 46); Flange(p, S, 100, 46); p.Dot(52, 45, 41, Around(38, 26, 76, (0, S.Hi), (0.45, S.Mid), (1, S.Lo)), S.Edge, 1.4); Bolts(p, S, 52, 45, 37, 8, 1.6, 0.39); p.Dot(52, 45, 32, C.Face, S.Edge, 1.2); 
    }
    static void MeterLive(ILightPainter p, Tones C, Skin S, About o)
    {
        var c = Working(C, o); p.Fill(Outline.Box(27, 28, 50, 17, 3), S.Well); p.Text(52, 41, o.Digits, 13, true, o.Digits == "--" ? Mix(C.Bad, White, 0.4) : White, 0); p.Push(52, 60, o.Q.Spin); for (double k = 0; k < 6; k++) { p.Push(0, 0, k * Tau / 6); p.Poly([(0, -10), (3, -4), (-3, -4)], c); p.Pop(); } p.Pop(); p.Dot(52, 60, 3.4, S.Mid, S.Edge, 0.9); if (o.St.Key == "bad" || o.St.Key == "lost") p.Stroke(Outline.Oval(52, 45, 32), C.Bad, 2.4); 
    }

    static readonly Outline BoxBlade = new Outline().M(0, -2).C(3, -8, 8, -11, 11, -8).C(12, -5, 8, -1, 2, 2).Z();
    static void BoxStill(ILightPainter p, Tones C, Skin S, About o)
    {
        Shadow(p, S, 64, 91, 62); Both(p, Outline.Box(4, 4, 120, 84, 7), Along(8, 4, 120, 88, (0, S.Hi), (0.45, S.Mid), (1, S.Lo)), S.Edge, 1.4); p.Stroke(Outline.Box(8, 8, 112, 76, 5), Veil(White, S.Gleam * 0.7), 1.2); Both(p, Outline.Box(14, 14, 66, 64, 4), Along(14, 14, 80, 78, (0, Mix(S.Mid, S.Hi, 0.6)), (1, S.Mid)), Veil(S.Edge, 0.6), 1); Both(p, Outline.Box(70, 38, 5, 18, 2), Standing(S.Dark, 70, 75), S.Edge, 0.9); 
    }
    static void BoxLive(ILightPainter p, Tones C, Skin S, About o)
    {
        var c = Working(C, o); var lost = o.St.Key == "lost"; p.Dot(101, 58, 15, S.Well, Rim(C, S, o), lost || o.St.Key == "bad" ? 2.4 : 1.2); if (lost) { p.Dot(101, 58, 13.5, C.Face); Unknown(p, C, 101, 58, 17); } else { p.Push(101, 58, o.Q.Spin); for (double k = 0; k < 5; k++) { p.Push(0, 0, k * Tau / 5); p.Fill(BoxBlade, Mix(c, White, 0.45)); p.Pop(); } p.Pop(); p.Dot(101, 58, 3, S.Mid, S.Edge, 0.8); p.Stroke(Outline.Oval(101, 58, 9), Veil(S.Edge, 0.5), 1); } for (double i = 0; i < 3; i++) Lamp(p, C, S, 90 + i * 11, 24, 3, i != 0 ? "off" : o.St.Key == "none" ? "off" : Says(o)); 
    }
}
