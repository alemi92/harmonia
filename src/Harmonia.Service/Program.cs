using System.Runtime.InteropServices;

// Harmonia.Service server | comm. It runs from its own folder inside the site's folder, as Rapid SCADA's programs do.
if (args is not ["server" or "comm"]) { Console.Error.WriteLine("Say which one to run: server or comm"); return 2; }
var done = new ManualResetEventSlim(); using var a = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; done.Set(); }); using var b = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; done.Set(); });
// When the program that started this one is gone, the line to it closes. Then this one stops in good order too, rather than run on with nobody watching.
if (Environment.GetEnvironmentVariable("HARMONIA_WATCHED") == "1") new Thread(() => { while (Console.In.ReadLine() is { } line) if (line == "stop") break; done.Set(); }) { IsBackground = true }.Start();
if (args[0] == "server") { var m = new Scada.Server.Engine.Manager(); if (!m.StartService()) { Console.Error.WriteLine("The server didn't start. Its log says why."); return 1; } Console.WriteLine("ready"); done.Wait(); m.StopService(); }
else { var m = new Scada.Comm.Engine.Manager(); if (!m.StartService()) { Console.Error.WriteLine("The link with the controller didn't start. Its log says why."); return 1; } Console.WriteLine("ready"); done.Wait(); m.StopService(); }
return 0;
