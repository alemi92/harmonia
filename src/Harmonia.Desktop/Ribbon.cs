using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

/// <summary>A small picture on the ribbon, drawn with the same painter as the sheets.</summary>
sealed class Picture : Control
{
    readonly Action<AvaloniaPainter, Palette> paint; readonly double scale; Palette colours = Palette.Light;
    public Picture(double width, double height, Action<AvaloniaPainter, Palette> paint, double scale = 1) { Width = width * scale; Height = height * scale; this.paint = paint; this.scale = scale; IsHitTestVisible = false; }
    public void Wear(Palette c) { colours = c; InvalidateVisual(); }
    public override void Render(DrawingContext ctx) { using (ctx.PushTransform(Matrix.CreateScale(scale, scale))) paint(new AvaloniaPainter(ctx), colours); }
}

/// <summary>A button with a sign above its words.</summary>
sealed class SignButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    readonly TextBlock words = Ribbon.Small(""); string sign = "";
    public SignButton(string text, string sign, Action act)
    {
        Width = 66; Height = 76; Padding = new Thickness(2, 6, 2, 2); Background = Brushes.Transparent; VerticalContentAlignment = VerticalAlignment.Top; HorizontalContentAlignment = HorizontalAlignment.Center;
        Content = new StackPanel { Spacing = 5, Children = { new Picture(Icons.Sign, Icons.Sign, (p, c) => Icons.Draw(p, this.sign, c.Ink, c.Pick), 1.25) { HorizontalAlignment = HorizontalAlignment.Center }, words } }; Wear(text, sign); Click += (_, _) => act();
    }
    public string Text => words.Text ?? "";
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == IsEffectivelyEnabledProperty) Opacity = IsEffectivelyEnabled ? 1 : 0.4; }
    public void Wear(string text, string sign) { words.Text = text; this.sign = sign; AutomationProperties.SetName(this, text); ((StackPanel)Content!).Children[0].InvalidateVisual(); }
}

/// <summary>Something that can be dragged from the ribbon onto the sheet. A plain click puts it in the middle.</summary>
sealed class Tile : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    /// <summary>What happens while it's carried, when it's let go, and when that is called off.</summary>
    public Action<PointerEventArgs>? Carried, Dropped; public Action? CalledOff;
    Point? from; bool carrying, over;
    public Tile(string name, string about, Action<AvaloniaPainter, Palette> picture, Action act)
    {
        Width = 66; Height = 76; Padding = new Thickness(1, 3, 1, 1); Background = Brushes.Transparent; VerticalContentAlignment = VerticalAlignment.Top; HorizontalContentAlignment = HorizontalAlignment.Center; AutomationProperties.SetName(this, name); ToolTip.SetTip(this, about); Click += (_, _) => act();
        Content = new StackPanel { Spacing = 1, Children = { new Picture(Icons.Wide, Icons.High, picture) { HorizontalAlignment = HorizontalAlignment.Center }, Ribbon.Small(name) } };
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); over = false; from = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? e.GetPosition(this) : null; }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (from is not { } a || over) return; var b = e.GetPosition(this); if (!carrying && Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 7) return;
        if (!carrying) { carrying = true; ToolTip.SetIsOpen(this, false); } Carried?.Invoke(e);
    }
    // What was carried isn't a click any more, also when it's let go over the button that it came from.
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { var was = carrying; if (was) over = true; base.OnPointerReleased(e); from = null; carrying = false; if (was) Dropped?.Invoke(e); }
    protected override void OnClick() { if (!over) base.OnClick(); over = false; }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); Leave(); from = null; }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape && carrying) { over = true; Leave(); e.Handled = true; } else { if (e.Key is Key.Enter or Key.Space) over = false; base.OnKeyDown(e); } }
    void Leave() { if (!carrying) return; carrying = false; CalledOff?.Invoke(); }
}

/// <summary>The ribbon across the top of the window: tabs, and under them what belongs to the open one.</summary>
sealed class Ribbon : Border
{
    readonly StackPanel heads = new() { Orientation = Orientation.Horizontal, Spacing = 2 }; readonly StackPanel first = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 14, 0) }; readonly Panel body = new() { Height = 104 }; readonly DockPanel top = new() { Margin = new Thickness(10, 5, 10, 0) };
    readonly List<(Button Head, Border Line, ScrollViewer Page, StackPanel Row, string Name)> tabs = []; readonly RepeatButton left = Arrow("‹"), right = Arrow("›"); Palette colours = Palette.Light; string open = "";
    public event Action<string>? Turned;
    public Ribbon()
    {
        top.Children.Add(first); top.Children.Add(heads); DockPanel.SetDock(first, Dock.Left); left.HorizontalAlignment = HorizontalAlignment.Left; right.HorizontalAlignment = HorizontalAlignment.Right; left.Click += (_, _) => Slide(-120); right.Click += (_, _) => Slide(120);
        Child = new StackPanel { Children = { top, new Border { Child = body } } }; BorderThickness = new Thickness(0, 0, 0, 1); body.Children.Add(left); body.Children.Add(right);
        // A wheel that turns up and down moves a ribbon that is too long for the window sideways.
        body.AddHandler(PointerWheelChangedEvent, (_, e) => { Slide(-(e.Delta.Y + e.Delta.X) * 70); e.Handled = true; }, RoutingStrategies.Tunnel);
    }
    static RepeatButton Arrow(string s) => new() { Content = s, Width = 22, Height = 76, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), IsVisible = false, ZIndex = 2, Focusable = false, FontSize = 18 };
    public static TextBlock Small(string text) => new() { Text = text, FontSize = 11, LineHeight = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    public void First(params Control[] what) => first.Children.AddRange(what);
    public StackPanel Tab(string name, string key = "")
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 0) }; var page = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = row, IsVisible = false, Tag = name }; page.ScrollChanged += (_, _) => Ends(); page.SizeChanged += (_, _) => Ends();
        var line = new Border { Height = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 0), IsVisible = false }; var head = new Button { Content = name, Tag = "tab " + name, Background = Brushes.Transparent, Padding = new Thickness(12, 4, 12, 3), CornerRadius = new CornerRadius(5, 5, 0, 0), MinHeight = 27 }; head.Click += (_, _) => Open(name);
        heads.Children.Add(new StackPanel { Children = { head, line } }); body.Children.Insert(0, page); tabs.Add((head, line, page, row, name)); return row;
    }
    public string Now => open;
    /// <summary>What stands on each tab.</summary>
    public IEnumerable<(string Name, Control Row)> Rows => tabs.Select(t => (t.Name, (Control)t.Row));
    public void Open(string name)
    {
        if (!tabs.Exists(t => t.Name == name)) return; var turned = open != name; open = name; foreach (var t in tabs) { var on = t.Name == name; t.Page.IsVisible = t.Line.IsVisible = on; t.Head.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal; } Ends(); if (turned) Turned?.Invoke(name);
    }
    /// <summary>A number beside the name of a tab, or none when it's 0.</summary>
    public void Badge(string name, int n)
    {
        var head = tabs.Find(t => t.Name == name).Head; var text = n == 0 ? name : $"{name} ({n})"; if (Equals(head.Content, text)) return; head.Content = text; if (n == 0) head.ClearValue(Button.ForegroundProperty); else head.Foreground = AvaloniaPainter.Brush(colours.Bad);
    }
    ScrollViewer? Page => tabs.Find(t => t.Name == open).Page;
    void Slide(double by) { if (Page is { } p) p.Offset = new Vector(Math.Clamp(p.Offset.X + by, 0, Math.Max(0, p.Extent.Width - p.Viewport.Width)), 0); }
    void Ends() { if (Page is not { } p) return; left.IsVisible = p.Offset.X > 1; right.IsVisible = p.Offset.X < p.Extent.Width - p.Viewport.Width - 1; }

    /// <summary>Things that belong together, with a word for them underneath.</summary>
    public static Control Group(string caption, params Control[] what)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Height = 78 }; row.Children.AddRange(what); var name = Small(caption); name.Opacity = 0.7; name.TextWrapping = TextWrapping.NoWrap;
        return new Border { Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 0, 5), BorderThickness = new Thickness(0, 0, 1, 0), Tag = "group", Child = new StackPanel { Spacing = 2, Children = { row, name } } };
    }
    /// <summary>A choice with its name above it.</summary>
    public static Control Pair(string label, Control what) => new StackPanel { Spacing = 4, Margin = new Thickness(4, 8, 4, 0), Children = { new TextBlock { Text = label, FontSize = 12 }, what } };

    public void Wear(Palette c)
    {
        colours = c; Background = AvaloniaPainter.Brush(c.Ground); BorderBrush = AvaloniaPainter.Brush(c.Edge); ((Border)((StackPanel)Child!).Children[1]).Background = AvaloniaPainter.Brush(c.Face); foreach (var t in tabs) { t.Line.Background = AvaloniaPainter.Brush(c.Pick); Dress(t.Row); }
        foreach (var a in new[] { left, right }) a.Background = AvaloniaPainter.Brush(c.Button);
    }
    /// <summary>Gives new things on a tab the colours of the rest.</summary>
    public void Dress(Panel row) { foreach (var b in row.Children.OfType<Border>()) { b.BorderBrush = AvaloniaPainter.Brush(colours.Edge); Dress((Control)b); } }
    void Dress(Control c) { switch (c) { case Picture p: p.Wear(colours); break; case Panel q: foreach (var k in q.Children) Dress(k); break; case ContentControl { Content: Control k }: Dress(k); break; case Decorator { Child: { } k }: Dress(k); break; } }
}
