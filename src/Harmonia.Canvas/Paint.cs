using System.Globalization;

namespace Harmonia.Canvas;

/// <summary>A colour, as red, green, blue and how solid it is. Mirrors the colour texts of web/draw.js.</summary>
public readonly record struct Hue(uint Value)
{
    public static Hue Of(string s) => new(uint.Parse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture) is var v && s.Length == 7 ? v << 8 | 255 : v);
    public static implicit operator Hue(string s) => Of(s);
    uint Part(int k) => Value >> (24 - 8 * k) & 255;
    static uint Whole(double v) => (uint)Math.Floor(Math.Clamp(v, 0, 255) + 0.5);
    /// <summary>A colour between this one and another. 0 is this one, 1 the other.</summary>
    public Hue Mix(Hue b, double t) { uint v = 0; for (var k = 0; k < 3; k++) v = v << 8 | Whole(Part(k) + ((double)b.Part(k) - Part(k)) * t); return new(v << 8 | 255); }
    /// <summary>The same colour, see-through.</summary>
    public Hue Veil(double a) => new(Value & 0xffffff00 | Whole(a * 255));
    /// <summary>For Avalonia, which wants how solid it is first.</summary>
    public uint Argb => Value >> 8 | Value << 24;
    public string Rgb => "#" + (Value >> 8).ToString("x6"); public double Solid => (Value & 255) / 255.0;
    public override string ToString() => "#" + Value.ToString("x8");
}
/// <summary>Light and shade: colours along a line, or from a middle outwards when R is more than 0. Stops go from 0 to 1.</summary>
public sealed class Shade(double x1, double y1, double x2, double y2, double r, (double At, Hue Colour)[] stops)
{
    public double X1 { get; } = x1; public double Y1 { get; } = y1; public double X2 { get; } = x2; public double Y2 { get; } = y2; public double R { get; } = r; public (double At, Hue Colour)[] Stops { get; } = stops;
    public static Shade Along(double x1, double y1, double x2, double y2, params (double, Hue)[] stops) => new(x1, y1, x2, y2, 0, stops);
    public static Shade Around(double x, double y, double r, params (double, Hue)[] stops) => new(x, y, x, y, r, stops);
}
/// <summary>What to paint with: one colour, or light and shade.</summary>
public readonly struct Paint
{
    public Hue Colour { get; private init; } public Shade? Shade { get; private init; }
    public static implicit operator Paint(Hue c) => new() { Colour = c }; public static implicit operator Paint(string c) => new() { Colour = Hue.Of(c) }; public static implicit operator Paint(Shade s) => new() { Shade = s };
}

/// <summary>A shape made of lines and curves. Mirrors Outline in web/draw.js. D holds: 0 x y = move, 1 x y = line, 2 and three points = curve, 3 = close.</summary>
public sealed class Outline
{
    public List<double> D { get; } = [];
    /// <summary>The same shape as the painter keeps it, so that it's made only once.</summary>
    public object? Kept { get; set; }
    public Outline M(double x, double y) { D.Add(0); D.Add(x); D.Add(y); return this; }
    public Outline L(double x, double y) { D.Add(1); D.Add(x); D.Add(y); return this; }
    public Outline C(double a, double b, double c, double d, double x, double y) { D.Add(2); D.Add(a); D.Add(b); D.Add(c); D.Add(d); D.Add(x); D.Add(y); return this; }
    public Outline Z() { D.Add(3); return this; }
    /// <summary>Part of an oval, from one angle to another. It goes on from the last point, or starts there.</summary>
    public Outline Arc(double x, double y, double rx, double ry, double from, double to)
    {
        var n = Math.Max(1, (int)Math.Ceiling(Math.Abs(to - from) / 1.571)); double s = (to - from) / n, k = 4.0 / 3 * Math.Tan(s / 4), a = from, px = x + rx * Math.Cos(a), py = y + ry * Math.Sin(a); if (D.Count > 0) L(px, py); else M(px, py);
        for (var i = 0; i < n; i++) { var b = a + s; C(x + rx * (Math.Cos(a) - k * Math.Sin(a)), y + ry * (Math.Sin(a) + k * Math.Cos(a)), x + rx * (Math.Cos(b) + k * Math.Sin(b)), y + ry * (Math.Sin(b) - k * Math.Cos(b)), x + rx * Math.Cos(b), y + ry * Math.Sin(b)); a = b; }
        return this;
    }
    public static Outline Way(params (double X, double Y)[] pts) { var o = new Outline(); for (var i = 0; i < pts.Length; i++) if (i > 0) o.L(pts[i].X, pts[i].Y); else o.M(pts[i].X, pts[i].Y); return o; }
    public static Outline Of(params (double X, double Y)[] pts) => Way(pts).Z();
    public static Outline Box(double x, double y, double w, double h, double r = 0)
    {
        if (r <= 0) return Of((x, y), (x + w, y), (x + w, y + h), (x, y + h)); var k = r * 0.4477;
        return new Outline().M(x + r, y).L(x + w - r, y).C(x + w - k, y, x + w, y + k, x + w, y + r).L(x + w, y + h - r).C(x + w, y + h - k, x + w - k, y + h, x + w - r, y + h).L(x + r, y + h).C(x + k, y + h, x, y + h - k, x, y + h - r).L(x, y + r).C(x, y + k, x + k, y, x + r, y).Z();
    }
    public static Outline Oval(double x, double y, double rx, double? ry = null) => new Outline().Arc(x, y, rx, ry ?? rx, 0, Math.PI * 2).Z();
}

/// <summary>The drawing calls that equipment needs beside the plain ones: light, turning, cutting out and fading.</summary>
public interface ILightPainter : IPainter
{
    void Fill(Outline o, Paint paint);
    /// <summary>Dash holds lengths of line and gap. Off is how far that pattern has moved along.</summary>
    void Stroke(Outline o, Paint paint, double w, double[]? dash = null, double off = 0, bool round = true);
    /// <summary>Moves, turns and stretches what comes next, until Pop.</summary>
    void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null);
    void Clip(Outline o);
    void Fade(double a);
    void Pop();
    // The plain calls once more, with light or see-through colours.
    void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4);
    void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1);
    void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1);
    void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain);
    void Text(double x, double y, string s, double size, bool bold, Hue fill, int align = -1);
}

/// <summary>Writes every drawing call down as text, with numbers in hundredths. Two pictures are the same when their texts are. Mirrors Tape in web/draw.js.</summary>
public sealed class Tape(bool keep = false) : ILightPainter
{
    readonly System.Text.StringBuilder? text = keep ? new() : null; uint hash = 2166136261;
    public string Written => text?.ToString() ?? ""; public int Calls { get; private set; }
    public string Hash => hash.ToString("x8");
    void Add(char c) { hash = (hash ^ c) * 16777619; text?.Append(c); }
    void Say(string s) { foreach (var c in s) Add(c); Add(' '); }
    // Whole hundredths, written out without making a text of each.
    void Say(double v) { var n = (long)Math.Floor(v * 100 + 0.5); if (n < 0) { Add('-'); n = -n; } Span<char> d = stackalloc char[20]; var k = 0; do { d[k++] = (char)('0' + n % 10); n /= 10; } while (n > 0); while (k > 0) Add(d[--k]); Add(' '); }
    void Say(Hue c) { var v = c.Value; Add('#'); for (var k = 28; k >= 0; k -= 4) Add("0123456789abcdef"[(int)(v >> k & 15)]); Add(' '); }
    void Say(Paint p) { if (p.Shade is not { } s) { Say(p.Colour); return; } Add('('); Say(s.X1); Say(s.Y1); Say(s.X2); Say(s.Y2); Say(s.R); foreach (var (at, c) in s.Stops) { Say(at); Say(c); } Add(')'); }
    void Say(Outline o) { foreach (var v in o.D) Say(v); }
    void Call(char c) { Calls++; Add('\n'); Add(c); Add(' '); }
    public void Fill(Outline o, Paint paint) { Call('F'); Say(paint); Say(o); }
    public void Stroke(Outline o, Paint paint, double w, double[]? dash = null, double off = 0, bool round = true) { Call('S'); Say(paint); Say(w); if (dash != null) { Add('d'); foreach (var d in dash) Say(d); Say(off); } Say(round ? "r" : "b"); Say(o); }
    public void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null) { Call('P'); Say(x); Say(y); Say(turn * 100); Say(sx); Say(sy ?? sx); }
    public void Clip(Outline o) { Call('C'); Say(o); }
    public void Fade(double a) { Call('A'); Say(a); }
    public void Pop() => Call('.');
    static Hue? Maybe(string? s) => s == null ? (Hue?)null : Hue.Of(s);
    public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) => Dot(x, y, r, Hue.Of(fill), Maybe(stroke), sw);
    public void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4) { Call('O'); Say(x); Say(y); Say(r); Say(fill); Edge(stroke, sw); }
    void Edge(Hue? stroke, double sw) { if (stroke is not { } s) return; Say(s); Say(sw); }
    public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) { if (fill != null) { Rect(x, y, w, h, r, Hue.Of(fill), Maybe(stroke), sw); return; } Call('R'); Say(x); Say(y); Say(w); Say(h); Say(r); Say("none"); Edge(Maybe(stroke), sw); }
    public void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1) { Call('R'); Say(x); Say(y); Say(w); Say(h); Say(r); Say(fill); Edge(stroke, sw); }
    public void Head(double x, double y, double w, double h, double r, string fill) { Call('H'); Say(x); Say(y); Say(w); Say(h); Say(r); Say(Hue.Of(fill)); }
    public void Text(double x, double y, string s, double size, bool bold, string fill, int align = -1) => Text(x, y, s, size, bold, Hue.Of(fill), align);
    public void Text(double x, double y, string s, double size, bool bold, Hue fill, int align = -1) { Call('T'); Say(x); Say(y); Say(size); Say(bold ? "b" : "n"); Say(fill); Say((double)align); Say(s); }
    public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain) => Line(points, Hue.Of(stroke), w, style);
    public void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain) { Call('L'); Say(stroke); Say(w); Say((double)(int)style); foreach (var (x, y) in points) { Say(x); Say(y); } }
    public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1) => Poly(points, Hue.Of(fill), Maybe(stroke), sw);
    public void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1) { Call('G'); Say(fill); Edge(stroke, sw); foreach (var (x, y) in points) { Say(x); Say(y); } }
    public void Curve(Curve c, string stroke, double w, WireStyle style) { Call('U'); Say(Hue.Of(stroke)); Say(w); Say((double)(int)style); foreach (var v in new[] { c.X1, c.Y1, c.Ax, c.Ay, c.Bx, c.By, c.X2, c.Y2 }) Say(v); }
}
