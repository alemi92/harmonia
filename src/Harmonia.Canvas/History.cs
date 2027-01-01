using System.Globalization;
using System.Text;

namespace Harmonia.Canvas;

/// <summary>Something whose past can be looked at. The key is the one that its channel in Rapid SCADA has, such as "o:tank.0".</summary>
public sealed record Track(string Key, string Group, string Name, string Unit, double Digits, bool OnOff)
{
    /// <summary>Everything in a diagram that has a past: readings, what the rules work out, and whether each machine runs.</summary>
    public static List<Track> Of(Engine e)
    {
        var all = new List<Track>(); foreach (var it in e.Doc.View.Items) if (it.Run is > 0) { var key = "f:" + ((int)it.Run.Value).ToString(CultureInfo.InvariantCulture); if (!all.Exists(t => t.Key == key)) all.Add(new(key, "Machines", it.Label + " running", "", 0, true)); }
        foreach (var n in e.Doc.Nodes)
        {
            var k = e.KindOf(n); for (var p = 0; p < k.Out.Length; p++) if (k.Out[p].Type != PortType.Any) { var (unit, digits) = e.UnitOf(new(n.Id, p)); var bit = k.Out[p].Type == PortType.OnOff; all.Add(new($"o:{n.Id}.{p}", n.Kind is "reading" or "entry" or "number" && p == 0 || k.Own != null ? "Readings" : "Logic", e.NameOf(new(n.Id, p)), bit ? "" : unit, digits, bit)); }
        }
        string[] order = ["Readings", "Machines", "Logic"]; return [.. all.OrderBy(t => Array.IndexOf(order, t.Group))];
    }
    /// <summary>Its value now, or null when that isn't known.</summary>
    public double? Now(Engine e)
    {
        if (Key.StartsWith("f:")) return e.Doc.View.Items.Find(i => i.Run is { } r && (int)r == int.Parse(Key[2..], CultureInfo.InvariantCulture)) is { } it ? e.WatchOf(it).Ran : null;
        return Diagram.Parse(Key[2..]) is { } o ? e.Out(o.Node).ElementAtOrDefault(o.Port) : null;
    }
}

/// <summary>Keeps what a simulated plant did, as Rapid SCADA's archives do for a real one: every 5 seconds for two hours, and every minute for a week.</summary>
public sealed class Recorder
{
    sealed class Reel(double every, int most)
    {
        public readonly List<double> Times = []; public readonly Dictionary<string, List<double>> Values = []; double last = double.NegativeInfinity; readonly HashSet<string> was = [];
        public void Take(Engine e, List<Track> tracks)
        {
            // A short pulse between two notes still shows, because "on" is remembered until the next one.
            foreach (var t in tracks) if (t.OnOff && t.Now(e) == 1) was.Add(t.Key); if (e.Time - last < every && e.Time >= last) return; if (e.Time < last) { Times.Clear(); Values.Clear(); } last = e.Time;
            foreach (var t in tracks) { if (!Values.TryGetValue(t.Key, out var l)) Values[t.Key] = l = []; while (l.Count < Times.Count) l.Add(double.NaN); l.Add(was.Contains(t.Key) ? 1 : t.Now(e) ?? double.NaN); } Times.Add(e.Time); was.Clear();
            if (Times.Count > most + most / 8) { var n = Times.Count - most; Times.RemoveRange(0, n); foreach (var l in Values.Values) l.RemoveRange(0, Math.Min(n, l.Count)); }
        }
    }
    readonly Reel close = new(5, 1440), far = new(60, 10080); List<Track> tracks = []; object? of;
    /// <summary>To be called after each step of the simulation.</summary>
    /// <param name="shape">Anything that changes when the diagram does.</param>
    public void Take(Engine e, object shape) { if (!ReferenceEquals(of, shape)) { of = shape; tracks = Track.Of(e); } close.Take(e, tracks); far.Take(e, tracks); }
    public List<(double T, double? V)> Past(string key, double from, double to)
    {
        var all = new List<(double, double?)>(); var fine = to - from <= 7200; var edge = fine && close.Times.Count > 0 ? close.Times[0] : double.PositiveInfinity; Add(far, from, Math.Min(to, edge)); if (fine) Add(close, Math.Max(from, edge), to); return all;
        void Add(Reel r, double a, double b) { if (!r.Values.TryGetValue(key, out var l)) return; var k = r.Times.BinarySearch(a); if (k < 0) k = ~k; if (k > 0) k--; for (; k < r.Times.Count && r.Times[k] <= b; k++) if (all.Count == 0 || r.Times[k] > all[^1].Item1) all.Add((r.Times[k], k < l.Count && !double.IsNaN(l[k]) ? l[k] : null)); }
    }
}

/// <summary>The historian's chart: a lane for each unit, a strip for everything that is on or off, and one line of time under all of them.</summary>
public sealed class HistoryChart
{
    public sealed record Line(Track Track, int Colour, IReadOnlyList<(double T, double? V)> Points);
    public List<Line> Lines { get; } = []; public double From { get; set; } public double To { get; set; } = 1;
    /// <summary>The moment that a person points at.</summary>
    public double? At { get; set; }
    /// <summary>How a moment is written: short for the line of time, in full for the moment pointed at.</summary>
    public Func<double, bool, string> Clock { get; set; } = (t, full) => full ? Scene.Moment(t) : Scene.Clock(t);
    /// <summary>What to add to a time so that whole days start at 0.</summary>
    public double Shift { get; set; }

    static readonly string[] light = ["#0f5e8c", "#b4500a", "#5a3d8a", "#2b7a3d", "#a3195b", "#7a5a12", "#1f7a83", "#3f4b49"], dark = ["#6fbdf0", "#ffa65c", "#c3a6f5", "#7fd694", "#ff8fc0", "#e0c36a", "#6fd3da", "#c3ccc8"];
    public const int Most = 8; public static string ColourOf(int k, Palette C) => (C.Night ? dark : light)[k % Most];
    const double Left = 58, Right = 14, Foot = 26, Strip = 34, Head = 20;
    double Across(double t, double w) => Left + (t - From) / (To - From) * (w - Left - Right);
    /// <summary>The moment under a point of the chart.</summary>
    public double? TimeAt(double x, double w) => x >= Left && x <= w - Right && To > From ? From + (x - Left) / (w - Left - Right) * (To - From) : null;
    static double Nice(double span, int parts) { var raw = span / Math.Max(1, parts); if (!(raw > 0)) return 1; var ten = Math.Pow(10, Math.Floor(Math.Log10(raw))); var q = raw / ten; return ten * (q <= 1 ? 1 : q <= 2 ? 2 : q <= 5 ? 5 : 10); }
    static readonly double[] steps = [10, 30, 60, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400, 172800];
    public static double? ValueAt(IReadOnlyList<(double T, double? V)> points, double t) { int a = 0, b = points.Count - 1, hit = -1; while (a <= b) { var m = (a + b) / 2; if (points[m].T <= t) { hit = m; a = m + 1; } else b = m - 1; } return hit < 0 ? null : points[hit].V; }
    static string Say(Track t, double? v) => v is not { } x ? "no data" : t.OnOff ? x != 0 ? "on" : "off" : (Scene.Fmt(x, t.Digits) + " " + t.Unit).Trim();

    public void Draw(ILightPainter p, Palette C, double w, double h)
    {
        p.Rect(0, 0, w, h, 0, C.Ground); if (w < 160 || h < 120 || !(To > From)) return;
        var lanes = Lines.Where(l => !l.Track.OnOff).GroupBy(l => l.Track.Unit).ToList(); var bits = Lines.Where(l => l.Track.OnOff).ToList(); double y = 8, floor = h - Foot, room = Math.Max(0, floor - y - bits.Count * Strip), each = lanes.Count > 0 ? room / lanes.Count : 0;
        // The line of time. A new day gets a stronger line.
        var step = steps.FirstOrDefault(s => (To - From) / s <= Math.Max(2, (w - Left - Right) / 96), 604800); for (var t = Math.Ceiling((From + Shift) / step) * step - Shift; t <= To; t += step) { var x = Across(t, w); p.Line([(x, 8), (x, floor)], C.Grid, Math.Abs(Math.IEEERemainder(t + Shift, 86400)) < 1 ? 2 : 1); p.Text(x, h - 9, step >= 86400 ? Clock(t, true).Split(',')[0] : Clock(t, false), 11, false, C.Mute, 0); }
        foreach (var lane in lanes)
        {
            var all = lane.SelectMany(l => l.Points).Where(q => q.V != null && q.T >= From && q.T <= To).Select(q => q.V!.Value).ToList(); double lo = all.Count > 0 ? all.Min() : 0, hi = all.Count > 0 ? all.Max() : 1; if (lo >= 0 && lo < (hi - lo) * 0.6) lo = 0; 
            // What hardly changes is drawn as a line that hardly changes, and not blown up until the last digit fills the chart.
            var least = Math.Max(Math.Max(Math.Abs(hi), Math.Abs(lo)) * 0.02, 6 * Math.Pow(10, -lane.Max(l => l.Track.Digits))); if (hi - lo < least) { var pad = (least - (hi - lo)) / 2; var bare = lo >= 0; lo -= pad; hi += pad; if (bare && lo < 0) { hi -= lo; lo = 0; } }
            double top = y + Head + 4, bottom = y + each - 8; if (bottom - top < 20) { y += each; continue; } var by = Nice(hi - lo, (int)Math.Max(2, (bottom - top) / 38)); lo = Math.Floor(lo / by + 1e-9) * by; hi = Math.Ceiling(hi / by - 1e-9) * by; double Up(double v) => bottom - (v - lo) / (hi - lo) * (bottom - top); var digits = by >= 1 ? 0 : Math.Min(4, Math.Ceiling(-Math.Log10(by) - 1e-9));
            for (var v = lo; v <= hi + by / 2; v += by) { p.Line([(Left, Up(v)), (w - Right, Up(v))], C.Grid, 1); p.Text(Left - 8, Up(v) + 4, Scene.Fmt(Math.Abs(v) < by / 1000 ? 0 : v, digits), 11, false, C.Mute, 1); } Names(lane, y + 14, lane.Key); p.Clip(Outline.Box(Left, top - 3, w - Left - Right, bottom - top + 6)); foreach (var l in lane) Curve(l, Up); p.Pop(); y += each;
        }
        foreach (var l in bits)
        {
            Names([l], y + 13, ""); p.Rect(Left, y + 20, w - Left - Right, 9, 2, C.Grid); double? on = null; var last = From;
            foreach (var (t, v) in l.Points) { if (v == 1) { on ??= Math.Max(t, From); last = t; } else if (on is { } a) { if (t > From) Bar(a, Math.Min(t, To)); on = null; } } if (on is { } b) Bar(b, Math.Max(Math.Min(last, To), b)); y += Strip;
            void Bar(double a, double b) { double x1 = Across(a, w), x2 = Math.Max(Across(b, w), x1 + 1.5); p.Rect(x1, y + 20, Math.Min(x2, w - Right) - x1, 9, 1, ColourOf(l.Colour, C)); }
        }
        if (At is { } at && at >= From && at <= To) { var x = Across(at, w); p.Line([(x, 8), (x, floor)], C.Ink, 1); var s = Clock(at, true); var wide = Scene.Wide(s, 11) + 12; var mid = Math.Clamp(x, wide / 2, w - wide / 2); p.Rect(mid - wide / 2, h - 23, wide, 18, 3, C.Ink); p.Text(mid, h - 10, s, 11, true, C.Face, 0); }

        // Names and values stand above each lane, in the colour of their line.
        void Names(IEnumerable<Line> of, double at, string unit)
        {
            var x = Left + 4; if (unit != "") p.Text(Left - 8, at, unit, 11, true, C.Mute, 1);
            foreach (var l in of) { var v = Say(l.Track, At is { } t ? ValueAt(l.Points, t) : l.Points.Count > 0 ? l.Points[^1].V : null); var name = Scene.Fit(l.Track.Name, 210, 12); p.Rect(x, at - 9, 10, 10, 2, ColourOf(l.Colour, C)); p.Text(x + 15, at, name, 12, false, C.Ink); x += 15 + Scene.Wide(name, 12) * 0.92 + 7; p.Text(x, at, v, 12, true, C.Ink); x += Scene.Wide(v, 12) + 22; }
        }
        // More points than dots across: each column shows its lowest and its highest, so that no peak is lost.
        void Curve(Line l, Func<double, double> up)
        {
            var run = new List<(double X, double Y)>(); var col = double.NaN; double lo = 0, hi = 0, end = 0; var c = Hue.Of(ColourOf(l.Colour, C));
            void Column() { if (double.IsNaN(col)) return; if (hi - lo > 1e-12) { run.Add((col, up(lo))); run.Add((col, up(hi))); } run.Add((col, up(end))); col = double.NaN; }
            void Break() { Column(); if (run.Count > 1) p.Line(run.ToArray(), c, 1.8); else if (run.Count == 1) p.Dot(run[0].X, run[0].Y, 1.6, (Paint)c); run.Clear(); }
            foreach (var (t, v) in l.Points) { if (v is not { } z) { Break(); continue; } var x = Math.Round(Across(t, w)); if (x != col) { Column(); col = x; lo = hi = z; } lo = Math.Min(lo, z); hi = Math.Max(hi, z); end = z; } Break();
        }
    }

    /// <summary>The lines as a table that a spreadsheet can open: one row for each moment, one column for each line. An empty cell means that the value wasn't known.</summary>
    public string Table(Func<double, string> when)
    {
        static string Cell(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; var t = new StringBuilder(); t.Append("Time"); foreach (var l in Lines) t.Append(',').Append(Cell(l.Track.Name + (l.Track.Unit == "" ? "" : $" ({l.Track.Unit})"))); t.Append("\r\n"); var at = new int[Lines.Count];
        foreach (var moment in Lines.SelectMany(l => l.Points.Select(q => q.T)).Where(q => q >= From && q <= To).Distinct().Order())
        {
            t.Append(Cell(when(moment))); for (var k = 0; k < Lines.Count; k++) { var q = Lines[k].Points; while (at[k] < q.Count && q[at[k]].T < moment) at[k]++; t.Append(','); if (at[k] < q.Count && q[at[k]].T == moment && q[at[k]].V is { } v) t.Append(v.ToString("0.######", CultureInfo.InvariantCulture)); } t.Append("\r\n");
        }
        return t.ToString();
    }
}
