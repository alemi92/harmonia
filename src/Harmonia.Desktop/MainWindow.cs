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
    readonly Catalog cat = Catalog.Load(); readonly CanvasView canvas; readonly PlantBoard board = new(); readonly StackPanel side = new() { Margin = new Thickness(14), Spacing = 6 }; readonly List<ScreenWindow> screens = []; readonly Stack<(string Json, int Stamp)> past = new();
    readonly TextBlock when = new() { Margin = new Thickness(14, 8), TextWrapping = TextWrapping.Wrap, MaxWidth = 620, TextAlignment = TextAlignment.Right }, log = new() { Margin = new Thickness(14, 8), TextWrapping = TextWrapping.Wrap };
    readonly ComboBox speed = new() { ItemsSource = new[] { "Real time", "20 times", "60 times", "240 times", "900 times" } }, fault = new() { MinWidth = 190 }; readonly Button undo; readonly SignButton play; readonly Ribbon ribbon = new(); readonly CheckBox calm = new() { Content = "Calm grey look" }; readonly ComboBox moves = new() { ItemsSource = Movement.Names, SelectedIndex = Movement.Choice };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(66) };
    Engine engine = null!; Scene scene = null!; PlantView plant = null!; bool playing = true, filling; string tab = ""; double owed; bool rules => tab == "Logic"; DateTime last = DateTime.UtcNow, saidUntil; string said = ""; int stamp, saved, stamps; bool leaving, broken; // each change gets a stamp, so that it's known whether this one is saved
    readonly TextBlock trouble = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold }; readonly Border banner = new() { Padding = new Thickness(14, 8), IsVisible = false };

    public MainWindow()
    {
        Width = 1500; Height = 900; WindowStartupLocation = WindowStartupLocation.CenterScreen; canvas = new CanvasView(cat); undo = Tool("Undo", Undo); play = new SignButton("Pause", "pause", () => { playing = !playing; play!.Wear(playing ? "Pause" : "Run", playing ? "pause" : "run"); });
        signOut = new SignButton("Leave the site", "leave", async () => { if (await MayLeave()) New(); }); putToWork = Tool("Put to work", PutToWork); MakeRibbon();
        mayswitch.IsCheckedChanged += (_, _) => { if (filling || mirror is not { } m || mayswitch.IsChecked is not { } on) return; waiting++; Say("Sent. Waiting for the plant's answer."); Answer(m.Order(PointMap.Sys.Live, on ? 1 : 0), on ? "The rules may switch machines now." : "The rules only watch now. The controller takes every machine to its safe side."); };
        var root = new DockPanel(); var foot = new DockPanel(); DockPanel.SetDock(when, Dock.Right); foot.Children.Add(when); foot.Children.Add(log); notice.Child = new WrapPanel { ItemSpacing = 12, LineSpacing = 4, Children = { draft, putToWork } }; banner.Child = trouble; banner.Background = AvaloniaPainter.Brush(Palette.Light.Bad); panel.Content = side;
        foreach (var (c, where) in new (Control, Dock)[] { (ribbon, Dock.Top), (banner, Dock.Top), (notice, Dock.Top), (foot, Dock.Bottom), (panel, Dock.Right) }) { DockPanel.SetDock(c, where); root.Children.Add(c); }
        sheets.Children.AddRange([board, canvas, hint, journal, chart, devices, examples]); root.Children.Add(sheets); Content = root; WatchPresses(panel);

        foreach (var b in new Board[] { canvas, board }) { b.Changing += Keep; b.Changed += Rebuilt; b.Picked += Side; b.Pushed += Push; b.Said += Say; }
        speed.SelectionChanged += (_, _) => { if (!filling && speed.SelectedIndex >= 0) engine.Doc.Speed = speeds[speed.SelectedIndex]; };
        fault.SelectionChanged += (_, _) => { if (filling || fault.SelectedIndex < 0) return; if (engine.Plant is ISimulated s) s.Fault = s.Faults[fault.SelectedIndex].Id; else if (mirror is { } m) { waiting++; Answer(m.Order(PointMap.Sys.Fault, fault.SelectedIndex), fault.SelectedIndex == 0 ? "The pretend plant has no fault now." : "The pretend plant has that fault now."); } };
        moves.SelectionChanged += (_, _) => { if (moves.SelectedIndex >= 0) Movement.Choice = moves.SelectedIndex; }; board.Less = () => Movement.Less; board.Running = () => OnSite ? link?.Up == true : playing; Movement.Ask(); Activated += (_, _) => Movement.Ask();
        ActualThemeVariantChanged += (_, _) => Repaint(); calm.IsCheckedChanged += (_, _) => Repaint(); Repaint();
        KeyDown += (_, e) =>
        {
            if (e.KeyModifiers is not (KeyModifiers.Control or KeyModifiers.Meta)) return; Action? act = e.Key switch { Key.Z when e.Source is not TextBox => Undo, Key.S => () => _ = SaveFile(false), Key.O => OpenFile, Key.N => NewPressed, _ => null }; if (act == null) return; act(); e.Handled = true;
        };
        Closing += async (_, e) => { if (leaving || stamp == saved) return; e.Cancel = true; if (await MayLeave()) { leaving = true; Close(); } };
        Closed += (_, _) => { timer.Stop(); foreach (var w in screens.ToList()) w.Close(); (engine.Plant as IDisposable)?.Dispose(); link?.Dispose(); };
        New(); timer.Tick += (_, _) => Tick(); timer.Start(); Opened += (_, _) =>
        {
            // On a small screen the panel with the alarms would open outside it. So fill the screen instead.
            if (Screens.ScreenFromWindow(this) is { } s && (s.WorkingArea.Width / s.Scaling < Width || s.WorkingArea.Height / s.Scaling < Height + 40)) WindowState = WindowState.Maximized; board.FitAll(); canvas.FitAll();
        };
    }
    Palette Colours() => (ActualThemeVariant == ThemeVariant.Dark, calm.IsChecked == true) switch { (true, true) => Palette.DarkCalm, (true, _) => Palette.Dark, (_, true) => Palette.LightCalm, _ => Palette.Light };
    void Repaint() { var c = Colours(); Background = AvaloniaPainter.Brush(c.Face); canvas.Colours = board.Colours = c; canvas.Redraw(); board.Redraw(); ribbon.Wear(c); WearPages(c); }
    static Button Tool(string text, Action act) { var b = new Button { Content = text }; b.Click += (_, _) => act(); return b; }
    void Say(string text) { said = text; saidUntil = DateTime.UtcNow.AddSeconds(5); }

    /// <summary>Puts a diagram on the screen. One with equipment in it opens ready to run, and an empty one ready to draw.</summary>
    bool Open(string json, string? from = null)
    {
        Diagram d; try { d = Diagram.Read(json, cat); } catch (FormatException e) { Say(e.Message); return false; } Use(new Engine(d, cat), true); saved = stamp; file = from; Turn(d.View.Items.Count > 0 ? "Operate" : d.Nodes.Count > 0 ? "Logic" : "Design"); return true;
    }
    void New() => Open(Diagram.Fresh().Write());
    async void NewPressed() { if (await MayLeave()) New(); }
    /// <summary>Where this diagram was opened from or saved to last.</summary>
    string? file;
    async void Answer(Task<string?> order, string done) { var no = await order; waiting = Math.Max(0, waiting - 1); Say(no == null ? done : "Not done: " + no); }
    // Puts an engine on the screen. The caller says whether its diagram counts as saved.
    void Use(Engine next, bool warm)
    {
        foreach (var w in screens.ToList()) w.Close(); if (engine != null && !ReferenceEquals(engine.Plant, next.Plant)) (engine.Plant as IDisposable)?.Dispose();
        engine = next; recorder = new(); tanks = new(); var d = engine.Doc; if (warm) engine.WarmUp(() => recorder.Take(engine, d)); scene = new Scene(engine); plant = new PlantView(engine) { Arranging = tab == "Design" }; owed = 0; Forget(); past.Clear(); undo.IsEnabled = false; filling = true;
        speed.SelectedIndex = Math.Max(0, Array.IndexOf(speeds, engine.Doc.Speed)); var sim = engine.Plant as ISimulated; speed.IsEnabled = fault.IsEnabled = sim != null; fault.ItemsSource = sim?.Faults.Select(f => f.Label).ToArray(); fault.SelectedIndex = sim == null ? -1 : 0; filling = false;
        play.IsEnabled = sim != null; last = DateTime.UtcNow; canvas.Show(scene); board.Show(plant); Rebuilt(); Turn(tab); if (sim != null) { LeaveLive(); ShowLive(); }
    }
    // After a change in the wiring: work out the new order, and look it over for what can't be safe.
    void Rebuilt() { engine.Compile(); findings = Safety.Inspect(engine.Doc, cat); shape = new(); FillParts(); }
    object shape = new(); Filling tanks = new();
    List<Finding> findings = [];
    void Tick()
    {
        Remember(); var now = DateTime.UtcNow; var gone = (now - last).TotalSeconds;
        // On a live site nothing is worked out here. The screen shows what the rules in Rapid SCADA's server found.
        if (OnSite) { if (gone >= 0.25) { last = now; LiveTick(gone); } }
        else
        {
            last = now; if (playing)
            {
                // Slow clocks take smaller steps, so that what a person does shows within a second.
                var step = Math.Min(engine.Doc.Step, Math.Max(engine.Doc.Speed, 0.1)); owed += Math.Min(gone, 0.5) * engine.Doc.Speed / step; for (var k = 0; owed >= 1 && k < 1500; k++, owed--) { engine.Step(step); tanks.Step(plant, step); recorder.Take(engine, shape); } owed %= 1;
            }
        }
        when.Text = Scene.Moment(engine.Time) + ". " + Status(); log.Text = DateTime.UtcNow < saidUntil ? said : string.Join("     ", engine.Log.Take(3).Select(l => Scene.Clock(l.Time) + "  " + l.Text)); if (canvas.IsVisible) canvas.InvalidateVisual(); if (board.IsVisible) board.Feed(); if (tab is "Operate" or "Alarms" or "File") PlantTick(); PageTick(); foreach (var w in screens) w.Refresh();
    }
    string Status() => OnSite ? LiveStatus() : "Simulated readings, no plant is connected.";

    void Keep() { past.Push((engine.Doc.Write(), stamp)); stamp = ++stamps; undo.IsEnabled = true; }
    void Undo()
    {
        if (!past.TryPop(out var before)) return; stamp = before.Stamp; var old = Diagram.Read(before.Json, cat); var d = engine.Doc; d.Nodes.Clear(); d.Nodes.AddRange(old.Nodes); d.Wires.Clear(); d.Wires.AddRange(old.Wires); d.Types.Clear(); d.Types.AddRange(old.Types); d.Parts.Clear(); d.Parts.AddRange(old.Parts); d.View.Items.Clear(); d.View.Items.AddRange(old.View.Items); d.View.Pipes.Clear(); d.View.Pipes.AddRange(old.View.Pipes);
        scene.Selected = null; scene.SelectedWire = null; plant.Selected = null; plant.SelectedPipe = null; undo.IsEnabled = past.Count > 0; scene.Group.Clear(); Rebuilt(); Side();
    }
    void Push(Node n)
    {
        switch (n.Kind)
        {
            case "screen": var w = new ScreenWindow(scene, n, Colours); w.Closed += (_, _) => screens.Remove(w); screens.Add(w); w.Show(); break;
            case "toggle" when OnSite: Sent(engine.Operate(new(Do.Set, n.Id, engine.Out(n.Id).ElementAtOrDefault(0) == 1 ? 0 : 1))); break;
            case "toggle": Keep(); n.Set["on"] = n.Num("on") != 0 ? "0" : "1"; Side(); break;
            case "entry" when engine.SimulateOperator: Keep(); if (n.Num("auto") != 0) n.Set["auto"] = "0"; else { n.Set["auto"] = "1"; engine.Press(n.Id); } Side(); break;
            case "entry": if (rules) scene.Selected = n.Id; Side(); Say("Type the test result in the panel on the right."); break;
            default: Sent(engine.Press(n.Id)); break;
        }
    }

    // The panel shows the parts you can add, or the settings of the picked part.
    void Side()
    {
        // The panel can be rebuilt while a person is typing a test result, because an alarm came up. What they typed stays.
        var was = side.Children.OfType<TextBox>().FirstOrDefault(b => b.Tag != null); var (typing, words, at) = (was?.IsFocused ?? false, was?.Text, was?.CaretIndex ?? 0); FillSide();
        if (was != null && side.Children.OfType<TextBox>().FirstOrDefault(b => Equals(b.Tag, was.Tag)) is { } box) { box.Text = words; box.CaretIndex = at; if (typing) box.Focus(); }
    }
    void FillSide()
    {
        side.Children.Clear(); if (tab == "Historian") { PastSide(); return; } if (tab == "Devices") { DeviceSide(); return; } if (!rules) { PlantSide(); return; } var n = engine.Doc.Find(scene.Selected);
        if (scene.Group.Count > 0) { GroupSide(); return; }
        if (n == null)
        {
            foreach (var (refuse, title) in new[] { (true, "Fix before it can run a real plant"), (false, "Worth knowing") })
                if (findings.Where(f => f.Refuse == refuse).ToList() is { Count: > 0 } list) { side.Children.Add(Heading(title, 14)); foreach (var f in list) { var b = Tool("", () => { scene.Selected = f.Node.Split('/')[0]; Side(); }); b.Content = Words(f.Text); b.HorizontalAlignment = HorizontalAlignment.Stretch; side.Children.Add(b); } }
            side.Children.Add(Heading("Logic")); side.Children.Add(Words("Drag parts down from the ribbon. Pull a wire from a dot on a part's right side to a dot on another part's left side. Click a part to set it up. Hold Shift and click several to make one part of them.")); return;
        }
        var kind = engine.KindOf(n); side.Children.Add(Heading(kind.Name)); side.Children.Add(Words(kind.About + (kind.About.Length > 0 && ".?!".Contains(kind.About[^1]) ? "" : ".")));
        if (n.Kind == "entry") TestBox(n);
        Field("Name", n.Title, v => n.Title = v); foreach (var s in kind.Settings) Field(s.Label, n[s.Key], v => { n.Set[s.Key] = v; Rebuilt(); });
        side.Children.Add(Tool("Remove", canvas.RemovePicked));
    }
    // Several parts picked together can become one.
    void GroupSide()
    {
        side.Children.Add(Heading($"{scene.Group.Count} parts picked")); side.Children.Add(Words("Make one part of them, and use it again as often as you like. Its inputs, outputs and settings come from the parts inside."));
        var name = new TextBox { PlaceholderText = "Name of the new part" }; side.Children.Add(name);
        side.Children.Add(Tool("Make one part of these", () =>
        {
            Keep(); var (id, why) = Safety.MakePart(engine.Doc, cat, scene.Group, (name.Text ?? "").Trim()); if (why != null) { stamp = past.Pop().Stamp; undo.IsEnabled = past.Count > 0; Say(why); return; }
            scene.Group.Clear(); scene.Selected = id; Rebuilt();
            // It can be wider than what it's made of, so it moves to the nearest place where it covers nothing.
            if (engine.Doc.Find(id) is { } m) { double w = scene.KindOf(m).Width, h = scene.Tall(m); (m.X, m.Y) = Room.Near(m.X + w / 2, m.Y + h / 2, w, h, engine.Doc.Nodes.Where(n => n != m).Select(n => (n.X, n.Y, scene.KindOf(n).Width, scene.Tall(n))).ToList()); canvas.Reveal(m.X, m.Y, w, h); }
            Side(); Say("Made. It's under My parts now, ready to use again.");
        }));
        side.Children.Add(Tool("Leave them as they are", () => { scene.Group.Clear(); Side(); }));
    }
    // On a real plant a person types the result of each hand test.
    void TestBox(Node n)
    {
        if (engine.SimulateOperator) return; var box = new TextBox { PlaceholderText = "Test result", Tag = "test " + n.Id }; side.Children.Add(box);
        side.Children.Add(Tool("Enter this test", () => { if (double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) { var no = engine.EnterTest(n.Id, v); if (no == null) box.Text = ""; if (OnSite || no != null) Sent(no); else Say("Test entered."); } else Say("Type a number, like 0.35."); }));
    }
    void Field(string label, string value, Action<string> set)
    {
        var kept = false; var box = new TextBox { Text = value }; side.Children.Add(Words(label)); side.Children.Add(box);
        box.TextChanged += (_, _) => { if (box.Text == value && !kept) return; if (!kept) { Keep(); kept = true; } set(box.Text ?? ""); };
    }
    // A second pump is called "Pump 2", so that lists can tell them apart.
    string Called(string name) { bool Taken(string s) => engine.Doc.Nodes.Exists(n => n.Title == s) || engine.Doc.View.Items.Exists(i => i.Label == s); if (!Taken(name)) return name; var k = 2; while (Taken($"{name} {k}")) k++; return $"{name} {k}"; }
    /// <summary>Puts a part into the rules, and equipment of your own onto the plant too. Without a place it lands in the middle of what is in sight.</summary>
    Node Add(Kind k, (double X, double Y)? at = null)
    {
        Keep(); var (mx, my) = rules && at is { } p ? p : canvas.Middle(); var (x, y) = scene.Place(mx, my, k); var name = Called(k.Name); var n = engine.Doc.Add(k, x, y); n.Title = name; scene.Selected = n.Id; scene.SelectedWire = null; scene.Group.Clear();
        if (k.Own is { } own) { var (px, py) = !rules && at is { } q ? (q.X, q.Y + 20) : board.Middle(); (px, py) = plant.Place(px, py, own.Shape); plant.SelectedPipe = null; plant.Selected = engine.Doc.View.Add("own", name, px, py, n.Id).Id; }
        Rebuilt(); Side(); if (rules) canvas.Reveal(n.X, n.Y, k.Width, scene.Tall(n)); if (k.Own != null && engine.Doc.View.Find(plant.Selected) is { } i) { var (w, h) = plant.Size(i); board.Reveal(i.X, i.Y, w, h + 48); } return n;
    }
    /// <summary>Puts a piece of equipment onto the plant.</summary>
    void Add(string type, string name, (double X, double Y)? at = null)
    {
        Keep(); var (mx, my) = at is { } p ? (p.X, p.Y + 20) : board.Middle(); var (x, y) = plant.Place(mx, my, type); var i = engine.Doc.View.Add(type, Called(name), x, y); plant.SelectedPipe = null; plant.Selected = i.Id; var (w, h) = plant.Size(i); board.Reveal(x, y, w, h + 40); Rebuilt(); Side(); board.Look(true);
    }
    static TextBlock Heading(string text, double size = 17) => new() { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
    static TextBlock Words(string text) => new() { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };

    /// <summary>Says that something went wrong, for as long as the window is open. The rules don't run in this window, so the plant goes on.</summary>
    public void WentWrong(Exception e)
    {
        broken = true; var file = Trouble.Write(e); trouble.Text = $"Harmonia had an error at {DateTime.Now:HH:mm}, so what you see may be wrong. Save your diagram, then close Harmonia and open it again. The details are in {file}."; banner.IsVisible = true;
    }
    /// <summary>True when the diagram can go: nothing would be lost, or a person has said what to do with it.</summary>
    async Task<bool> MayLeave()
    {
        if (stamp == saved) return true; bool save = false, drop = false; var ask = new Window { Title = "Save your changes?", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var form = new StackPanel { Margin = new Thickness(18), Spacing = 12 }; form.Children.Add(Words($"You changed \"{engine.Doc.Name}\", and it isn't saved.")); var row = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; form.Children.Add(row);
        foreach (var (text, act) in new (string, Action)[] { ("Save", () => save = true), ("Don't save", () => drop = true), ("Keep working", () => { }) }) row.Children.Add(Tool(text, () => { act(); ask.Close(); })); ask.Content = form; await ask.ShowDialog(this);
        return drop || save && await SaveFile(false);
    }
    async void OpenFile()
    {
        try
        {
            if (!await MayLeave()) return;
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a diagram", FileTypeFilter = [diagrams] }); if (files.Count == 0) return;
            await using var s = await files[0].OpenReadAsync(); using var r = new StreamReader(s); Open(await r.ReadToEndAsync(), files[0].TryGetLocalPath());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("That file didn't open: " + e.Message); }
    }
    /// <summary>Opens a diagram that was given when the program started, such as one dropped onto it.</summary>
    public void OpenGiven(string path) { try { Open(File.ReadAllText(path), Path.GetFullPath(path)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("That file didn't open: " + e.Message); } }
    /// <summary>True once the diagram is safely on disk. It asks where, unless it knows from before.</summary>
    async Task<bool> SaveFile(bool ask)
    {
        try
        {
            var to = ask ? null : file; IStorageFile? picked = null;
            if (to == null)
            {
                picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save this diagram", SuggestedFileName = engine.Doc.Name + ".json", DefaultExtension = "json", FileTypeChoices = [diagrams] }); if (picked == null) return false; to = picked.TryGetLocalPath();
                // A plant that nobody named yet takes the name of its file.
                if (engine.Doc.Name == Diagram.Fresh().Name && Path.GetFileNameWithoutExtension(picked.Name) is { Length: > 0 } name) engine.Doc.Name = name;
            }
            var (text, now) = (System.Text.Encoding.UTF8.GetBytes(engine.Doc.Write()), stamp); if (to != null) { await WriteWhole(to, text); file = to; } else { await using var s = await picked!.OpenWriteAsync(); s.SetLength(0); await s.WriteAsync(text); }
            saved = now; Say("Saved " + (to != null ? Path.GetFileName(to) : picked!.Name) + "."); return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The diagram wasn't saved: " + e.Message); return false; }
    }
    // Written beside the old file first, and swapped in when it's whole. A power cut leaves the old one or the new one, never half of one.
    static async Task WriteWhole(string path, byte[] text) { var half = path + ".saving"; await using (var s = File.Create(half)) { await s.WriteAsync(text); s.Flush(true); } File.Move(half, path, true); }
}
