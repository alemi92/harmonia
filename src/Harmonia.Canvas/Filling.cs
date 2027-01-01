namespace Harmonia.Canvas;

/// <summary>Lets the tanks of a plant that somebody just drew fill and empty, so that its rules can be tried out. Without this their level would stand at its practice value for ever.
/// It goes by the pipes on the plant view, and only by those that are proven to flow. It is a rough stand-in: each such pipe moves six tenths of a tank in an hour.</summary>
public sealed class Filling
{
    const double AnHour = 60; readonly Dictionary<string, (double From, double Level)> levels = [];

    public void Step(PlantView view, double seconds)
    {
        var e = view.Engine; HashSet<string>? seen = null;
        foreach (var it in e.Doc.View.Items)
        {
            if (view.Shape(it) is not ("tank" or "hopper") || it.Value is not { } v || e.Find(v.Node) is not { Kind: "reading" } n || n["unit"].Trim() != "%" || !e.Invents(n) || !(seen ??= []).Add(n.Id)) continue;
            double flow = 0; foreach (var p in e.Doc.View.Pipes) { var into = PlantPipe.Side(p.To)?.Item == it.Id; if (into == (PlantPipe.Side(p.From)?.Item == it.Id) || view.Runs(p) is not ("flow", var share)) continue; flow += into ? share : -share; }
            // Somebody who types another practice value starts again from there.
            var from = n.Num("pretend"); var level = levels.TryGetValue(n.Id, out var was) && was.From == from ? was.Level : from; if (flow != 0) level = Math.Clamp(level + flow * AnHour * seconds / 3600, 0, Math.Max(100, from)); levels[n.Id] = (from, level); e.Pretend[n.Id] = level;
        }
        foreach (var gone in levels.Keys.Where(k => seen?.Contains(k) != true).ToList()) { levels.Remove(gone); e.Pretend.Remove(gone); }
    }
}
