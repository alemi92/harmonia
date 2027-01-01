using System.ComponentModel;
using System.Diagnostics;
using Harmonia.Exe;

// Harmonia.exe, as people get it. The first time it unpacks what it carries into the person's own folder. After that it only looks whether everything is still there, and opens the window.
// Whatever goes wrong is put right if it can be, and otherwise said in a window of its own: nothing here ends without a word.
var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
string? no = null; Action<string, double> say = (_, _) => { };
if (OperatingSystem.IsWindows()) no = Ready.During(tell => { say = tell; return Guarded(); }); else if ((no = Guarded()) != null) Console.Error.WriteLine(no);
if (no == null) return 0; try { Directory.CreateDirectory(Path.Combine(home, "Harmonia")); File.AppendAllText(Path.Combine(home, "Harmonia", "errors.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {no}\n\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
if (OperatingSystem.IsWindows()) Ready.Tell(no); return 1;

// Answers what went wrong in words that help, or null.
string? Guarded()
{
    try { return Open(); }
    catch (InvalidDataException e) { return $"This copy of Harmonia is damaged. Please get the file again.\n\n({e.Message})"; }
    // What Windows says when a disk is full, and then what Linux says.
    catch (IOException e) when (OperatingSystem.IsWindows() ? (e.HResult & 0xffff) is 112 or 39 : e.HResult == 28) { return $"There isn't enough room on {Path.GetPathRoot(home)} for Harmonia's files. Make some room, then open it again."; }
    catch (IOException e) { return $"Harmonia can't put its files in order. Close every window and console of Harmonia, then open it again.\n\n({e.Message})"; }
    catch (UnauthorizedAccessException e) { return $"Harmonia isn't allowed to write its files. They belong in {Path.Combine(home, "Harmonia")}.\n\n({e.Message})"; }
    catch (Win32Exception e) { return $"Windows didn't let Harmonia start. A virus scanner or a rule of this computer may be in the way.\n\n({e.Message})"; }
    catch (Exception e) { return "Harmonia can't start, because of something that nobody foresaw.\n\n" + e; }
}

string? Open()
{
    if (home == "") return "Windows doesn't say where your own files belong, so Harmonia has nowhere to put its own."; var package = Package.Open(Environment.ProcessPath!); var folder = Path.Combine(home, "Harmonia", "program", package.Id);
    Make(package, folder, false);
    for (var again = false; ; again = true)
    {
        var i = new ProcessStartInfo(Path.Combine(folder, "programs", "window", OperatingSystem.IsWindows() ? "Harmonia.exe" : "Harmonia")) { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory }; foreach (var a in args) i.ArgumentList.Add(File.Exists(a) ? Path.GetFullPath(a) : a);
        using var p = Process.Start(i) ?? throw new Win32Exception("It didn't start."); if (OperatingSystem.IsWindows()) Ready.Allow(p.Id);
        // Stays until the window is there, because only then nothing can go wrong unseen any more.
        var since = Stopwatch.StartNew(); while (since.Elapsed.TotalSeconds < 90) { if (p.WaitForExit(40)) break; if (OperatingSystem.IsWindows() ? Ready.Shows(p.Id) : since.Elapsed.TotalSeconds > 4) return null; }
        if (!p.HasExited || p.ExitCode == 0) return null; var code = p.ExitCode;
        // It ended at once. If any of its files has changed, that is why, and they are put right. Once is enough.
        if (!again && Make(package, folder, true)) continue; return $"Harmonia stopped while it was starting (code {(code < -1 ? "0x" + code.ToString("X8") : code)}). If it wrote down why, it is in {Path.Combine(home, "Harmonia", "errors.txt")}.";
    }
}

// Sees to it that every file is there. Answers whether anything had to be written.
bool Make(Package package, string folder, bool everyByte)
{
    bool Whole() => File.Exists(Path.Combine(folder, Package.Complete)); if (!everyByte && Whole() && package.Wrong(folder, false).Count == 0) return false;
    var first = !Directory.Exists(folder); say(first ? "Getting ready. This happens only the first time." : "Checking its files.", 0); Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
    // When it's opened twice at once, the second waits for the first.
    using var one = Alone(folder + ".lock"); if (!everyByte && Whole() && package.Wrong(folder, false).Count == 0) return false;
    var wrong = package.Wrong(folder, true); if (wrong.Count > 0)
    {
        var need = wrong.Sum(f => f.Size) + 20_000_000; if (Room(folder) < need) throw new IOException("The disk is full.", OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28);
        say(first ? "Getting ready. This happens only the first time." : "Putting its files right.", 0); Directory.CreateDirectory(folder); File.Delete(Path.Combine(folder, Package.Complete)); package.Put(folder, wrong, x => say("", x));
    }
    using (var s = new FileStream(Path.Combine(folder, Package.Complete), FileMode.Create)) { s.Write("Harmonia unpacked everything here. It can be deleted while no Harmonia runs, and comes back the next time.\n"u8); s.Flush(true); }
    say("Opening.", 1); return wrong.Count > 0;
}

// A folder on a network has no drive to ask. Then it's found out while writing.
static long Room(string folder) { try { return new DriveInfo(folder).AvailableFreeSpace; } catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return long.MaxValue; } }
static FileStream Alone(string file) { var since = Stopwatch.StartNew(); while (true) try { return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (Exception e) when (e is IOException or UnauthorizedAccessException && since.Elapsed.TotalMinutes < 5) { Thread.Sleep(100); } }
