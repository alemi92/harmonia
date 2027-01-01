using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia;
using Harmonia.Canvas;

namespace Harmonia.Desktop;

// Puts the diagram on the screen to work in a Rapid SCADA server on this computer. The starter that came with this program does it, in a console of its own, so the plant goes on when this window is closed.
public partial class MainWindow
{
    SignButton startHere = null!;
    /// <summary>The starter that came with this window, or null when it came alone.</summary>
    static string? Starter { get; } = new[] { Environment.GetEnvironmentVariable("HARMONIA_STARTER"), Path.Combine(AppContext.BaseDirectory, "..", "..", OperatingSystem.IsWindows() ? "Harmonia.Start.exe" : "Harmonia.Start") }.Where(f => !string.IsNullOrEmpty(f) && File.Exists(f)).Select(f => Path.GetFullPath(f!)).FirstOrDefault();
    /// <summary>Where the sites of this computer are kept. Only its owner can look in there, because they hold passwords.</summary>
    static string Sites => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Harmonia", "sites");
    static string FolderFor(string name) => Path.Combine(Sites, string.Concat(name.Trim().Split([.. Path.GetInvalidFileNameChars(), '.'])).Trim());
    // Whoever runs a site holds this file open.
    static bool InUse(string folder) { var f = Path.Combine(folder, "in-use"); if (!File.Exists(f)) return false; try { using var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; } }

    /// <summary>Which version this is, and whose work is in it.</summary>
    async void About()
    {
        var of = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MainWindow).Assembly)?.InformationalVersion.Split('+') ?? [""]; var licences = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "licences"));
        var ask = new Window { Title = "About Harmonia", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner }; var form = new StackPanel { Margin = new Thickness(18), Spacing = 8 }; ask.Content = form; var row = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var c in new Control[] { new TextBlock { Text = "Harmonia", FontSize = 20, FontWeight = Avalonia.Media.FontWeight.SemiBold }, Words($"Version {of[0]}{(of.Length > 1 && of[1].Length > 6 ? ", made from " + of[1][..7] : "")}"), Words("Draw a plant, wire its rules, and run it. Real plants run in Rapid SCADA, by Rapid Software. The window is made with Avalonia."), row }) form.Children.Add(c);
        if (Directory.Exists(licences)) row.Children.Add(Tool("Licences", () => { try { using var p = Process.Start(new ProcessStartInfo(licences) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { Say("The licences are in " + licences); } })); var close = Tool("Close", ask.Close); close.IsCancel = true; row.Children.Add(close); await ask.ShowDialog(this);
    }

    async void RunHere()
    {
        if (Starter is not { } starter) { Say("This window came without a server. Use the Harmonia program, or start Harmonia.Start yourself."); return; } if (OnSite) { Say("This plant runs in Rapid SCADA already. Leave the site first to start another one."); return; }
        if (engine.Doc.Nodes.Count == 0) { Say("There is nothing to run yet. Add readings and commands under Logic, or open an example."); return; } Rebuilt(); if (findings.Find(f => f.Refuse) is { } bad) { Say($"Not yet: {bad.Text} Everything that must change is listed under Logic."); return; }
        TextBox name = new() { Text = engine.Doc.Name }, address = new() { PlaceholderText = "192.168.1.20", IsVisible = false }; var with = new ComboBox { ItemsSource = new[] { "A pretend one, to try things on", "A real one, over Modbus TCP" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch }; TextBlock there = Words(""), why = Words(""); why.Foreground = AvaloniaPainter.Brush(Colours().Bad); Button go = null!; var over = false;
        var ask = new Window { Title = "Start a Rapid SCADA server", Width = 460, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner }; ask.Closed += (_, _) => over = true; var form = new StackPanel { Margin = new Thickness(18), Spacing = 6 }; ask.Content = form; var warn = Words("It only watches at first. Nothing is switched until you tick \"Rules may switch machines\"."); warn.IsVisible = false;
        void There() { var f = FolderFor(name.Text ?? ""); there.Text = Path.GetFileName(f) == "" ? "" : InUse(f) ? "A site with this name runs already. Close its console first, or choose another name." : Directory.Exists(f) ? "There is a site with this name. It gets this plant, and keeps its history and passwords. Its earlier plant is kept beside it." : ""; }
        name.TextChanged += (_, _) => There(); with.SelectionChanged += (_, _) => address.IsVisible = warn.IsVisible = with.SelectedIndex == 1; There();
        foreach (var c in new Control[] { Words("The rules then run in Rapid SCADA on this computer, and go on when you close this window. A console shows that they run. Closing the console stops them, and the machines go to their safe side."), Words("Name of the site"), name, there, Words("The controller"), with, address, warn, why }) form.Children.Add(c);
        form.Children.Add(go = Tool("Start", async () =>
        {
            var (folder, real) = (FolderFor(name.Text ?? ""), with.SelectedIndex == 1); if (Path.GetFileName(folder) == "") { why.Text = "Give it a name."; return; } if (InUse(folder)) { why.Text = "A site with this name runs already."; return; } if (real && (address.Text ?? "").Trim() == "") { why.Text = "Type the controller's address."; return; }
            go.IsEnabled = false; why.Text = "Starting. This takes up to a minute."; var no = await StartSite(starter, folder, real ? address.Text!.Trim() : null, () => over); if (over) return; go.IsEnabled = true; if (no == null) ask.Close(); else why.Text = no;
        })); go.IsDefault = true; await ask.ShowDialog(this);
    }

    // Answers why not, or null once the site runs and is on the screen.
    async Task<string?> StartSite(string starter, string folder, string? controller, Func<bool> calledOff)
    {
        try
        {
            Directory.CreateDirectory(folder); var old = Path.Combine(folder, "Views", "Harmonia", "site.json"); if (File.Exists(old)) { Directory.CreateDirectory(Path.Combine(folder, "earlier")); File.Copy(old, Path.Combine(folder, "earlier", DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".json"), true); }
            var plan = Path.Combine(folder, "from-the-window.json"); await WriteWhole(plan, System.Text.Encoding.UTF8.GetBytes(engine.Doc.Write())); var since = DateTime.UtcNow;
            // Windows gives it a console of its own this way. Elsewhere it goes on in the background.
            var i = new ProcessStartInfo(starter) { UseShellExecute = OperatingSystem.IsWindows(), WorkingDirectory = folder }; foreach (var a in new[] { plan, "--site", folder, "--no-window" }.Concat(controller == null ? [] : ["--controller", controller])) i.ArgumentList.Add(a); using var p = Process.Start(i); if (p == null) return "The server can't be started.";
            for (var k = 0; k < 360; k++)
            {
                await Task.Delay(250); if (calledOff()) return null; if (p.HasExited) return LastWords(folder) is { Length: > 0 } words ? "It stopped again. " + words : $"It stopped as soon as it started (code {p.ExitCode}). It didn't say why."; if (!Answers(folder, since)) continue;
                // Whoever starts a site on this computer can read its passwords anyway, so nobody has to type one here.
                var word = File.ReadLines(Path.Combine(folder, "passwords.txt")).FirstOrDefault(l => l.StartsWith("admin: "))?.Split(' ')[1]; if (await TryConnect(Path.Combine(folder, "app.xml"), "", "admin", word ?? "") is { } no) return "It runs, but this window can't connect to it. " + no; Say("It runs in Rapid SCADA now. You are signed in as admin."); return null;
            }
            return "It didn't come up within a minute and a half. " + LastWords(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return "It can't be started: " + e.Message; }
    }
    static bool Answers(string folder, DateTime since)
    {
        try { using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "status.json"))); return j.RootElement.GetProperty("at").GetDateTime().ToUniversalTime() > since && j.RootElement.GetProperty("health").GetString() is "Good" or "Trouble"; } catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or UnauthorizedAccessException or FormatException) { return false; }
    }
    static string LastWords(string folder) { try { var f = Path.Combine(folder, "starter.log"); return File.ReadLines(f).LastOrDefault(l => l.Trim() != "") is { } l ? "Its last words: " + l.Trim() : ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } }
}
