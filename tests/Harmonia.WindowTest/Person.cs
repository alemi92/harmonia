using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Harmonia.Canvas;
using Harmonia.Desktop;

namespace Harmonia.WindowTest;

static class Search
{
    public static List<T> FindAll<T>(this Visual v) where T : Visual => v.GetVisualDescendants().OfType<T>().ToList();
}

/// <summary>Uses the window the way a person does: it looks up where something is on the screen, then moves the real mouse there and presses real keys.
/// Nothing in the program is called or changed from here. It is only looked at.</summary>
sealed class Person(string folder)
{
    public readonly List<(string What, bool Ok, string Detail)> Results = [];
    int shots;

    // Looking.
    public static T Ui<T>(Func<T> look) => Dispatcher.UIThread.Invoke(look);
    static object? Peek(object from, string field)
    {
        for (var t = from.GetType(); t != null; t = t.BaseType) if (t.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is { } f) return f.GetValue(from);
        throw new MissingFieldException(from.GetType().Name, field);
    }
    static IReadOnlyList<Window> Windows => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop ? desktop.Windows : [];
    /// <summary>True once the program has made its first window.</summary>
    public static bool Started => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: not null };
    public static MainWindow Main => Windows.OfType<MainWindow>().Single();
    public static Engine TheEngine => (Engine)Peek(Main, "engine")!;
    public static Scene TheScene => (Scene)Peek(Main, "scene")!;
    public static PlantView ThePlant => (PlantView)Peek(Main, "plant")!;
    public static CanvasView RulesSheet => (CanvasView)Peek(Main, "canvas")!;
    public static PlantBoard PlantSheet => (PlantBoard)Peek(Main, "board")!;
    public static string Said => Ui(() => ((TextBlock)Peek(Main, "log")!).Text ?? "");
    public static Window? Other(string title) => Ui(() => Windows.FirstOrDefault(w => w.Title == title));
    static string TextOf(Control c) => c switch { TextBlock t => t.Text ?? "", ContentControl { Content: string s } => s, ContentControl { Content: Control k } => TextOf(k), Panel q => q.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "", _ => "" };
    static IEnumerable<T> All<T>(Window? w) where T : Control => (w ?? Main).GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);
    /// <summary>All the words now in a window, outside the drawings.</summary>
    public static string Words(Window? w = null) => Ui(() => string.Join("\n", All<TextBlock>(w).Select(t => t.Text)));

    static Ribbon TheRibbon => (Ribbon)Peek(Main, "ribbon")!;
    public static string OpenTab => Ui(() => TheRibbon.Now);
    /// <summary>Opens a tab of the window.</summary>
    public void Tab(string name) { Click(Reach(Look<Button>("tab " + name, b => b.Tag as string == "tab " + name, null), "tab " + name)); Until(() => OpenTab == name, 2); Pause(150); }
    // What stands on another tab has to be brought up first, as a person would. Answers the tab that was open, when it had to change.
    string? Bring<T>(Func<T, bool> which) where T : Control
    {
        var (was, to) = Ui(() => (TheRibbon.Now, All<T>(null).Any(which) ? null : TheRibbon.Rows.FirstOrDefault(r => r.Row.GetLogicalDescendants().OfType<T>().Any(which)).Name ?? (((ScrollViewer)Peek(Main, "examples")!).GetLogicalDescendants().OfType<T>().Any(which) ? "Examples" : null))); if (to == null) return null; Tab(to); return was;
    }

    // Where things are, in screen dots.
    static PixelPoint Middle(Visual v) => v.PointToScreen(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2));
    public static PixelPoint On(Board b, double x, double y) => Ui(() => { double vx = (double)Peek(b, "vx")!, vy = (double)Peek(b, "vy")!, z = (double)Peek(b, "zoom")!; return b.PointToScreen(new Point(vx + x * z, vy + y * z)); });
    public static PixelPoint Head(string node) => Ui(() => TheEngine.Doc.Find(node) ?? throw new Exception("No part " + node)) is var n ? On(Ui(() => RulesSheet), n.X + 40, n.Y + 12) : default;
    public static PixelPoint Output(string node, int port) { var p = Ui(() => TheScene.OutPort(TheEngine.Doc.Find(node)!, port)); return On(Ui(() => RulesSheet), p.X, p.Y); }
    public static PixelPoint Input(string node, int port) { var p = Ui(() => Scene.InPort(TheEngine.Doc.Find(node)!, port)); return On(Ui(() => RulesSheet), p.X, p.Y); }
    public static PixelPoint Symbol(string item) { var p = Ui(() => { var i = TheEngine.Doc.View.Find(item)!; var (w, h) = ThePlant.Size(i); return (i.X + w / 2, i.Y + h / 2); }); return On(Ui(() => PlantSheet), p.Item1, p.Item2); }
    public static PixelPoint Side(string item, char side) { var p = Ui(() => ThePlant.Side(TheEngine.Doc.View.Find(item)!, side)); return On(Ui(() => PlantSheet), p.X, p.Y); }

    // Doing, with the real mouse and keyboard.
    static void Do(params string[] words)
    {
        var info = new ProcessStartInfo("xdotool") { RedirectStandardError = true }; foreach (var w in words) info.ArgumentList.Add(w);
        using var p = Process.Start(info)!; var wrong = p.StandardError.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("xdotool " + (words[0] == "type" ? "type" : string.Join(" ", words)) + ": " + wrong); // what was typed can be a password, so it stays out of the log
    }
    /// <summary>The title of the window that has the keyboard, whichever program it belongs to.</summary>
    public static string Active() { using var p = Process.Start(new ProcessStartInfo("xdotool", "getactivewindow getwindowname") { RedirectStandardOutput = true, RedirectStandardError = true })!; var name = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return name; }
    static void Pause(int ms = 120) => Thread.Sleep(ms);
    static string N(int v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public void Point(PixelPoint p) { Do("mousemove", N(p.X), N(p.Y)); Pause(70); }
    public void Click(PixelPoint p, string? holding = null) { Point(p); if (holding != null) Do("keydown", holding); Do("click", "1"); Pause(); if (holding != null) Do("keyup", holding); Pause(); }
    public void Drag(PixelPoint a, PixelPoint b, Action? half = null)
    {
        Point(a); Do("mousedown", "1"); Pause(60); for (var k = 1; k <= 8; k++) { Do("mousemove", N(a.X + (b.X - a.X) * k / 8), N(a.Y + (b.Y - a.Y) * k / 8)); Pause(25); if (k == 5) half?.Invoke(); } Do("mouseup", "1"); Pause();
    }
    public void Wheel(PixelPoint p, int turns) { Point(p); Do("click", "--repeat", N(Math.Abs(turns)), "--delay", "20", turns > 0 ? "5" : "4"); Pause(); }
    /// <summary>Drags the sheet itself, or turns the wheel over it.</summary>
    public static (double X, double Y, double Zoom) ViewOf(Board b) => Ui(() => ((double)Peek(b, "vx")!, (double)Peek(b, "vy")!, (double)Peek(b, "zoom")!));
    public void Key(string keys) { Do("key", "--clearmodifiers", keys); Pause(); }
    public void Type(string words) { Do("type", "--delay", "15", words); Pause(); }

    /// <summary>Scrolls a control into sight with the wheel, as a person would, and checks that nothing covers it.</summary>
    PixelPoint Reach(Control c, string what)
    {
        var again = 0; for (var turn = 0; turn < 60; turn++)
        {
            var (seen, at, scroll, down) = Ui(() =>
            {
                if (c.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(Long) is { } r && c.TranslatePoint(new Point(0, 0), r)?.X is { } left && (left < 0 || left + c.Bounds.Width > r.Bounds.Width)) return (false, Middle(c), Middle(r), left > 0); // a ribbon that is longer than the window
                var s = c.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(v => v.Extent.Height > v.Viewport.Height + 1); if (s == null) return (true, Middle(c), default(PixelPoint), true);
                var top = c.TranslatePoint(new Point(0, 0), s)?.Y ?? 0; return (top >= 0 && top + c.Bounds.Height <= s.Bounds.Height, Middle(c), Middle(s), top > 0);
            });
            if (!seen) { Wheel(scroll, down ? 1 : -1); continue; }
            var over = Ui(() => { var root = TopLevel.GetTopLevel(c)!; var hit = root.InputHitTest(root.PointToClient(at)) as Visual; return hit == null ? "nothing takes the click there" : hit == c || c.IsVisualAncestorOf(hit) ? "" : hit.GetType().Name + " is in front of it"; });
            if (over == "") return at;
            // A panel that was made afresh this very moment has no places yet. What really covers a button still does so a second later.
            if (++again > 10) throw new Exception($"\"{what}\" can't be clicked: {over}."); Pause(100);
        }
        throw new Exception($"\"{what}\" can't be scrolled into sight.");
    }
    T Look<T>(string what, Func<T, bool> which, Window? w) where T : Control { T? c = null; Until(() => Ui(() => (c = All<T>(w).FirstOrDefault(which)) != null), 4); return c ?? throw new Exception($"There is no {typeof(T).Name} \"{what}\" to be seen."); }
    // How often the window refused a press because the panel had just changed. A person reads that, and presses again.
    static int Slips => Ui(() => (int)Peek(Main, "slips")!);
    static bool Long(ScrollViewer v) => v.Extent.Width > v.Viewport.Width + 1 && v.HorizontalScrollBarVisibility == Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;
    /// <summary>Where something on the ribbon is, to drag it from there.</summary>
    public PixelPoint Tile(string name) { Bring<Button>(b => TextOf(b) == name); return Where(name); }
    public void Press(string button, Window? w = null) { if (w == null) Bring<Button>(b => TextOf(b) == button); if (w != null) { Click(Where(button, w)); return; } for (var go = 0; go < 6; go++) { var was = Slips; Click(Where(button, w)); if (Slips == was) return; Pause(600); } throw new Exception($"\"{button}\" kept moving away."); }
    /// <summary>Presses a button at the very moment when something else takes its place. Answers whether the window noticed.</summary>
    public bool PressAsItMoves(string button, Action change) { Pause(800); var at = Where(button); Point(at); var was = Slips; change(); Pause(150); Do("click", "1"); Pause(); return Slips > was; }
    /// <summary>Where a button is. The panel is made afresh when the plant changes, so when the one that was found is gone, this looks again, as a person would.</summary>
    PixelPoint Where(string button, Window? w = null)
    {
        for (var go = 1; ; go++) { var b = Look<Button>(button, b => TextOf(b) == button, w); try { if (!Ui(() => b.IsEffectivelyEnabled)) throw new Exception($"\"{button}\" is greyed out."); return Reach(b, button); } catch (Exception) when (go < 4 && Ui(() => TopLevel.GetTopLevel(b) == null)) { } }
    }
    /// <summary>Presses a button slowly, and does something between down and up.</summary>
    public void PressSlowly(string button, Action between) { for (var go = 0; ; go++) { var was = Slips; Point(Where(button)); Do("mousedown", "1"); Pause(60); if (Slips != was && go < 6) { Do("mouseup", "1"); Pause(600); continue; } try { between(); } finally { Do("mouseup", "1"); Pause(); } return; } }
    public void Tick(string box, Window? w = null) { var was = w == null ? Bring<CheckBox>(b => TextOf(b) == box) : null; Click(Reach(Look<CheckBox>(box, b => TextOf(b) == box, w), box)); if (was != null) Tab(was); }
    /// <summary>Fills in the box that shows this hint, or that stands under this label.</summary>
    public void Fill(string hintOrLabel, string words, Window? w = null, int which = 0)
    {
        TextBox? box = null; Until(() => Ui(() => { var hinted = All<TextBox>(w).Where(b => b.PlaceholderText == hintOrLabel).Skip(which).FirstOrDefault(); var label = All<TextBlock>(w).FirstOrDefault(t => t.Text == hintOrLabel && t.Parent is Panel); box = hinted ?? (label?.Parent is Panel p ? p.Children.SkipWhile(c => c != label).Skip(1).FirstOrDefault() as TextBox : null); return box != null; }), 4);
        if (box == null) throw new Exception($"There is no box for \"{hintOrLabel}\"."); Click(Reach(box, hintOrLabel)); Key("ctrl+a"); Type(words);
    }
    public void Choose(ComboBox list, string option)
    {
        var was = Ui(() => TopLevel.GetTopLevel(list) is null or MainWindow) ? Bring<ComboBox>(b => b == list) : null; try { Pick(list, option); } finally { if (was != null) Tab(was); }
    }
    /// <summary>The list under this label, in the panel on the right.</summary>
    public static ComboBox List(string label) => Ui(() => All<TextBlock>(null).FirstOrDefault(t => t.Text == label && t.Parent is Panel)?.Parent is Panel p ? p.Children.SkipWhile(c => (c as TextBlock)?.Text != label).Skip(1).FirstOrDefault() as ComboBox : null) ?? throw new Exception($"There is no list under \"{label}\".");
    void Pick(ComboBox list, string option)
    {
        Click(Reach(list, option)); Pause(350); var at = Ui(() => { for (var i = 0; i < list.ItemCount; i++) if (list.Items[i] as string == option) return list.ContainerFromIndex(i) is { IsEffectivelyVisible: true } c ? (PixelPoint?)Middle(c) : null; return null; });
        if (at is not { } p) throw new Exception($"\"{option}\" isn't in the open list."); Click(p); Pause(250);
    }
    public static ComboBox Faults => Ui(() => (ComboBox)Peek(Main, "fault")!);
    public static ComboBox Moves => Ui(() => (ComboBox)Peek(Main, "moves")!);
    public static ComboBox Speeds => Ui(() => (ComboBox)Peek(Main, "speed")!);

    public static bool Until(Func<bool> so, double seconds) { var end = DateTime.UtcNow.AddSeconds(seconds); while (!so()) { if (DateTime.UtcNow > end) return false; Thread.Sleep(60); } return true; }

    /// <summary>A picture of the whole screen, just as it is.</summary>
    public string Shot(string name)
    {
        Pause(250); var file = $"{++shots:00}-{name}.png"; using var p = Process.Start(new ProcessStartInfo("import") { ArgumentList = { "-window", "root", Path.Combine(folder, file) } })!; p.WaitForExit(); return file;
    }
    /// <summary>Every dot on the screen.</summary>
    public byte[] Pixels() { var file = Path.Combine(Path.GetTempPath(), "harmonia-screen.rgb"); using var p = Process.Start(new ProcessStartInfo("import") { ArgumentList = { "-window", "root", "-depth", "8", file } })!; p.WaitForExit(); return File.ReadAllBytes(file); }
    /// <summary>Films the window for some seconds, just as it is on the screen, while something happens. Then it makes the film small.</summary>
    public void Film(string name, int seconds, Action meanwhile, bool untilDone = false)
    {
        var (at, w, h) = Ui(() => { var z = Main.RenderScaling; return (Main.PointToScreen(new Point(0, 0)), (int)(Main.Bounds.Width * z) / 2 * 2, (int)(Main.Bounds.Height * z) / 2 * 2); }); string raw = Path.Combine(Path.GetTempPath(), name + ".mkv"), done = Path.Combine(folder, name + ".mp4");
        static Process Tool(string words) => Process.Start(new ProcessStartInfo("ffmpeg", "-loglevel error -y " + words) { RedirectStandardInput = true })!;
        using (var film = Tool($"-f x11grab -draw_mouse 1 -framerate 30 -video_size {w}x{h} -i {Environment.GetEnvironmentVariable("DISPLAY")}+{at.X},{at.Y} -t {seconds} -c:v libx264 -preset ultrafast -qp 0 \"{raw}\"")) { meanwhile(); if (untilDone) { film.StandardInput.Write("q"); film.StandardInput.Flush(); } film.WaitForExit(); if (film.ExitCode != 0) throw new Exception("ffmpeg ended with code " + film.ExitCode); }
        using var small = Tool($"-i \"{raw}\" -c:v libx264 -preset slow -crf 22 -pix_fmt yuv420p -movflags +faststart \"{done}\""); small.WaitForExit(); File.Delete(raw); Check("Filmed " + name, small.ExitCode == 0 && new FileInfo(done).Length is > 50_000 and < 6_000_000, $"{new FileInfo(done).Length / 1000} kB, {w} x {h}");
    }
    public void Check(string what, bool ok, string detail = "") { Results.Add((what, ok, detail)); Console.WriteLine($"{(ok ? "ok    " : "WRONG ")} {what}{(detail == "" ? "" : ": " + detail)}"); if (!ok) Shot("wrong"); }
    /// <summary>One thing to try. If it goes wrong, it's written down and the rest goes on.</summary>
    public void Try(string what, Action steps)
    {
        Console.WriteLine("--- " + what); try { steps(); } catch (Exception e) { Check(what, false, e.Message); try { foreach (var w in Ui(() => Windows.Where(w => w is not MainWindow).ToList())) Dispatcher.UIThread.Invoke(w.Close); } catch (TaskCanceledException) { } }
    }

    /// <summary>Words outside the drawings that are cut off, or that reach past the edge of their window.</summary>
    public void NothingCut(string where, Window? w = null)
    {
        var cut = Ui(() =>
        {
            var root = w ?? Main; var bad = new List<string>();
            foreach (var t in All<TextBlock>(root))
            {
                if (string.IsNullOrEmpty(t.Text) || t.Bounds.Width <= 0) continue; var needs = t.TextLayout.Width; var tall = t.TextLayout.Height; if (needs > t.Bounds.Width + 1.5 || tall > t.Bounds.Height + 1.5) { bad.Add($"\"{t.Text}\" is cut off"); continue; }
                if (t.GetVisualAncestors().OfType<ScrollViewer>().Any(Long)) continue; if (t.TranslatePoint(new Point(0, 0), root) is not { } p) continue; var scrolls = t.GetVisualAncestors().OfType<ScrollViewer>().Any(); if (p.X < -1 || p.X + t.Bounds.Width > root.ClientSize.Width + 1 || !scrolls && (p.Y < -1 || p.Y + t.Bounds.Height > root.ClientSize.Height + 1)) bad.Add($"\"{t.Text}\" is past the edge");
                if (scrolls && t.GetVisualAncestors().OfType<ScrollViewer>().First() is var s && t.TranslatePoint(new Point(0, 0), s) is { } q && q.X + t.Bounds.Width > s.Viewport.Width + 1.5) bad.Add($"\"{t.Text}\" is wider than its panel");
            }
            return bad;
        });
        Check("No words are cut off: " + where, cut.Count == 0, string.Join("; ", cut.Take(6)));
    }
}
