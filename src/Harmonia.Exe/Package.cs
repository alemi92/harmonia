using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Harmonia.Exe;

/// <summary>Everything that Harmonia.exe carries behind its own end: a list of files with their size and hash, and then their contents, packed as one.
/// Each file is checked when it's unpacked, and can be checked again and put right at any time.</summary>
public sealed class Package
{
    /// <summary>One file. Path is written with slashes, and never leads out of its folder.</summary>
    public readonly record struct Entry(string Path, long Size, string Hash);
    // Written backwards here, so that the only place where it stands forwards is where the package begins.
    static readonly byte[] mark = [.. "\n1 egakcap ainomraH\n"u8.ToArray().Reverse()];
    /// <summary>Written last. Without it, every file is checked byte by byte, because a power cut may have come between.</summary>
    public const string Complete = "complete.txt";
    readonly string source; readonly long begins;
    public IReadOnlyList<Entry> Files { get; }
    /// <summary>A name for these very files. Another version has another one.</summary>
    public string Id { get; }
    public long Size => Files.Sum(f => f.Size);

    Package(string source, long begins, List<Entry> files, string id) { this.source = source; this.begins = begins; Files = files; Id = id; }

    /// <summary>Puts every file of a folder behind a program.</summary>
    public static Package Write(string program, string folder, string target, int quality = 9, Action<double>? progress = null)
    {
        var root = Path.GetFullPath(folder); var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(f => (File: f, Entry: new Entry(Path.GetRelativePath(root, f).Replace('\\', '/'), new FileInfo(f).Length, HashOf(f)))).OrderBy(f => Path.GetExtension(f.File), StringComparer.Ordinal).ThenBy(f => Path.GetFileName(f.File), StringComparer.Ordinal).ThenBy(f => f.Entry.Path, StringComparer.Ordinal).ToList();
        if (files.Count == 0) throw new InvalidDataException("There is nothing to pack in " + root); if (files.Find(f => !Fits(f.Entry.Path)) is { File: not null } odd) throw new InvalidDataException("This name can't be packed: " + odd.File);
        var list = Encoding.UTF8.GetBytes(string.Concat(files.Select(f => $"{f.Entry.Size.ToString(CultureInfo.InvariantCulture)} {f.Entry.Hash} {f.Entry.Path}\n")));
        using (var to = File.Create(target))
        {
            using (var from = File.OpenRead(program)) from.CopyTo(to); if (Find(program) >= 0) throw new InvalidDataException("This program carries a package already: " + program);
            to.Write(mark); to.Write(SHA256.HashData(list)); to.Write(BitConverter.GetBytes(list.Length)); to.Write(list);
            // A file that is there more than once is packed once. The same order is kept when it's unpacked.
            var all = files.DistinctBy(f => f.Entry.Hash).ToList(); var (whole, done) = (all.Sum(f => f.Entry.Size), 0L); using var small = new Squeezer(to, quality);
            foreach (var f in all) { using var from = File.OpenRead(f.File); var some = new byte[1 << 20]; for (int n; (n = from.Read(some)) > 0;) { small.Write(some.AsSpan(0, n)); done += n; progress?.Invoke((double)done / whole); } }
        }
        return Open(target);
    }

    /// <summary>Reads the list of what a program carries.</summary>
    public static Package Open(string program)
    {
        var at = Find(program); if (at < 0) throw new InvalidDataException("It carries no files."); using var s = new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); s.Position = at + mark.Length;
        try
        {
            using var r = new BinaryReader(s, Encoding.UTF8, true); var hash = r.ReadBytes(32); var n = r.ReadInt32(); if (n is < 1 or > 50_000_000) throw new InvalidDataException("The list of its files is damaged."); var list = r.ReadBytes(n); if (!SHA256.HashData(list).AsSpan().SequenceEqual(hash)) throw new InvalidDataException("The list of its files is damaged.");
            var files = Encoding.UTF8.GetString(list).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ', 3)).Select(p => new Entry(p[2], long.Parse(p[0], CultureInfo.InvariantCulture), p[1])).ToList(); if (files.Exists(f => !Fits(f.Path))) throw new InvalidDataException("The list of its files is damaged.");
            return new(program, s.Position, files, Convert.ToHexStringLower(hash)[..12]);
        }
        catch (Exception e) when (e is EndOfStreamException or FormatException or IndexOutOfRangeException) { throw new InvalidDataException("The list of its files is damaged."); }
    }

    /// <summary>Which files are missing or not as they should be. Looking at the sizes takes a moment, and at every byte a few seconds.</summary>
    public List<Entry> Wrong(string folder, bool everyByte)
    {
        if (!everyByte) return [.. Files.Where(f => new FileInfo(Place(folder, f)) is var i && !(i.Exists && i.Length == f.Size))];
        var wrong = new bool[Files.Count]; Parallel.For(0, Files.Count, k => { try { var i = new FileInfo(Place(folder, Files[k])); wrong[k] = !i.Exists || i.Length != Files[k].Size || HashOf(i.FullName) != Files[k].Hash; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { wrong[k] = true; } }); return [.. Files.Where((_, k) => wrong[k])];
    }

    /// <summary>Unpacks these files. Each one is written beside its place, checked, and only then put there.</summary>
    public void Put(string folder, IReadOnlyCollection<Entry> which, Action<double>? progress = null)
    {
        if (which.Count == 0) return; var wanted = which.GroupBy(f => f.Hash).ToDictionary(g => g.Key, g => g.ToList()); var all = Files.DistinctBy(f => f.Hash).ToList(); var (whole, done) = (all.Sum(f => f.Size), 0L); var left = wanted.Count;
        using var s = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan); s.Position = begins; using var open = new BrotliStream(s, CompressionMode.Decompress); var some = new byte[1 << 17];
        foreach (var f in all)
        {
            var places = wanted.GetValueOrDefault(f.Hash); var part = places == null ? null : Place(folder, places[0]) + ".part"; if (part != null) Directory.CreateDirectory(Path.GetDirectoryName(part)!); using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            try
            {
                using (var to = part == null ? null : new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17))
                {
                    for (var still = f.Size; still > 0;) { int n; try { n = open.Read(some, 0, (int)Math.Min(some.Length, still)); } catch (InvalidOperationException) { n = 0; } catch (InvalidDataException) { n = 0; } if (n == 0) throw new InvalidDataException("Some of it is missing or damaged."); hash.AppendData(some, 0, n); to?.Write(some, 0, n); still -= n; done += n; progress?.Invoke((double)done / whole); }
                    to?.Flush(true);
                }
                if (Convert.ToHexStringLower(hash.GetHashAndReset()) != f.Hash) throw new InvalidDataException("Some of it is missing or damaged."); if (part == null) continue;
                foreach (var more in places!.Skip(1)) { var to = Place(folder, more); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(part, to + ".part", true); using (var w = new FileStream(to + ".part", FileMode.Open, FileAccess.ReadWrite)) w.Flush(true); Settle(to); }
                Settle(Place(folder, places![0]));
            }
            catch when (part != null) { try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }
            if (--left == 0) break; // the rest is there already
        }
    }

    // A virus scanner may hold a new file for a moment.
    static void Settle(string place) { if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(place + ".part", (UnixFileMode)0b111_101_101); for (var k = 0; ; k++) try { File.Move(place + ".part", place, true); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && k < 40) { Thread.Sleep(250); } }
    static string Place(string folder, Entry f) => Path.Combine(folder, f.Path.Replace('/', Path.DirectorySeparatorChar));
    static bool Fits(string path) => path.Length is > 0 and < 200 && !path.Any(c => c is '\\' or ':' or '\n' || char.IsControl(c)) && path.Split('/').All(p => p is not ("" or "." or "..")) && !path.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
    static string HashOf(string file) { using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 17, FileOptions.SequentialScan); return Convert.ToHexStringLower(SHA256.HashData(s)); }

    // Where the package begins: right behind the program, so within its first hundred megabytes.
    static long Find(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); var some = new byte[1 << 20]; var kept = 0; long from = 0;
        while (from < 100_000_000) { var n = s.Read(some, kept, some.Length - kept); if (n == 0) return -1; var at = some.AsSpan(0, kept + n).IndexOf(mark); if (at >= 0) return from + at; var keep = Math.Min(mark.Length - 1, kept + n); some.AsSpan(kept + n - keep, keep).CopyTo(some); from += kept + n - keep; kept = keep; } return -1;
    }

    /// <summary>Brotli with the widest window there is, so that what the programs share is packed once.</summary>
    sealed class Squeezer(Stream to, int quality) : IDisposable
    {
        BrotliEncoder brotli = new(quality, 24); readonly byte[] some = new byte[1 << 17];
        public void Write(ReadOnlySpan<byte> from) { while (from.Length > 0) { brotli.Compress(from, some, out var read, out var written, false); from = from[read..]; to.Write(some, 0, written); } }
        public void Dispose() { System.Buffers.OperationStatus s; do { s = brotli.Compress([], some, out _, out var written, true); to.Write(some, 0, written); } while (s == System.Buffers.OperationStatus.DestinationTooSmall); brotli.Dispose(); }
    }
}
