// Harmonia.Pack <the program that opens it> <a folder with everything it needs> <the one file to make> [how hard to squeeze, 0 to 11]
using Harmonia.Exe;

if (args is not [var program, var folder, var target, ..]) { Console.Error.WriteLine("Harmonia.Pack <program> <folder> <file to make>"); return 2; }
var told = 0; var p = Package.Write(program, folder, target, args.Length > 3 ? int.Parse(args[3]) : 9, d => { if ((int)(d * 10) > told) Console.WriteLine($"{++told * 10} %"); });
// What was packed must come out again, or it's no use to anybody.
var look = Path.Combine(Path.GetTempPath(), "harmonia-pack-" + Guid.NewGuid().ToString("N")); try { p.Put(look, [.. p.Files]); if (p.Wrong(look, true) is { Count: > 0 } wrong) { Console.Error.WriteLine("It doesn't come out as it went in: " + string.Join(", ", wrong.Select(w => w.Path))); return 1; } } finally { if (Directory.Exists(look)) Directory.Delete(look, true); }
Console.WriteLine($"{target}: {p.Files.Count} files, {p.Size / 1e6:0.0} MB, packed into {new FileInfo(target).Length / 1e6:0.0} MB. Version {p.Id}."); return 0;
