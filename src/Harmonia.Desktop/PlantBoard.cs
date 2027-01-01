using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

/// <summary>The plant: equipment and pipes. Everything stays put until Arranging is on.
/// The picture lies in layers: the metal that never moves, kept as a finished picture, and above it each pipe, each moving part, the words and the alarm marks, each by itself. So a turning pump costs no more than the pump.</summary>
public class PlantBoard : Board
{
    /// <summary>One layer. It catches no clicks.</summary>
    sealed class Layer : Control { readonly Action<DrawingContext> paint; public Layer(Action<DrawingContext> paint) { this.paint = paint; IsHitTestVisible = false; } public override void Render(DrawingContext ctx) => paint(ctx); }

    public PlantView? View { get; private set; }
    /// <summary>False while a simulation is paused or a live site can't be reached. Then nothing moves.</summary>
    public Func<bool> Running { get; set; } = () => true;
    /// <summary>True when a person or the computer's own settings ask for less movement.</summary>
    public Func<bool> Less { get; set; } = () => false;
    Stage? stage; Layer? back, carried; readonly BitmapCache cache = new(); readonly Dictionary<PlantPipe, Layer> pipes = []; readonly Dictionary<PlantItem, (Layer Live, Layer Words, Layer Marks)> items = []; readonly List<object> shown = [];
    static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    readonly Governor governor = new(); double painted, heeded; TimeSpan used; bool asked, fresh; internal long Pictures { get; private set; }
    /// <summary>For measuring only: this many pictures a second, whatever they cost.</summary>
    internal int? Fixed; internal int Rate => Fixed ?? governor.Rate; internal Stage? Stage => stage;
    PlantItem? held; string from = "";

    public void Show(PlantView view) { View = view; drag = ""; stage = new(view); Lay(); FitSoon(); }
    protected override (double X, double Y, double W, double H)? Extent() => View is not { } v ? null : v.Engine.Doc.View.Items.Count == 0 ? Bare : v.Bounds(); protected override bool Dots => View!.Arranging; protected override void Paint(DrawingContext ctx) { }
    public override void Redraw() { if (View == null) return; stage!.Forget(); Look(true); }

    // The layer at the back paints the sheet too. What is left here can't be seen, but it catches the clicks.
    public override void Render(DrawingContext ctx) => ctx.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Redraw(); }

    // One layer for each thing on the plant, back to front.
    void Lay()
    {
        VisualChildren.Clear(); pipes.Clear(); items.Clear(); shown.Clear(); if (View is not { } v) return; var screen = v.Engine.Doc.View; var m = stage!.Motion;
        Layer On(Action<AvaloniaPainter> draw) => new(ctx => { using (ctx.PushTransform(new Matrix(zoom, 0, 0, zoom, vx, vy))) draw(new AvaloniaPainter(ctx)); });
        // The finished picture is as large as the sheet, with no gap in it. Then it's copied dot by dot. Any other size would be stretched a little each time, which is slow and takes the sharpness away.
        back = new(ctx => { using (ctx.PushClip(new Rect(Bounds.Size))) { Sheet(ctx); using (ctx.PushTransform(new Matrix(zoom, 0, 0, zoom, vx, vy))) v.Back(new AvaloniaPainter(ctx), Colours); } }) { ClipToBounds = true, CacheMode = cache }; foreach (var q in screen.Pipes) pipes[q] = On(p => v.PipeLive(p, Colours, q, m)); foreach (var it in screen.Items) items[it] = (On(p => v.Live(p, Colours, it, m)), On(p => v.Words(p, Colours, it)), On(p => v.Marks(p, Colours, it, m, painted)));
        VisualChildren.Add(back); VisualChildren.AddRange(pipes.Values); VisualChildren.AddRange(items.Values.Select(i => i.Live)); VisualChildren.AddRange(items.Values.Select(i => i.Words)); VisualChildren.AddRange(items.Values.Select(i => i.Marks));
        // What is being carried here from the ribbon, above everything else.
        carried = On(p => { if (Carried is not { } c) return; var shape = v.Engine.Parts.Kinds.TryGetValue(c.What, out var k) && k.Own is { } own ? own.Shape : c.What; var (w, h) = PlantView.Sizes.GetValueOrDefault(shape, PlantView.Sizes["box"]); p.Push(c.At.X - w / 2, c.At.Y - h / 2); p.Fade(0.75); v.Carried(p, Colours, shape); p.Pop(); p.Pop(); }); VisualChildren.Add(carried);
        shown.AddRange(screen.Pipes); shown.AddRange(screen.Items); stage.Forget(); InvalidateMeasure();
    }
    protected override void ShowCarried() => carried?.InvalidateVisual();
    bool Same() { var screen = View!.Engine.Doc.View; if (shown.Count != screen.Pipes.Count + screen.Items.Count) return false; var k = 0; foreach (var p in screen.Pipes) if (!ReferenceEquals(shown[k++], p)) return false; foreach (var i in screen.Items) if (!ReferenceEquals(shown[k++], i)) return false; return true; }

    /// <summary>To be called when there may be new readings, and after everything a person does. It paints what looks different now, and goes on by itself while something moves.</summary>
    public void Look(bool readings)
    {
        fresh = false; if (View is not { } v || stage is not { } s || !IsEffectivelyVisible) return; if (!Same()) Lay(); painted = Now; s.Motion.Less = Less(); s.Look(painted, Running(), readings, Colours); if (s.Back || s.Pipes.Count + s.Live.Count + s.Words.Count + s.Marks.Count > 0) Pictures++;
        if (s.Back) back!.InvalidateVisual(); foreach (var p in s.Pipes) pipes[p].InvalidateVisual(); foreach (var i in s.Live) items[i].Live.InvalidateVisual(); foreach (var i in s.Words) items[i].Words.InvalidateVisual(); foreach (var i in s.Marks) items[i].Marks.InvalidateVisual();
        if (s.Busy) Next();
        // How hard the program worked since two seconds ago. After a longer while, as behind the rules view, it would be the cost of something else.
        if (painted - heeded < 2000) return; var now = Environment.CpuUsage.TotalTime; if (painted - heeded < 3000) governor.Heed((now - used).TotalMilliseconds / (painted - heeded), painted / 1000); (used, heeded) = (now, painted);
    }
    /// <summary>To be called when there may be new readings. While something moves they come with the next picture, so that the pictures follow each other evenly.</summary>
    public void Feed() { if (asked && Now - painted < 1000.0 / Rate - 4) fresh = true; else Look(true); }
    void Next() { if (asked || TopLevel.GetTopLevel(this) is not { } top || top is Window { WindowState: WindowState.Minimized }) return; asked = true; top.RequestAnimationFrame(_ => { asked = false; if (Now - painted >= 1000.0 / Rate - 4) Look(fresh); else if (IsEffectivelyVisible) Next(); }); }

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
        HasPicked(); Look(true); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (View is not { } v) return; var at = e.GetPosition(this); var p = Spot(at);
        switch (drag)
        {
            case "view": vx = at.X - grab.X; vy = at.Y - grab.Y; Redraw(); return;
            case "item": if (!moved) { WillChange(); moved = true; } held!.X = Snap(p.X - grab.X); held.Y = Snap(p.Y - grab.Y); break;
            case "pipe": v.Pull = (from, p.X, p.Y); break;
            default: Cursor = new Cursor(v.HitTest(p.X, p.Y).What switch { PlantHitKind.None => StandardCursorType.Arrow, PlantHitKind.Side => StandardCursorType.Cross, PlantHitKind.Item when v.Arranging => StandardCursorType.SizeAll, _ => StandardCursorType.Hand }); return;
        }
        Look(true);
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
        Look(true);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (View is not { } v) return; var it = v.Engine.Doc.View.Find(v.Selected); var (dx, dy) = Arrow(e.Key);
        if ((dx, dy) != (0, 0)) { if (it != null && v.Arranging) { WillChange(); it.X += dx; it.Y += dy; } else { vx -= dx * 5; vy -= dy * 5; Redraw(); } }
        else if (e.Key is Key.Delete or Key.Back && v.Arranging) RemovePicked(); else if (e.Key == Key.Escape) { v.Selected = null; v.SelectedPipe = null; HasPicked(); } else return;
        Look(true); e.Handled = true;
    }
    public void RemovePicked()
    {
        if (View is not { } v) return; var d = v.Engine.Doc;
        if (v.SelectedPipe is { } p) { WillChange(); d.View.Pipes.Remove(p); v.SelectedPipe = null; }
        else if (d.View.Find(v.Selected) is { } it) { WillChange(); if (it is { Type: "own", Node: { } node }) d.Remove(node); else d.View.Remove(i => i == it); v.Selected = null; } else return;
        HasChanged(); HasPicked(); Look(true);
    }
}

/// <summary>How much may move: as the computer is set, everything, or less. Kept from one day to the next.</summary>
static class Movement
{
    public static readonly string[] Names = ["As the computer is set", "Full", "Less"];
    static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Harmonia", "movement.txt"); static volatile bool computer; static DateTime looked;
    static int choice = Read();
    public static int Choice { get => choice; set { choice = value; try { Directory.CreateDirectory(Path.GetDirectoryName(File)!); System.IO.File.WriteAllText(File, value.ToString()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } }
    public static bool Less => choice == 2 || choice == 0 && computer;
    static int Read() { try { return int.TryParse(System.IO.File.ReadAllText(File), out var n) && n is >= 0 and <= 2 ? n : 0; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; } }

    /// <summary>Asks the computer whether its owner switched animations off. It asks aside, so that the window never waits for the answer.</summary>
    public static void Ask()
    {
        if (DateTime.UtcNow - looked < TimeSpan.FromSeconds(20)) return; looked = DateTime.UtcNow;
        Task.Run(() =>
        {
            if (OperatingSystem.IsWindows()) { computer = SystemParametersInfoW(0x1042, 0, out var moves, 0) && moves == 0; return; }
            computer = OperatingSystem.IsMacOS() ? Says("defaults", "read com.apple.universalaccess reduceMotion") == "1" : Says("gsettings", "get org.gnome.desktop.interface enable-animations") == "false" || Says("kreadconfig6", "--group KDE --key AnimationDurationFactor") == "0" || Says("kreadconfig5", "--group KDE --key AnimationDurationFactor") == "0";
        });
    }
    static string Says(string program, string words)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(program, words) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }); if (p == null) return ""; var said = p.StandardOutput.ReadToEndAsync(); if (p.WaitForExit(3000)) return said.Result.Trim(); p.Kill(); return "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or AggregateException) { return ""; } // this computer doesn't have that program
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint what, uint size, out int value, uint keep);
}
