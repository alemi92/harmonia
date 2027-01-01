using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

// The panel beside the plant: alarms, details of one machine, or the tools for arranging the screen.
public partial class MainWindow
{
    string shownKey = ""; readonly List<Action> fresh = [];

    // Rebuilds the panel only when something in it changed, so that a button isn't replaced while it's being pressed.
    // While the mouse or a finger is down it waits, or the button would be gone before it's let go, and the press would be lost without a word.
    // Never for longer than a few seconds, so that a release that nobody saw can't freeze the panel.
    void PlantTick() { if (plant.Arranging) return; if (PanelKey() != shownKey && DateTime.UtcNow > pressedUntil) { Side(); return; } foreach (var f in fresh) f(); }
    DateTime pressedUntil;
    void WatchPresses(Control panel)
    {
        panel.AddHandler(PointerPressedEvent, (_, e) => { if (Slipped(e.GetPosition(side))) { e.Handled = true; slips++; Say("The panel changed just as you pressed, so nothing was done. Press again."); } else pressedUntil = DateTime.UtcNow.AddSeconds(3); }, RoutingStrategies.Tunnel, true);
        panel.AddHandler(PointerWheelChangedEvent, (_, _) => meantAt = DateTime.UtcNow, RoutingStrategies.Tunnel, true);
        AddHandler(PointerPressedEvent, (_, e) => { if (e.Source is Visual v && v != panel && !panel.IsVisualAncestorOf(v)) meantAt = DateTime.UtcNow; }, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, (_, _) => pressedUntil = default, RoutingStrategies.Tunnel, true);
    }

    // The plant changes the panel by itself, and then a button can slide under a finger that is already on its way down. A press that would hit something else than what stood there half a second ago does nothing, and says so.
    // Changes that the person made count as meant: a click on the plant, or a turn of the wheel.
    readonly Queue<(DateTime When, List<(Rect At, string What)> Buttons)> stood = new(); DateTime meantAt; int slips;
    List<(Rect At, string What)> Buttons() => side.GetVisualDescendants().OfType<Button>().Where(b => b.Bounds.Width > 0).Select(b => (new Rect(b.TranslatePoint(default, side) ?? default, b.Bounds.Size), $"{b.Tag}|{b.Content}")).ToList();
    static string? At(List<(Rect At, string What)> buttons, Point p) { foreach (var b in buttons) if (b.At.Contains(p)) return b.What; return null; }
    void Remember() { var now = DateTime.UtcNow; while (stood.TryPeek(out var old) && now - old.When > TimeSpan.FromMilliseconds(500)) stood.Dequeue(); stood.Enqueue((now, Buttons())); }
    bool Slipped(Point p) { var here = At(Buttons(), p); var now = DateTime.UtcNow; return stood.Any(s => now - s.When <= TimeSpan.FromMilliseconds(500) && s.When - meantAt > TimeSpan.FromMilliseconds(250) && At(s.Buttons, p) != here); }
    // A beacon also goes on when something it depends on isn't known. Then there can be nothing in the list, and that needs saying.
    PlantItem? Ringing() => engine.Doc.View.Items.Find(i => plant.Shape(i) == "beacon" && plant.StateOf(i).On && plant.StateOf(i).Key != "none");
    string PanelKey()
    {
        var alarms = string.Join(",", engine.Alarms.Select(a => $"{a.Key}{a.Active}{a.Seen}{a.AsideUntil > engine.Time}")); if (engine.Doc.View.Find(plant.Selected) is not { } it) return $"list|{Ringing()?.Id}|{alarms}"; var w = engine.WatchOf(it);
        return $"{it.Id}|{plant.StateOf(it)}|{w.Asked}|{w.Ran}|{string.Join(",", engine.WhyOf(it).Select(r => r.Ok + r.Text.Split(':')[0]))}|{(it.Acts ?? (it.Type == "start" ? it.Node : null)) is { } go && engine.Find(go) != null && engine.State(go).Running}|{plant.Ready(it)}|{plant.ValueOf(it) == null}|{alarms}";
    }
    void Live(TextBlock t, Func<string> text) { t.Text = text(); side.Children.Add(t); fresh.Add(() => { var now = text(); if (t.Text != now) t.Text = now; }); }
    void Row(params Button?[] buttons) => Row("", buttons);
    // What the buttons are about tells one Accept from another.
    void Row(string about, params Button?[] buttons) { var r = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; foreach (var b in buttons) if (b != null) { b.Tag = about; r.Children.Add(b); } side.Children.Add(r); }

    void PlantSide()
    {
        fresh.Clear(); shownKey = plant.Arranging ? "" : PanelKey(); var it = engine.Doc.View.Find(plant.Selected);
        if (plant.Arranging) { ArrangeSide(it); return; } if (it != null) { Face(it); return; }
        var now = engine.Live().ToList(); side.Children.Add(Heading(now.Count > 0 ? "Alarms, most urgent first" : "No alarms")); if (now.Count == 0 && Ringing() is { } bell) { side.Children.Add(Words($"{bell.Label} is on all the same. Click it to see why.")); } foreach (var a in now) Card(a);
        var away = engine.Alarms.Where(a => a.AsideUntil > engine.Time).ToList(); if (away.Count > 0) { side.Children.Add(Heading("Set aside", 14)); foreach (var a in away) Card(a); }
        if (tab != "Alarms") side.Children.Add(Words("Click any equipment to see what it's doing and why."));
    }
    void Card(AlarmLine a)
    {
        var aside = a.AsideUntil > engine.Time; var head = new TextBlock { Text = $"{a.Level}  {a.Text}", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }; if (a.Active && a.Level == 1) head.Foreground = AvaloniaPainter.Brush(Colours().Bad); side.Children.Add(head);
        side.Children.Add(Words(Scene.Clock(a.Time) + (a.Active ? "" : ", over now") + (a.Seen ? ", accepted" : "") + (aside ? ", set aside until " + Scene.Clock(a.AsideUntil) : "")));
        if (a.Key != "contact") Row(a.Key, a.Seen ? null : Tool("Accept", () => { Sent(engine.Operate(new(Do.Accept, a.Key))); Side(); }), aside ? Tool("Bring back", () => { Sent(engine.Operate(new(Do.Back, a.Key))); Side(); }) : a.Active ? Tool("Set aside 1 h", () => { Sent(engine.Operate(new(Do.Aside, a.Key, 1))); Side(); }) : null);
    }

    void Face(PlantItem it)
    {
        var st = plant.StateOf(it); var w = engine.WatchOf(it); side.Children.Add(Heading(it.Label));
        if (it.Value is { } e) Live(new TextBlock { FontSize = 24, FontWeight = FontWeight.SemiBold }, () => { var (unit, digits) = engine.UnitOf(e); return plant.ValueOf(it) is { } v ? Scene.Fmt(v, digits) + " " + unit : "No data"; }); else if (st.Text != "") side.Children.Add(new TextBlock { Text = st.Text, FontSize = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (plant.OwnOf(it) is { } own) foreach (var (r, j) in own.Kind.Reads.Select((r, j) => (r, j))) Live(Words(""), () => Scene.ReadingText(r, engine.Out(own.Node.Id).ElementAtOrDefault(j)));
        // The buttons come before everything that grows and shrinks, so that they stay where they are.
        var go = it.Acts ?? (it.Type == "start" ? it.Node : null); var command = engine.Find(it.Command); var rule = engine.Doc.Find((it.Command ?? it.Node ?? it.Value?.Node)?.Split('/')[0]); Button? start = null;
        if (go != null && engine.Find(go) != null) { var run = engine.State(go).Running; start = Tool(run ? "Stop the plant" : "Start the plant", () => Sent(engine.Operate(new(run ? Do.Stop : Do.Start, go)))); start.IsEnabled = run || engine.In(go).ElementAtOrDefault(0) == 1; }
        Row(it.Id, start, command == null ? null : Tool(st.Held ? "Let the rules run it" : "Hold it off", () => Sent(engine.Operate(new(st.Held ? Do.Release : Do.Hold, command.Id)))), rule == null ? null : Tool("Show its rules", () => { scene.Selected = rule.Id; Turn("Logic"); canvas.Centre(rule.X + 90, rule.Y + 60); }), Tool("Back to alarms", () => { plant.Selected = null; Side(); }));
        if (it.Command != null) side.Children.Add(Words("The rules ask for " + (w.Asked == true ? "on" : "off") + (it.Run is > 0 ? ". It reports " + (w.Ran == null ? "nothing" : w.Ran != 0 ? "on" : "off") + "." : ".")));
        if (st.Held) side.Children.Add(Words("This isn't a safety lock. Cut the power at the machine before anyone works on it."));
        if (it.Type == "test" && engine.Find(it.Node) is { } test) TestBox(test);
        if (it.Value != null) { var trend = new Trend(w.Trend, Colours) { Height = 60 }; side.Children.Add(trend); side.Children.Add(Words("Last " + engine.Doc.View.Hours.ToString(System.Globalization.CultureInfo.InvariantCulture) + " hours")); fresh.Add(trend.InvalidateVisual); }
        if (plant.AlarmOf(it) is { } a) Card(a);
        var why = engine.WhyOf(it); if (why.Count > 0) { var on = it.Command != null ? w.Asked == true : why.All(r => r.Ok); side.Children.Add(Heading(it.Command != null ? on ? "Why the rules want it on" : "What's holding it off" : on ? "Within its limits" : "What's wrong", 14)); for (var k = 0; k < why.Count; k++) { var j = k; Live(Words(""), () => engine.WhyOf(it).ElementAtOrDefault(j) is { } r ? (r.Ok ? "✓  " : "✕  ") + r.Text : ""); } }
    }
    /// <summary>A small line of what one reading has been doing.</summary>
    sealed class Trend(PartState past, Func<Palette> colours) : Control { public override void Render(DrawingContext ctx) { ctx.DrawRectangle(AvaloniaPainter.Brush(colours().Ground), null, new Rect(Bounds.Size)); Scene.Spark(new AvaloniaPainter(ctx), colours().Line1, past, 0, 4, 6, Bounds.Width - 8, Bounds.Height - 12); } }

    /// <param name="fresh">A last choice that makes what isn't there yet, and what it does.</param>
    void Pick(string label, IEnumerable<(string Id, string Name)> list, string? now, Action<string?> set, (string Name, Action Make)? fresh = null)
    {
        var all = new List<(string Id, string Name)> { ("", "Nothing") }; all.AddRange(list); if (fresh is { } f) all.Add(("+", f.Name)); side.Children.Add(Words(label)); var box = new ComboBox { ItemsSource = all.Select(q => q.Name).ToArray(), SelectedIndex = Math.Max(0, all.FindIndex(q => q.Id == (now ?? ""))), HorizontalAlignment = HorizontalAlignment.Stretch }; side.Children.Add(box);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex < 0) return; Keep(); var id = all[box.SelectedIndex].Id; if (id == "+") fresh!.Value.Make(); else set(id == "" ? null : id); Rebuilt(); Dispatcher.UIThread.Post(Side); };
    }
    // A new part behind a piece of equipment. It lands under the others of its kind, readings on the left and commands on the right.
    Node Behind(PlantItem it, string kind, string title)
    {
        var k = engine.Parts.Kinds[kind]; var same = engine.Doc.Nodes.Where(n => n.Kind == kind).ToList(); double x = same.Count > 0 ? same.Min(n => n.X) : kind == "command" ? 560 : 0, y = same.Count > 0 ? same.Max(n => n.Y + scene.Tall(n)) + 24 : 0; (x, y) = scene.Place(x + k.Width / 2, y + k.Height / 2, k); var n = engine.Doc.Add(k, x, y); n.Title = title; return n;
    }
    // The settings of the part behind this symbol, so that nobody has to go to another tab for them.
    void BehindSide(string heading, string? id)
    {
        if (engine.Doc.Find(id) is not { } n) return; side.Children.Add(Heading(heading, 14)); var k = engine.KindOf(n); foreach (var s in k.Settings) Field(s.Label, n[s.Key], v => { n.Set[s.Key] = v; Rebuilt(); }); side.Children.Add(Tool("Show it in Logic", () => { scene.Selected = n.Id; Turn("Logic"); canvas.Centre(n.X + 90, n.Y + 60); }));
    }
    void ArrangeSide(PlantItem? it)
    {
        var d = engine.Doc; var outs = d.Nodes.SelectMany(n => engine.KindOf(n).Out.Select((o, j) => (n, o, j))).Where(q => q.o.Type == PortType.Number).Select(q => ($"{q.n.Id}.{q.j}", engine.NameOf(new End(q.n.Id, q.j)))).ToList(); static End? Ends(string? v) => v == null ? null : new End(v[..v.LastIndexOf('.')], int.Parse(v[(v.LastIndexOf('.') + 1)..])); static double? Above(string s) => Diagram.Num(s) is > 0 and var n ? n : null;
        void Speed(string label, string top, End? now, double? full, Action<End?> rate, Action<double?> most) { Pick(label, outs, now is { } e ? $"{e.Node}.{e.Port}" : null, v => rate(Ends(v))); if (now != null) Field(top, full?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", v => most(Above(v))); }
        IEnumerable<(string, string)> Of(string kind) => d.Nodes.Where(n => n.Kind == kind).Select(n => (n.Id, n.Title));
        if (plant.SelectedPipe is { } p)
        {
            side.Children.Add(Heading("Pipe or cable")); Pick("Carries", PlantPipe.Kinds.Select(k => (k, char.ToUpperInvariant(k[0]) + k[1..])), p.Kind, k => p.Kind = k ?? "water"); side.Children.Add(Words("It shows flow while all of these say they're on:"));
            foreach (var m in d.View.Items.Where(i => PlantView.IsMachine(i.Type) && (i.Command != null || i.Run is > 0) || plant.OwnOf(i) is { } own && own.Kind.Reads.Any(r => r.Type == PortType.OnOff)))
            {
                var tick = new CheckBox { Content = m.Label + (p.Flow.Contains("!" + m.Id) ? " (flows while it's off)" : ""), IsChecked = p.Flow.Contains(m.Id) }; side.Children.Add(tick);
                tick.IsCheckedChanged += (_, _) => { Keep(); p.Flow.RemoveAll(f => f.TrimStart('!') == m.Id); if (tick.IsChecked == true) p.Flow.Add(m.Id); };
            }
            Speed("Its speed follows this reading", "That reading at full speed", p.Rate, p.Full, v => p.Rate = v, v => p.Full = v); if (p.Flow.Count == 0 && p.Rate == null) side.Children.Add(Words("Nothing here says whether anything runs through it, so it's drawn full and never moves."));
            Row(Tool("Remove", board.RemovePicked), Tool("Done", () => { plant.SelectedPipe = null; Side(); })); return;
        }
        if (it != null)
        {
            var shape = plant.Shape(it); double? Opt(string s) => s.Trim() == "" ? null : Diagram.Num(s); string Txt(double? v) => v?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""; side.Children.Add(Heading("Set up this symbol")); Field("Name", it.Label, v => it.Label = v);
            if (it.Type == "own") side.Children.Add(Words("Its readings and channels are on its box under Logic."));
            else if (PlantView.IsMachine(shape))
            {
                Pick("Switched by this command", Of("command"), it.Command, v => it.Command = v, ("A new command", () => { it.Command = Behind(it, "command", it.Label).Id; it.Run ??= d.NewChannel(); Say($"{it.Label} has a command now. Wire what switches it under Logic."); }));
                Field("Channel that says it's running", Txt(it.Run), v => it.Run = Opt(v)); if (shape is "pump" or "blower") Speed("Its speed follows this reading", "That reading at full speed", it.Rate, it.Full, v => it.Rate = v, v => it.Full = v);
            }
            else if (shape is "solar" or "inverter" or "battery" or "tank" or "gauge")
            {
                Pick("Shows this reading", outs, it.Value is { } e ? $"{e.Node}.{e.Port}" : null, v => { it.Value = Ends(v); it.Node = it.Value?.Node; }, ("A new reading", () =>
                {
                    var (what, unit, pretend, digits) = shape switch { "tank" => (" level", "%", "60", "0"), "battery" => (" charge", "%", "70", "0"), "solar" or "inverter" => (" power", "kW", "20", "1"), _ => ("", "", "50", "1") }; var n = Behind(it, "reading", it.Label + what); n.Set["unit"] = unit; n.Set["pretend"] = pretend; n.Set["digits"] = digits; if (unit == "%") (n.Set["least"], n.Set["most"]) = ("0", "100");
                    it.Value = new End(n.Id, 0); it.Node = n.Id; if (shape is "solar" or "inverter") it.Full ??= 30;
                }));
                if (shape == "gauge") { Field("Bottom of the scale", Txt(it.Min), v => it.Min = Opt(v)); Field("Top of the scale", Txt(it.Max), v => it.Max = Opt(v)); Pick("Normal range from this rule", Of("range"), it.Band, v => it.Band = v); }
                if (shape is "solar" or "inverter") Field("That reading at full power", Txt(it.Full), v => it.Full = Above(v)); if (shape == "battery") Speed("Power into it, below 0 when it supplies", "That reading at full power", it.Rate, it.Full, v => it.Rate = v, v => it.Full = v);
                if (shape == "tank") { Field("Channel that says its stirrer runs", Txt(it.Run), v => { it.Run = Opt(v); it.Stir = it.Run != null; }); Pick("Air comes in from", d.View.Items.Where(i => plant.Shape(i) == "blower").Select(i => (i.Id, i.Label)), it.Bubbles, v => it.Bubbles = v); }
            }
            else if (shape == "trend") Pick("Shows this plot from Logic", Of("plot"), it.Node, v => it.Node = v, ("A new plot", () => { it.Node = Behind(it, "plot", it.Label).Id; Say("The plot is under Logic. Wire up to three readings to it there."); }));
            Row(Tool("Remove", board.RemovePicked), Tool("Done", () => { plant.Selected = null; Side(); }));
            if (it.Command != null) BehindSide("The command behind it", it.Command); if (shape is "solar" or "inverter" or "battery" or "tank" or "gauge" && it.Value is { } behind && d.Find(behind.Node)?.Kind == "reading") BehindSide("The reading behind it", behind.Node); return;
        }
        side.Children.Add(Heading("Design the plant")); Field("Name of this plant", d.Name, v => d.Name = v.Trim() == "" ? Diagram.Fresh().Name : v.Trim());
        side.Children.Add(Words("Drag equipment down from the ribbon. Drag it again to move it, and its pipes follow. Drag from one blue dot to another to join two with a pipe. Click equipment or a pipe to set it up."));
        side.Children.Add(Words("Then wire what switches the machines under Logic, and run it under Operate."));
    }

    // The form for a new kind of equipment. It becomes a box under Logic and a symbol on the plant.
    async void DefineOwn()
    {
        var names = new[] { "Pump", "Fan or motor", "Valve", "Tank", "Treatment vessel", "Meter", "Plain box" }; string[] shapes = ["pump", "blower", "valve", "tank", "vessel", "meter", "box"]; TextBox name = new() { PlaceholderText = "Borehole pump" }; var looks = new ComboBox { ItemsSource = names, SelectedIndex = 6 }; var error = Words("");
        var ask = new Window { Title = "Define your own equipment", Width = 460, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner }; var form = new StackPanel { Margin = new Thickness(18), Spacing = 6 }; ask.Content = form;
        foreach (var c in new Control[] { Words("Give it the readings it sends and the switches it takes."), Words("Name"), name, Words("Looks like"), looks, Heading("Readings, up to 5", 14) }) form.Children.Add(c);
        var reads = Enumerable.Range(0, 5).Select(_ => (Label: new TextBox { Width = 180, PlaceholderText = "Flow" }, Type: new ComboBox { ItemsSource = new[] { "Number", "On or off" }, SelectedIndex = 0, Width = 120 }, Unit: new TextBox { Width = 90, PlaceholderText = "unit" })).ToList();
        foreach (var r in reads) { var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 }; row.Children.Add(r.Label); row.Children.Add(r.Type); row.Children.Add(r.Unit); form.Children.Add(row); }
        form.Children.Add(Heading("Switches, up to 3", 14)); var cmds = Enumerable.Range(0, 3).Select(_ => new TextBox { PlaceholderText = "Run" }).ToList(); foreach (var c in cmds) form.Children.Add(c); form.Children.Add(error); name.TextChanged += (_, _) => error.Text = ""; static string Clean(TextBox t) => (t.Text ?? "").Trim();
        form.Children.Add(Tool("Add it", () =>
        {
            var list = reads.Where(r => Clean(r.Label) != "").Select(r => new OwnReading(Clean(r.Label), r.Type.SelectedIndex == 1 ? PortType.OnOff : PortType.Number, Clean(r.Unit))).ToArray(); var on = cmds.Select(Clean).Where(c => c != "").ToArray();
            if (Clean(name) == "") { error.Text = "Give it a name."; return; } if (list.Length + on.Length == 0) { error.Text = "Give it at least one reading or switch."; return; }
            Keep(); var kind = engine.Doc.Define(Clean(name), shapes[looks.SelectedIndex], list, on); engine.Compile(); Add(engine.Parts.Kinds[kind.Id]); past.Pop(); ask.Close(); Say(kind.Name + " is on both screens, with channels of its own."); // one step to undo, not two
        }));
        await ask.ShowDialog(this);
    }
}
