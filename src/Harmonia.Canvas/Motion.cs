namespace Harmonia.Canvas;

/// <summary>How one piece of equipment stands now. Pace: how fast it goes, from 0 to 1. Spin: how far it has turned. Glow: lit or not. Open: a valve's place. Level: what a level or a needle shows.
/// Swell and Wave: how much, and how far, the water in it moves. Ring and Beat: a new alarm, and a new reading, from 0 to 1.</summary>
public sealed class Pose
{
    public double Pace, Spin, Glow, Open, Swell, Wave, Ring = 1, Beat = 1; public double? Level, Seen; public string Alarm = ""; public bool Moved = true;
    internal (double, double, double, double, double?, double, double, double, double) Now => (Pace, Spin, Glow, Open, Level, Swell, Wave, Ring, Beat);
}
/// <summary>What runs through one pipe. Fill: how far it has come. Tone: how strong its colour is. Fall: how far it has fallen out at the end.</summary>
public sealed class Flowing
{
    public double Fill, Tone, Pace, Phase, Wait, Fall, Share; public int Dir = 1; public string Key = "still"; public bool Moved = true;
    internal (double, double, double, double, double, string, int) Now => (Fill, Tone, Pace, Phase, Fall, Key, Dir); internal (double, double, double, double, double, string, int) Was;
}

/// <summary>What moves on the plant view, and how fast. Mirrors web/motion.js. Movement is a claim about the plant, so it needs proof. A machine moves only while it reports that it runs, not because it was asked to.
/// Water, power and air move only where the diagram names something that proves it, and that proof is known now. Without it, everything stands still.</summary>
public sealed class Motion(PlantView view)
{
    public const double Up = 1500, Down = 700, Travel = 1000, Lamp = 350, Lights = 900, Settle = 300, RingTime = 1100, BeatTime = 700, Stale = 4000, Longest = 50;
    static readonly string[] stores = ["tank", "battery", "river", "hopper", "end"]; // what holds enough to start from by itself
    static readonly string[] Waves = ["river", "tank", "vessel", "hopper", "inverter", "battery", "taps", "drain"]; // where water, or power, is seen to move
    // Radians in a millisecond, at full speed.
    static double SpinOf(string shape) => shape switch { "pump" => 0.0040, "blower" => 0.0052, "beacon" => 0.0050, "tank" => 0.0042, "meter" => 0.0030, "box" => 0.0052, "solar" => 0.0004, _ => 0 };
    internal static double Toward(double a, double b, double step) => a < b ? Math.Min(b, a + step) : Math.Max(b, a - step); internal static double Soft(double u) => u * u * (3 - 2 * u);

    readonly Dictionary<string, Pose> items = []; readonly Dictionary<PlantPipe, Flowing> pipes = []; double? at, clock; double clockAt;
    /// <summary>Everything stands still, and only colours, levels and words change. For people whom movement makes ill, and for slow computers.</summary>
    public bool Less { get; set; }
    /// <summary>How much the flows calm down, from 0 to 1, while an urgent alarm waits for someone.</summary>
    public double Hush { get; private set; }
    /// <summary>Whether the plant's own clock goes on. When it stops, nobody knows whether what is on the screen is still so.</summary>
    public bool Fresh { get; private set; }
    /// <summary>Whether anything still moves, so that another picture is worth painting.</summary>
    public bool Busy { get; private set; }
    public bool Started => at != null;
    static readonly Pose rest = new(); static readonly Flowing empty = new();
    public Pose PoseOf(PlantItem it) => items.GetValueOrDefault(it.Id) ?? rest;
    public Flowing FlowOf(PlantPipe p) => pipes.GetValueOrDefault(p) ?? empty;

    /// <summary>One picture further. Now is a count of milliseconds. Starts, stops and levels follow the clock, however few pictures there are. Only what turns or flows by is held back, so that it never seems to run backwards. Running is false while a simulation is paused, or a live site is out of reach.</summary>
    public bool Tick(double now, bool running = true)
    {
        var e = view.Engine; var screen = e.Doc.View; var first = at == null; var gone = first ? 0 : Math.Max(0, now - at!.Value); var dt = Math.Min(gone, Longest); at = now;
        if (e.Time != clock) { clock = e.Time; clockAt = now; } var fresh = Fresh = running && now - clockAt < Stale; var jump = first || Less; var busy = false;
        var loud = e.Alarms.Any(a => a.Active && !a.Seen && a.Level == 1 && !(a.AsideUntil > e.Time)); Hush = jump ? loud ? 1 : 0 : Toward(Hush, loud ? 1 : 0, gone / 500);
        foreach (var p in screen.Pipes) { if (!pipes.TryGetValue(p, out var q)) pipes[p] = q = new(); q.Was = q.Now; var s = view.Runs(p); q.Key = s.Key; q.Share = s.Share; q.Dir = s.Share < 0 ? -1 : 1; }
        foreach (var p in screen.Pipes)
        {
            var q = pipes[p]; var flows = q.Key == "flow" && fresh; var wants = flows && !Less ? Math.Sign(q.Share) * (0.3 + 0.7 * Math.Abs(q.Share)) : 0;
            if (q.Key == "lost") q.Fill = q.Tone = q.Pace = 0;
            else if (q.Key == "full") { q.Fill = q.Tone = 1; q.Pace = 0; }
            else if (jump) { q.Fill = q.Tone = q.Key == "flow" ? 1 : 0; q.Pace = first ? wants : 0; }
            else if (q.Key == "flow")
            {
                // Water reaches a pipe after it has run through the one before. A pipe that waits for itself, round a loop, goes after a while anyway.
                var from = PlantPipe.Side(p.From)?.Item; var wait = q.Fill == 0 && q.Dir > 0 && q.Wait < 3000 && screen.Find(from) is { } a && !stores.Contains(view.Shape(a)) && screen.Pipes.Exists(o => o != p && PlantPipe.Side(o.To)?.Item == from && pipes[o].Key == "flow" && pipes[o].Fill < 1);
                q.Wait = wait ? q.Wait + gone : 0; if (!wait) { q.Tone = 1; q.Fill = Toward(q.Fill, 1, gone / Math.Clamp(view.Long(p) * 3.6, 350, 1300)); } q.Pace = flows && q.Fill == 1 ? Toward(q.Pace, wants, gone / 600) : 0;
            }
            else { q.Wait = 0; q.Tone = Toward(q.Tone, 0, gone / 500); if (q.Tone == 0) q.Fill = 0; q.Pace = fresh ? Toward(q.Pace, 0, gone / 500) : 0; }
            q.Fall = q.Fill < 1 || q.Key == "full" ? 0 : jump ? 1 : Toward(q.Fall, 1, gone / 350); q.Phase += q.Pace * dt * 0.045; q.Moved = q.Was != q.Now; busy |= q.Moved; // it falls out at the end once the pipe is full
        }
        if (pipes.Count > screen.Pipes.Count) foreach (var p in pipes.Keys.Where(p => !screen.Pipes.Contains(p)).ToList()) pipes.Remove(p);
        foreach (var it in screen.Items)
        {
            if (!items.TryGetValue(it.Id, out var q)) items[it.Id] = q = new(); var was = q.Now; var t = view.Shape(it); var st = view.StateOf(it); var v = view.LevelOf(it); var a = view.AlarmOf(it); var lost = st.Key == "lost";
            var full = fresh && !Less && view.Proof(it) ? view.SpeedOf(it) : 0; q.Pace = !fresh || lost || Less ? 0 : first ? full : Toward(q.Pace, full, gone / (full > q.Pace ? Up : Down)); q.Spin += Soft(q.Pace) * dt * SpinOf(t);
            double lit = st.On && st.Key != "none" ? 1 : 0; q.Glow = lost || jump ? lost ? 0 : lit : Toward(q.Glow, lit, gone / (t is "homes" or "shops" ? Lights : Lamp));
            q.Open = jump || lost || it.Run is null or 0 ? lit : Toward(q.Open, lit, gone / Travel);
            q.Level = v is not { } to || q.Level is not { } level || jump ? v : Math.Abs(to - level) < 0.02 * Math.Max(1, Math.Abs(to)) / 10 ? to : level + (to - level) * (1 - Math.Exp(-gone / Settle));
            // Water moves in a tank, a filter or a river while something runs in or out, and at a tap or a drain while something runs to it.
            double stir = 0; if (Waves.Contains(t)) foreach (var p in screen.Pipes) if (p.Touches(it.Id)) stir = Math.Max(stir, Math.Abs(pipes[p].Pace)); q.Swell = !fresh || Less ? 0 : first ? Math.Min(1, stir * 3) : Toward(q.Swell, Math.Min(1, stir * 3), gone / 600); q.Wave += stir > 0 ? (0.4 + 0.6 * stir) * dt * 0.001 : 0;
            var key = a is { Seen: false } ? a.Key + a.Time : ""; if (key != q.Alarm) { q.Alarm = key; q.Ring = key != "" && !jump ? 0 : 1; } q.Ring = Less ? 1 : Math.Min(1, q.Ring + gone / RingTime);
            if (it.Type == "gauge") { if (q.Beat < 1) q.Beat = Math.Min(1, q.Beat + gone / BeatTime); if (fresh && !Less && !first && v != null && v != q.Seen && q.Beat == 1) q.Beat = 0; if (v == null || Less || !fresh) q.Beat = 1; q.Seen = v; }
            q.Moved = was != q.Now || first; busy |= q.Moved;
        }
        if (items.Count > screen.Items.Count) foreach (var id in items.Keys.Where(id => screen.Find(id) == null).ToList()) items.Remove(id);
        return Busy = busy;
    }
}
