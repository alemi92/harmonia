using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Harmonia.Canvas;
using Harmonia.RapidScada;

namespace Harmonia.Desktop;

// The window on a running site. Everything it shows then comes from Rapid SCADA's server, and everything a person does goes there. The rules run in the server, so closing this window changes nothing at the plant.
public partial class MainWindow
{
    readonly CheckBox mayswitch = new() { Content = "Rules may switch machines", IsVisible = false }; readonly Button putToWork; readonly TextBlock draft = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }; readonly Border notice = new() { Padding = new Thickness(14, 6), IsVisible = false, BorderThickness = new Thickness(0, 0, 0, 1) };
    ServerLink? link; ServerMirror? mirror; string? siteFolder; string running = ""; bool wasUp, asking; int waiting; DateTime lookedAt;
    bool OnSite => mirror != null;

    /// <summary>Opens the site in a folder that Harmonia.Start made, and asks who is there.</summary>
    public void OpenSite(string folder) => Opened += async (_, _) => { siteFolder = Path.GetFullPath(folder); await Connect(); };

    async void ConnectPressed() { if (await MayLeave()) await Connect(); }
    async Task Connect()
    {
        if (asking) return; asking = true;
        try
        {
            TextBox file = new() { Text = siteFolder is { } f ? Path.Combine(f, "app.xml") : "", PlaceholderText = "app.xml in the site's folder" }, host = new() { PlaceholderText = "This computer" }, user = new() { PlaceholderText = "operator" }, pass = new() { PasswordChar = '•' }; var why = Words(""); why.Foreground = AvaloniaPainter.Brush(Colours().Bad);
            var ask = new Window { Title = "Connect to Rapid SCADA", Width = 440, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner }; var form = new StackPanel { Margin = new Thickness(18), Spacing = 6 }; ask.Content = form; Button go = null!;
            form.Children.Add(Words("The site's file. Harmonia.Start puts it in the site's folder. Take a copy of it to another computer to look from there.")); form.Children.Add(file); form.Children.Add(Tool("Choose the file", async () => { var found = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose the site's app.xml", FileTypeFilter = [new("Site file") { Patterns = ["*.xml"] }] }); if (found.Count > 0 && found[0].TryGetLocalPath() is { } p) file.Text = p; }));
            foreach (var (label, box) in new[] { ("Name or address of the site's computer", host), ("Your name", user), ("Your password (not saved)", pass) }) { form.Children.Add(Words(label)); form.Children.Add(box); }
            form.Children.Add(Words("The first names and passwords are in passwords.txt, in the site's folder.")); form.Children.Add(why); go = Tool("Connect", async () =>
            {
                go.IsEnabled = false; why.Text = "Connecting…"; var no = await TryConnect((file.Text ?? "").Trim(), (host.Text ?? "").Trim(), (user.Text ?? "").Trim(), pass.Text ?? ""); go.IsEnabled = true; if (no == null) ask.Close(); else why.Text = no;
            });
            form.Children.Add(go); go.IsDefault = true; await ask.ShowDialog(this);
        }
        finally { asking = false; }
    }
    // Answers why not, or null once the site is on the screen.
    async Task<string?> TryConnect(string file, string host, string user, string password)
    {
        if (!File.Exists(file)) return "That file isn't there."; ServerLink next; try { next = new ServerLink(ServerLink.Options(file, host == "" ? null : host)); } catch (Exception e) when (e is IOException or System.Xml.XmlException or FormatException or InvalidDataException or UnauthorizedAccessException) { return "That isn't a site's file: " + e.Message; }
        try
        {
            if (await next.SignIn(user, password) is { } no) { next.Dispose(); return no; } var text = await next.Diagram(); var d = Diagram.Read(text, cat); if (await next.Mismatch(d.Points.Build(d, cat)) is { } wrong) { next.Dispose(); return "This site isn't as it should be, so it isn't shown. " + wrong; }
            siteFolder = Path.GetDirectoryName(Path.GetFullPath(file)); if (link is { } old) _ = Task.Run(old.Dispose); link = next; Follow(text, d); span.SelectedIndex = 0; Turn("Operate"); return null;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { next.Dispose(); return e.GetBaseException().Message; }
    }
    void Follow(string text, Diagram d)
    {
        var (l, m) = (link!, new ServerMirror(link!, d, cat)); running = d.Write(); mirror = null; Use(m.Show(d, cat), false); (link, mirror) = (l, m); saved = stamp; wasUp = true; m.Answered += (act, no) => Dispatcher.UIThread.Post(() => { waiting = Math.Max(0, waiting - 1); Say(no == null ? "Done. " + Told(act) : "Not done: " + no); Side(); }); ShowLive();
    }
    string Told(Act a) => (engine.Find(a.On)?.Title ?? engine.Alarms.Find(q => q.Key == a.On)?.Text ?? "") is { Length: > 0 } n ? n + "." : "";
    /// <summary>Something was sent. The answer comes a moment later, through Answered.</summary>
    void Sent(string? no) { if (no != null) Say(no); else if (OnSite) { waiting++; Say("Sent. Waiting for the plant's answer."); } }
    void LeaveLive() { if (link == null) return; var old = link; link = null; mirror = null; _ = Task.Run(old.Dispose); if (!broken) banner.IsVisible = false; ShowLive(); }

    // The toolbar, for a live site or for a simulation.
    void ShowLive()
    {
        switches.IsVisible = mayswitch.IsVisible = OnSite; if (tab == "Devices") Side(); mayswitch.IsEnabled = link?.Who?.MayChange == true; signOut.IsVisible = OnSite; if (OnSite) { play.IsEnabled = speed.IsEnabled = false; var faults = Simulations.For(engine.Doc.Plant).Faults; filling = true; fault.ItemsSource = faults.Select(f => f.Label).ToArray(); fault.SelectedIndex = -1; filling = false; }
        ShowDraft();
    }
    readonly SignButton signOut;
    void ShowDraft() { var changed = OnSite && stamp != saved; notice.IsVisible = changed; draft.Text = "Changed here only. The plant still runs the diagram before it."; putToWork.IsEnabled = link?.Who?.MayChange == true; }

    void LiveTick(double gone)
    {
        if (link is not { } l || mirror is not { } m) return; engine.Follow(m, gone); filling = true; var may = m.Get(PointMap.Sys.Live); mayswitch.IsChecked = may == null ? null : may == 1; var practice = m.Get(PointMap.Sys.Fault); fault.IsEnabled = practice != null && l.Who?.MayChange == true; fault.SelectedIndex = practice is { } p && p < fault.ItemCount ? (int)p : -1; filling = false; ShowDraft();
        // Without contact it says so across the whole window, because a person may be looking at one machine and not at the alarm list.
        if (!broken) { banner.IsVisible = !l.Up; if (!l.Up) trouble.Text = $"NO CONTACT with Rapid SCADA since {l.Lost?.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)}. Nothing on this screen is known now. The rules may still be running at the plant."; }
        if (l.Up && !wasUp || l.Up && DateTime.UtcNow - lookedAt > TimeSpan.FromSeconds(60)) CheckDiagram(); wasUp = l.Up;
    }
    // Somebody may have put another diagram to work. This window must not go on showing the old one.
    async void CheckDiagram()
    {
        lookedAt = DateTime.UtcNow; if (link is not { } l) return;
        try
        {
            var text = await l.Diagram(); var d = Diagram.Read(text, cat); d.Points.Build(d, cat); if (!ReferenceEquals(l, link) || d.Write() == running) return;
            if (stamp != saved) { Say("Another diagram runs at the plant now. Save yours, then connect again to see it."); return; } Follow(text, d); Say("Another diagram runs at the plant now. This is it.");
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Say("The plant's diagram couldn't be read: " + e.GetBaseException().Message); }
    }

    /// <summary>Hands the diagram on the screen to the site. Harmonia.Start checks it there once more, puts it to work, and goes back to the one before if it doesn't come up.</summary>
    async void PutToWork()
    {
        if (!OnSite || siteFolder is not { } folder) return; Rebuilt(); if (findings.Where(f => f.Refuse).ToList() is { Count: > 0 } bad) { Say($"Not yet: {bad[0].Text}" + (bad.Count > 1 ? $" And {bad.Count - 1} more, listed under Logic." : "")); return; }
        if (!Directory.Exists(Path.Combine(folder, "ScadaServer"))) { Say("This only works on the site's own computer. Save the diagram, and put it in the site's folder there with the name next.json."); return; }
        var sure = false; var ask = new Window { Title = "Put this diagram to work?", Width = 420, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner }; var form = new StackPanel { Margin = new Thickness(18), Spacing = 12 }; ask.Content = form;
        form.Children.Add(Words("Every machine goes to its safe side for some seconds, and Start must be pressed again. The diagram that runs now is kept in the folder \"earlier\".")); var row = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; row.Children.Add(Tool("Put it to work", () => { sure = true; ask.Close(); })); row.Children.Add(Tool("Not now", ask.Close)); form.Children.Add(row); await ask.ShowDialog(this); if (!sure) return;
        try
        {
            var answer = Path.Combine(folder, "next-answer.txt"); File.Delete(answer); var next = Path.Combine(folder, "next.json"); var half = next + ".saving"; var (text, now) = (engine.Doc.Write(), stamp); await File.WriteAllTextAsync(half, text); File.Move(half, next, true); putToWork.IsEnabled = false; Say("Handed over. Waiting for the plant.");
            for (var k = 0; k < 240 && !File.Exists(answer); k++) await Task.Delay(500); if (!File.Exists(answer)) { Say("No answer from the site after two minutes. Is Harmonia.Start running there? The diagram before it still counts."); return; }
            await Task.Delay(200); var said = await File.ReadAllTextAsync(answer); if (said.StartsWith("Done")) { saved = now; past.Clear(); undo.IsEnabled = false; running = ""; } Say(said); lookedAt = default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The diagram couldn't be handed over: " + e.Message); }
    }

    string LiveStatus() => link is not { } l ? "" : l.Up ? $"Live from Rapid SCADA, signed in as {l.Who?.Name}{(l.Who?.MayRun == true ? "" : ", only looking")}." + (waiting > 0 ? " Waiting for an answer." : "") + (l.Missing == "" ? "" : $" {l.Missing.TrimEnd('.')}.") : $"NO CONTACT since {l.Lost?.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)}. {l.Problem.TrimEnd('.')}.";
}
