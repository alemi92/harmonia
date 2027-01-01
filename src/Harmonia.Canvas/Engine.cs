namespace Harmonia.Canvas;

public record LogLine(double Time, string Text, bool Bad);
/// <summary>One line of the alarm list: active or over, accepted or not, and perhaps set aside for a while. Level 1 is the most urgent.</summary>
public class AlarmLine
{
    public required string Key { get; init; }
    public required string Text { get; init; }
    public required int Level { get; init; }
    public required string From { get; init; }
    public double Time { get; set; }
    public bool Active { get; set; } = true;
    public bool Seen { get; set; }
    public double AsideUntil { get; set; }
    /// <summary>The event that Rapid SCADA keeps for it, or 0 when there is none.</summary>
    public long EventId { get; set; }
}
/// <summary>What the plant view knows about one machine: what it was asked, what it reports, and what's wrong with it.</summary>
public class Watch { public bool? Asked; public double? Ran; public string Bad = ""; public double? Since; public PartState Trend { get; } = new(); }
public record Reason(bool Ok, string Text);

/// <summary>What a person can do from any screen.</summary>
public enum Do { Start, Stop, Retry, Test, Hold, Release, Set, Accept, Aside, Back }
/// <param name="On">The part or the alarm it's done to.</param>
/// <param name="Value">A test result, a number, or the hours to set an alarm aside.</param>
public record Act(Do What, string On, double Value = 0);

/// <summary>What a part remembers between steps.</summary>
public class PartState
{
    /// <summary>What a person just asked of it: 1 to start or try again, -1 to stop.</summary>
    public int Order;
    public bool On, Running, Fault, Want, Held, Lost; public int Phase, Count, Changes = -1; public double Since = double.NaN, Left, Due, LostAt = double.NaN, MovedAt = double.NaN; public double? Day, Last, Manual;
    public string Say = ""; public double? Tested, TestedAt; public bool? Sent;
    public double[] AlarmSince = []; public bool[] AlarmUp = []; public List<string> Why = [];
    public double Every, LastAt; public bool[] Seen = []; public bool Filled; public List<(double T, double?[] V)> History = [];
}

/// <summary>Runs a diagram. Same steps, in the same order, as web/engine.js.
/// A signal is a number, 1 or 0 for yes and no, or null when nobody knows. Unknown never turns into yes: it travels along the wires until it reaches a machine, which then goes to its safe side.</summary>
public partial class Engine
{
    readonly Catalog basic; Catalog cat; Flat flat; readonly ISimulated? sim;
    readonly Dictionary<string, double?[]> ins = [], outs = []; readonly Dictionary<string, PartState> state = [];
    public Diagram Doc { get; }
    public IPlant Plant { get; }
    public double Time { get; private set; }
    public List<LogLine> Log { get; } = [];
    public List<AlarmLine> Alarms { get; } = [];
    readonly Dictionary<string, Watch> watch = [];

    /// <summary>Lets the diagram play the operator: do the hand tests on time and press Start each morning. Off for a real plant, where only a person may do that.</summary>
    public bool SimulateOperator { get; init; }
    /// <summary>How many seconds a machine or a sensor gets before something counts as wrong.</summary>
    public double Patience { get; init; } = 15;
    /// <summary>Told when an alarm starts (true) or is over (false).</summary>
    public event Action<AlarmLine, bool>? AlarmChanged;

    public Engine(Diagram doc, Catalog catalog, IPlant? plant = null, double? start = null)
    {
        Doc = doc; cat = basic = catalog; Time = start ?? doc.Start; Plant = plant ?? Simulations.For(doc.Plant); sim = Plant as ISimulated; SimulateOperator = sim != null; flat = null!; Compile();
    }

    public IReadOnlyList<double?> In(string id) => ins.GetValueOrDefault(id, []);
    public IReadOnlyList<double?> Out(string id) => outs.GetValueOrDefault(id, []);
    /// <summary>What a person sees wired to each input.</summary>
    public IReadOnlyList<End?> Source(string id) => flat.Wired.GetValueOrDefault(id, []);
    public PartState State(string id) => state[id];
    public Watch WatchOf(PlantItem i) => watch.GetValueOrDefault(i.Id) ?? new();
    /// <summary>The parts this diagram can use, its own equipment and made parts included.</summary>
    public Catalog Parts => cat;
    public Flat Flat => flat;
    public Kind KindOf(Node n) => cat.Kinds[n.Kind];
    /// <summary>A part by name, also when it sits inside a made one.</summary>
    public Node? Find(string? id) => id != null && flat.All.TryGetValue(id, out var n) ? n : null;
    double? Value(End e) => outs.TryGetValue(e.Node, out var o) && e.Port >= 0 && e.Port < o.Length ? o[e.Port] : null;

    /// <summary>Call after adding, removing, rewiring or changing parts. It opens up the made ones, and works out an order in which each part comes after those that feed it.</summary>
    public void Compile()
    {
        cat = basic.With(Doc); flat = new Flat(Doc, cat);
        foreach (var (id, n) in flat.All)
        {
            var k = cat.Kinds[n.Kind]; if (!state.TryGetValue(id, out var s)) state[id] = s = new PartState();
            if (s.AlarmSince.Length != k.In.Length) { s.AlarmSince = Enumerable.Repeat(double.NaN, k.In.Length).ToArray(); s.AlarmUp = new bool[k.In.Length]; }
            if (!outs.TryGetValue(id, out var o) || o.Length != k.Out.Length) outs[id] = new double?[k.Out.Length];
        }
        foreach (var id in state.Keys.Where(id => !flat.All.ContainsKey(id)).ToList()) { state.Remove(id); outs.Remove(id); ins.Remove(id); Alarms.RemoveAll(a => a.From == id || a.Key.StartsWith(id + ".")); }
    }

    public void Step(double dt)
    {
        Time += dt; Plant.Step(dt, Time);
        foreach (var n in flat.Order)
        {
            var from = flat.Feeds[n.Id]; var i = new double?[from.Length]; for (var j = 0; j < from.Length; j++) i[j] = from[j] is { } e ? Value(e) : null;
            ins[n.Id] = i; outs[n.Id] = Run(n, i, from, state[n.Id], dt);
        }
        ShowMade(); Check(dt);
    }
    // A made part shows what its inside works out.
    void ShowMade()
    {
        foreach (var (id, n) in flat.All) if (cat.Kinds[n.Kind].Part is { } p) { ins[id] = flat.Feeds[id].Select(e => e is { } f ? Value(f) : null).ToArray(); outs[id] = p.Out.Select((_, k) => Value(flat.Real(new(id, k)))).ToArray(); }
    }

    // Is each machine doing what it was asked, and is each reading alive? One that isn't, for longer than it needs, is an alarm.
    void Check(double dt)
    {
        foreach (var id in watch.Keys.Where(id => Doc.View.Find(id) == null).ToList()) { watch.Remove(id); Alarms.RemoveAll(a => a.Key == "eq." + id); }
        foreach (var it in Doc.View.Items)
        {
            var w = TrendOf(it);
            w.Asked = it.Command != null && state.TryGetValue(it.Command, out var c) ? c.Sent : null;
            w.Ran = it.Run is not > 0 ? null : Pretends((int)it.Run.Value) ? sim!.Fault == "deaf" ? 0 : w.Asked is { } said ? Bit(said) : null : Plant.Read((int)it.Run.Value);
            if (w.Asked is not { } asked || w.Ran is not { } ran || ran == 1 == asked) { w.Since = null; if (w.Bad != "") { w.Bad = ""; Clear("eq." + it.Id, it.Label); } continue; }
            w.Since ??= Time; if (Time - w.Since < Math.Max(Patience, 2 * dt + 1)) continue;
            var verb = Verb(it, asked);
            if (w.Bad != verb) { w.Bad = verb; Raise("eq." + it.Id, it.Label + " " + verb, 1, it.Id); }
        }
        foreach (var n in flat.Order)
        {
            if (n.Kind != "reading" && KindOf(n).Own == null) continue; var s = state[n.Id]; var key = "rd." + n.Id;
            if (outs[n.Id].All(v => v != null)) { s.LostAt = double.NaN; if (s.Lost) { s.Lost = false; Clear(key, n.Title + " reads again"); } continue; }
            if (double.IsNaN(s.LostAt)) s.LostAt = Time;
            if (!s.Lost && Time - s.LostAt >= Math.Max(60, Patience)) { s.Lost = true; Raise(key, n.Title + ": " + (s.Say == "" ? NoSignal : s.Say), 2, n.Id); }
        }
    }
    static string Verb(PlantItem it, bool asked) => it.Type == "valve" ? asked ? "failed to open" : "failed to close" : asked ? "failed to start" : "failed to stop";
    const string NoSignal = "no signal";
    static string ReadingSays(Node n, int phase, double x) => phase == 2 ? $"reads {Scene.Fmt(x, n.Num("digits"))}, which can't be right" : phase == 3 ? $"hasn't moved for {n["stuck"]} minutes" : "";
    Watch TrendOf(PlantItem it)
    {
        if (!watch.TryGetValue(it.Id, out var w)) watch[it.Id] = w = new();
        if (it.Value is { } v) Record(w.Trend, [Value(v)], [v], Doc.View.Hours);
        return w;
    }
    void Raise(string key, string text, int level, string from)
    {
        Say("Alarm: " + text, true); Alarms.RemoveAll(a => a.Key == key); var line = new AlarmLine { Key = key, Text = text, Level = level, From = from, Time = Time }; Alarms.Insert(0, line); AlarmChanged?.Invoke(line, true);
    }
    void Clear(string key, string text) { Say("Cleared: " + text, false); if (Alarms.Find(a => a.Key == key) is not { } a) return; a.Active = false; if (a.Seen) Alarms.Remove(a); AlarmChanged?.Invoke(a, false); }
    /// <summary>An alarm about the system itself, such as a full disk. It joins the same list.</summary>
    public void SystemAlarm(string key, bool on, string? text = null)
    {
        var known = PointMap.Sys.Alarms.First(a => a.Key == key); var up = Alarms.Exists(a => a.Key == key && a.Active);
        if (on && !up) Raise(key, text ?? known.Text, known.Level, "system"); else if (!on && up) Clear(key, known.Text);
    }
    /// <summary>A person has seen it. It stays listed until it's over.</summary>
    public void Accept(string key) => Operate(new(Do.Accept, key));
    /// <summary>Hides an alarm for a while. It comes back by itself.</summary>
    public void SetAside(string key, double hours) => Operate(new(Do.Aside, key, hours));
    /// <summary>The alarms to show now, most urgent first, then newest.</summary>
    public IEnumerable<AlarmLine> Live() => Alarms.Where(a => a.AsideUntil <= Time).OrderBy(a => a.Level).ThenByDescending(a => a.Time);
    /// <summary>Runs the simulated plant ahead, so that plots open with something in them.</summary>
    public void WarmUp(Action? each = null) { for (var i = 0; i < (int)(Doc.Warm / Doc.Step); i++) { Step(Doc.Step); each?.Invoke(); } Log.Clear(); Alarms.RemoveAll(a => !a.Active); }

    /// <summary>Set when the rules run somewhere else, such as in Rapid SCADA. What a person does then goes there. It answers why it couldn't be sent, or null.</summary>
    public Func<Act, string?>? Elsewhere { get; set; }
    /// <summary>Does what a person asked. Answers why not, or null when it's done.</summary>
    public string? Operate(Act a, string by = "")
    {
        if (Elsewhere != null) return Elsewhere(a);
        var who = by == "" ? "" : by + ": "; var line = Alarms.Find(q => q.Key == a.On);
        if (a.What is Do.Accept or Do.Aside or Do.Back)
        {
            if (line == null) return "That alarm isn't in the list any more.";
            if (a.What == Do.Accept) { line.Seen = true; Say("Accepted: " + line.Text, false); if (!line.Active) Alarms.Remove(line); }
            else if (a.What == Do.Back) line.AsideUntil = 0;
            else { if (!(a.Value > 0 && a.Value <= 72)) return "An alarm can be set aside for up to 72 hours."; line.AsideUntil = Time + a.Value * 3600; Say(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Set aside for {a.Value} h: {line.Text}"), false); }
            return null;
        }
        if (Find(a.On) is not { } n) return "That part isn't in this diagram."; var s = state[n.Id];
        switch (a.What, n.Kind)
        {
            case (Do.Start, "start"): if (ins.GetValueOrDefault(n.Id)?[0] != 1) return n.Title + " can't start yet."; s.Order = 1; if (by != "") Say(who + "started " + n.Title, false); return null;
            case (Do.Stop, "start"): s.Order = -1; if (by != "") Say(who + "stopped " + n.Title, false); return null;
            case (Do.Retry, "dose"): s.Order = 1; if (by != "") Say(who + "reset " + n.Title, false); return null;
            case (Do.Test, "entry"):
                if (!double.IsFinite(a.Value)) return "That isn't a number."; s.Tested = a.Value; s.TestedAt = Time; Say(who + n.Title + ": " + Scene.Fmt(a.Value, n.Num("digits")) + " " + n["unit"], false); return null;
            case (Do.Hold, "command"): if (!s.Held) { s.Held = true; Say(who + "Held off by hand: " + n.Title, false); } return null;
            case (Do.Release, "command"): if (s.Held) { s.Held = false; Say(who + "Let go of " + n.Title, false); } return null;
            case (Do.Set, "number"):
                if (!double.IsFinite(a.Value)) return "That isn't a number."; if (n["min"] != "" && a.Value < n.Num("min") || n["max"] != "" && a.Value > n.Num("max")) return $"{n.Title} can be {n["min"]} to {n["max"]}.";
                s.Manual = a.Value; if (by != "") Say(who + n.Title + " set to " + Scene.Fmt(a.Value, n.Num("digits")), false); return null;
            case (Do.Set, "toggle"): s.Manual = a.Value != 0 ? 1 : 0; if (by != "") Say(who + n.Title + (a.Value != 0 ? " on" : " off"), false); return null;
            default: return n.Title + " can't do that.";
        }
    }
    /// <summary>The one button that a part has: start or stop, try again, or take the test that the simulation knows the answer to.</summary>
    public string? Press(string id)
    {
        if (Find(id) is not { } n) return null; var s = state[id];
        if (n.Kind == "start") return Operate(new(s.Running ? Do.Stop : Do.Start, id)); if (n.Kind == "dose") return Operate(new(Do.Retry, id)); if (Elsewhere == null) s.Order = 1; return null;
    }
    /// <summary>An operator's hand test, typed in.</summary>
    public string? EnterTest(string id, double value) => Operate(new(Do.Test, id, value));

    void Say(string text, bool bad) { Log.Insert(0, new LogLine(Time, text, bad)); if (Log.Count > 60) Log.RemoveAt(60); }
    public string NameOf(End e) => flat.NameOf(e);
    /// <summary>Unit and decimals of an output.</summary>
    public (string Unit, double Digits) UnitOf(End e) => flat.UnitOf(e);
    PortType TypeOf(End e) => cat.Kinds[flat.All[e.Node].Kind].Out[e.Port].Type;
    static double? Bit(bool b) => b ? 1 : 0;
    internal static double? AllOf(IEnumerable<double?> v) { var yes = false; var unsure = false; foreach (var x in v) { if (x == 0) return 0; if (x == null) unsure = true; else yes = true; } return unsure ? null : Bit(yes); }
    internal static double? AnyOf(IEnumerable<double?> v) { var unsure = false; foreach (var x in v) { if (x == 1) return 1; if (x == null) unsure = true; } return unsure ? null : 0; }
    internal static int LevelOf(Node alarm) { var level = Math.Floor(alarm.Num("level") + 0.5); return (int)Math.Clamp(level == 0 ? 2 : level, 1, 3); }
    // In a practice run, a channel that the simulation doesn't know shows its pretend value.
    bool Pretends(int channel) => sim != null && !sim.Knows(channel);
    double? Take(Node n, string channel, string pretend) => !Pretends((int)n.Num(channel)) ? Plant.Read((int)n.Num(channel)) : sim!.Fault == "silent" ? null : channel == "channel" && Pretend.TryGetValue(n.Id, out var now) ? now : n.Num(pretend);
    /// <summary>What a reading shows in a practice run in place of the value that was typed for it, by part. Filling moves the levels of tanks this way.</summary>
    public Dictionary<string, double> Pretend { get; } = [];
    /// <summary>Whether this reading is made up here, because neither a real plant nor a simulation has its channel.</summary>
    public bool Invents(Node reading) => Pretends((int)reading.Num("channel"));

    // Keeps 240 points for a plot. A short pulse between two points still shows, because "on" is remembered until the next one.
    void Record(PartState s, double?[] i, End?[] from, double hours)
    {
        var every = Math.Max(hours, 0.05) * 3600 / 240;
        if (s.Every != every || s.Seen.Length != i.Length) { s.Every = every; s.History.Clear(); s.LastAt = -1e18; s.Seen = new bool[i.Length]; s.Filled = false; }
        if (!s.Filled && Plant is IHistorian h) s.Filled = Fill(h, s, from, hours, every);
        for (var j = 0; j < i.Length; j++) if (i[j] == 1) s.Seen[j] = true;
        if (Time - s.LastAt < every) return;
        s.LastAt = Time; var row = new double?[i.Length];
        for (var j = 0; j < i.Length; j++) row[j] = from[j] is { } e && TypeOf(e) == PortType.OnOff && i[j] != null ? Bit(s.Seen[j]) : i[j];
        s.History.Add((Time, row)); Array.Clear(s.Seen); if (s.History.Count > 241) s.History.RemoveAt(0);
    }

    // Puts stored readings in front of the live ones. Answers false while some of them are still on their way.
    bool Fill(IHistorian h, PartState s, End?[] from, double hours, double every)
    {
        var past = new IReadOnlyList<PastPoint>?[from.Length]; var waits = false; hours = Math.Max(hours, 0.05);
        for (var j = 0; j < from.Length; j++) if (from[j] is { } e && ChannelOf(e) is { } c and > 0 && (past[j] = h.Past(c, hours)) == null) waits = true;
        if (waits) return false; var first = s.History.Count > 0 ? s.History[0].T : Time; var rows = new List<(double T, double?[] V)>(); var at = new int[from.Length];
        for (var k = 240; k >= 1; k--)
        {
            var t = Time - k * every; if (t >= first) break; var row = new double?[from.Length];
            for (var j = 0; j < from.Length; j++)
            {
                if (past[j] is not { Count: > 0 } p) continue; while (at[j] + 1 < p.Count && Time - p[at[j] + 1].SecondsAgo <= t) at[j]++;
                var q = p[at[j]]; var age = t - (Time - q.SecondsAgo); row[j] = age >= 0 && age <= Math.Max(q.Lasts, every) ? TypeOf(from[j]!.Value) == PortType.OnOff ? q.Value is { } v ? Bit(v != 0) : null : q.Value : null;
            }
            rows.Add((t, row));
        }
        if (rows.Exists(r => r.V.Any(v => v != null))) { s.History.InsertRange(0, rows); if (s.History.Count > 241) s.History.RemoveRange(0, s.History.Count - 241); } return true;
    }
    // Everything that a part works out has its own channel, and so its own history. A diagram that never met Rapid SCADA only knows the channels of its sensors.
    int? ChannelOf(End e)
    {
        e = flat.Real(e); if (Doc.Points.Numbers.TryGetValue($"o:{e.Node}.{e.Port}", out var c)) return c;
        return Find(e.Node) is not { } n ? null : n.Kind == "reading" ? (int)n.Num("channel") : KindOf(n).Own != null ? (int)n.Num("c" + e.Port) : null;
    }

    double?[] Run(Node n, double?[] i, End?[] from, PartState s, double dt)
    {
        var t = Time; var v = i.Length > 0 ? i[0] : null; var order = s.Order; s.Order = 0; var pressed = order > 0;
        if (KindOf(n).Own is { } own)
        {
            for (var j = 0; j < own.Switches.Length; j++) if (from[j] != null) Plant.Command((int)n.Num("w" + j), i[j] == 1);
            return own.Reads.Select((r, j) => { var x = Take(n, "c" + j, "p" + j); return r.Type == PortType.OnOff && x != null ? Bit(x != 0) : x; }).ToArray();
        }
        switch (n.Kind)
        {
            case "reading":
            {
                // A dead, impossible or frozen reading is no reading.
                if (Take(n, "channel", "pretend") is not { } x) { s.Say = NoSignal; s.Last = null; return [null]; }
                if (x != s.Last || double.IsNaN(s.MovedAt)) { s.Last = x; s.MovedAt = t; }
                s.Phase = n["least"].Trim() != "" && x < n.Num("least") || n["most"].Trim() != "" && x > n.Num("most") ? 2 : n.Num("stuck") > 0 && !Pretends((int)n.Num("channel")) && t - s.MovedAt > n.Num("stuck") * 60 ? 3 : 0;
                s.Say = ReadingSays(n, s.Phase, x); return [s.Phase == 0 ? x : null];
            }
            case "number": return [s.Manual ?? n.Num("value")];
            case "toggle": return [Bit((s.Manual ?? n.Num("on")) != 0)];
            case "alarms": { var known = Standing(n); return [Bit(known.Count > 0), Bit(known.Exists(a => !a.Seen && a.AsideUntil <= t))]; }
            case "entry":
            {
                double gap = n.Num("every") * 3600, h = t / 3600 % 24; var shift = h >= n.Num("from") && h < n.Num("to");
                if ((pressed || SimulateOperator && n.Num("auto") == 1 && shift && (s.TestedAt == null || t - s.TestedAt >= gap)) && Plant.HandTest((int)n.Num("channel")) is { } r) { s.Tested = r; s.TestedAt = t; }
                var fresh = s.TestedAt != null && t - s.TestedAt <= gap + 600; s.Due = s.TestedAt == null ? 0 : gap - (t - s.TestedAt.Value);
                return [s.Tested, Bit(fresh), Bit(!fresh)];
            }
            case "range": { if (v == null) return [null, null]; var ok = v >= n.Num("lo") && v <= n.Num("hi"); return [Bit(ok), Bit(!ok)]; }
            case "switch":
            {
                double on = n.Num("on"), off = n.Num("off"), lost = n.Num("lost");
                if (v == null) { if (lost == 1) s.On = true; else if (lost != 2) { s.On = false; return [null]; } } else if (on <= off) { if (v < on) s.On = true; else if (v > off) s.On = false; } else if (v > on) s.On = true; else if (v < off) s.On = false;
                return [Bit(s.On)];
            }
            case "dose": return Dose(n, v, from[1] == null || i[1] == 1, pressed, s, t);
            case "hold":
            {
                if (double.IsNaN(s.Since)) s.Since = -1e18; var w = v == 1; var min = n.Num("min") * 60;
                if (w != s.On && t - s.Since >= min) { s.On = w; s.Since = t; }
                s.Left = Math.Max(0, min - (t - s.Since)); return [Bit(s.On)];
            }
            case "all": return [AllOf(i.Where((_, j) => from[j] != null))];
            case "any": return [AnyOf(i.Where((_, j) => from[j] != null))];
            case "not": return [v == null ? null : Bit(v != 1)];
            case "maths": return [v is { } a && i[1] is { } b ? n["op"] switch { "+" => a + b, "*" => a * b, "/" => b == 0 ? null : a / b, _ => a - b } : null];
            case "start":
            {
                var ok = v == 1; var day = Math.Floor((t / 3600 - n.Num("at")) / 24); s.Day ??= day;
                if (!ok && s.Running) { s.Running = false; Say(n.Title + ": stopped, and waits for a person", false); }
                if (day > s.Day) { s.Day = day; s.Want = SimulateOperator && n.Num("auto") == 1; }
                if (s.Want && (t / 3600 - n.Num("at")) % 24 > 8) s.Want = false;
                if (order != 0) { s.Want = false; s.Running = order > 0 && ok; } else if (s.Want && ok) { s.Running = true; s.Want = false; }
                return [Bit(s.Running)];
            }
            case "plot": case "screen": Record(s, i, from, n.Num("hours")); return [];
            case "command":
                // With nothing certain to go on, the machine goes to its safe side.
                if (from[0] != null) { var w = !s.Held && (v == null ? n.Num("doubt") == 1 : v == 1); if (s.Sent != w) { s.Sent = w; s.Changes++; } Plant.Command((int)n.Num("channel"), w); }
                return [];
            case "alarm": return [Alarm(n, i, from, s, t)];
            default: return [];
        }
    }

    // The alarms that an alarm list counts. They were raised in the turn before, by rules, machines, sensors or the system itself.
    internal List<AlarmLine> Standing(Node list) => Alarms.Where(a => a.Active && a.Level <= LevelOf(list)).ToList();

    double?[] Dose(Node n, double? v, bool may, bool pressed, PartState s, double t)
    {
        if (double.IsNaN(s.Since)) s.Since = t; if (pressed) { s.Fault = false; s.Count = 0; s.Phase = 0; }
        if (v == null || !may || s.Fault || v > n.Num("max"))
        {
            if (!s.Fault) s.Count = 0; s.Phase = 0; s.Say = DoseSays(n, v, may, s, t); return [0, Bit(s.Fault)];
        }
        if (s.Phase == 0) { if (v < n.Num("below")) { s.Phase = 1; s.Since = t; s.Count = 1; } }
        else if (s.Phase == 1) { if (t - s.Since >= n.Num("pulse")) { s.Phase = 2; s.Since = t; } }
        else if (t - s.Since >= n.Num("wait"))
        {
            if (v >= n.Num("until")) { s.Phase = 0; s.Count = 0; } else if (s.Count >= n.Num("tries")) { s.Fault = true; s.Phase = 0; } else { s.Phase = 1; s.Since = t; s.Count++; }
        }
        s.Say = DoseSays(n, v, may, s, t); return [Bit(s.Phase == 1), Bit(s.Fault)];
    }
    static string DoseSays(Node n, double? v, bool may, PartState s, double t) => s.Fault ? "Gave up. Check the pump" : v == null ? "No reading, so no dosing" : !may ? "Not allowed now" : v > n.Num("max") ? "Too high, so no dosing"
        : s.Phase switch { 1 => $"Dosing now, dose {s.Count}", 2 => $"Waiting, {Math.Max(0, Math.Floor(n.Num("wait") - (t - s.Since) + 0.5))} s left", _ => "Holding, no dose needed" };

    double? Alarm(Node n, double?[] i, End?[] from, PartState s, double t)
    {
        s.Why = []; var unsure = false;
        for (var j = 0; j < from.Length; j++)
        {
            var key = $"{n.Id}.{j}";
            if (from[j] == null) { s.AlarmSince[j] = double.NaN; if (s.AlarmUp[j]) { s.AlarmUp[j] = false; Alarms.RemoveAll(a => a.Key == key); } continue; }
            var seen = flat.Wired[n.Id][j]!.Value;
            if (i[j] == 0) { s.AlarmSince[j] = double.NaN; if (s.AlarmUp[j]) { s.AlarmUp[j] = false; Clear(key, NameOf(seen)); } continue; }
            if (double.IsNaN(s.AlarmSince[j])) s.AlarmSince[j] = t; if (t - s.AlarmSince[j] < n.Num("after") * 60) continue;
            if (i[j] == null) { unsure = true; continue; } // unknown starts no alarm here, because the dead reading behind it has its own. It ends none either.
            if (!s.AlarmUp[j]) { s.AlarmUp[j] = true; Raise(key, NameOf(seen), LevelOf(n), flat.Real(seen).Node); }
            s.Why.Add(NameOf(seen));
        }
        return s.Why.Count > 0 ? 1 : unsure ? null : 0;
    }

    /// <summary>Why is this output on or off? Follows the wires back to the readings that decide it.</summary>
    public List<Reason> Why(End e, int depth = 0)
    {
        e = flat.Real(e); if (Find(e.Node) is not { } n || depth > 12) return [];
        var s = state[n.Id]; var i = In(n.Id); var from = flat.Feeds[n.Id]; var o = Out(n.Id); var v = i.Count > 0 ? i[0] : null; var on = e.Port < o.Count && o[e.Port] == 1; End? up = from.Length > 0 ? from[0] : null; var (unit, digits) = up is { } u ? UnitOf(u) : ("", 1);
        var val = v == null ? "no reading" : (Scene.Fmt(v, digits) + " " + unit).Trim(); List<Reason> Line(bool ok, string text) => [new(ok, n.Title + ": " + text)]; List<Reason> Up() => up is { } q ? Why(q, depth + 1) : [];
        List<Reason> Each(bool only, bool want) => from.Index().Where(q => q.Item != null && (!only || i.ElementAtOrDefault(q.Index) == 1 == want)).SelectMany(q => Why(q.Item!.Value, depth + 1)).ToList();
        return n.Kind switch
        {
            "all" => Each(!on, false), "any" => Each(on, true),
            "start" => on ? Line(true, "running") : v == 1 ? Line(false, "waits for a person to press Start") : [.. Line(false, "can't start yet"), .. Up()],
            "range" => Line(v != null && e.Port == 0 == on, $"{val}, allowed {n["lo"]} to {n["hi"]}"),
            "switch" => Line(on, n.Num("on") <= n.Num("off") ? $"{val}, on below {n["on"]}, off above {n["off"]}" : $"{val}, on above {n["on"]}, off below {n["off"]}"),
            "entry" => e.Port == 0 ? Line(true, "entered by the operator") : Line(e.Port == 1 ? on : !on, o[1] == 1 ? "test in date" : "test is late"),
            "hold" => [.. Line(on, on ? "on" : "off"), .. on ? [] : Up()],
            "dose" => Line(e.Port == 0 ? !s.Fault : on, s.Say),
            "alarms" => on ? Standing(n).Where(a => e.Port == 0 || !a.Seen && a.AsideUntil <= Time).Select(a => new Reason(false, a.Text)).ToList() : Line(true, "quiet"),
            "alarm" => on ? s.Why.Select(t => new Reason(false, t)).ToList() : o.Count > 0 && o[0] == null ? Line(false, "can't tell") : Line(true, "quiet"),
            _ => Line(on, on ? "on" : "off")
        };
    }
    /// <summary>The reasons to show beside a machine, a gauge or the Start button, each one once.</summary>
    public List<Reason> WhyOf(PlantItem it)
    {
        if (it.Command != null && state.TryGetValue(it.Command, out var c) && c.Held) return [new(false, "Someone is holding it off by hand")];
        End? from = it.Command != null && Source(it.Command) is { Count: > 0 } s ? s[0] : it.Band != null ? new End(it.Band, 0) : it.Type == "start" && it.Node != null ? new End(it.Node, 0) : null; return from is { } e ? Why(e).DistinctBy(r => r.Text).ToList() : [];
    }
}
