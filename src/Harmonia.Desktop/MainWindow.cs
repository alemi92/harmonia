using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

public partial class MainWindow : Window
{
    static readonly double[] speeds = [1, 20, 60, 240, 900]; static readonly FilePickerFileType diagrams = new("Harmonia diagram") { Patterns = ["*.json"] };
    readonly Catalog cat = Catalog.Load(); readonly CanvasView canvas; readonly PlantBoard board = new(); readonly StackPanel side = new() { Margin = new Thickness(14), Spacing = 6 }; readonly List<ScreenWindow> screens = []; readonly Stack<string> past = new();
    readonly TextBlock when = new() { VerticalAlignment = VerticalAlignment.Center }, log = new() { Margin = new Thickness(14, 8), TextWrapping = TextWrapping.Wrap };
    readonly ComboBox speed = new() { ItemsSource = new[] { "Real time", "20 times", "60 times", "240 times", "900 times" } }, fault = new() { MinWidth = 190 }; readonly Button undo, play, plantTab, rulesTab, arrange; readonly CheckBox calm = new() { Content = "Calm grey look" };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(66) };
    Engine engine = null!; Scene scene = null!; PlantView plant = null!; bool playing = true, filling, rules; double owed; DateTime last = DateTime.UtcNow, saidUntil; string said = "";

    public MainWindow()
    {
        Title = "Harmonia canvas"; Width = 1500; Height = 900; canvas = new CanvasView(cat);
        undo = Tool("Undo", Undo); play = Tool("Pause", () => { playing = !playing; play!.Content = playing ? "Pause" : "Run"; });
        plantTab = Tool("Plant", () => Turn(false)); rulesTab = Tool("Rules", () => Turn(true)); arrange = Tool("Arrange", () => { plant.Arranging = !plant.Arranging; plant.Selected = null; plant.SelectedPipe = null; arrange!.Content = plant.Arranging ? "Done arranging" : "Arrange"; Side(); });
        var bar = new WrapPanel { Margin = new Thickness(8), ItemSpacing = 6, LineSpacing = 6 };
        var examples = Catalog.Examples.Reverse().Select(f => (Control)Tool(Diagram.Read(Catalog.Text(f), cat).Name, () => Open(Catalog.Text(f))));
        foreach (var c in new Control[] { plantTab, rulesTab }.Concat(examples).Concat([Tool("Open", OpenFile), Tool("Save as", SaveFile), play, Label("Speed"), speed, Label("Try a fault"), fault, undo, Tool("Fit", () => { if (rules) canvas.FitAll(); else board.FitAll(); }), arrange, calm])) bar.Children.Add(c);
#if RAPIDSCADA
        bar.Children.Add(Tool("Rapid SCADA", Connect)); bar.Children.Add(commands); commands.IsCheckedChanged += (_, _) => { if (engine.Plant is Harmonia.RapidScada.RapidScadaPlant p) p.CommandsOn = commands.IsChecked == true; };
#endif
        bar.Children.Add(when);
        var root = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(log, Dock.Bottom); var panel = new ScrollViewer { Width = 300, Content = side }; DockPanel.SetDock(panel, Dock.Right);
        root.Children.Add(bar); root.Children.Add(log); root.Children.Add(panel); var sheets = new Panel(); sheets.Children.Add(board); sheets.Children.Add(canvas); root.Children.Add(sheets); Content = root;

        foreach (var b in new Board[] { canvas, board }) { b.Changing += Keep; b.Changed += Rebuilt; b.Picked += Side; b.Pushed += Push; b.Said += Say; }
        speed.SelectionChanged += (_, _) => { if (!filling && speed.SelectedIndex >= 0) engine.Doc.Speed = speeds[speed.SelectedIndex]; };
        fault.SelectionChanged += (_, _) => { if (!filling && engine.Plant is ISimulated s && fault.SelectedIndex >= 0) s.Fault = s.Faults[fault.SelectedIndex].Id; };
        ActualThemeVariantChanged += (_, _) => Repaint(); calm.IsCheckedChanged += (_, _) => Repaint(); Repaint();
        KeyDown += (_, e) => { if (e.Key == Key.Z && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta && e.Source is not TextBox) { Undo(); e.Handled = true; } };
        Closed += (_, _) => { timer.Stop(); foreach (var w in screens.ToList()) w.Close(); (engine.Plant as IDisposable)?.Dispose(); };
        Open(Catalog.Text("water-power.json")); timer.Tick += (_, _) => Tick(); timer.Start(); Opened += (_, _) => { board.FitAll(); canvas.FitAll(); };
    }
    Palette Colours() => (ActualThemeVariant == ThemeVariant.Dark, calm.IsChecked == true) switch { (true, true) => Palette.DarkCalm, (true, _) => Palette.Dark, (_, true) => Palette.LightCalm, _ => Palette.Light };
    void Repaint() { canvas.Colours = board.Colours = Colours(); canvas.InvalidateVisual(); board.InvalidateVisual(); }
    void Turn(bool toRules) { rules = toRules; canvas.IsVisible = rules; board.IsVisible = arrange.IsVisible = !rules; plantTab.IsEnabled = rules; rulesTab.IsEnabled = !rules; Side(); }
    static Button Tool(string text, Action act) { var b = new Button { Content = text }; b.Click += (_, _) => act(); return b; }
    static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    void Say(string text) { said = text; saidUntil = DateTime.UtcNow.AddSeconds(5); }

    void Open(string json) { Diagram d; try { d = Diagram.Read(json, cat); } catch (FormatException e) { Say(e.Message); return; } Use(new Engine(d, cat), true); }
    void Use(Engine next, bool warm)
    {
        foreach (var w in screens.ToList()) w.Close(); if (engine != null && !ReferenceEquals(engine.Plant, next.Plant)) (engine.Plant as IDisposable)?.Dispose();
        engine = next; if (warm) engine.WarmUp(); scene = new Scene(engine); plant = new PlantView(engine); arrange.Content = "Arrange"; owed = 0; past.Clear(); undo.IsEnabled = false; filling = true;
        speed.SelectedIndex = Math.Max(0, Array.IndexOf(speeds, engine.Doc.Speed)); var sim = engine.Plant as ISimulated; speed.IsEnabled = fault.IsEnabled = sim != null; fault.ItemsSource = sim?.Faults.Select(f => f.Label).ToArray(); fault.SelectedIndex = sim == null ? -1 : 0; filling = false;
        play.IsEnabled = sim != null; last = DateTime.UtcNow; canvas.Show(scene); board.Show(plant); Rebuilt(); Turn(rules);
#if RAPIDSCADA
        commands.IsVisible = sim == null;
#endif
    }
    // After a change in the wiring: work out the new order, and look it over for what can't be safe.
    void Rebuilt() { engine.Compile(); findings = Safety.Inspect(engine.Doc, cat); }
    List<Finding> findings = [];
    void Tick()
    {
        var now = DateTime.UtcNow; var gone = (now - last).TotalSeconds;
        // A real plant runs on the real clock, so a test goes out of date even while this computer sleeps.
        if (engine.Plant is not ISimulated) { if (gone >= 1) { last = now; engine.Step(gone); } }
        else { last = now; if (playing) { owed += Math.Min(gone, 0.5) * engine.Doc.Speed / engine.Doc.Step; for (var k = 0; owed >= 1 && k < 1500; k++, owed--) engine.Step(engine.Doc.Step); owed %= 1; } }
        when.Text = $"Day {(long)(engine.Time / 86400) + 1}, {Scene.Clock(engine.Time)}. " + Status(); log.Text = DateTime.UtcNow < saidUntil ? said : string.Join("     ", engine.Log.Take(3).Select(l => Scene.Clock(l.Time) + "  " + l.Text)); if (rules) canvas.InvalidateVisual(); else { board.InvalidateVisual(); PlantTick(); } foreach (var w in screens) w.Refresh();
    }
    string Status()
    {
#if RAPIDSCADA
        if (engine.Plant is Harmonia.RapidScada.RapidScadaPlant p) return "Rapid SCADA: " + p.Status;
#endif
        return "Simulated readings, no plant is connected.";
    }

    void Keep() { past.Push(engine.Doc.Write()); undo.IsEnabled = true; }
    void Undo()
    {
        if (!past.TryPop(out var json)) return; var old = Diagram.Read(json, cat); var d = engine.Doc; d.Nodes.Clear(); d.Nodes.AddRange(old.Nodes); d.Wires.Clear(); d.Wires.AddRange(old.Wires); d.Types.Clear(); d.Types.AddRange(old.Types); d.Parts.Clear(); d.Parts.AddRange(old.Parts); d.View.Items.Clear(); d.View.Items.AddRange(old.View.Items); d.View.Pipes.Clear(); d.View.Pipes.AddRange(old.View.Pipes);
        scene.Selected = null; scene.SelectedWire = null; plant.Selected = null; plant.SelectedPipe = null; undo.IsEnabled = past.Count > 0; scene.Group.Clear(); Rebuilt(); Side();
    }
    void Push(Node n)
    {
        switch (n.Kind)
        {
            case "screen": var w = new ScreenWindow(scene, n, Colours); w.Closed += (_, _) => screens.Remove(w); screens.Add(w); w.Show(); break;
            case "toggle": Keep(); n.Set["on"] = n.Num("on") != 0 ? "0" : "1"; Side(); break;
            case "entry" when engine.SimulateOperator: Keep(); if (n.Num("auto") != 0) n.Set["auto"] = "0"; else { n.Set["auto"] = "1"; engine.Press(n.Id); } Side(); break;
            case "entry": if (rules) scene.Selected = n.Id; Side(); Say("Type the test result in the panel on the right."); break;
            default: if (engine.Press(n.Id) is { } no) Say(no); break;
        }
    }

    // The panel shows the parts you can add, or the settings of the picked part.
    void Side()
    {
        side.Children.Clear(); if (!rules) { PlantSide(); return; } var n = engine.Doc.Find(scene.Selected);
        if (scene.Group.Count > 0) { GroupSide(); return; }
        if (n == null)
        {
            foreach (var (refuse, title) in new[] { (true, "Fix before it can run a real plant"), (false, "Worth knowing") })
                if (findings.Where(f => f.Refuse == refuse).ToList() is { Count: > 0 } list) { side.Children.Add(Heading(title, 14)); foreach (var f in list) { var b = Tool("", () => { scene.Selected = f.Node.Split('/')[0]; Side(); }); b.Content = Words(f.Text); b.HorizontalAlignment = HorizontalAlignment.Stretch; side.Children.Add(b); } }
            side.Children.Add(Heading("Add a part")); side.Children.Add(Words("Click one to put it on the canvas. Drag from a dot on its right side to a dot on another part's left side to wire them. Hold Shift and click several parts to make one part of them."));
            side.Children.Add(Tool("Define new equipment", DefineOwn));
            foreach (var g in engine.Parts.Groups) { side.Children.Add(Heading(g, 14)); foreach (var k in engine.Parts.Kinds.Values.Where(k => k.Group == g)) { var b = Tool(k.Name, () => Add(k)); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left; ToolTip.SetTip(b, k.About); side.Children.Add(b); } }
            return;
        }
        var kind = engine.KindOf(n); side.Children.Add(Heading(kind.Name)); side.Children.Add(Words(kind.About + "."));
        if (n.Kind == "entry") TestBox(n);
        Field("Name", n.Title, v => n.Title = v); foreach (var s in kind.Settings) Field(s.Label, n[s.Key], v => { n.Set[s.Key] = v; Rebuilt(); });
        side.Children.Add(Tool("Remove", canvas.RemovePicked)); side.Children.Add(Tool("Add another part", () => { scene.Selected = null; Side(); }));
    }
    // Several parts picked together can become one.
    void GroupSide()
    {
        side.Children.Add(Heading($"{scene.Group.Count} parts picked")); side.Children.Add(Words("Make one part of them, and use it again as often as you like. Its inputs, outputs and settings come from the parts inside."));
        var name = new TextBox { PlaceholderText = "Name of the new part" }; side.Children.Add(name);
        side.Children.Add(Tool("Make one part of these", () =>
        {
            Keep(); var (id, why) = Safety.MakePart(engine.Doc, cat, scene.Group, (name.Text ?? "").Trim()); if (why != null) { past.Pop(); undo.IsEnabled = past.Count > 0; Say(why); return; }
            scene.Group.Clear(); scene.Selected = id; Rebuilt(); Side(); Say("Made. It's under My parts now, ready to use again.");
        }));
        side.Children.Add(Tool("Leave them as they are", () => { scene.Group.Clear(); Side(); }));
    }
    // On a real plant a person types the result of each hand test.
    void TestBox(Node n)
    {
        if (engine.SimulateOperator) return; var box = new TextBox { PlaceholderText = "Test result" }; side.Children.Add(box);
        side.Children.Add(Tool("Enter this test", () => { if (double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) { engine.EnterTest(n.Id, v); box.Text = ""; Say("Test entered."); } else Say("Type a number, like 0.35."); }));
    }
    void Field(string label, string value, Action<string> set)
    {
        var kept = false; var box = new TextBox { Text = value }; side.Children.Add(Words(label)); side.Children.Add(box);
        box.TextChanged += (_, _) => { if (box.Text == value && !kept) return; if (!kept) { Keep(); kept = true; } set(box.Text ?? ""); };
    }
    Node Add(Kind k)
    {
        Keep(); var (mx, my) = canvas.Middle(); var (x, y) = scene.Place(mx, my, k); var n = engine.Doc.Add(k, x, y); scene.Selected = n.Id;
        if (k.Own is { } own) { var (px, py) = board.Middle(); (px, py) = plant.Place(px, py, own.Shape); plant.Selected = engine.Doc.View.Add("own", k.Name, px, py, n.Id).Id; }
        Rebuilt(); Side(); return n;
    }
    static TextBlock Heading(string text, double size = 17) => new() { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
    static TextBlock Words(string text) => new() { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };

    async void OpenFile()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a diagram", FileTypeFilter = [diagrams] }); if (files.Count == 0) return;
            await using var s = await files[0].OpenReadAsync(); using var r = new StreamReader(s); Open(await r.ReadToEndAsync());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("That file didn't open: " + e.Message); }
    }
    async void SaveFile()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save this diagram", SuggestedFileName = engine.Doc.Name + ".json", DefaultExtension = "json", FileTypeChoices = [diagrams] }); if (file == null) return;
            await using var s = await file.OpenWriteAsync(); s.SetLength(0); await using var w = new StreamWriter(s); await w.WriteAsync(engine.Doc.Write()); Say("Saved " + file.Name + ".");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The diagram wasn't saved: " + e.Message); }
    }

#if RAPIDSCADA
    readonly CheckBox commands = new() { Content = "Let this diagram switch machines", IsVisible = false };
    // Opens the diagram on screen against a real server. It only watches until a person ticks the box above.
    async void Connect()
    {
        TextBox host = new() { Text = "localhost" }, port = new() { Text = "10000" }, user = new(), pass = new() { PasswordChar = '•' }; var ok = false; var ask = new Window { Title = "Connect to Rapid SCADA", Width = 380, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var form = new StackPanel { Margin = new Thickness(18), Spacing = 6 }; foreach (var (label, box) in new[] { ("Server", host), ("Port", port), ("User name", user), ("Password (not saved)", pass) }) { form.Children.Add(Words(label)); form.Children.Add(box); }
        form.Children.Add(Words("The diagram starts by watching. It switches nothing until you tick the box in the toolbar.")); form.Children.Add(Tool("Connect", () => { ok = true; ask.Close(); })); ask.Content = form; await ask.ShowDialog(this); if (!ok) return;
        var d = Diagram.Read(engine.Doc.Write(), cat); var options = new Scada.Client.ConnectionOptions { Host = host.Text ?? "", Port = int.TryParse(port.Text, out var q) ? q : 10000, Username = user.Text ?? "", Password = pass.Text ?? "" };
        var plant = new Harmonia.RapidScada.RapidScadaPlant(options); commands.IsChecked = false; Use(new Engine(d, cat, plant, DateTime.Now.TimeOfDay.TotalSeconds), false);
    }
#endif
}
