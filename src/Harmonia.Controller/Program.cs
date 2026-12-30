using System.Diagnostics;
using System.Globalization;
using System.Net;
using Harmonia.Canvas;
using Harmonia.Controller;

// Harmonia.Controller diagram.json [port] [speed] [start hour]
if (args.Length == 0) { Console.Error.WriteLine("Give it a diagram: Harmonia.Controller diagram.json [port] [speed] [start hour]"); return 2; }
double Arg(int k, double d) => args.Length > k && double.TryParse(args[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : d;
var cat = Catalog.Load(); var doc = Diagram.Read(File.ReadAllText(args[0]), cat); var box = new PretendController(doc, cat, Arg(2, 1), Arg(3, 9) * 3600); using var server = new ModbusServer(box, IPAddress.Loopback, (int)Arg(1, 5020));
Console.WriteLine($"Pretend controller for \"{doc.Name}\" on port {server.Port}. Nothing real is connected."); var clock = Stopwatch.StartNew(); var before = TimeSpan.Zero; var safe = true;
// Stops when the program that started it is gone, or asks it to.
var over = false; if (Environment.GetEnvironmentVariable("HARMONIA_WATCHED") == "1") new Thread(() => { while (Console.In.ReadLine() is { } line) if (line == "stop") break; Volatile.Write(ref over, true); }) { IsBackground = true }.Start();
while (!Volatile.Read(ref over))
{
    Thread.Sleep(50); var now = clock.Elapsed; box.Step((now - before).TotalSeconds); before = now;
    if (box.Safe != safe) { safe = box.Safe; Console.WriteLine($"{DateTime.Now:HH:mm:ss} " + (safe ? "No heartbeat. Every machine is on its safe side." : "Heartbeat heard. Machines take orders again.")); }
}
return 0;
