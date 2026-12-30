namespace Harmonia.Canvas;

/// <summary>Says which layers of the plant view have to be painted again, so that a turning pump costs no more than the pump. It never guesses: whatever looks different from what was painted is on the list.</summary>
public sealed class Stage(PlantView view)
{
    public Motion Motion { get; } = view.Motion ??= new(view);
    /// <summary>What has to be painted again after the last look.</summary>
    public bool Back { get; private set; }
    public HashSet<PlantPipe> Pipes { get; } = []; public HashSet<PlantItem> Live { get; } = []; public HashSet<PlantItem> Words { get; } = []; public HashSet<PlantItem> Marks { get; } = [];
    /// <summary>Whether something still moves, so that the next picture is worth painting soon.</summary>
    public bool Busy { get; private set; }
    int back; Palette? colours; bool calmed; double hush = -1; readonly Dictionary<PlantPipe, (int Way, string Kind)> pipes = []; readonly Dictionary<PlantItem, PlantView.Seen> lives = []; readonly Dictionary<PlantItem, (string Hash, double At)> words = []; readonly Dictionary<PlantItem, (int Level, bool Seen, double X, double Y)?> marks = [];

    /// <summary>Everything is painted again at the next look.</summary>
    public void Forget() { back = 0; pipes.Clear(); lives.Clear(); words.Clear(); marks.Clear(); }

    /// <summary>One picture further. Readings is true when new readings or a person's hand may have changed the words. Now is a count of milliseconds.</summary>
    public bool Look(double now, bool running, bool readings, Palette C)
    {
        Motion.Tick(now, running); if (!ReferenceEquals(C, colours) || Motion.Less != calmed) { Forget(); colours = C; calmed = Motion.Less; } var screen = view.Engine.Doc.View; Pipes.Clear(); Live.Clear(); Words.Clear(); Marks.Clear();
        var key = view.BackKey(); Back = key != back; back = key; var rings = false;
        foreach (var p in screen.Pipes) { var k = (view.WayKey(p), p.Kind); var f = Motion.FlowOf(p); if (!pipes.TryGetValue(p, out var was) || was != k || f.Moved || Motion.Hush != hush && f.Pace != 0) Pipes.Add(p); pipes[p] = k; } hush = Motion.Hush;
        foreach (var it in screen.Items)
        {
            var k = view.SeenOf(it, Motion); if (!lives.TryGetValue(it, out var was) || was != k || view.LiveMoved(it, Motion)) Live.Add(it); lives[it] = k;
            if (readings || !words.ContainsKey(it))
            {
                // A plot moves on with every step of a fast simulation, and it's the largest thing on the screen. Twice a second is enough for a line.
                var kept = words.TryGetValue(it, out var w); if (!kept || it.Type != "trend" || now - w.At >= 500 || now < w.At) { var t = new Tape(); view.Words(t, C, it); if (!kept || w.Hash != t.Hash) Words.Add(it); words[it] = (t.Hash, now); }
            }
            var a = view.AlarmOf(it); (int, bool, double, double)? m = a == null ? null : (a.Level, a.Seen, it.X, it.Y); var pulse = a is { Seen: false } && !Motion.Less; rings |= pulse; if (!marks.TryGetValue(it, out var q) || q != m || pulse || m != null && Motion.PoseOf(it) is { Moved: true, Ring: > 0 }) Marks.Add(it); marks[it] = m;
        }
        if (lives.Count > screen.Items.Count || pipes.Count > screen.Pipes.Count) { foreach (var it in lives.Keys.Where(i => !screen.Items.Contains(i)).ToList()) { lives.Remove(it); words.Remove(it); marks.Remove(it); } foreach (var p in pipes.Keys.Where(p => !screen.Pipes.Contains(p)).ToList()) pipes.Remove(p); }
        return Busy = Motion.Busy || rings;
    }
}

/// <summary>Chooses how many pictures a second the plant view makes. It starts with 30. It makes fewer when Harmonia works the computer hard, so that there's always time left for readings, alarms and clicks, and more where there's room for them.</summary>
public sealed class Governor
{
    static readonly int[] steps = [60, 30, 20, 12]; const double Hard = 0.30; int at = 1, calm, hard; double fell = double.NegativeInfinity, rose = double.NegativeInfinity, wait = 20;
    public int Rate => steps[at];
    /// <summary>Load is how much of one processor core the whole program used since the last time, and now a count of seconds. It's asked every other second.</summary>
    public void Heed(double load, double now)
    {
        // Opening a diagram is hard work once. Only when it stays hard does the rate go down.
        if (load > Hard)
        {
            calm = 0; if (++hard < 2 || at == steps.Length - 1) return;
            // A faster rate that was too much after all is left alone for longer each time, up to ten minutes.
            if (now - rose < 60) wait = Math.Min(600, wait * 2); at++; hard = 0; fell = now; return;
        }
        hard = 0; if (at == 0 || load * steps[at - 1] / steps[at] > Hard * 0.85) { calm = 0; return; }
        if (++calm >= 3 && now - fell > wait) { at--; calm = 0; rose = now; }
    }
}
