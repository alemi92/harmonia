using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Harmonia.Start;

/// <summary>One program that must keep running. When it stops by itself it's started again: at once, then after 2, 5, 10 and 30 seconds, so that a fault that comes back doesn't eat the computer.</summary>
public sealed class Kept(string name, string folder, string dll, string[] args, Action<string> say) : IDisposable
{
    static readonly int[] Pauses = [1, 2, 5, 10, 30]; Process? process; DateTime startedAt, nextTry; int falls; bool wanted; readonly object gate = new();
    public string Name => name; public int Id => process is { HasExited: false } p ? p.Id : 0; public int Falls => falls; public bool Up => Id != 0;
    /// <summary>Whether it has said that it's ready since it last started.</summary>
    public bool Ready { get; private set; }
    /// <summary>The program that runs .NET programs: the same one that runs this one.</summary>
    static readonly string Dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    public void Start() { lock (gate) { wanted = true; Run(); } }
    void Run()
    {
        var info = new ProcessStartInfo(File.Exists(Dotnet) ? Dotnet : "dotnet") { WorkingDirectory = folder, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true }; // without a part in our console, closing that console stops only us, and the line that closes then lets the program stop in good order
        info.ArgumentList.Add(Path.Combine(folder, dll)); foreach (var a in args) info.ArgumentList.Add(a); info.Environment["HARMONIA_WATCHED"] = "1";
        startedAt = DateTime.UtcNow; Ready = false;
        try
        {
            process = Process.Start(info); if (process == null) throw new InvalidOperationException("it didn't start");
            process.OutputDataReceived += (_, e) => { if (e.Data == "ready") Ready = true; else if (!string.IsNullOrWhiteSpace(e.Data)) say($"{name}: {e.Data}"); }; process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) say($"{name}: {e.Data}"); }; process.BeginOutputReadLine(); process.BeginErrorReadLine();
        }
        catch (Exception e) { process = null; say($"{name} can't be started: {e.Message}"); nextTry = DateTime.UtcNow.AddSeconds(30); }
    }
    /// <summary>Call it about once a second.</summary>
    public void Look()
    {
        lock (gate)
        {
            if (!wanted || Up) { if (Up && falls > 0 && (DateTime.UtcNow - startedAt).TotalMinutes > 10) falls = 0; return; }
            if (process != null) { var code = process.ExitCode; process.Dispose(); process = null; var pause = Pauses[Math.Min(falls++, Pauses.Length - 1)]; nextTry = DateTime.UtcNow.AddSeconds(pause); say($"{name} stopped by itself (code {code}). It starts again in {pause} seconds."); }
            if (DateTime.UtcNow >= nextTry) { say($"{name} starts again."); Run(); }
        }
    }
    /// <summary>For a program that still runs but no longer answers.</summary>
    public void Kill(string why) { lock (gate) { if (Up) { say($"{name} is stopped by force: {why}"); process!.Kill(true); process.WaitForExit(5000); } } }
    public void Dispose()
    {
        lock (gate)
        {
            wanted = false; if (process is not { HasExited: false } p) return; try { p.StandardInput.WriteLine("stop"); p.StandardInput.Close(); } catch (IOException) { }
            if (!p.WaitForExit(20000)) { say($"{name} doesn't stop in good order, so it's stopped by force."); p.Kill(true); p.WaitForExit(5000); } p.Dispose(); process = null;
        }
    }
}
