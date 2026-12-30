using System.Text.Json.Nodes;
using Harmonia.Canvas;

/// <summary>Plays the plant view as a window would, picture after picture. Mirrors web/films.js.</summary>
static class Films
{
    public static readonly Palette[] Looks = [Palette.Light, Palette.Dark, Palette.LightCalm, Palette.DarkCalm];
    /// <summary>Name, diagram, engine steps between two readings, and what happens at which picture. A picture is 40 milliseconds, and new readings come with every third.</summary>
    public static readonly (string Name, string File, int Steps, Dictionary<int, string> Events)[] All =
    [
        ("water, a normal day", "water-power.json", 1, []), ("water, stop and start", "water-power.json", 1, new() { [10] = "press go", [60] = "press go" }), ("water, pump fails", "water-power.json", 6, new() { [5] = "fault pump", [90] = "accept eq.pump", [120] = "fault " }), ("water, valve fails", "water-power.json", 6, new() { [5] = "fault valve" }), ("water, sensor fails", "water-power.json", 6, new() { [5] = "fault sensor", [100] = "less" }), ("water, evening", "water-power.json", 40, []),
        ("leach, a normal day", "leach-tank.json", 8, []), ("leach, probe fails", "leach-tank.json", 8, new() { [20] = "fault probe" }), ("leach, blower fails", "leach-tank.json", 8, new() { [20] = "fault blower", [100] = "pause" }),
        ("own equipment", "own-equipment.json", 1, new() { [60] = "fault silent", [110] = "fault " }), ("readings stop coming", "water-power.json", 1, new() { [20] = "stuck" })
    ];
    public const int Last = 160; public static readonly int[] Shots = [0, 6, 15, 25, 40, 64, 70, 76, 90, 110, 130, 160];
    public static void Play((string Name, string File, int Steps, Dictionary<int, string> Events) film, Diagram d, Catalog cat, Action<int, PlantView, Motion> shot)
    {
        var e = new Engine(d, cat); e.WarmUp(); var v = new PlantView(e); var m = v.Motion = new Motion(v); bool running = true, stuck = false;
        for (var k = 0; k <= Last; k++)
        {
            var words = film.Events.GetValueOrDefault(k, "").Split(' ', 2); var arg = words.ElementAtOrDefault(1) ?? "";
            switch (words[0]) { case "fault": ((ISimulated)e.Plant).Fault = arg; break; case "press": e.Press(arg); break; case "accept": e.Accept(arg); break; case "less": m.Less = true; break; case "pause": running = false; break; case "stuck": stuck = true; break; }
            if (k % 3 == 0 && running && !stuck) for (var i = 0; i < film.Steps; i++) e.Step(d.Step); m.Tick(k * 40, running); shot(k, v, m);
        }
    }
    static Tape Write(Action<Tape> draw, bool keep = false) { var t = new Tape(keep); draw(t); return t; }
    /// <summary>The layers of one picture, in the order in which they are written down, each with a name.</summary>
    public static IEnumerable<(string Name, Action<ILightPainter> Draw)> Layers(PlantView v, Motion m, Palette C, double now)
    {
        yield return ("the background", p => v.Back(p, C)); foreach (var q in v.Engine.Doc.View.Pipes) yield return ($"the pipe from {q.From} to {q.To}", p => v.PipeLive(p, C, q, m));
        foreach (var it in v.Engine.Doc.View.Items) { yield return ("the moving part of " + it.Id, p => v.Live(p, C, it, m)); yield return ("the words of " + it.Id, p => v.Words(p, C, it)); yield return ("the alarm mark of " + it.Id, p => v.Marks(p, C, it, m, now)); }
    }
    /// <summary>What differs from the page's list, with the first layer that does.</summary>
    public static List<string> Compare(string[] expected, Func<string, Diagram> load, Catalog cat, string? dump = null)
    {
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>(); var lines = expected.ToDictionary(l => l[..l.LastIndexOf('|')], l => l[(l.LastIndexOf('|') + 1)..].Split(' '));
        Parallel.ForEach(All, film => Play(film, load(film.File), cat, (k, v, m) =>
        {
            var n = Array.IndexOf(Shots, k); if (n < 0) return; if (!lines.TryGetValue($"{film.Name}|{k}", out var want)) { wrong.Add($"{film.Name}, picture {k}: the page has no such picture"); return; } var i = 0;
            foreach (var (name, draw) in Layers(v, m, Looks[n % 4], k * 40)) { var t = Write(draw, dump != null); if (i >= want.Length || t.Hash[4..] != want[i]) { wrong.Add($"{film.Name}, picture {k}: {name} looks different"); if (dump != null) { File.WriteAllText(dump, $"{film.Name}|{k}|{name}\n{t.Written}"); dump = null; } } i++; }
            if (i != want.Length) wrong.Add($"{film.Name}, picture {k}: {i} layers, and the page has {want.Length}");
        }));
        return [.. wrong.Order()];
    }
}
