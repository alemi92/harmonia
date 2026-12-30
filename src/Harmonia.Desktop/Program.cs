using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Rendering.Composition;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Harmonia.Desktop;

public class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(); desktop.MainWindow = window; if (desktop.Args is ["--site", var folder, ..]) window.OpenSite(folder);
            // An error that nobody foresaw must not close the window without a word. It stays, and says so.
            Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; window.WentWrong(e.Exception); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try { return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        catch (Exception e) { Console.Error.WriteLine("Harmonia stopped because of an error, written to " + Trouble.Write(e) + ".\n" + e); return 1; }
    }
    // Things that move lie far apart. So only their own places are painted again, and not everything between them.
    // Without a graphics card, Linux keeps the last picture of the window, so that the rest of it isn't copied each time.
    internal static int Try(string what, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable("TRY_" + what), out var n) ? n : otherwise;
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().With(new CompositionOptions { UseRegionDirtyRectClipping = Try("region", 1) == 1, MaxDirtyRects = Try("rects", 8) }).With(new X11PlatformOptions { UseRetainedFramebuffer = Try("retain", 1) == 1, UseXShmFramebuffer = Try("shm", 0) == 1 }).WithInterFont().LogToTrace();
}

/// <summary>Keeps errors that nobody foresaw in a file, so that somebody can find out what happened.</summary>
static class Trouble
{
    static int written;
    /// <summary>Writes the error down, and answers where. An error that comes back many times a second is written fifty times at most.</summary>
    public static string Write(Exception e)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Harmonia", "errors.txt");
        try { if (written++ < 50) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {e}\n\n"); } return file; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return "no file, because " + x.Message; }
    }
}
