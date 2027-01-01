using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

/// <summary>Passes the canvas's few drawing calls to Avalonia.</summary>
sealed class AvaloniaPainter(DrawingContext ctx) : ILightPainter
{
    static readonly Dictionary<string, IImmutableBrush> brushes = []; static readonly Dictionary<uint, IImmutableBrush> hues = []; static readonly Typeface plain = new("fonts:Inter#Inter"), bold = new("fonts:Inter#Inter", FontStyle.Normal, FontWeight.SemiBold);
    static readonly DashStyle broken = new([3, 2.5], 0), live = new([3.4, 2.4], 0);
    public static IImmutableBrush Brush(string colour) { if (!brushes.TryGetValue(colour, out var b)) brushes[colour] = b = new SolidColorBrush(Color.Parse(colour)).ToImmutable(); return b; }
    // A light that comes on goes through many colours. Only so many are kept.
    static IImmutableBrush Brush(Hue c) { if (hues.TryGetValue(c.Value, out var b)) return b; if (hues.Count > 4000) hues.Clear(); return hues[c.Value] = new ImmutableSolidColorBrush(Color.FromUInt32(c.Argb)); }
    static IImmutableBrush Brush(Paint p)
    {
        if (p.Shade is not { } s) return Brush(p.Colour); var stops = Array.ConvertAll(s.Stops, q => new ImmutableGradientStop(q.At, Color.FromUInt32(q.Colour.Argb))); RelativePoint a = new(s.X1, s.Y1, RelativeUnit.Absolute), b = new(s.X2, s.Y2, RelativeUnit.Absolute); var r = new RelativeScalar(s.R, RelativeUnit.Absolute);
        return s.R > 0 ? new ImmutableRadialGradientBrush(stops, center: a, gradientOrigin: a, radiusX: r, radiusY: r) : new ImmutableLinearGradientBrush(stops, startPoint: a, endPoint: b);
    }
    static ImmutablePen? Pen(Hue? c, double w) => c is { } h ? new ImmutablePen(Brush(h), w, null, PenLineCap.Flat, PenLineJoin.Round) : null;
    // A shape is made once, and kept with its outline.
    static Geometry Shape(Outline o)
    {
        if (o.Kept is Geometry g) return g; var made = new StreamGeometry(); var d = o.D; using (var c = made.Open())
        {
            var open = false; for (var i = 0; i < d.Count;)
                switch (d[i])
                {
                    case 0: if (open) c.EndFigure(false); c.BeginFigure(new Point(d[i + 1], d[i + 2]), true); open = true; i += 3; break;
                    case 1: c.LineTo(new Point(d[i + 1], d[i + 2])); i += 3; break;
                    case 2: c.CubicBezierTo(new Point(d[i + 1], d[i + 2]), new Point(d[i + 3], d[i + 4]), new Point(d[i + 5], d[i + 6])); i += 7; break;
                    default: c.EndFigure(true); open = false; i++; break;
                }
            if (open) c.EndFigure(false);
        }
        o.Kept = made; return made;
    }
    readonly Stack<DrawingContext.PushedState> pushed = new();
    public void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null) => pushed.Push(ctx.PushTransform(Matrix.CreateScale(sx, sy ?? sx) * Matrix.CreateRotation(turn) * Matrix.CreateTranslation(x, y)));
    public void Clip(Outline o) => pushed.Push(ctx.PushGeometryClip(Shape(o))); public void Fade(double a) => pushed.Push(ctx.PushOpacity(a)); public void Pop() => pushed.Pop().Dispose();
    public void Fill(Outline o, Paint paint) => ctx.DrawGeometry(Brush(paint), null, Shape(o));
    public void Stroke(Outline o, Paint paint, double w, double[]? dash = null, double off = 0, bool round = true)
    {
        // Dashes are counted in line widths, and how far they moved only matters within one round of the pattern.
        ImmutableDashStyle? style = null; if (dash != null) { var all = dash.Sum(); style = new(dash.Select(d => d / w), -(off % all) / w); }
        ctx.DrawGeometry(null, new ImmutablePen(Brush(paint), w, style, round ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round), Shape(o));
    }

    public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) =>
        ctx.DrawRectangle(fill == null ? null : Brush(fill), stroke == null ? null : new Pen(Brush(stroke), sw), new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), r, r);
    public void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1) => ctx.DrawRectangle(Brush(fill), Pen(stroke, sw), new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), r, r);
    public void Head(double x, double y, double w, double h, double r, string fill) => ctx.DrawRectangle(Brush(fill), null, new RoundedRect(new Rect(x, y, w, h), r, r, 0, 0));
    public void Text(double x, double y, string s, double size, bool heavy, string fill, int align = -1) => Text(x, y, s, size, heavy, Hue.Of(fill), align);
    public void Text(double x, double y, string s, double size, bool heavy, Hue fill, int align = -1)
    {
        if (s == "") return; var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, heavy ? bold : plain, size, Brush(fill));
        ctx.DrawText(t, new Point(align < 0 ? x : align == 0 ? x - t.Width / 2 : x - t.Width, y - t.Baseline));
    }
    public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) => ctx.DrawEllipse(Brush(fill), stroke == null ? null : new Pen(Brush(stroke), sw), new Point(x, y), r, r);
    public void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4) => ctx.DrawEllipse(Brush(fill), Pen(stroke, sw), new Point(x, y), r, r);
    public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1) => Poly(points, Hue.Of(fill), stroke == null ? (Hue?)null : Hue.Of(stroke), sw);
    public void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(points[0].X, points[0].Y), true); foreach (var p in points.Skip(1)) c.LineTo(new Point(p.X, p.Y)); c.EndFigure(true); }
        ctx.DrawGeometry(Brush(fill), Pen(stroke, sw), g);
    }
    public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain) => Line(points, Hue.Of(stroke), w, style);
    public void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(points[0].X, points[0].Y), false); foreach (var p in points.Skip(1)) c.LineTo(new Point(p.X, p.Y)); c.EndFigure(false); }
        ctx.DrawGeometry(null, new Pen(Brush(stroke), w, style switch { LineStyle.Moving => new DashStyle([10 / w, 12 / w], 0), LineStyle.Dotted => new DashStyle([3 / w, 5 / w], 0), _ => null }, style == LineStyle.Plain ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round), g); // dashes are counted in line widths
    }
    public void Curve(Curve q, string stroke, double w, WireStyle style)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(q.X1, q.Y1), false); c.CubicBezierTo(new Point(q.Ax, q.Ay), new Point(q.Bx, q.By), new Point(q.X2, q.Y2)); c.EndFigure(false); }
        ctx.DrawGeometry(null, new Pen(Brush(stroke), w, style switch { WireStyle.Broken => broken, WireStyle.Live => live, _ => null }), g);
    }
}

/// <summary>A sheet that can be moved and zoomed, with dots behind it.</summary>
public abstract class Board : Control
{
    public Palette Colours { get; set; } = Palette.Light;
    /// <summary>Raised before a change, so that it can be undone.</summary>
    public event Action? Changing;
    /// <summary>Raised after parts, wires or pipes change.</summary>
    public event Action? Changed;
    public event Action? Picked;
    public event Action<Node>? Pushed;
    public event Action<string>? Said;
    protected void WillChange() => Changing?.Invoke(); protected void HasChanged() => Changed?.Invoke(); protected void HasPicked() => Picked?.Invoke(); protected void Push(Node n) => Pushed?.Invoke(n); protected void Say(string s) => Said?.Invoke(s);

    protected double vx, vy, zoom = 1; protected string drag = ""; protected Point grab; protected bool moved;
    protected Board() { Focusable = true; ClipToBounds = true; }
    /// <summary>How much of an empty sheet to show.</summary>
    protected static readonly (double X, double Y, double W, double H) Bare = (-540, -320, 1080, 640);
    protected abstract (double X, double Y, double W, double H)? Extent(); protected abstract void Paint(DrawingContext ctx); protected abstract bool Dots { get; }

    public void FitAll()
    {
        if (Extent() is not { } b) return; double w = Bounds.Width > 0 ? Bounds.Width : 1100, h = Bounds.Height > 0 ? Bounds.Height : 700;
        zoom = Math.Clamp(Math.Min(w / (b.W + 60), h / (b.H + 60)), 0.4, 1.4); vx = (w - b.W * zoom) / 2 - b.X * zoom; vy = (h - b.H * zoom) / 2 - b.Y * zoom; Redraw();
    }
    /// <summary>Paints the whole sheet again, after it moved or changed its colours.</summary>
    public virtual void Redraw() => InvalidateVisual();
    bool waiting;
    /// <summary>Fits once the sheet has a size, since a hidden one has none.</summary>
    protected void FitSoon() { waiting = Bounds.Width <= 0; FitAll(); }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (waiting && Bounds.Width > 0) { waiting = false; FitAll(); } }
    public (double X, double Y) Middle() => Bounds.Width > 0 || Extent() is not { } b ? ((Bounds.Width / 2 - vx) / zoom, (Bounds.Height / 2 - vy) / zoom) : (b.X + b.W / 2, b.Y + b.H / 2);
    /// <summary>The spot on the sheet under a point of this control, or null when the point lies outside it.</summary>
    public (double X, double Y)? Under(Point p) => new Rect(Bounds.Size).Contains(p) && IsEffectivelyVisible ? (Spot(p).X, Spot(p).Y) : null;
    /// <summary>What a person is carrying here from the ribbon, and where it would land. Null when nothing is.</summary>
    public (string What, (double X, double Y) At)? Carried { get; private set; }
    public void Carry(string? what, (double X, double Y)? at) { Carried = what != null && at is { } p ? (what, p) : null; ShowCarried(); }
    protected virtual void ShowCarried() => InvalidateVisual();
    public void Centre(double x, double y) { zoom = Math.Max(zoom, 0.8); vx = Bounds.Width / 2 - x * zoom; vy = Bounds.Height / 2 - y * zoom; Redraw(); }

    /// <summary>Moves the sheet just far enough to show a part that would otherwise lie outside it, and zooms out if it's too big.</summary>
    public void Reveal(double x, double y, double w, double h)
    {
        const double edge = 24; if (Bounds.Width <= 0) return; if ((w * zoom + 2 * edge > Bounds.Width) || h * zoom + 2 * edge > Bounds.Height) zoom = Math.Max(0.2, Math.Min((Bounds.Width - 2 * edge) / w, (Bounds.Height - 2 * edge) / h));
        vx += Math.Min(0, Bounds.Width - edge - (vx + (x + w) * zoom)); vx += Math.Max(0, edge - (vx + x * zoom)); vy += Math.Min(0, Bounds.Height - edge - (vy + (y + h) * zoom)); vy += Math.Max(0, edge - (vy + y * zoom)); Redraw();
    }

    public override void Render(DrawingContext ctx) => Sheet(ctx);
    /// <summary>The empty sheet, and on it what doesn't have a layer of its own.</summary>
    protected void Sheet(DrawingContext ctx)
    {
        ctx.DrawRectangle(AvaloniaPainter.Brush(Colours.Canvas), null, new Rect(Bounds.Size)); if (Extent() == null) return;
        var step = 24 * zoom; var dot = AvaloniaPainter.Brush(Colours.Dots); if (Dots && step > 9) for (var x = Mod(vx, step); x < Bounds.Width; x += step) for (var y = Mod(vy, step); y < Bounds.Height; y += step) ctx.DrawRectangle(dot, null, new Rect(x - 1, y - 1, 2, 2));
        using (ctx.PushTransform(new Matrix(zoom, 0, 0, zoom, vx, vy))) Paint(ctx);
    }
    static double Mod(double a, double b) => (a % b + b) % b;
    protected Point Spot(Point p) => new((p.X - vx) / zoom, (p.Y - vy) / zoom);
    protected static double Snap(double v) => Math.Round(v / 4) * 4;
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); var at = e.GetPosition(this); var z = Math.Clamp(zoom * Math.Exp(e.Delta.Y * 0.14), 0.2, 2.5); var q = z / zoom; vx = at.X - (at.X - vx) * q; vy = at.Y - (at.Y - vy) * q; zoom = z; Redraw(); e.Handled = true;
    }
    protected static (int X, int Y) Arrow(Key k) => k switch { Key.Left => (-8, 0), Key.Right => (8, 0), Key.Up => (0, -8), Key.Down => (0, 8), _ => (0, 0) };
}

/// <summary>The rules: drag parts, pull wires, slide numbers. All of the drawing and hit testing is in Scene.</summary>
public class CanvasView(Catalog cat) : Board
{
    public Scene? Scene { get; private set; }
    Node? held; string before = ""; bool kept, fromOutput; End pullEnd;
    public void Show(Scene scene) { Scene = scene; drag = ""; FitSoon(); }
    protected override (double X, double Y, double W, double H)? Extent() => Scene is not { } s ? null : s.Engine.Doc.Nodes.Count == 0 ? Bare : s.Bounds(); protected override bool Dots => true;
    protected override void Paint(DrawingContext ctx)
    {
        var p = new AvaloniaPainter(ctx); Scene!.Draw(p, Colours); if (Carried is not { } c || !Scene.Engine.Parts.Kinds.TryGetValue(c.What, out var k)) return;
        p.Push(c.At.X - k.Width / 2, c.At.Y - k.Height / 2); p.Fade(0.7); p.Rect(0, 0, k.Width, k.Height, 5, Colours.Face, Colours.Pick, 2); p.Head(0, 0, k.Width, 26, 5, Colours.Group(k.Group)); p.Text(10, 18, k.Name, 13, true, Colours.OnHead); p.Pop(); p.Pop();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); if (Scene is not { } s) return; Focus(); e.Pointer.Capture(this); var at = e.GetPosition(this); var p = Spot(at);
        var hit = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? s.HitTest(p.X, p.Y) : new Hit(HitKind.None); s.SelectedWire = null;
        switch (hit.What)
        {
            case HitKind.None: s.Selected = null; s.Group.Clear(); drag = "view"; grab = new Point(at.X - vx, at.Y - vy); break;
            case HitKind.Wire: s.Selected = null; s.SelectedWire = hit.Wire; break;
            case HitKind.Button: Push(hit.Node!); break;
            case HitKind.Slider: if (s.Engine.Following) before = hit.Node!["value"]; else WillChange(); s.Selected = hit.Node!.Id; held = hit.Node; drag = "slide"; s.Sliding = held.Id; s.Slide(held, p.X); break;
            case HitKind.Output: StartPull(new End(hit.Node!.Id, hit.Port), true, false, p); break;
            case HitKind.Input:
                var end = new End(hit.Node!.Id, hit.Port);
                if (s.Engine.Doc.Wires.Find(w => w.To == end) is { } old) { WillChange(); s.Engine.Doc.Wires.Remove(old); HasChanged(); StartPull(old.From, true, true, p); } else StartPull(end, false, false, p);
                break;
            case HitKind.Node when e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                if (s.Group.Count == 0 && s.Selected is { } first) s.Group.Add(first); if (!s.Group.Remove(hit.Node!.Id)) s.Group.Add(hit.Node.Id); s.Selected = null; break;
            case HitKind.Node:
                s.Group.Clear(); held = hit.Node!; s.Selected = held.Id; drag = "part"; moved = false; grab = new Point(p.X - held.X, p.Y - held.Y); var all = s.Engine.Doc.Nodes; all.Remove(held); all.Add(held); break;
        }
        HasPicked(); InvalidateVisual(); e.Handled = true;
    }
    void StartPull(End end, bool output, bool already, Point p) { drag = "wire"; pullEnd = end; fromOutput = output; kept = already; Scene!.Pull = (end, output, p.X, p.Y); }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (Scene is not { } s) return; var at = e.GetPosition(this); var p = Spot(at);
        switch (drag)
        {
            case "view": vx = at.X - grab.X; vy = at.Y - grab.Y; break;
            case "part": if (!moved) { WillChange(); moved = true; } held!.X = Snap(p.X - grab.X); held.Y = Snap(p.Y - grab.Y); break;
            case "slide": s.Slide(held!, p.X); break;
            case "wire": s.Pull = (pullEnd, fromOutput, p.X, p.Y); break;
            default: Cursor = new Cursor(s.HitTest(p.X, p.Y).What switch { HitKind.None => StandardCursorType.Arrow, HitKind.Node => StandardCursorType.SizeAll, HitKind.Input or HitKind.Output => StandardCursorType.Cross, _ => StandardCursorType.Hand }); return;
        }
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); if (Scene is not { } s) return; var was = drag; drag = ""; e.Pointer.Capture(null);
        if (was == "wire")
        {
            s.Pull = null; var p = Spot(e.GetPosition(this)); var hit = s.HitTest(p.X, p.Y);
            if (hit.What == (fromOutput ? HitKind.Input : HitKind.Output))
            {
                var other = new End(hit.Node!.Id, hit.Port); var (a, b) = fromOutput ? (pullEnd, other) : (other, pullEnd); var why = Safety.WhyNotJoin(s.Engine.Doc, cat, a, b);
                if (why != null) Say(why); else { if (!kept) WillChange(); s.Engine.Doc.Join(a, b); HasChanged(); }
            }
        }
        if (was == "slide")
        {
            s.Sliding = null;
            // On a live site the slider sends an order, and shows the plant's value again. It doesn't change the diagram.
            if (s.Engine.Following && held is { } n) { var asked = n.Num("value"); n.Set["value"] = before; if (s.Engine.Operate(new(Do.Set, n.Id, asked)) is { } no) Say(no); else Say("Sent. Waiting for the plant's answer."); }
            HasPicked();
        } InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (Scene is not { } s) return; var n = s.Engine.Doc.Find(s.Selected); var (dx, dy) = Arrow(e.Key);
        if ((dx, dy) != (0, 0)) { if (n != null) { WillChange(); n.X += dx; n.Y += dy; } else { vx -= dx * 5; vy -= dy * 5; } }
        else if (e.Key is Key.Delete or Key.Back) RemovePicked(); else if (e.Key == Key.Escape) { s.Group.Clear(); s.Selected = null; s.SelectedWire = null; HasPicked(); }
        else if (e.Key is Key.Enter or Key.Space && n != null && s.ButtonOf(n) != null) Push(n); else return;
        InvalidateVisual(); e.Handled = true;
    }
    public void RemovePicked()
    {
        if (Scene is not { } s) return; var d = s.Engine.Doc;
        if (s.SelectedWire is { } w) { WillChange(); d.Wires.Remove(w); s.SelectedWire = null; } else if (s.Selected is { } id) { WillChange(); d.Remove(id); s.Selected = null; } else return;
        HasChanged(); HasPicked(); InvalidateVisual();
    }
}

/// <summary>One operator screen, alone in a window that can go on another monitor.</summary>
public class ScreenWindow : Window
{
    sealed class Face(Scene scene, string id, Func<Palette> colours) : Control { public override void Render(DrawingContext ctx) { if (scene.Engine.Doc.Find(id) is { } n) scene.DrawScreen(new AvaloniaPainter(ctx), colours(), n, Bounds.Width, Bounds.Height); } }
    readonly Face face;
    public ScreenWindow(Scene scene, Node n, Func<Palette> colours) { Title = n.Title; Width = 1180; Height = 680; Content = face = new Face(scene, n.Id, colours); }
    public void Refresh() => face.InvalidateVisual();
}
