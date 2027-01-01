using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

/// <summary>The historian's chart as a control. It follows the mouse with a line, and shows the values of that moment.</summary>
sealed class ChartView : Control
{
    public HistoryChart Chart { get; } = new(); public Palette Colours { get; set; } = Palette.Light;
    public ChartView() => ClipToBounds = true;
    public override void Render(DrawingContext ctx) => Chart.Draw(new AvaloniaPainter(ctx), Colours, Bounds.Width, Bounds.Height);
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); Chart.At = Chart.TimeAt(e.GetPosition(this).X, Bounds.Width); InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Chart.At = null; InvalidateVisual(); }
}

// The tabs of the window, what stands on the ribbon for each, and the pages that aren't drawings.
public partial class MainWindow
{
    readonly Panel sheets = new(); readonly ScrollViewer panel = new() { Width = 300 }; readonly StackPanel hint = new() { Spacing = 8, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460 };
    readonly DockPanel journal = new() { IsVisible = false }, devices = new() { IsVisible = false }; readonly ChartView chart = new() { IsVisible = false }; readonly ScrollViewer examples = new() { IsVisible = false }; StackPanel designRow = null!, logicRow = null!; string shownParts = "?"; Recorder recorder = new();

    void MakeRibbon()
    {
        static TextBlock Note(string s) => new() { Text = s, Width = 330, TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.85, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) }; static void Put(StackPanel row, params Control[] groups) => row.Children.AddRange(groups);
        undo.Padding = new Thickness(10, 3); undo.MinHeight = 27; undo.VerticalAlignment = VerticalAlignment.Top; var fit = Tool("Fit", () => { if (rules) canvas.FitAll(); else board.FitAll(); }); fit.Padding = undo.Padding; fit.MinHeight = 27; fit.VerticalAlignment = VerticalAlignment.Top; ToolTip.SetTip(undo, "Takes the last change back (Ctrl+Z)"); ToolTip.SetTip(fit, "Shows the whole plant, or all of its logic"); ribbon.First(undo, fit);
        Put(ribbon.Tab("File"), Ribbon.Group("Diagram", new SignButton("New", "new", NewPressed), new SignButton("Open", "open", OpenFile), new SignButton("Save", "save", async () => await SaveFile(false)), new SignButton("Save as", "save as", async () => await SaveFile(true))), Ribbon.Group("Harmonia", new SignButton("About", "about", About)), Note("A diagram is one file: the plant, its logic and its channels. Keep a copy somewhere else."));
        calm.VerticalAlignment = VerticalAlignment.Bottom; Put(ribbon.Tab("Operate"), Ribbon.Group("Clock", play, Ribbon.Pair("Speed", speed)), Ribbon.Group("Practice", Ribbon.Pair("Try a fault", fault)), Ribbon.Group("Look", Ribbon.Pair("Movement", moves), new StackPanel { Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Children = { calm } }));
        designRow = ribbon.Tab("Design"); logicRow = ribbon.Tab("Logic");
        Put(ribbon.Tab("Alarms"), Ribbon.Group("Take along", new SignButton("Export", "export", ExportJournal)), Note("The list on the right is what's wrong now. Below is everything that happened, newest first."));
        span.SelectionChanged += (_, _) => ChartTick(); Put(ribbon.Tab("Historian"), Ribbon.Group("Show", Ribbon.Pair("Period", span)), Ribbon.Group("Take along", new SignButton("Export", "export", ExportPast)), Note("Tick up to eight readings on the right. Point at the chart to read the values of one moment."));
        startHere = new SignButton("Start server", "server", RunHere); Put(ribbon.Tab("Devices"), Ribbon.Group("Rapid SCADA", startHere, new SignButton("Connect", "connect", ConnectPressed), signOut), Ribbon.Group("Machines", new StackPanel { Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { mayswitch } }), Ribbon.Group("Controller", new SignButton("Register sheet", "export", ExportRegisters)));
        Put(ribbon.Tab("Examples"), Note("Whole plants to look at and to change. Each one opens as a copy, so you can't spoil it."));
        ribbon.Turned += Shown; MakePages();
    }

    /// <summary>Opens a tab.</summary>
    void Turn(string name) { if (ribbon.Now == name) Shown(name); else ribbon.Open(name); }
    void Shown(string name)
    {
        // File has no page of its own. It leaves the one that was open.
        if (name == "File" && tab is "Design" or "Logic" or "Operate") { board.Look(true); return; }
        tab = name; if (plant == null) return; plant.Arranging = name == "Design"; if (name == "Alarms") { plant.Selected = null; plant.SelectedPipe = null; }
        board.IsVisible = name is "Operate" or "Design" or "File"; canvas.IsVisible = name == "Logic"; journal.IsVisible = name == "Alarms"; chart.IsVisible = name == "Historian"; devices.IsVisible = name == "Devices"; examples.IsVisible = name == "Examples"; panel.IsVisible = name != "Examples";
        pageAt = default; Side(); Hint(); if (board.IsVisible) board.Redraw(); PageTick();
    }
    void Hint()
    {
        var bare = tab == "Logic" ? engine.Doc.Nodes.Count == 0 : tab is "Design" or "Operate" or "File" && engine.Doc.View.Items.Count == 0; hint.IsVisible = bare; if (!bare) return; var (a, b) = tab switch { "Logic" => ("Drag parts here from the ribbon", "Readings come in, rules work on them, and commands switch the machines."), "Design" => ("Drag equipment here from the ribbon", "Or open a whole plant under Examples."), _ => ("This plant is empty", "Put equipment on it under Design, or open a whole plant under Examples.") };
        if (hint.Children is [TextBlock one, TextBlock two]) { one.Text = a; two.Text = b; }
    }

    // What can be dragged: equipment on Design, and the parts of the rules on Logic. Made again only when the diagram has other equipment or parts of its own.
    void FillParts()
    {
        Hint(); var now = string.Join("|", engine.Doc.Types.Select(t => t.Id + t.Name + t.Shape).Concat(engine.Doc.Parts.Select(p => p.Id + p.Name))); if (now == shownParts) return; shownParts = now; designRow.Children.Clear(); logicRow.Children.Clear(); var kinds = engine.Parts.Kinds;
        Tile Own(OwnKind t) => Carry(new Tile(t.Name, "Your own equipment", (p, c) => Icons.Equipment(p, c, t.Shape), () => Add(kinds[t.Id])), t.Id, at => Add(kinds[t.Id], at)); Tile Fresh() => new("New equipment", "Define equipment that isn't here yet: its readings, its switches and its look", Icons.New, DefineOwn);
        foreach (var (group, items) in PlantView.Symbols) designRow.Children.Add(Ribbon.Group(group, items.Select(i => (Control)Carry(new Tile(i.Name, "Drag it onto the plant", (p, c) => Icons.Equipment(p, c, i.Type), () => Add(i.Type, i.Name)), i.Type, at => Add(i.Type, i.Name, at))).ToArray()));
        designRow.Children.Add(Ribbon.Group("Your own", engine.Doc.Types.Select(t => (Control)Own(t)).Append(Fresh()).ToArray()));
        foreach (var g in cat.Groups) logicRow.Children.Add(Ribbon.Group(g, Of(g))); if (Of("My parts") is { Length: > 0 } mine) logicRow.Children.Add(Ribbon.Group("My parts", mine)); logicRow.Children.Add(Ribbon.Group("Your own", engine.Doc.Types.Select(t => (Control)Own(t)).Append(Fresh()).ToArray()));
        Control[] Of(string g) => kinds.Values.Where(k => k.Group == g).Select(k => (Control)Carry(new Tile(k.Name, k.About, (p, c) => Icons.Part(p, c, k.Id, k.Group), () => Add(k)), k.Id, at => Add(k, at))).ToArray(); ribbon.Dress(designRow); ribbon.Dress(logicRow);
    }
    // While it's carried it shows on the sheet where it would land. Let go anywhere else, nothing happens.
    Tile Carry(Tile t, string what, Action<(double X, double Y)> put)
    {
        Board On() => rules ? canvas : board; t.Carried = e => { var at = On().Under(e.GetPosition(On())); On().Carry(what, at); t.Cursor = new Cursor(at != null ? StandardCursorType.DragCopy : StandardCursorType.No); };
        t.Dropped = e => { var at = On().Under(e.GetPosition(On())); On().Carry(null, null); t.Cursor = Cursor.Default; if (at is { } p) { put(p); On().Focus(); } }; t.CalledOff = () => { On().Carry(null, null); t.Cursor = Cursor.Default; }; return t;
    }

    // The pages.
    sealed record Happened(double Time, string When, string Text, bool Bad); sealed record Device(Signal Point, TextBlock Value);
    readonly ObservableCollection<Happened> happened = []; LogLine? newest; readonly TextBlock nothing = Words("Nothing has happened yet."), deviceNote = Words(""); readonly StackPanel deviceRows = new(); readonly List<Device> deviceList = []; object? deviceShape; DateTime pageAt;
    void MakePages()
    {
        foreach (var size in new[] { 22.0, 14 }) hint.Children.Add(new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = size > 20 ? 0.75 : 0.6, FontWeight = size > 20 ? FontWeight.SemiBold : FontWeight.Normal });
        static TextBlock Cell(string s, int column, bool strong = false) { var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal }; Grid.SetColumn(t, column); return t; }
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*"), Margin = new Thickness(18, 14, 18, 6), Children = { Cell("When", 0, true), Cell("What happened", 1, true) } }; DockPanel.SetDock(head, Dock.Top); journal.Children.Add(head); nothing.Margin = new Thickness(18, 4); DockPanel.SetDock(nothing, Dock.Top); journal.Children.Add(nothing);
        journal.Children.Add(new ListBox { ItemsSource = happened, Background = Brushes.Transparent, ItemTemplate = new FuncDataTemplate<Happened>((h, _) => { var t = Cell(h?.Text ?? "", 1, h?.Bad == true); if (h?.Bad == true) t.Foreground = AvaloniaPainter.Brush(Colours().Bad); return new Grid { ColumnDefinitions = new ColumnDefinitions("144,*"), Children = { Cell(h?.When ?? "", 0), t } }; }) });
        deviceNote.Margin = new Thickness(18, 14, 18, 0); DockPanel.SetDock(deviceNote, Dock.Top); devices.Children.Add(deviceNote); devices.Children.Add(new ScrollViewer { Content = deviceRows, Padding = new Thickness(18, 10) });
        var cards = new WrapPanel { Margin = new Thickness(18), ItemSpacing = 18, LineSpacing = 18 }; examples.Content = cards; foreach (var f in Catalog.Examples.Reverse()) cards.Children.Add(Example(f));
    }
    Control Example(string f)
    {
        var d = Diagram.Read(Catalog.Text(f), cat); var e = new Engine(d, cat); for (var k = 0; k < 5; k++) e.Step(d.Step); var v = new PlantView(e); var (x, y, w, h) = v.Bounds(); const double wide = 430, high = 250; var z = Math.Min((wide - 20) / w, (high - 20) / h); var about = f switch { "water-power.json" => "Solar panels, a river pump, treatment, and a clean tank for a small community.", "leach-tank.json" => "A gold leach tank, with lime in small doses and air from a blower.", _ => "" };
        var b = new Button { Width = wide + 26, Padding = new Thickness(13), HorizontalContentAlignment = HorizontalAlignment.Left, Content = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = d.Name, FontSize = 17, FontWeight = FontWeight.SemiBold }, new Picture(wide, high, (p, c) => { p.Rect(0, 0, wide, high, 4, c.Canvas); p.Push((wide - w * z) / 2 - x * z, (high - h * z) / 2 - y * z, 0, z); v.Draw(p, c); p.Pop(); }), new TextBlock { Text = about, TextWrapping = TextWrapping.Wrap, MaxWidth = wide, Opacity = 0.8 } } } };
        AutomationProperties.SetName(b, d.Name); b.Click += async (_, _) => { if (await MayLeave()) Open(Catalog.Text(f)); }; return b;
    }
    void WearPages(Palette c)
    {
        chart.Colours = c; chart.InvalidateVisual(); foreach (var p in new Panel[] { journal, devices }) p.Background = AvaloniaPainter.Brush(c.Face); examples.Background = AvaloniaPainter.Brush(c.Canvas); notice.Background = AvaloniaPainter.Brush(c.Face); notice.BorderBrush = AvaloniaPainter.Brush(c.Edge); sheets.Background = AvaloniaPainter.Brush(c.Canvas);
        foreach (var t in hint.Children.OfType<TextBlock>()) t.Foreground = AvaloniaPainter.Brush(c.Ink); foreach (var b in ((Panel)examples.Content!).Children.OfType<Button>()) { b.Background = AvaloniaPainter.Brush(c.Face); ((Picture)((Panel)b.Content!).Children[1]).Wear(c); }
    }
    void Forget() { happened.Clear(); newest = null; picks.Clear(); pickedOnce = false; fetched.Clear(); deviceShape = null; }

    /// <summary>To be called with every tick. Each page brings itself up to date about once a second.</summary>
    void PageTick()
    {
        Note(); var wrong = engine.Live().Count(a => a.Active && !a.Seen); ribbon.Badge("Alarms", wrong); var title = $"{engine.Doc.Name}{(stamp == saved ? "" : " *")} - Harmonia"; if (Title != title) Title = title;
        if (DateTime.UtcNow - pageAt < TimeSpan.FromSeconds(1)) return; pageAt = DateTime.UtcNow; if (chart.IsVisible) ChartTick(); if (devices.IsVisible) DeviceTick();
    }
    // The simulation forgets old lines, so the journal keeps its own. On a site it's the server that keeps them.
    void Note()
    {
        nothing.IsVisible = happened.Count == 0;
        if (mirror is { } m)
        {
            if (!journal.IsVisible || DateTime.UtcNow - pageAt < TimeSpan.FromSeconds(1)) return; var now = m.News.Take(1000).Select(n => new Happened(engine.Time - n.SecondsAgo, Real(n.SecondsAgo), n.Text, n.Bad)).ToList(); if (now.Count == happened.Count && (now.Count == 0 || now[0].Text == happened[0].Text && now[0].When == happened[0].When)) return; happened.Clear(); foreach (var h in now) happened.Add(h); return;
        }
        if (engine.Log.Count == 0 || ReferenceEquals(engine.Log[0], newest)) return; var upTo = newest == null ? engine.Log.Count : engine.Log.FindIndex(l => ReferenceEquals(l, newest)); if (upTo < 0) upTo = engine.Log.Count; for (var k = upTo - 1; k >= 0; k--) { var l = engine.Log[k]; happened.Insert(0, new(l.Time, $"Day {(long)(l.Time / 86400) + 1}, {Scene.Clock(l.Time)}", l.Text, l.Bad)); } newest = engine.Log[0]; while (happened.Count > 2000) happened.RemoveAt(happened.Count - 1);
    }
    double Pace => mirror?.Get(PointMap.Sys.Speed) is > 0 and var s ? s : 1;
    string Real(double ago) => DateTime.Now.AddSeconds(-ago / Pace).ToString("d MMM, HH:mm:ss", CultureInfo.InvariantCulture);

    // The historian.
    readonly ComboBox span = new() { ItemsSource = new[] { "1 hour", "8 hours", "1 day", "7 days" }, SelectedIndex = 2, MinWidth = 110 }; readonly List<(string Key, int Colour)> picks = []; bool pickedOnce; readonly Dictionary<(string, double), (double At, IReadOnlyList<PastPoint> Points)> fetched = [];
    void ChartTick()
    {
        if (!chart.IsVisible) return; var tracks = Track.Of(engine); if (!pickedOnce && tracks.Count > 0) { pickedOnce = true; foreach (var t in tracks.Where(t => t.Group == "Readings" && !t.OnOff).Take(4).Concat(tracks.Where(t => t.Group == "Machines").Take(2))) picks.Add((t.Key, picks.Count)); Side(); }
        var c = chart.Chart; double hours = new[] { 1.0, 8, 24, 168 }[Math.Max(0, span.SelectedIndex)], now = engine.Time; (c.From, c.To) = (now - hours * 3600, now); c.Lines.Clear();
        foreach (var (key, colour) in picks) if (tracks.Find(t => t.Key == key) is { } t) c.Lines.Add(new(t, colour, Past(t, c.From, now, hours)));
        // At a real site the line of time shows the date and time there. A practice plant can run faster, so it has days of its own.
        if (OnSite && Pace == 1) { var at = DateTime.Now; c.Clock = (x, full) => at.AddSeconds(x - now).ToString(full ? "d MMM HH:mm" : "HH:mm", CultureInfo.InvariantCulture); c.Shift = at.TimeOfDay.TotalSeconds - now; } else { c.Clock = (x, full) => (full ? $"Day {(long)Math.Floor(x / 86400) + 1}, " : "") + Scene.Clock(x); c.Shift = 0; }
        chart.InvalidateVisual();
    }
    List<(double T, double? V)> Past(Track t, double from, double to, double hours)
    {
        var here = recorder.Past(t.Key, from, to); here.Add((to, t.Now(engine))); if (mirror is not { } m) return here; var channel = t.Key.StartsWith("f:") ? int.Parse(t.Key[2..], CultureInfo.InvariantCulture) : engine.Doc.Points.Numbers.GetValueOrDefault(t.Key); if (channel == 0) return here;
        // What the server stored comes a moment later. Until a newer answer is there, the last one stays. What came in since then is added from here.
        if (m.Past(channel, hours) is { } got) fetched[(t.Key, hours)] = (to, got); if (!fetched.TryGetValue((t.Key, hours), out var old)) return here; var all = new List<(double T, double? V)>(); foreach (var p in old.Points) { var at = old.At - p.SecondsAgo; if (all.Count > 0 && p.Lasts > 0 && at - all[^1].T > p.Lasts) all.Add((all[^1].T + p.Lasts, null)); all.Add((at, p.Value)); }
        var last = all.Count > 0 ? all[^1].T : double.NegativeInfinity; all.AddRange(here.Where(p => p.T > last)); return all;
    }
    void PastSide()
    {
        side.Children.Add(Heading("Readings")); var tracks = Track.Of(engine); if (tracks.Count == 0) { side.Children.Add(Words("There is nothing to show yet. Everything that you add under Logic can be shown here.")); return; }
        foreach (var g in tracks.GroupBy(t => t.Group))
        {
            side.Children.Add(Heading(g.Key == "Readings" ? "Measured" : g.Key, 14));
            foreach (var t in g)
            {
                var k = picks.FindIndex(p => p.Key == t.Key); var tick = new CheckBox { IsChecked = k >= 0, Content = new TextBlock { Text = t.Name + (t.Unit == "" ? "" : $" ({t.Unit})"), TextWrapping = TextWrapping.Wrap, MaxWidth = 210, FontWeight = k >= 0 ? FontWeight.SemiBold : FontWeight.Normal, Foreground = k >= 0 ? AvaloniaPainter.Brush(HistoryChart.ColourOf(picks[k].Colour, Colours())) : null } }; if (k < 0) ((TextBlock)tick.Content).ClearValue(TextBlock.ForegroundProperty); side.Children.Add(tick);
                tick.IsCheckedChanged += (_, _) =>
                {
                    if (tick.IsChecked != true) picks.RemoveAll(p => p.Key == t.Key); else if (picks.Count >= HistoryChart.Most) { tick.IsChecked = false; Say($"The chart shows {HistoryChart.Most} at a time. Take one off first."); return; } else { var free = Enumerable.Range(0, HistoryChart.Most).First(c => picks.TrueForAll(p => p.Colour != c)); picks.Add((t.Key, free)); }
                    meantAt = DateTime.UtcNow; ChartTick(); Side();
                };
            }
        }
    }

    // Files to take along.
    async Task Export(string title, string name, string kind, string pattern, Func<byte[]> make)
    {
        try
        {
            var to = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = title, SuggestedFileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())) + pattern[1..], DefaultExtension = pattern[2..], FileTypeChoices = [new(kind) { Patterns = [pattern] }] }); if (to == null) return;
            if (to.TryGetLocalPath() is { } path) await WriteWhole(path, make()); else { await using var s = await to.OpenWriteAsync(); s.SetLength(0); await s.WriteAsync(make()); } Say("Saved " + to.Name + ".");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("It wasn't saved: " + e.Message); }
    }
    // The mark at the start tells a spreadsheet program how to read letters such as ³.
    static byte[] Sheet(string text) => [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(text)];
    async void ExportPast() { ChartTick(); var c = chart.Chart; if (c.Lines.Count == 0) { Say("Tick a reading first."); return; } var real = OnSite && Pace == 1; var (now, at) = (engine.Time, DateTime.Now); await Export("Save these readings", engine.Doc.Name + " history", "Table for a spreadsheet", "*.csv", () => Sheet(c.Table(t => real ? at.AddSeconds(t - now).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : $"Day {(long)Math.Floor(t / 86400) + 1} {TimeSpan.FromSeconds(Math.Floor((t % 86400 + 86400) % 86400)):hh\\:mm\\:ss}"))); }
    async void ExportJournal() { if (happened.Count == 0) { Say("Nothing has happened yet."); return; } static string Cell(string s) => "\"" + s.Replace("\"", "\"\"") + "\""; await Export("Save what happened", engine.Doc.Name + " alarms", "Table for a spreadsheet", "*.csv", () => Sheet("When,What happened,Kind\r\n" + string.Concat(happened.Select(h => $"{Cell(h.When)},{Cell(h.Text)},{(h.Bad ? "alarm" : "")}\r\n")))); }
    /// <summary>Every point of the diagram with its channel. Worked out on a copy, so that looking changes nothing.</summary>
    List<Signal> PointsNow() { var copy = Diagram.Read(engine.Doc.Write(), cat); return copy.Points.Build(copy, cat); }
    async void ExportRegisters() { var copy = Diagram.Read(engine.Doc.Write(), cat); var points = copy.Points.Build(copy, cat); if (!points.Exists(p => p.Use is PointUse.Sensor or PointUse.Machine)) { Say("There are no channels yet. Add readings and commands first."); return; } await Export("Save the register sheet", engine.Doc.Name + " controller", "Text", "*.txt", () => System.Text.Encoding.UTF8.GetBytes(Registers.Sheet(copy, points).Replace("\n", "\r\n"))); }

    // The devices.
    void DeviceTick()
    {
        if (!ReferenceEquals(deviceShape, shape))
        {
            deviceShape = shape; deviceRows.Children.Clear(); deviceList.Clear(); var all = PointsNow().Where(p => p.Use is PointUse.Sensor or PointUse.Machine).ToList(); deviceNote.Text = all.Count == 0 ? "There are no channels yet. Every reading and every command that you add gets one by itself." : $"{all.Count} channels between the rules and the controller, over Modbus TCP.";
            Grid Line(bool strong, params string[] words) { var g = new Grid { ColumnDefinitions = new ColumnDefinitions("80,*,90,110,130"), Margin = new Thickness(0, 5) }; for (var k = 0; k < words.Length; k++) { var t = new TextBlock { Text = words[k], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0), FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal }; Grid.SetColumn(t, k); g.Children.Add(t); } deviceRows.Children.Add(g); return g; }
            if (all.Count > 0) Line(true, "Channel", "Name", "Kind", "Register", "Now"); foreach (var p in all) { var g = Line(false, p.Channel.ToString(CultureInfo.InvariantCulture), p.Name, p.Use == PointUse.Machine ? "Machine" : "Reading", p.Use == PointUse.Machine ? $"Coil {p.Slot}" : $"{Registers.ReadingAt(p.Slot)}, {Registers.ReadingAt(p.Slot) + 1}", ""); deviceList.Add(new(p, (TextBlock)g.Children[4])); }
        }
        foreach (var d in deviceList) { var v = Now(d.Point); d.Value.Text = v is not { } x ? "no signal" : d.Point.OnOff ? x != 0 ? "on" : "off" : (Scene.Fmt(x, d.Point.Digits) + " " + d.Point.Unit).Trim(); }
    }
    double? Now(Signal p)
    {
        if (mirror is { } m) return link?.Up == true ? m.Read(p.Channel) : null; foreach (var it in engine.Doc.View.Items) if (it.Run is { } r && (int)r == p.Channel) return engine.WatchOf(it).Ran;
        foreach (var n in engine.Flat.Order)
        {
            if (n.Kind == "reading" && (int)n.Num("channel") == p.Channel) return engine.Out(n.Id).ElementAtOrDefault(0); if (n.Kind == "command" && (int)n.Num("channel") == p.Channel) return engine.State(n.Id).Sent is { } on ? on ? 1 : 0 : null;
            if (engine.KindOf(n).Own is { } own) for (var j = 0; j < own.Reads.Length; j++) if ((int)n.Num("c" + j) == p.Channel) return engine.Out(n.Id).ElementAtOrDefault(j);
        }
        return null;
    }
    void DeviceSide()
    {
        if (mirror is not { } m || link is not { } l) { side.Children.Add(Heading("No device is connected")); side.Children.Add(Words("The readings are simulated in this window.")); side.Children.Add(Words("Start server puts this plant to work in Rapid SCADA on this computer, with a pretend controller or a real one. Connect opens a site that runs already.")); side.Children.Add(Words("Register sheet saves a list for whoever programs the controller.")); return; }
        side.Children.Add(Heading("Rapid SCADA")); side.Children.Add(Words(l.Up ? $"Connected. Signed in as {l.Who?.Name}." : "No contact. " + l.Problem + ".")); side.Children.Add(Words("The site's folder: " + siteFolder)); side.Children.Add(Heading("Controller")); var gone = ((AlarmBits)(int)(m.Get("a:sys.link") ?? 0)).HasFlag(AlarmBits.Active); side.Children.Add(Words(!l.Up ? "Not known now." : gone ? "No contact. It takes every machine to its safe side by itself." : m.Get(PointMap.Sys.Safe) == 1 ? "Connected, and in its safe state. Every machine is on its safe side." : "Connected, and it takes orders."));
        side.Children.Add(Words(m.Get(PointMap.Sys.Fault) != null ? "This is the pretend controller. Nothing real is connected." : m.Get(PointMap.Sys.Live) == 1 ? "The rules may switch machines." : "The rules only watch. Nothing is switched."));
    }
}
