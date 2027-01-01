using System.Globalization;
using Harmonia.Canvas;

/// <summary>The historian and the ribbon's pictures: what was recorded comes back as it was, holes stay holes, and nothing that can be dragged lacks a picture.</summary>
static class PastChecks
{
    public static void Run(Catalog cat, Action<string, bool, string> ok)
    {
        var d = Diagram.Read(Catalog.Text("water-power.json"), cat); var e = new Engine(d, cat); var r = new Recorder(); var said = new Dictionary<double, double?>(); var start = 0.0;
        e.WarmUp(() => r.Take(e, d)); start = e.Time; var plant = (ISimulated)e.Plant; for (var k = 0; k < 540; k++) { plant.Fault = k is > 200 and < 400 ? "sensor" : ""; e.Step(20); r.Take(e, d); said[e.Time] = e.Out("ntu")[0]; }
        var tracks = Track.Of(e); var past = r.Past("o:ntu.0", start + 20, e.Time); ok("the historian keeps every reading as it was, to the minute", past.Count > 170 && past.Where(p => said.ContainsKey(p.T)).All(p => said[p.T] == p.V), $"{past.Count} kept");
        ok("  and a sensor that was dead leaves a hole, not its last value", past.Count(p => p.V == null) is > 60 and < 70 && past.Where(p => p.V == null).All(p => p.T > start + 200 * 20 && p.T <= start + 401 * 20), past.Count(p => p.V == null).ToString());
        ok("  and a day back is still there", r.Past("o:sun.0", e.Time - 86400, e.Time) is { Count: > 1400 } day && day.Max(p => p.V) > 15, ""); ok("  and the last hour is finer", r.Past("o:sun.0", e.Time - 3600, e.Time).Count >= 180, r.Past("o:sun.0", e.Time - 3600, e.Time).Count.ToString());
        ok("everything in a diagram that has a past can be picked, once", tracks.Count == tracks.DistinctBy(t => t.Key).Count() && tracks.Exists(t => t.Key == "f:403" && t.Group == "Machines") && tracks.Exists(t => t.Key == "o:lvl.0" && t.Unit == "%"), "");
        var c = new HistoryChart { From = e.Time - 3600, To = e.Time }; foreach (var key in new[] { "o:ntu.0", "f:403" }) c.Lines.Add(new(tracks.Find(t => t.Key == key)!, c.Lines.Count, r.Past(key, c.From, c.To))); var rows = c.Table(t => t.ToString(CultureInfo.InvariantCulture)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        ok("the exported table has a row for each moment and a column for each line", rows[0] == "Time,Cloudiness sensor (NTU),River pump running" && rows.Length > 180 && rows.All(l => l.Split(',').Length == 3), rows[0] + $", {rows.Length} rows");
        // A chart must never stop the window, whatever it's given: no lines, no points, flat lines, huge numbers, a span of nothing, a tiny window.
        var wrong = new List<string>(); foreach (var values in new double?[][] { [], [null], [5], [5, 5, 5], [0, 0], [1e300, -1e300], [double.NaN, double.PositiveInfinity], [1e-9, 2e-9], [null, 3, null, 4, null] }) foreach (var span in new[] { 0.0, 1, 3600, 1e7 }) foreach (var (w, h) in new[] { (0.0, 0.0), (50, 50), (200, 130), (1200, 700) }) foreach (var bit in new[] { false, true })
            try { var q = new HistoryChart { From = 100, To = 100 + span, At = 100 + span / 2 }; for (var k = 0; k < 3; k++) q.Lines.Add(new(new("o:x." + k, "Readings", "A reading", k == 0 ? "kW" : "%", 1, bit), k, values.Select((v, j) => (100 + j * 10.0, v)).ToList())); q.Draw(new Tape(), Palette.Light, w, h); } catch (Exception x) { wrong.Add($"{values.Length} values over {span} on {w} x {h}: {x.GetType().Name}"); }
        ok("odd readings never stop the chart", wrong.Count == 0, string.Join("; ", wrong.Take(5)));
        // The clock: a real plant's counts from the year 2000, and a practice plant has days of its own.
        var noon = (new DateTime(2027, 1, 2, 12, 0, 5) - new DateTime(2000, 1, 1)).TotalSeconds; ok("a real plant shows the date, and a practice plant its own day", Scene.Moment(noon) == "2 Jan, 12:00" && Scene.Moment(noon, "yyyy-MM-dd HH:mm:ss", true) == "2027-01-02 12:00:05" && Scene.Moment(86400 + 8 * 3600) == "Day 2, 08:00" && Scene.Moment(8 * 3600 + 7, "", true) == "Day 1, 08:00:07", Scene.Moment(noon, "", true));
        // The pictures on the ribbon.
        string Drawn(Action<Tape> draw) { var t = new Tape(); draw(t); return t.Hash; } var blank = Drawn(_ => { }); var parts = cat.Kinds.Values.ToDictionary(k => k.Id, k => Drawn(t => Icons.Part(t, Palette.Light, k.Id, k.Group))); var unknown = Drawn(t => Icons.Part(t, Palette.Light, "nothing like this", "Rules"));
        ok("every part for the rules has a picture of its own", parts.Values.Distinct().Count() == parts.Count && !parts.ContainsValue(unknown), ""); var gear = PlantView.Symbols.SelectMany(g => g.Items).Select(i => i.Type).Concat(OwnKind.Shapes).Distinct().ToDictionary(s => s, s => Drawn(t => Icons.Equipment(t, Palette.Light, s))); ok("and so has every piece of equipment", gear.Values.Distinct().Count() == gear.Count && !gear.ContainsValue(blank), "");
        var fresh = Diagram.Read(Diagram.Fresh().Write(), cat); var bare = new Engine(fresh, cat); for (var k = 0; k < 50; k++) bare.Step(1); new PlantView(bare).Draw(new Tape(), Palette.Light); new Scene(bare).Draw(new Tape(), Palette.Light); ok("an empty plant runs, draws, and has nothing to fix", fresh.Nodes.Count + fresh.View.Items.Count == 0 && Safety.Inspect(fresh, cat).Count == 0 && bare.Alarms.Count == 0 && Track.Of(bare).Count == 0, "");
    }
}
