using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

/// <summary>Passes the canvas's few drawing calls to Avalonia.</summary>
sealed class AvaloniaPainter(DrawingContext ctx, double flow = 0) : IPainter
{
    static readonly Dictionary<string, IBrush> brushes = []; static readonly Typeface plain = new("fonts:Inter#Inter"), bold = new("fonts:Inter#Inter", FontStyle.Normal, FontWeight.SemiBold);
    static readonly DashStyle broken = new([3, 2.5], 0), live = new([3.4, 2.4], 0);
    public static IBrush Brush(string colour) { if (!brushes.TryGetValue(colour, out var b)) brushes[colour] = b = new SolidColorBrush(Color.Parse(colour)).ToImmutable(); return b; }

    public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) =>
        ctx.DrawRectangle(fill == null ? null : Brush(fill), stroke == null ? null : new Pen(Brush(stroke), sw), new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), r, r);
    public void Head(double x, double y, double w, double h, double r, string fill) => ctx.DrawRectangle(Brush(fill), null, new RoundedRect(new Rect(x, y, w, h), r, r, 0, 0));
    public void Text(double x, double y, string s, double size, bool heavy, string fill, int align = -1)
    {
        if (s == "") return; var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, heavy ? bold : plain, size, Brush(fill));
        ctx.DrawText(t, new Point(align < 0 ? x : align == 0 ? x - t.Width / 2 : x - t.Width, y - t.Baseline));
    }
    public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) => ctx.DrawEllipse(Brush(fill), stroke == null ? null : new Pen(Brush(stroke), sw), new Point(x, y), r, r);
    public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(points[0].X, points[0].Y), true); foreach (var p in points.Skip(1)) c.LineTo(new Point(p.X, p.Y)); c.EndFigure(true); }
        ctx.DrawGeometry(Brush(fill), stroke == null ? null : new Pen(Brush(stroke), sw, lineJoin: PenLineJoin.Round), g);
    }
    public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(points[0].X, points[0].Y), false); foreach (var p in points.Skip(1)) c.LineTo(new Point(p.X, p.Y)); c.EndFigure(false); }
        ctx.DrawGeometry(null, new Pen(Brush(stroke), w, style switch { LineStyle.Moving => new DashStyle([10 / w, 12 / w], -(flow % 22) / w), LineStyle.Dotted => new DashStyle([3 / w, 5 / w], 0), _ => null }, style == LineStyle.Plain ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round), g); // dashes are counted in line widths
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
    protected abstract (double X, double Y, double W, double H)? Extent(); protected abstract void Paint(DrawingContext ctx); protected abstract bool Dots { get; }

    public void FitAll()
    {
        if (Extent() is not { } b) return; double w = Bounds.Width > 0 ? Bounds.Width : 1100, h = Bounds.Height > 0 ? Bounds.Height : 700;
        zoom = Math.Clamp(Math.Min(w / (b.W + 60), h / (b.H + 60)), 0.4, 1.4); vx = (w - b.W * zoom) / 2 - b.X * zoom; vy = (h - b.H * zoom) / 2 - b.Y * zoom; InvalidateVisual();
    }
    bool waiting;
    /// <summary>Fits once the sheet has a size, since a hidden one has none.</summary>
    protected void FitSoon() { waiting = Bounds.Width <= 0; FitAll(); }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (waiting && Bounds.Width > 0) { waiting = false; FitAll(); } }
    public (double X, double Y) Middle() => Bounds.Width > 0 || Extent() is not { } b ? ((Bounds.Width / 2 - vx) / zoom, (Bounds.Height / 2 - vy) / zoom) : (b.X + b.W / 2, b.Y + b.H / 2);
    public void Centre(double x, double y) { zoom = Math.Max(zoom, 0.8); vx = Bounds.Width / 2 - x * zoom; vy = Bounds.Height / 2 - y * zoom; InvalidateVisual(); }

    /// <summary>Moves the sheet just far enough to show a part that would otherwise lie outside it, and zooms out if it's too big.</summary>
    public void Reveal(double x, double y, double w, double h)
    {
        const double edge = 24; if (Bounds.Width <= 0) return; if ((w * zoom + 2 * edge > Bounds.Width) || h * zoom + 2 * edge > Bounds.Height) zoom = Math.Max(0.2, Math.Min((Bounds.Width - 2 * edge) / w, (Bounds.Height - 2 * edge) / h));
        vx += Math.Min(0, Bounds.Width - edge - (vx + (x + w) * zoom)); vx += Math.Max(0, edge - (vx + x * zoom)); vy += Math.Min(0, Bounds.Height - edge - (vy + (y + h) * zoom)); vy += Math.Max(0, edge - (vy + y * zoom)); InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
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
        base.OnPointerWheelChanged(e); var at = e.GetPosition(this); var z = Math.Clamp(zoom * Math.Exp(e.Delta.Y * 0.14), 0.2, 2.5); var q = z / zoom; vx = at.X - (at.X - vx) * q; vy = at.Y - (at.Y - vy) * q; zoom = z; InvalidateVisual(); e.Handled = true;
    }
    protected static (int X, int Y) Arrow(Key k) => k switch { Key.Left => (-8, 0), Key.Right => (8, 0), Key.Up => (0, -8), Key.Down => (0, 8), _ => (0, 0) };
}

/// <summary>The rules: drag parts, pull wires, slide numbers. All of the drawing and hit testing is in Scene.</summary>
public class CanvasView(Catalog cat) : Board
{
    public Scene? Scene { get; private set; }
    Node? held; string before = ""; bool kept, fromOutput; End pullEnd;
    public void Show(Scene scene) { Scene = scene; drag = ""; FitSoon(); }
    protected override (double X, double Y, double W, double H)? Extent() => Scene?.Bounds(); protected override bool Dots => true;
    protected override void Paint(DrawingContext ctx) => Scene!.Draw(new AvaloniaPainter(ctx), Colours);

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

/// <summary>The plant: equipment and pipes. Everything stays put until Arranging is on.</summary>
public class PlantBoard : Board
{
    public PlantView? View { get; private set; }
    PlantItem? held; string from = "";
    public void Show(PlantView view) { View = view; drag = ""; FitSoon(); }
    protected override (double X, double Y, double W, double H)? Extent() => View?.Bounds(); protected override bool Dots => View!.Arranging;
    protected override void Paint(DrawingContext ctx) { var now = (double)Environment.TickCount64; View!.Draw(new AvaloniaPainter(ctx, now / 45), Colours, now); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); if (View is not { } v) return; Focus(); e.Pointer.Capture(this); var at = e.GetPosition(this); var p = Spot(at);
        var hit = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? v.HitTest(p.X, p.Y) : new PlantHit(PlantHitKind.None); v.SelectedPipe = null;
        switch (hit.What)
        {
            case PlantHitKind.None: v.Selected = null; drag = "view"; grab = new Point(at.X - vx, at.Y - vy); break;
            case PlantHitKind.Button: if (v.Ready(hit.Item!) && v.Engine.Find(hit.Item!.Node) is { } n) { if (n.Kind == "entry") v.Selected = hit.Item.Id; Push(n); } break;
            case PlantHitKind.Pipe: v.Selected = null; v.SelectedPipe = hit.Pipe; break;
            case PlantHitKind.Side: drag = "pipe"; held = hit.Item; from = $"{hit.Item!.Id}.{hit.Side}"; v.Pull = (from, p.X, p.Y); break;
            case PlantHitKind.Item: v.Selected = hit.Item!.Id; if (v.Arranging) { drag = "item"; held = hit.Item; moved = false; grab = new Point(p.X - held.X, p.Y - held.Y); } break;
        }
        HasPicked(); InvalidateVisual(); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (View is not { } v) return; var at = e.GetPosition(this); var p = Spot(at);
        switch (drag)
        {
            case "view": vx = at.X - grab.X; vy = at.Y - grab.Y; break;
            case "item": if (!moved) { WillChange(); moved = true; } held!.X = Snap(p.X - grab.X); held.Y = Snap(p.Y - grab.Y); break;
            case "pipe": v.Pull = (from, p.X, p.Y); break;
            default: Cursor = new Cursor(v.HitTest(p.X, p.Y).What switch { PlantHitKind.None => StandardCursorType.Arrow, PlantHitKind.Side => StandardCursorType.Cross, PlantHitKind.Item when v.Arranging => StandardCursorType.SizeAll, _ => StandardCursorType.Hand }); return;
        }
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); if (View is not { } v) return; var was = drag; drag = ""; e.Pointer.Capture(null);
        if (was == "pipe")
        {
            v.Pull = null; var p = Spot(e.GetPosition(this)); var hit = v.HitTest(p.X, p.Y);
            if (hit is { What: PlantHitKind.Side, Item: { } to } && to != held)
            {
                WillChange(); var pipe = new PlantPipe { From = from, To = $"{to.Id}.{hit.Side}", Flow = new[] { held!, to }.Where(i => PlantView.IsMachine(i.Type)).Select(i => i.Id).ToList() }; v.Engine.Doc.View.Pipes.Add(pipe); v.Selected = null; v.SelectedPipe = pipe; HasPicked();
            }
            else Say("Drop it on another blue dot to join the two.");
        }
        InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (View is not { } v) return; var it = v.Engine.Doc.View.Find(v.Selected); var (dx, dy) = Arrow(e.Key);
        if ((dx, dy) != (0, 0)) { if (it != null && v.Arranging) { WillChange(); it.X += dx; it.Y += dy; } else { vx -= dx * 5; vy -= dy * 5; } }
        else if (e.Key is Key.Delete or Key.Back && v.Arranging) RemovePicked(); else if (e.Key == Key.Escape) { v.Selected = null; v.SelectedPipe = null; HasPicked(); } else return;
        InvalidateVisual(); e.Handled = true;
    }
    public void RemovePicked()
    {
        if (View is not { } v) return; var d = v.Engine.Doc;
        if (v.SelectedPipe is { } p) { WillChange(); d.View.Pipes.Remove(p); v.SelectedPipe = null; }
        else if (d.View.Find(v.Selected) is { } it) { WillChange(); if (it is { Type: "own", Node: { } node }) d.Remove(node); else d.View.Remove(i => i == it); v.Selected = null; } else return;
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
