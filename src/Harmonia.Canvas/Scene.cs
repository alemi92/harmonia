using System.Globalization;
using System.Text;

namespace Harmonia.Canvas;

/// <summary>The few drawing calls the canvas needs. Avalonia, SVG or anything else can stand behind it.</summary>
public interface IPainter
{
    void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1);
    /// <summary>A box head: round corners at the top only.</summary>
    void Head(double x, double y, double w, double h, double r, string fill);
    /// <summary>Text with its baseline at y. Align is -1 for left, 0 for middle, 1 for right.</summary>
    void Text(double x, double y, string s, double size, bool bold, string fill, int align = -1);
    void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4);
    void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain);
    void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1);
    void Curve(Curve c, string stroke, double w, WireStyle style);
}
/// <summary>Moving is for pipes with something running through them.</summary>
public enum LineStyle { Plain, Moving, Dotted }
public enum WireStyle { Plain, Live, Broken }
public readonly record struct Curve(double X1, double Y1, double Ax, double Ay, double Bx, double By, double X2, double Y2)
{
    public (double X, double Y) At(double u) { var v = 1 - u; double F(double a, double b, double c, double d) => v * v * v * a + 3 * v * v * u * b + 3 * v * u * u * c + u * u * u * d; return (F(X1, Ax, Bx, X2), F(Y1, Ay, By, Y2)); }
}

/// <summary>Colours as #rrggbb. Grey while all is well, amber for on, red for trouble.</summary>
public record Palette(string Canvas, string Dots, string Ground, string Face, string Edge, string Ink, string Mute, string OnHead, string Pick, string Number, string On, string Idle, string Off, string Bad, string BadSoft,
    string WireEdge, string Water, string Grid, string Button, string HeadButton, string Line1, string Line2, string Line3, string Readings, string Rules, string Screens, string Actions)
{
    public static readonly Palette Light = new("#d3d8d2", "#bfc6bf", "#e3e6e1", "#fbfbf9", "#a9b0aa", "#1d2422", "#55605c", "#ffffff", "#0b6bcb", "#3f4b49", "#d97a00", "#8f9b95", "#bcc4be", "#c1121f", "#fde9e7", "#3f4b49", "#2e7fa8", "#cdd3cd", "#eceee9", "#5a6461", "#0f5e8c", "#b4500a", "#5a3d8a", "#1f5f66", "#7a5a12", "#2e3633", "#3a4f86");
    public static readonly Palette Dark = new("#171b1a", "#262c2a", "#161a19", "#29302e", "#49524f", "#eef1ee", "#a9b4b0", "#ffffff", "#6db3ff", "#c3ccc8", "#f59a23", "#66716d", "#3f4946", "#ff6b6b", "#4a2222", "#c3ccc8", "#3f94bf", "#323a38", "#38413e", "#5a6461", "#6fbdf0", "#ffa65c", "#c3a6f5", "#2a727a", "#80601a", "#4a5451", "#46609f") { Plant = Metal.Dark, Night = true };
    public Metal Plant { get; init; } = Metal.Light; public bool Night { get; init; } public bool Calm { get; init; }
    /// <summary>The calm look is grey until something is wrong, so that trouble is the only colour on the screen.</summary>
    public static readonly Palette LightCalm = Light with { Calm = true, Water = "#7f9aa6", Plant = Metal.Light with { Steel = "#cfd4d0", SteelDark = "#6d7773", Run = "#f7f8f6", Stop = "#858e8a", Power = "#7b817c", Lime = "#c4c6be", Air = "#b4c0c2", Slurry = "#9b968c", Pipe = "#b4bcb6", Solar = "#75827f", Roof = "#9aa39e", Wall = "#e4e7e2", Good = "#b9c6cc" } };
    public static readonly Palette DarkCalm = Dark with { Calm = true, Water = "#5f7c89", Plant = Metal.Dark with { Steel = "#4d5754", SteelDark = "#9aa5a1", Run = "#e4e9e6", Stop = "#6a7571", Power = "#a3aca7", Lime = "#7c807a", Air = "#75868a", Slurry = "#7b766d", Pipe = "#39423f", Solar = "#66736f", Roof = "#66716d", Wall = "#5a6461", Good = "#4e6068" } };
    public string Group(string g) => g switch { "Readings" => Readings, "Rules" => Rules, "Screens" => Screens, "Equipment" => Plant.Own, _ => Actions };
}
/// <summary>Colours of the equipment on the plant view.</summary>
public record Metal(string Steel, string SteelDark, string Shine, string Run, string Stop, string Power, string Lime, string Air, string Slurry, string Pipe, string Solar, string Roof, string Wall, string Good, string Warn, string Note, string Own)
{
    public static readonly Metal Light = new("#c3cacc", "#59646a", "#ffffff", "#2f9e44", "#8b9498", "#f2b01e", "#d9cfae", "#8fc7de", "#a77b4b", "#aab3b5", "#1f4e79", "#a4492f", "#efe6d6", "#9ccf9f", "#f08c00", "#1971c2", "#6b3f5e");
    public static readonly Metal Dark = new("#56626a", "#aab6bc", "#e6eef2", "#37b24d", "#707c82", "#f2b93b", "#b8ad88", "#6fb0ca", "#a57a4c", "#3c464a", "#2f6ba3", "#b9583c", "#8c8475", "#3f7d4a", "#ffa726", "#4dabf7", "#7f4d70");
}

public enum HitKind { None, Node, Input, Output, Button, Slider, Wire }
public record Hit(HitKind What, Node? Node = null, int Port = 0, Wire? Wire = null);
public record PartButton(double X, double Y, double W, double H, string Label);
public record SourceInfo(string Title, bool OnOff, string Unit, double Digits, Node Node);

public static class Room
{
    /// <summary>The nearest empty place to a point, so that a new part doesn't land on top of another. Takes and answers top left corners, except for the point itself.</summary>
    public static (double X, double Y) Near(double cx, double cy, double w, double h, IReadOnlyCollection<(double X, double Y, double W, double H)> taken)
    {
        double mx = Math.Round((cx - w / 2) / 4) * 4, my = Math.Round((cy - h / 2) / 4) * 4; const double gap = 20;
        for (var r = 0; r < 60; r++) for (var q = 0; q < Math.Max(1, r * 8); q++)
        {
            var u = q / Math.Max(1.0, r * 8) * Math.PI * 2; double x = mx + Math.Round(Math.Cos(u) * r * 9) * 4, y = my + Math.Round(Math.Sin(u) * r * 7) * 4;
            if (taken.All(t => x + w + gap < t.X || t.X + t.W + gap < x || y + h + gap < t.Y || t.Y + t.H + gap < y)) return (x, y);
        }
        return (mx, my);
    }
}

/// <summary>Draws the diagram and answers "what is under the pointer". Mirrors web/scene.js, and knows nothing about Avalonia, so it can be tested without a window.</summary>
public class Scene(Engine engine)
{
    const double Top = 26, Row = 22, First = Top + 17;
    public Engine Engine { get; } = engine;
    Diagram Doc => Engine.Doc;
    public string? Selected { get; set; }
    /// <summary>Parts picked together, to make one of them.</summary>
    public HashSet<string> Group { get; } = [];
    public Wire? SelectedWire { get; set; }
    public (End End, bool FromOutput, double X, double Y)? Pull { get; set; }

    public Kind KindOf(Node n) => Engine.KindOf(n);
    static bool Grows(Node n) => n.Kind is "all" or "any" or "alarm";
    /// <summary>Parts with many inputs show the wired ones and one spare.</summary>
    public int Rows(Node n) { var k = KindOf(n); if (!Grows(n)) return k.In.Length; var s = Engine.Source(n.Id); var last = -1; for (var i = 0; i < s.Count; i++) if (s[i] != null) last = i; return Math.Clamp(last + 2, 2, k.In.Length); }
    public double Tall(Node n) => Grows(n) ? First + Rows(n) * Row + (n.Kind == "alarm" ? 18 : -2) : KindOf(n).Height;
    public static (double X, double Y) InPort(Node n, int i) => (n.X, n.Y + First + i * Row);
    public (double X, double Y) OutPort(Node n, int i) => (n.X + KindOf(n).Width, n.Y + First + i * Row);

    public static string Fmt(double? v, double digits) => v is { } x ? x.ToString(Math.Abs(x) < 1e12 ? "F" + (int)Math.Clamp(digits, 0, 4) : "G4", CultureInfo.InvariantCulture) : "No data";
    /// <summary>The day and the time. A real plant goes by the clock on the wall, which counts from the year 2000. A practice plant has days of its own.</summary>
    public static string Moment(double t, string wall = "d MMM, HH:mm", bool seconds = false) => t is > 3e8 and < 1e11 ? new DateTime(2000, 1, 1).AddSeconds(Math.Floor(t)).ToString(wall, System.Globalization.CultureInfo.InvariantCulture) : $"Day {(long)Math.Floor(t / 86400) + 1}, {Clock(t)}{(seconds ? $":{((long)Math.Floor(t) % 60 + 60) % 60:00}" : "")}";
    public static string Clock(double t) { var m = ((long)Math.Floor(t / 60) % 1440 + 1440) % 1440; return $"{m / 60:00}:{m % 60:00}"; }
    internal static string Fit(string s, double w, double size) { var k = (int)(w / (size * 0.52)); return s.Length > k ? s[..Math.Max(1, k - 1)] + "…" : s; }
    internal static double Wide(string s, double size) => s.Sum(c => c is '.' or ',' ? 0.29 : c == '-' ? 0.46 : 0.63) * size;
    internal static string Span(double s) { var m = (long)Math.Max(0, Math.Floor(s / 60 + 0.5)); return m >= 60 ? $"{m / 60} h {m % 60} min" : $"{m} min"; }

    /// <summary>What feeds an input, so that plots and screens can label it.</summary>
    public SourceInfo? SourceOf(Node n, int i)
    {
        if (Engine.Source(n.Id) is not { } s || i >= s.Count || s[i] is not { } e || Doc.Find(e.Node) is not { } m) return null;
        var o = KindOf(m); var bit = o.Out[e.Port].Type == PortType.OnOff; var (unit, digits) = Engine.UnitOf(e); return new(o.Own != null ? m.Title + ", " + o.Out[e.Port].Label : o.Part != null && o.Out.Length > 1 ? o.Out[e.Port].Label : m.Title, bit, bit ? "" : unit, digits, m);
    }
    /// <summary>One of your own equipment's readings in words, like "Flow: 4.2 L/s".</summary>
    public static string ReadingText(OwnReading r, double? v) => r.Label + ": " + (v == null ? "no data" : r.Type == PortType.OnOff ? v != 0 ? "on" : "off" : (Fmt(v, r.Digits) + " " + r.Unit).Trim());
    public PartButton? ButtonOf(Node n)
    {
        var s = Engine.State(n.Id); var bottom = n.Y + Tall(n);
        return n.Kind switch
        {
            "entry" => new(n.X + 12, bottom - 32, 104, 24, !Engine.SimulateOperator ? "Enter test" : n.Num("auto") != 0 ? "Miss the tests" : "Test now"),
            "start" => new(n.X + 12, bottom - 32, 74, 24, s.Running ? "Stop" : "Start"),
            "toggle" => new(n.X + 12, bottom - 34, 74, 24, (Engine.Following ? Engine.Out(n.Id).ElementAtOrDefault(0) == 1 : n.Num("on") != 0) ? "Turn off" : "Turn on"),
            "dose" when s.Fault => new(n.X + 12, bottom - 32, 80, 24, "Try again"),
            "screen" => new(n.X + KindOf(n).Width - 92, n.Y + 2, 86, 22, "Open full size"),
            _ => null
        };
    }
    (double X, double Y, double W) Track(Node n) => (n.X + 14, n.Y + Tall(n) - 22, KindOf(n).Width - 28);
    /// <summary>The Number part whose slider is being dragged now.</summary>
    public string? Sliding { get; set; }
    /// <summary>Moves a Number part's slider to where the pointer is.</summary>
    public void Slide(Node n, double x)
    {
        var t = Track(n); double a = n.Num("min"), b = n.Num("max");
        n.Set["value"] = Fmt(a + Math.Clamp((x - t.X) / t.W, 0, 1) * (b - a), n.Num("digits"));
    }

    public (double X, double Y, double W, double H) Bounds()
    {
        if (Doc.Nodes.Count == 0) return (0, 0, 100, 100);
        double a = Doc.Nodes.Min(n => n.X), b = Doc.Nodes.Min(n => n.Y); return (a, b, Doc.Nodes.Max(n => n.X + KindOf(n).Width) - a, Doc.Nodes.Max(n => n.Y + Tall(n)) - b);
    }

    public (double X, double Y) Place(double cx, double cy, Kind k) => Room.Near(cx, cy, k.Width, k.Height, Doc.Nodes.Select(n => (n.X, n.Y, KindOf(n).Width, Tall(n))).ToList());

    public Hit HitTest(double x, double y)
    {
        bool Near((double X, double Y) p) => Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)) < 11;
        for (var q = Doc.Nodes.Count - 1; q >= 0; q--)
        {
            var n = Doc.Nodes[q]; var k = KindOf(n);
            for (var i = 0; i < k.Out.Length; i++) if (Near(OutPort(n, i))) return new(HitKind.Output, n, i);
            for (var i = 0; i < Rows(n); i++) if (Near(InPort(n, i))) return new(HitKind.Input, n, i);
            if (x < n.X || y < n.Y || x > n.X + k.Width || y > n.Y + Tall(n)) continue;
            if (ButtonOf(n) is { } b && x >= b.X && x <= b.X + b.W && y >= b.Y && y <= b.Y + b.H) return new(HitKind.Button, n);
            if (n.Kind == "number" && y > Track(n).Y - 12) return new(HitKind.Slider, n);
            return new(HitKind.Node, n);
        }
        foreach (var w in Doc.Wires) if (CurveOf(w) is { } c) for (var j = 0; j <= 25; j++) { var p = c.At(j / 25.0); if (Math.Abs(p.X - x) < 7 && Math.Abs(p.Y - y) < 7) return new(HitKind.Wire, Wire: w); }
        return new(HitKind.None);
    }
    Curve? CurveOf(Wire w) => Doc.Find(w.From.Node) is { } m && Doc.Find(w.To.Node) is { } n ? Bend(OutPort(m, w.From.Port), InPort(n, w.To.Port)) : null;
    static Curve Bend((double X, double Y) a, (double X, double Y) b) { var d = Math.Clamp(Math.Abs(b.X - a.X) * 0.5, 30, 160); return new(a.X, a.Y, a.X + d, a.Y, b.X - d, b.Y, b.X, b.Y); }

    public void Draw(IPainter p, Palette C)
    {
        // Wires that only feed a screen go first and stay faint, unless that screen or its source is picked.
        for (var pass = 0; pass < 2; pass++)
            foreach (var w in Doc.Wires)
            {
                if (CurveOf(w) is not { } c) continue;
                Node m = Doc.Find(w.From.Node)!, to = Doc.Find(w.To.Node)!; var v = Engine.Out(m.Id)[w.From.Port]; var bit = KindOf(m).Out[w.From.Port].Type == PortType.OnOff; var picked = SelectedWire == w;
                var quiet = KindOf(to).Group == "Screens" && Selected != to.Id && Selected != m.Id && !picked; if (quiet == (pass == 1)) continue;
                if (picked) p.Curve(c, C.Pick, 7, WireStyle.Plain);
                if (quiet) p.Curve(c, C.Off, 1.3, WireStyle.Plain); else if (v == null) p.Curve(c, C.Bad, 2, WireStyle.Broken);
                else if (bit) p.Curve(c, v != 0 ? C.On : C.Idle, v != 0 ? 3 : 1.8, v != 0 ? WireStyle.Live : WireStyle.Plain); else p.Curve(c, C.Number, 2, WireStyle.Plain);
            }
        if (Pull is { } u && Doc.Find(u.End.Node) is { } o) p.Curve(u.FromOutput ? Bend(OutPort(o, u.End.Port), (u.X, u.Y)) : Bend((u.X, u.Y), InPort(o, u.End.Port)), C.Pick, 3, WireStyle.Broken);
        foreach (var n in Doc.Nodes) Box(p, C, n);
    }

    void Box(IPainter p, Palette C, Node n)
    {
        var k = KindOf(n); var kh = Tall(n); var ins = Engine.In(n.Id); var outs = Engine.Out(n.Id); var s = Engine.State(n.Id); double x = n.X, y = n.Y; var from = Engine.Source(n.Id);
        double? I(int i) => i < ins.Count ? ins[i] : null; double? O(int i) => i < outs.Count ? outs[i] : null; var ring = n.Kind == "alarm" && O(0) == 1;
        if (Selected == n.Id || Group.Contains(n.Id)) p.Rect(x - 4, y - 4, k.Width + 8, kh + 8, 9, null, C.Pick, 3);
        p.Rect(x, y, k.Width, kh, 6, ring ? C.BadSoft : C.Face, ring ? C.Bad : C.Edge, ring ? 2 : 1); p.Head(x, y, k.Width, Top, 6, ring ? C.Bad : C.Group(k.Group));
        p.Text(x + 10, y + 18, Fit(n.Title, k.Width - (n.Kind == "screen" ? 112 : 20), 13), 13, true, C.OnHead);
        for (var i = 0; i < Rows(n); i++)
        {
            var (px, py) = InPort(n, i); var wired = from[i] != null; var q = SourceOf(n, i); var bit = q?.OnOff ?? false;
            if (k.Group != "Screens" || n.Kind is "lamp" or "tank") p.Text(px + 10, py + 4, Grows(n) ? q == null ? "" : Fit(q.Title, k.Width - 62, 12) : k.Part != null ? Fit(k.In[i].Label, k.Room(i).In, 12) : k.In[i].Label, 12, false, wired ? C.Ink : C.Mute);
            p.Dot(px, py, 4.5, !wired ? C.Face : I(i) == null ? C.Bad : !bit ? C.Number : I(i) == 1 ? C.On : C.Face, wired ? C.WireEdge : C.Edge);
        }
        for (var i = 0; i < k.Out.Length; i++)
        {
            var (px, py) = OutPort(n, i); var bit = k.Out[i].Type == PortType.OnOff;
            if (k.Own is { } own) p.Text(px - 10, py + 4, Fit(ReadingText(own.Reads[i], O(i)), k.In.Length > 0 ? 118 : 184, 12), 12, false, O(i) == null ? C.Bad : C.Ink, 1); else if (k.Out.Length > 1 || bit) p.Text(px - 10, py + 4, k.Part != null ? Fit(k.Out[i].Label, k.Room(i).Out, 12) : k.Out[i].Label, 12, false, C.Ink, 1);
            p.Dot(px, py, 4.5, O(i) == null ? C.Bad : !bit ? C.Number : O(i) != 0 ? C.On : C.Face, C.WireEdge);
        }
        void Big(double? v, double yy, double size) { if (v == null) { p.Text(x + 12, yy, "No data", 18, true, C.Bad); return; } var t = Fmt(v, n.Num("digits")); p.Text(x + 12, yy, t, size, true, C.Ink); p.Text(x + 17 + Wide(t, size), yy, n["unit"], 13, false, C.Mute); }
        void Small(string t, double yy, bool bad = false) => p.Text(x + 12, yy, Fit(t, k.Width - 24, 12), 12, false, bad ? C.Bad : C.Mute);
        switch (n.Kind)
        {
            case "reading": Big(O(0), y + 60, 26); Small("Channel " + n["channel"], y + 81); break;
            case "entry":
                Big(O(0), y + 56, 22); var late = O(2) == 1; var h = Engine.Time / 3600 % 24; var shift = h >= n.Num("from") && h < n.Num("to");
                Small(late ? shift ? "Test is late" : "Off shift, no test in date" : "Next test in " + Span(s.Due), y + 92, late && shift); break;
            case "number":
                double? set = Engine.Following && Sliding != n.Id ? O(0) : n.Num("value"); var now = set ?? n.Num("min"); p.Text(x + 12, y + 48, Fmt(set, n.Num("digits")) + " " + n["unit"], 16, true, C.Ink); var tr = Track(n); var width = n.Num("max") - n.Num("min"); var part = Math.Clamp((now - n.Num("min")) / (width == 0 ? 1 : width), 0, 1);
                p.Rect(tr.X, tr.Y, tr.W, 4, 2, C.Off); p.Dot(tr.X + tr.W * part, tr.Y + 2, 7, C.Pick, C.Face); break;
            case "alarms": var stand = Engine.Standing(n).Count; Small(O(0) == null ? "Not known" : stand == 0 ? "Quiet" : stand == 1 ? "1 alarm stands" : $"{stand} alarms stand", y + 86, stand > 0); break;
            case "range": Small($"From {n["lo"]} to {n["hi"]}", y + 86); break;
            case "switch": Small(n.Num("on") <= n.Num("off") ? $"On below {n["on"]}, off above {n["off"]}" : $"On above {n["on"]}, off below {n["off"]}", y + 74); break;
            case "dose": Small(s.Say, y + (s.Fault ? 88 : 98), s.Fault); break;
            case "hold": Small($"At least {n["min"]} min each way", y + 71); break;
            case "maths": Small(O(0) == null ? "No data" : $"a {n["op"]} b = {Fmt(O(0), n.Num("digits"))} {n["unit"]}", y + 86, O(0) == null); break;
            case "start": Small(s.Running ? "Running" : I(0) == 1 ? "Ready, press Start" : "Can't start yet", y + 68); break;
            case "command": var held = s.Held; p.Text(x + 78, y + 47, held ? "Held off" : s.Sent switch { true => "On", false => "Off", _ => "Not wired" }, 18, true, held ? C.Bad : s.Sent == true ? C.On : C.Mute); Small($"Channel {n["channel"]} · {Math.Max(0, s.Changes)} {(s.Changes == 1 ? "change" : "changes")}", y + 81); break;
            case "alarm": Small(ring ? s.Why.FirstOrDefault() ?? "" : "Quiet", y + kh - 10, ring); break;
            case "lamp": p.Dot(x + k.Width - 34, y + 54, 13, I(0) == 1 ? C.On : C.Off, C.Edge); break;
            case "tank":
                double tx = x + 48, ty = y + 78, tw = k.Width - 64, th = 104, u = Math.Clamp((I(0) ?? 0) / 100, 0, 1), top = ty + th - (th - 3) * u;
                p.Rect(tx, ty, tw, th, 4, C.Ground, C.Edge, 1.5); if (u > 0) p.Rect(tx + 2, top - 1, tw - 4, (th - 3) * u, 2, C.Water); if (I(1) == 1) p.Line([(tx + 14, ty - 8), (tx + 14, top)], C.Water, 4);
                p.Text(tx + tw / 2, y + 201, I(0) == null ? "No data" : Fmt(I(0), 0) + " %", 13, true, I(0) == null ? C.Bad : C.Ink, 0); break;
            case "plot": Plot(p, C, n, s, x + 44, y + 36, k.Width - 58, kh - 74); break;
            case "screen": Tiles(p, C, n, s, I, x + 14, y + 36, k.Width - 24, kh - 44); break;
        }
        if (ButtonOf(n) is { } b) { var head = n.Kind == "screen"; p.Rect(b.X, b.Y, b.W, b.H, 4, head ? C.HeadButton : C.Button, head ? null : C.Edge); p.Text(b.X + b.W / 2, b.Y + b.H / 2 + 4, b.Label, 12, true, head ? C.OnHead : C.Ink, 0); }
    }

    // Lines for readings, a band along the bottom for on and off.
    internal void Plot(IPainter p, Palette C, Node n, PartState s, double x, double y, double w, double h)
    {
        var from = Enumerable.Range(0, 3).Select(i => SourceOf(n, i)).ToArray(); double span = Math.Max(n.Num("hours"), 0.05) * 3600, t1 = Engine.Time, t0 = t1 - span;
        var nums = Enumerable.Range(0, 3).Where(i => from[i] is { OnOff: false }).ToList(); var bits = Enumerable.Range(0, 3).Where(i => from[i] is { OnOff: true }).ToList(); var ph = h - bits.Count * 12;
        var vals = s.History.SelectMany(r => nums.Select(i => r.V[i])).OfType<double>().ToList(); double lo = vals.Count > 0 ? vals.Min() : 0, hi = vals.Count > 0 ? vals.Max() : 1, pad = (hi - lo == 0 ? 1 : hi - lo) * 0.08;
        lo = n["min"].Trim() == "" ? lo - pad : vals.Count > 0 ? Math.Min(n.Num("min"), lo) : n.Num("min"); hi = n["max"].Trim() == "" ? hi + pad : vals.Count > 0 ? Math.Max(n.Num("max"), hi) : n.Num("max"); // the scale stretches rather than hide a reading
        if (hi <= lo) hi = lo + Math.Max(1, Math.Abs(lo) / 1000); // a scale that is upside down, or as flat as a line, can't be drawn
        double X(double t) => x + (t - t0) / span * w; double Y(double v) => y + ph - (Math.Clamp(v, lo, hi) - lo) / (hi - lo) * ph; string[] colours = [C.Line1, C.Line2, C.Line3]; var rows = s.History.Where(r => r.T >= t0).ToList();
        p.Rect(x, y, w, h, 0, C.Ground);
        for (var q = 0; q <= 2; q++) { var v = lo + (hi - lo) * q / 2; p.Line([(x, Y(v)), (x + w, Y(v))], C.Grid, 1); p.Text(x - 6, Y(v) + 4, Fmt(v, hi - lo < 3 ? 1 : 0), 11, false, C.Mute, 1); }
        foreach (var i in nums) Runs(p, rows.Select(r => (r.V[i] is null, X(r.T), r.V[i] is { } v ? Y(v) : 0)), colours[i], 2);
        foreach (var (i, j) in bits.Select((i, j) => (i, j)))
        {
            double by = y + ph + j * 12 + 3; double? start = null; void End(double t) { p.Rect(X(start!.Value), by, Math.Max(1.5, X(t) - X(start.Value)), 8, 0, C.On); start = null; }
            foreach (var r in rows) { if (r.V[i] == 1) start ??= r.T; else if (start != null) End(r.T); } if (start != null) End(t1);
        }
        p.Text(x, y + h + 14, Clock(t0), 11, false, C.Mute); p.Text(x + w, y + h + 14, Clock(t1), 11, false, C.Mute, 1);
        var key = nums.Concat(bits).ToList(); var lx = x; foreach (var i in key) { var tw = w * (from[i]!.Title.Length + 4) / key.Sum(q => from[q]!.Title.Length + 4); p.Rect(lx, y + h + 21, 12, 4, 0, from[i]!.OnOff ? C.On : colours[i]); p.Text(lx + 17, y + h + 27, Fit(from[i]!.Title, tw - 24, 12), 12, false, C.Ink); lx += tw; }
        if (key.Count == 0) p.Text(x + w / 2, y + h / 2, "Wire a reading in on the left", 13, false, C.Mute, 0);
    }
    static void Runs(IPainter p, IEnumerable<(bool Gap, double X, double Y)> points, string colour, double width)
    {
        var run = new List<(double, double)>(); foreach (var (gap, px, py) in points) { if (!gap) { run.Add((px, py)); continue; } if (run.Count > 1) p.Line(run, colour, width); run = []; } if (run.Count > 1) p.Line(run, colour, width);
    }
    void Tiles(IPainter p, Palette C, Node n, PartState s, Func<int, double?> I, double x, double y, double w, double h)
    {
        double cw = (w - 8) / 2, ch = (h - 12) / 4;
        for (var i = 0; i < 8; i++)
        {
            double tx = x + i % 2 * (cw + 8), ty = y + i / 2 * (ch + 4); p.Rect(tx, ty, cw, ch, 3, C.Ground); if (SourceOf(n, i) is not { } q) continue;
            p.Text(tx + 8, ty + 16, Fit(q.Title, cw - 16, 12), 12, false, C.Mute); var v = I(i);
            if (v == null) p.Text(tx + 8, ty + 38, "No data", 16, true, C.Bad);
            else if (q.OnOff) { p.Dot(tx + 15, ty + 33, 6, v != 0 ? C.On : C.Off, C.Edge); p.Text(tx + 28, ty + 38, v != 0 ? "On" : "Off", 16, true, C.Ink); }
            else { p.Text(tx + 8, ty + 39, Fmt(v, q.Digits) + " " + q.Unit, 17, true, C.Ink); Spark(p, C.Line1, s, i, tx + cw - 74, ty + 20, 66, 20); }
        }
    }
    /// <summary>One operator screen by itself, to fill a window of its own.</summary>
    public void DrawScreen(IPainter p, Palette C, Node n, double w, double h)
    {
        var used = Enumerable.Range(0, 8).Select(i => (i, q: SourceOf(n, i))).Where(x => x.q != null).ToList(); var s = Engine.State(n.Id); var ins = Engine.In(n.Id);
        p.Rect(0, 0, w, h, 0, C.Canvas); p.Text(24, 44, n.Title, 28, true, C.Ink); p.Text(w - 24, 44, Clock(Engine.Time), 22, false, C.Mute, 1);
        var bottom = h - 36 - Math.Min(4, Engine.Log.Count) * 22; for (var j = 0; j < Math.Min(4, Engine.Log.Count); j++) { var l = Engine.Log[j]; p.Text(24, bottom + 26 + j * 22, Clock(l.Time) + "  " + l.Text, 15, l.Bad, l.Bad ? C.Bad : C.Mute); }
        var cols = w > 1100 ? 4 : w > 640 ? 2 : 1; var rows = Math.Max(1, (used.Count + cols - 1) / cols); double cw = (w - 48 - (cols - 1) * 12) / cols, ch = Math.Max(90, (bottom - 64 - rows * 12) / rows);
        for (var j = 0; j < used.Count; j++)
        {
            var (i, q) = used[j]; double tx = 24 + j % cols * (cw + 12), ty = 64 + j / cols * (ch + 12); var v = i < ins.Count ? ins[i] : null; var alarm = q!.Node.Kind == "alarm"; var bad = v == null || alarm && v == 1; var big = Math.Clamp(ch * 0.26, 24, 54);
            p.Rect(tx, ty, cw, ch, 6, C.Face, bad ? C.Bad : C.Edge, bad ? 3 : 1); p.Text(tx + 16, ty + 28, Fit(q.Title, cw - 32, 16), 16, false, C.Mute);
            var text = v == null ? "No data" : alarm ? v == 1 ? "Ringing" : "Quiet" : q.OnOff ? v == 1 ? "On" : "Off" : Fmt(v, q.Digits);
            p.Text(tx + 16, ty + 34 + big, text, big, true, bad ? C.Bad : q.OnOff && v == 1 ? C.On : C.Ink); if (v != null && !q.OnOff) { p.Text(tx + 24 + Wide(text, big), ty + 34 + big, q.Unit, 18, false, C.Mute); Spark(p, C.Line1, s, i, tx + 16, ty + 50 + big, cw - 32, Math.Max(10, ch - big - 66)); }
        }
    }
    /// <summary>A small trend with no scale, for a tile.</summary>
    public static void Spark(IPainter p, string colour, PartState s, int i, double x, double y, double w, double h)
    {
        var vals = s.History.Select(r => i < r.V.Length ? r.V[i] : null).ToList(); var good = vals.OfType<double>().ToList(); if (good.Count == 0) return; double lo = good.Min(), d = good.Max() - lo; if (d == 0) d = 1;
        Runs(p, vals.Select((v, j) => (v == null, x + j / 240.0 * w, y + h - ((v ?? lo) - lo) / d * h)), colour, 1.5);
    }
}

/// <summary>Paints to an SVG picture, for tests, reports and web pages.</summary>
public class SvgPainter : ILightPainter
{
    readonly StringBuilder o = new(); int ids;
    static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture); static string Esc(string s) => System.Security.SecurityElement.Escape(s) ?? "";
    public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) => o.Append($"<rect x=\"{N(x)}\" y=\"{N(y)}\" width=\"{N(w)}\" height=\"{N(h)}\" rx=\"{N(r)}\" fill=\"{fill ?? "none"}\"{(stroke == null ? "" : $" stroke=\"{stroke}\" stroke-width=\"{N(sw)}\"")}/>");
    public void Head(double x, double y, double w, double h, double r, string fill) => o.Append($"<path d=\"M{N(x)} {N(y + h)}V{N(y + r)}a{N(r)} {N(r)} 0 0 1 {N(r)} {N(-r)}H{N(x + w - r)}a{N(r)} {N(r)} 0 0 1 {N(r)} {N(r)}V{N(y + h)}z\" fill=\"{fill}\"/>");
    public void Text(double x, double y, string s, double size, bool bold, string fill, int align = -1) => o.Append($"<text x=\"{N(x)}\" y=\"{N(y)}\" font-size=\"{N(size)}\" font-weight=\"{(bold ? 600 : 400)}\" fill=\"{fill}\" text-anchor=\"{(align < 0 ? "start" : align == 0 ? "middle" : "end")}\">{Esc(s)}</text>");
    public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) => o.Append($"<circle cx=\"{N(x)}\" cy=\"{N(y)}\" r=\"{N(r)}\" fill=\"{fill}\"{(stroke == null ? "" : $" stroke=\"{stroke}\" stroke-width=\"{N(sw)}\"")}/>");
    public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1) => o.Append($"<polygon points=\"{string.Join(" ", points.Select(q => N(q.X) + "," + N(q.Y)))}\" fill=\"{fill}\"{(stroke == null ? "" : $" stroke=\"{stroke}\" stroke-width=\"{N(sw)}\" stroke-linejoin=\"round\"")}/>");
    public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain) => o.Append($"<polyline points=\"{string.Join(" ", points.Select(q => N(q.X) + "," + N(q.Y)))}\" fill=\"none\" stroke=\"{stroke}\" stroke-width=\"{N(w)}\" stroke-linejoin=\"round\" stroke-linecap=\"{(style == LineStyle.Plain ? "round" : "butt")}\"{style switch { LineStyle.Moving => " stroke-dasharray=\"10 12\"", LineStyle.Dotted => " stroke-dasharray=\"3 5\"", _ => "" }}/>");
    public void Curve(Curve c, string stroke, double w, WireStyle style) => o.Append($"<path d=\"M{N(c.X1)} {N(c.Y1)}C{N(c.Ax)} {N(c.Ay)} {N(c.Bx)} {N(c.By)} {N(c.X2)} {N(c.Y2)}\" fill=\"none\" stroke=\"{stroke}\" stroke-width=\"{N(w)}\"{(style == WireStyle.Broken ? " stroke-dasharray=\"6 5\"" : "")}/>");
    // Light and see-through colours, for the plant view.
    static string Way(Outline w) { var s = new StringBuilder(); var d = w.D; for (var i = 0; i < d.Count;) { var n = d[i] switch { 0 or 1 => 2, 2 => 6, _ => 0 }; s.Append(d[i] switch { 0 => 'M', 1 => 'L', 2 => 'C', _ => 'z' }); for (var k = 1; k <= n; k++) s.Append(k > 1 ? " " : "").Append(N(d[i + k])); i += n + 1; } return s.ToString(); }
    static string See(string what, Hue c) => $" {what}=\"{c.Rgb}\"" + (c.Solid < 1 ? $" {what}-opacity=\"{c.Solid.ToString("0.###", CultureInfo.InvariantCulture)}\"" : "");
    string With(string what, Paint p)
    {
        if (p.Shade is not { } s) return See(what, p.Colour); var id = "g" + ++ids; var stops = string.Concat(s.Stops.Select(q => $"<stop offset=\"{N(q.At)}\"{See("stop-color", q.Colour).Replace("stop-color-opacity", "stop-opacity")}/>"));
        o.Append(s.R > 0 ? $"<radialGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" cx=\"{N(s.X1)}\" cy=\"{N(s.Y1)}\" r=\"{N(s.R)}\">{stops}</radialGradient>" : $"<linearGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" x1=\"{N(s.X1)}\" y1=\"{N(s.Y1)}\" x2=\"{N(s.X2)}\" y2=\"{N(s.Y2)}\">{stops}</linearGradient>"); return $" {what}=\"url(#{id})\"";
    }
    static string Edge(Hue? c, double w) => c is { } q ? See("stroke", q) + $" stroke-width=\"{N(w)}\" stroke-linejoin=\"round\"" : "";
    public void Fill(Outline w, Paint paint) { var f = With("fill", paint); o.Append($"<path d=\"{Way(w)}\"{f}/>"); }
    public void Stroke(Outline w, Paint paint, double width, double[]? dash = null, double off = 0, bool round = true) { var f = With("stroke", paint); o.Append($"<path d=\"{Way(w)}\" fill=\"none\"{f} stroke-width=\"{N(width)}\" stroke-linejoin=\"round\" stroke-linecap=\"{(round ? "round" : "butt")}\"{(dash == null ? "" : $" stroke-dasharray=\"{string.Join(" ", dash.Select(N))}\" stroke-dashoffset=\"{N(-off)}\"")}/>"); }
    public void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null) => o.Append($"<g transform=\"translate({N(x)} {N(y)}){(turn == 0 ? "" : $" rotate({N(turn * 180 / Math.PI)})")}{(sx == 1 && (sy ?? sx) == 1 ? "" : $" scale({N(sx)} {N(sy ?? sx)})")}\">");
    public void Clip(Outline w) => o.Append($"<clipPath id=\"c{++ids}\"><path d=\"{Way(w)}\"/></clipPath><g clip-path=\"url(#c{ids})\">"); public void Fade(double a) => o.Append($"<g opacity=\"{N(a)}\">"); public void Pop() => o.Append("</g>");
    public void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4) { var f = With("fill", fill); o.Append($"<circle cx=\"{N(x)}\" cy=\"{N(y)}\" r=\"{N(r)}\"{f}{Edge(stroke, sw)}/>"); }
    public void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1) { var f = With("fill", fill); o.Append($"<rect x=\"{N(x)}\" y=\"{N(y)}\" width=\"{N(w)}\" height=\"{N(h)}\" rx=\"{N(r)}\"{f}{Edge(stroke, sw)}/>"); }
    public void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1) => o.Append($"<polygon points=\"{string.Join(" ", points.Select(q => N(q.X) + "," + N(q.Y)))}\"{See("fill", fill)}{Edge(stroke, sw)}/>");
    public void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain) => Stroke(Outline.Way(points.ToArray()), stroke, w, style switch { LineStyle.Moving => [10, 12], LineStyle.Dotted => [3, 5], _ => null }, 0, style == LineStyle.Plain);
    public void Text(double x, double y, string s, double size, bool bold, Hue fill, int align = -1) => Text(x, y, s, size, bold, fill.Rgb, align);
    public string Finish((double X, double Y, double W, double H) box, string background, double margin = 24) => $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"{N(box.X - margin)} {N(box.Y - margin)} {N(box.W + 2 * margin)} {N(box.H + 2 * margin)}\" font-family=\"Inter, IBM Plex Sans, sans-serif\"><rect x=\"{N(box.X - margin)}\" y=\"{N(box.Y - margin)}\" width=\"100%\" height=\"100%\" fill=\"{background}\"/>{o}</svg>";
}
