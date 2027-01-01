using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

// Windows' own libraries come from Windows, and never from the folder that this program was downloaded to.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace Harmonia.Exe;

/// <summary>The small window that says that Harmonia is getting ready. It is drawn with what every Windows has, because nothing else is unpacked yet.
/// It shows when there's something to wait for, and not when Harmonia opens at once.</summary>
[SupportedOSPlatform("windows")]
static unsafe partial class Ready
{
    const int Wide = 420, High = 132; static readonly Stopwatch since = Stopwatch.StartNew(); static volatile string words = "Opening."; static volatile bool wanted; static double part, shown = -1; static nint window; static uint dots = 96; static bool dark, seen, over;
    static int Px(double v) => (int)Math.Round(v * dots / 96);

    /// <summary>Does the work on the side, and answers what it answers.</summary>
    public static string? During(Func<Action<string, double>, string?> work)
    {
        string? answer = null; dots = GetDpiForSystem(); uint light = 1, size = 4; RegGetValueW(unchecked((int)0x80000001), @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0x10, null, &light, &size); dark = light == 0;
        fixed (char* name = "HarmoniaReady")
        {
            var c = new Kind { size = (uint)sizeof(Kind), style = 0x20000, act = &Act, program = GetModuleHandleW(null), pointer = LoadCursorW(0, 32514), name = name }; RegisterClassExW(&c);
            window = CreateWindowExW(0x40000, "HarmoniaReady", "Harmonia is getting ready", 0x80000000, (GetSystemMetrics(0) - Px(Wide)) / 2, (GetSystemMetrics(1) - Px(High)) / 2, Px(Wide), Px(High), 0, 0, c.program, 0);
        }
        var round = 2; DwmSetWindowAttribute(window, 33, &round, 4); SetTimer(window, 1, 40, 0);
        var t = new Thread(() => { try { answer = work((w, p) => { if (w != "") words = w; Volatile.Write(ref part, p); wanted = true; }); } finally { over = true; PostMessageW(window, 0x8001, 0, 0); } }) { IsBackground = true }; t.Start();
        Message m; while (GetMessageW(&m, 0, 0, 0) > 0) { TranslateMessage(&m); DispatchMessageW(&m); } return answer;
    }

    [UnmanagedCallersOnly]
    static nint Act(nint w, uint what, nint a, nint b)
    {
        switch (what)
        {
            case 0x0113: if (!seen && !over && (wanted || since.ElapsedMilliseconds > 1500)) { seen = true; ShowWindow(w, 5); SetForegroundWindow(w); } if (seen && Math.Abs(shown - Volatile.Read(ref part)) > 0.002) InvalidateRect(w, 0, 0); return 0; // the timer
            case 0x8001: DestroyWindow(w); return 0; // the work is done
            case 0x0002: PostQuitMessage(0); return 0;
            case 0x0014: return 1; // nothing to wipe: every dot is painted below
            case 0x0084: return 2; // it can be dragged anywhere
            case 0x000F: Paint(w); return 0;
            default: return DefWindowProcW(w, what, a, b);
        }
    }

    static void Paint(nint w)
    {
        Sheet s; var screen = BeginPaint(w, &s); int wide = Px(Wide), high = Px(High); nint dc = CreateCompatibleDC(screen), map = CreateCompatibleBitmap(screen, wide, high), was = SelectObject(dc, map); shown = Volatile.Read(ref part);
        void Fill(double x, double y, double wd, double h, uint colour) { var r = new Box { l = Px(x), t = Px(y), r = Px(x + wd), b = Px(y + h) }; var brush = CreateSolidBrush(colour); FillRect(dc, &r, brush); DeleteObject(brush); }
        void Write(string text, double y, double size, int weight, uint colour) { var font = CreateFontW(-Px(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI"); var old = SelectObject(dc, font); SetBkMode(dc, 1); SetTextColor(dc, colour); var r = new Box { l = Px(104), t = Px(y), r = Px(Wide - 20), b = Px(High) }; DrawTextW(dc, text, -1, &r, 0x8800); SelectObject(dc, old); DeleteObject(font); }
        // Windows writes its colours backwards: blue, green, red.
        uint face = dark ? 0x28231Du : 0xFFFFFFu, edge = dark ? 0x4A423Au : 0xDAD3CBu, ink = dark ? 0xF2EEEAu : 0x2B2217u, soft = dark ? 0xB8AEA4u : 0x6B6051u, work = dark ? 0xC4B84Eu : 0x7F7717u, bare = dark ? 0x3F3730u : 0xEEE9E4u;
        Fill(0, 0, Wide, High, edge); Fill(1, 1, Wide - 2, High - 2, face); var icon = LoadImageW(GetModuleHandleW(null), 32512, 1, Px(56), Px(56), 0); if (icon != 0) { DrawIconEx(dc, Px(26), Px(36), icon, Px(56), Px(56), 0, 0, 3); DestroyIcon(icon); }
        Write("Harmonia", 28, 20, 600, ink); Write(words, 58, 14, 400, soft); Fill(104, 94, 288, 4, bare); Fill(104, 94, 288 * Math.Clamp(shown, 0, 1), 4, work);
        BitBlt(screen, 0, 0, wide, high, dc, 0, 0, 0xCC0020); SelectObject(dc, was); DeleteObject(map); DeleteDC(dc); EndPaint(w, &s);
    }

    /// <summary>Says what went wrong, and waits until it's read.</summary>
    public static void Tell(string what) => MessageBoxW(0, what, "Harmonia", 0x10 | 0x10000 | 0x40000);
    /// <summary>Lets the window that opens come to the front.</summary>
    public static void Allow(int program) => AllowSetForegroundWindow((uint)program);
    /// <summary>Whether this program has a window on the screen.</summary>
    public static bool Shows(int program) { var q = new Question { program = (uint)program }; EnumWindows(&Look, (nint)(&q)); return q.found != 0; }
    struct Question { public uint program; public int found; }
    [UnmanagedCallersOnly] static int Look(nint w, nint q) { uint whose; GetWindowThreadProcessId(w, &whose); if (whose != ((Question*)q)->program || IsWindowVisible(w) == 0) return 1; ((Question*)q)->found = 1; return 0; }

    struct Box { public int l, t, r, b; }
    struct Message { public nint window; public uint what; public nint a, b; public uint time; public int x, y; public uint more; }
    struct Sheet { public nint dc; public int wipe; public Box box; public int restore, update; public fixed byte more[32]; }
    struct Kind { public uint size, style; public delegate* unmanaged<nint, uint, nint, nint, nint> act; public int more, each; public nint program, icon, pointer, ground; public char* menu, name; public nint small; }
    [LibraryImport("user32")] private static partial ushort RegisterClassExW(Kind* c);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint CreateWindowExW(uint more, string name, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint program, nint what);
    [LibraryImport("user32")] private static partial int GetMessageW(Message* m, nint w, uint from, uint to);
    [LibraryImport("user32")] private static partial int TranslateMessage(Message* m);
    [LibraryImport("user32")] private static partial nint DispatchMessageW(Message* m);
    [LibraryImport("user32")] private static partial int PostMessageW(nint w, uint what, nint a, nint b);
    [LibraryImport("user32")] private static partial void PostQuitMessage(int code);
    [LibraryImport("user32")] private static partial nint DefWindowProcW(nint w, uint what, nint a, nint b);
    [LibraryImport("user32")] private static partial int DestroyWindow(nint w);
    [LibraryImport("user32")] private static partial int ShowWindow(nint w, int how);
    [LibraryImport("user32")] private static partial int SetForegroundWindow(nint w);
    [LibraryImport("user32")] private static partial int AllowSetForegroundWindow(uint program);
    [LibraryImport("user32")] private static partial int InvalidateRect(nint w, nint box, int wipe);
    [LibraryImport("user32")] private static partial nint SetTimer(nint w, nint id, uint every, nint act);
    [LibraryImport("user32")] private static partial nint LoadCursorW(nint program, nint name);
    [LibraryImport("user32")] private static partial nint LoadImageW(nint program, nint name, uint kind, int w, int h, uint how);
    [LibraryImport("user32")] private static partial int DrawIconEx(nint dc, int x, int y, nint icon, int w, int h, uint step, nint brush, uint how);
    [LibraryImport("user32")] private static partial int DestroyIcon(nint icon);
    [LibraryImport("user32")] private static partial int GetSystemMetrics(int what);
    [LibraryImport("user32")] private static partial uint GetDpiForSystem();
    [LibraryImport("user32")] private static partial nint BeginPaint(nint w, Sheet* s);
    [LibraryImport("user32")] private static partial int EndPaint(nint w, Sheet* s);
    [LibraryImport("user32")] private static partial int FillRect(nint dc, Box* r, nint brush);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int DrawTextW(nint dc, string text, int n, Box* r, uint how);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int MessageBoxW(nint owner, string text, string title, uint how);
    [LibraryImport("user32")] private static partial int EnumWindows(delegate* unmanaged<nint, nint, int> look, nint what);
    [LibraryImport("user32")] private static partial uint GetWindowThreadProcessId(nint w, uint* program);
    [LibraryImport("user32")] private static partial int IsWindowVisible(nint w);
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleBitmap(nint dc, int w, int h);
    [LibraryImport("gdi32")] private static partial nint SelectObject(nint dc, nint thing);
    [LibraryImport("gdi32")] private static partial int DeleteObject(nint thing);
    [LibraryImport("gdi32")] private static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32")] private static partial nint CreateSolidBrush(uint colour);
    [LibraryImport("gdi32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint CreateFontW(int h, int w, int slant, int turn, int weight, uint italic, uint under, uint strike, uint set, uint precise, uint clip, uint smooth, uint pitch, string name);
    [LibraryImport("gdi32")] private static partial int SetBkMode(nint dc, int how);
    [LibraryImport("gdi32")] private static partial uint SetTextColor(nint dc, uint colour);
    [LibraryImport("gdi32")] private static partial int BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
    [LibraryImport("kernel32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint GetModuleHandleW(string? name);
    [LibraryImport("dwmapi")] private static partial int DwmSetWindowAttribute(nint w, uint what, int* value, uint size);
    [LibraryImport("advapi32", StringMarshalling = StringMarshalling.Utf16)] private static partial int RegGetValueW(nint key, string path, string name, uint kind, uint* found, uint* value, uint* size);
}
