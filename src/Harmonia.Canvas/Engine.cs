namespace Harmonia.Canvas;

public record LogLine(double Time, string Text, bool Bad);
/// <summary>One line of the alarm list: active or over, accepted or not, and perhaps set aside for a while. Level 1 is the most urgent.</summary>
public class AlarmLine { public required string Key { get; init; } public required string Text { get; init; } public required int Level { get; init; } public required string From { get; init; } public double Time { get; init; } public bool Active { get; set; } = true; public bool Seen { get; set; } public double AsideUntil { get; set; } }
/// <summary>What the plant view knows about one machine: what it was asked, what it reports, and what's wrong with it.</summary>
public class Watch { public bool? Asked; public double? Ran; public string Bad = ""; public double? Since; public PartState Trend { get; } = new(); }
public record Reason(bool Ok, string Text);

/// <summary>What a part remembers between steps.</summary>
public class PartState
{
    public bool Pressed, On, Running, Fault, Want; public int Phase, Count, Changes = -1; public double Since = double.NaN, Left, Due; public double? Day;
    public string Say = ""; public double? Tested, TestedAt; public bool? Sent;
    public bool[] Loads = [true, true, true]; public double[] AlarmSince = []; public bool[] AlarmUp = []; public List<string> Why = [];
    public double Every, Last; public bool[] Seen = []; public bool Filled; public List<(double T, double?[] V)> History = [];
}

/// <summary>Runs a diagram. Same steps, in the same order, as web/engine.js.
/// A signal is a number, 1 or 0 for on and off, or null when there is no good reading. A missing reading never counts as "yes".</summary>
public class Engine
{
    readonly Catalog basic; Catalog cat; List<Node> order = [];
    readonly Dictionary<string, End?[]> src = []; readonly Dictionary<string, double?[]> ins = [], outs = []; readonly Dictionary<string, PartState> state = [];
    public Diagram Doc { get; }
    public IPlant Plant { get; }
    public double Time { get; private set; }
    public List<LogLine> Log { get; } = [];
    public List<AlarmLine> Alarms { get; } = [];
    readonly Dictionary<string, Watch> watch = [];

    /// <summary>Lets the diagram play the operator: do the hand tests on time and press Start each morning. Off for a real plant, where only a person may do that.</summary>
    public bool SimulateOperator { get; init; }

    public Engine(Diagram doc, Catalog catalog, IPlant? plant = null, double? start = null) { Doc = doc; cat = basic = catalog; Time = start ?? doc.Start; Plant = plant ?? Simulated(doc.Plant); SimulateOperator = Plant is ISimulated; Compile(); }
    public static ISimulated Simulated(string plant) => plant == "leach" ? new LeachPlant() : new WaterPlant();

    public IReadOnlyList<double?> In(string id) => ins.GetValueOrDefault(id, []);
    public IReadOnlyList<double?> Out(string id) => outs.GetValueOrDefault(id, []);
    public IReadOnlyList<End?> Source(string id) => src.GetValueOrDefault(id, []);
    public PartState State(string id) => state[id];
    public Watch WatchOf(PlantItem i) => watch.GetValueOrDefault(i.Id) ?? new();
    /// <summary>The parts this diagram can use, its own equipment included.</summary>
    public Catalog Parts => cat;
    public Kind KindOf(Node n) => cat.Kinds[n.Kind];

    /// <summary>Call after adding, removing or rewiring parts. It works out an order in which each part comes after those that feed it.</summary>
    public void Compile()
    {
        cat = basic.With(Doc.Types); src.Clear(); order = [];
        foreach (var n in Doc.Nodes)
        {
            var k = cat.Kinds[n.Kind]; src[n.Id] = new End?[k.In.Length];
            state.TryAdd(n.Id, new PartState { AlarmSince = Enumerable.Repeat(double.NaN, k.In.Length).ToArray(), AlarmUp = new bool[k.In.Length] }); outs.TryAdd(n.Id, new double?[k.Out.Length]);
        }
        foreach (var w in Doc.Wires) if (src.TryGetValue(w.To.Node, out var s)) s[w.To.Port] = w.From;
        var seen = new HashSet<string>();
        void Visit(Node n) { if (!seen.Add(n.Id)) return; foreach (var s in src[n.Id]) if (s is { } e && Doc.Find(e.Node) is { } m) Visit(m); order.Add(n); }
        foreach (var n in Doc.Nodes) Visit(n);
        foreach (var id in state.Keys.Where(id => !src.ContainsKey(id)).ToList()) { state.Remove(id); outs.Remove(id); ins.Remove(id); }
    }

    public void Step(double dt)
    {
        Time += dt; Plant.Step(dt, Time);
        foreach (var n in order)
        {
            var s = src[n.Id]; var i = new double?[s.Length]; for (var j = 0; j < s.Length; j++) i[j] = s[j] is { } e && outs.TryGetValue(e.Node, out var o) ? o[e.Port] : null;
            ins[n.Id] = i; outs[n.Id] = Run(n, i, s, state[n.Id], dt);
        }
        Check(dt);
    }

    // Is each machine doing what it was asked? One that isn't, for longer than it needs, is an alarm.
    void Check(double dt)
    {
        foreach (var id in watch.Keys.Where(id => Doc.View.Find(id) == null).ToList()) { watch.Remove(id); Alarms.RemoveAll(a => a.Key == "eq." + id); }
        foreach (var it in Doc.View.Items)
        {
            if (!watch.TryGetValue(it.Id, out var w)) watch[it.Id] = w = new();
            if (it.Value is { } v) Record(w.Trend, [outs.TryGetValue(v.Node, out var o) && v.Port < o.Length ? o[v.Port] : null], [v], Doc.Plant == "leach" ? 1.5 : 24);
            w.Asked = it.Command != null && state.TryGetValue(it.Command, out var c) ? c.Sent : null; w.Ran = it.Run is > 0 ? Plant.Read((int)it.Run.Value) : null;
            if (w.Asked is not { } asked || w.Ran is not { } ran || ran == 1 == asked) { w.Since = null; if (w.Bad != "") { w.Bad = ""; Clear("eq." + it.Id, it.Label); } continue; }
            w.Since ??= Time; if (Time - w.Since < Math.Max(15, 2 * dt + 1)) continue;
            var verb = it.Type == "valve" ? asked ? "failed to open" : "failed to close" : asked ? "failed to start" : "failed to stop";
            if (w.Bad != verb) { w.Bad = verb; Raise("eq." + it.Id, it.Label + " " + verb, 1, it.Id); }
        }
    }
    void Raise(string key, string text, int level, string from) { Say("Alarm: " + text, true); Alarms.RemoveAll(a => a.Key == key); Alarms.Insert(0, new AlarmLine { Key = key, Text = text, Level = level, From = from, Time = Time }); }
    void Clear(string key, string text) { Say("Cleared: " + text, false); if (Alarms.Find(a => a.Key == key) is { } a) { a.Active = false; if (a.Seen) Alarms.Remove(a); } }
    /// <summary>A person has seen it. It stays listed until it's over.</summary>
    public void Accept(string key) { if (Alarms.Find(a => a.Key == key) is not { } a) return; a.Seen = true; Say("Accepted: " + a.Text, false); if (!a.Active) Alarms.Remove(a); }
    /// <summary>Hides an alarm for a while. It comes back by itself.</summary>
    public void SetAside(string key, double hours) { if (Alarms.Find(a => a.Key == key) is { } a) { a.AsideUntil = Time + hours * 3600; Say($"Set aside for {hours} h: {a.Text}", false); } }
    /// <summary>The alarms to show now, most urgent first, then newest.</summary>
    public IEnumerable<AlarmLine> Live() => Alarms.Where(a => a.AsideUntil <= Time).OrderBy(a => a.Level).ThenByDescending(a => a.Time);
    /// <summary>Runs the simulated plant ahead, so that plots open with something in them.</summary>
    public void WarmUp() { for (var i = 0; i < (int)(Doc.Warm / Doc.Step); i++) Step(Doc.Step); Log.Clear(); Alarms.RemoveAll(a => !a.Active); }
    public void Press(string id) => state[id].Pressed = true;
    /// <summary>An operator's hand test, typed in.</summary>
    public void EnterTest(string id, double value) { state[id].Tested = value; state[id].TestedAt = Time; }

    void Say(string text, bool bad) { Log.Insert(0, new LogLine(Time, text, bad)); if (Log.Count > 60) Log.RemoveAt(60); }
    public string NameOf(End e) { var m = Doc.Find(e.Node)!; var o = cat.Kinds[m.Kind].Out; return m.Title + (o.Length > 1 ? $" ({o[e.Port].Label})" : ""); }
    /// <summary>Unit and decimals of an output.</summary>
    public (string Unit, double Digits) UnitOf(End e)
    {
        if (Doc.Find(e.Node) is not { } m) return ("", 1); if (KindOf(m).Own is { } own) return e.Port < own.Reads.Length ? (own.Reads[e.Port].Unit, own.Reads[e.Port].Digits) : ("", 1); return (m["unit"], m.Set.ContainsKey("digits") ? m.Num("digits") : 1);
    }
    PortType TypeOf(End e) => cat.Kinds[Doc.Find(e.Node)!.Kind].Out[e.Port].Type;
    static double? Bit(bool b) => b ? 1 : 0;

    // Keeps 240 points for a plot. A short pulse between two points still shows, because "on" is remembered until the next one.
    void Record(PartState s, double?[] i, End?[] from, double hours)
    {
        var every = Math.Max(hours, 0.05) * 3600 / 240;
        if (s.Every != every || s.Seen.Length != i.Length) { s.Every = every; s.History.Clear(); s.Last = -1e18; s.Seen = new bool[i.Length]; s.Filled = false; }
        if (!s.Filled && Plant is IHistorian h) s.Filled = Fill(h, s, from, hours, every);
        for (var j = 0; j < i.Length; j++) if (i[j] == 1) s.Seen[j] = true;
        if (Time - s.Last < every) return;
        s.Last = Time; var row = new double?[i.Length];
        for (var j = 0; j < i.Length; j++) row[j] = from[j] is { } e && TypeOf(e) == PortType.OnOff && i[j] != null ? Bit(s.Seen[j]) : i[j];
        s.History.Add((Time, row)); Array.Clear(s.Seen); if (s.History.Count > 241) s.History.RemoveAt(0);
    }

    // Puts stored readings in front of the live ones. Answers false while some of them are still on their way.
    // Only readings have a stored past. What a rule decided is known from now on.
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
    int? ChannelOf(End e) => Doc.Find(e.Node) is not { } n ? null : n.Kind == "reading" ? (int)n.Num("channel") : KindOf(n).Own != null ? (int)n.Num("c" + e.Port) : null;

    double?[] Run(Node n, double?[] i, End?[] from, PartState s, double dt)
    {
        var t = Time; var v = i.Length > 0 ? i[0] : null; var pressed = s.Pressed; s.Pressed = false;
        if (KindOf(n).Own is { } own)
        {
            for (var j = 0; j < own.Switches.Length; j++) if (from[j] != null) Plant.Command((int)n.Num("w" + j), i[j] == 1);
            return own.Reads.Select((r, j) => { double? x = Plant is ISimulated ? n.Num("p" + j) : Plant.Read((int)n.Num("c" + j)); return r.Type == PortType.OnOff && x != null ? Bit(x != 0) : x; }).ToArray(); // a simulated plant doesn't know this equipment
        }
        switch (n.Kind)
        {
            case "reading": return [Plant.Read((int)n.Num("channel"))];
            case "number": return [n.Num("value")];
            case "toggle": return [Bit(n.Num("on") != 0)];
            case "entry":
            {
                double gap = n.Num("every") * 3600, h = t / 3600 % 24; var shift = h >= n.Num("from") && h < n.Num("to");
                if ((pressed || SimulateOperator && n.Num("auto") == 1 && shift && (s.TestedAt == null || t - s.TestedAt >= gap)) && Plant.HandTest((int)n.Num("channel")) is { } r) { s.Tested = r; s.TestedAt = t; }
                var fresh = s.TestedAt != null && t - s.TestedAt <= gap + 600; s.Due = s.TestedAt == null ? 0 : gap - (t - s.TestedAt.Value);
                return [s.Tested, Bit(fresh), Bit(!fresh)];
            }
            case "range": { var ok = v >= n.Num("lo") && v <= n.Num("hi"); return [Bit(ok), Bit(!ok && from[0] != null)]; }
            case "switch":
            {
                double on = n.Num("on"), off = n.Num("off");
                if (v == null) s.On = false; else if (on <= off) { if (v < on) s.On = true; else if (v > off) s.On = false; } else if (v > on) s.On = true; else if (v < off) s.On = false;
                return [Bit(s.On)];
            }
            case "dose": return Dose(n, v, from[1] == null || i[1] == 1, pressed, s, t);
            case "hold":
            {
                if (double.IsNaN(s.Since)) s.Since = -1e18; var w = v == 1; var min = n.Num("min") * 60;
                if (w != s.On && t - s.Since >= min) { s.On = w; s.Since = t; }
                s.Left = Math.Max(0, min - (t - s.Since)); return [Bit(s.On)];
            }
            case "all": { var wired = from.Index().Where(x => x.Item != null).ToList(); return [Bit(wired.Count > 0 && wired.All(x => i[x.Index] == 1))]; }
            case "any": return [Bit(i.Any(x => x == 1))];
            case "not": return [v == null ? null : Bit(v != 1)];
            case "maths": return [v is { } a && i[1] is { } b ? n["op"] switch { "+" => a + b, "*" => a * b, "/" => b == 0 ? null : a / b, _ => a - b } : null];
            case "start":
            {
                var ok = v == 1; var day = Math.Floor((t / 3600 - n.Num("at")) / 24); s.Day ??= day;
                if (!ok && s.Running) { s.Running = false; Say(n.Title + ": stopped, and waits for a person", false); }
                if (day > s.Day) { s.Day = day; s.Want = SimulateOperator && n.Num("auto") == 1; }
                if (s.Want && (t / 3600 - n.Num("at")) % 24 > 8) s.Want = false;
                if (pressed) { s.Want = false; s.Running = !s.Running && ok; } else if (s.Want && ok) { s.Running = true; s.Want = false; }
                return [Bit(s.Running)];
            }
            case "shed":
            {
                double back = n.Num("back"); double[] lim = [n.Num("pumps"), n.Num("shops"), n.Num("homes")]; string[] who = ["Pumps", "Shops", "Homes"];
                for (var j = 0; j < 3; j++)
                {
                    // With no battery reading the pumps and shops go off, and the homes stay as they were.
                    var was = s.Loads[j]; if (v == null) { if (j < 2) s.Loads[j] = false; } else if (v < lim[j]) s.Loads[j] = false; else if (v >= lim[j] + back) s.Loads[j] = true;
                    if (was != s.Loads[j]) Say(who[j] + (s.Loads[j] ? " have power again" : " lose power, battery is low"), !s.Loads[j]);
                }
                return [Bit(s.Loads[0]), Bit(s.Loads[1]), Bit(s.Loads[2])];
            }
            case "plot": case "screen": Record(s, i, from, n.Num("hours")); return [];
            case "command":
                if (from[0] != null) { var w = v == 1 && n.Num("held") == 0; if (s.Sent != w) { s.Sent = w; s.Changes++; } Plant.Command((int)n.Num("channel"), w); }
                return [];
            case "alarm": return [Bit(Alarm(n, i, from, s, t))];
            default: return [];
        }
    }

    double?[] Dose(Node n, double? v, bool may, bool pressed, PartState s, double t)
    {
        const string gaveUp = "Gave up. Check the pump";
        if (double.IsNaN(s.Since)) s.Since = t; if (pressed) { s.Fault = false; s.Count = 0; s.Phase = 0; }
        if (v == null || !may || s.Fault || v > n.Num("max"))
        {
            if (!s.Fault) s.Count = 0; s.Phase = 0; s.Say = s.Fault ? gaveUp : v == null ? "No reading, so no dosing" : may ? "Too high, so no dosing" : "Not allowed now"; return [0, Bit(s.Fault)];
        }
        if (s.Phase == 0) { if (v < n.Num("below")) { s.Phase = 1; s.Since = t; s.Count = 1; } }
        else if (s.Phase == 1) { if (t - s.Since >= n.Num("pulse")) { s.Phase = 2; s.Since = t; } }
        else if (t - s.Since >= n.Num("wait"))
        {
            if (v >= n.Num("until")) { s.Phase = 0; s.Count = 0; } else if (s.Count >= n.Num("tries")) { s.Fault = true; s.Phase = 0; } else { s.Phase = 1; s.Since = t; s.Count++; }
        }
        s.Say = s.Fault ? gaveUp : s.Phase switch { 1 => $"Dosing now, dose {s.Count}", 2 => $"Waiting, {Math.Max(0, Math.Floor(n.Num("wait") - (t - s.Since) + 0.5))} s left", _ => "Holding, no dose needed" };
        return [Bit(s.Phase == 1), Bit(s.Fault)];
    }

    // A lost signal counts as an alarm too.
    bool Alarm(Node n, double?[] i, End?[] from, PartState s, double t)
    {
        s.Why = [];
        for (var j = 0; j < from.Length; j++)
        {
            if (from[j] is not { } w) { s.AlarmSince[j] = double.NaN; if (s.AlarmUp[j]) { s.AlarmUp[j] = false; Alarms.RemoveAll(a => a.Key == $"{n.Id}.{j}"); } continue; }
            if (i[j] == 0) { s.AlarmSince[j] = double.NaN; if (s.AlarmUp[j]) { s.AlarmUp[j] = false; Clear($"{n.Id}.{j}", NameOf(w)); } continue; }
            if (double.IsNaN(s.AlarmSince[j])) s.AlarmSince[j] = t;
            if (t - s.AlarmSince[j] < n.Num("after") * 60) continue;
            if (!s.AlarmUp[j]) { s.AlarmUp[j] = true; var level = Math.Floor(n.Num("level") + 0.5); Raise($"{n.Id}.{j}", NameOf(w), (int)Math.Clamp(level == 0 ? 2 : level, 1, 3), w.Node); }
            s.Why.Add(NameOf(w));
        }
        return s.Why.Count > 0;
    }

    /// <summary>Why is this output on or off? Follows the wires back to the readings that decide it.</summary>
    public List<Reason> Why(End e, int depth = 0)
    {
        if (Doc.Find(e.Node) is not { } n || depth > 8) return [];
        var s = state[n.Id]; var i = In(n.Id); var from = src[n.Id]; var o = Out(n.Id); var v = i.Count > 0 ? i[0] : null; var on = e.Port < o.Count && o[e.Port] == 1; End? up = from.Length > 0 ? from[0] : null; var (unit, digits) = up is { } u ? UnitOf(u) : ("", 1);
        var val = v == null ? "no reading" : (Scene.Fmt(v, digits) + " " + unit).Trim(); List<Reason> Line(bool ok, string text) => [new(ok, n.Title + ": " + text)]; List<Reason> Up() => up is { } q ? Why(q, depth + 1) : [];
        List<Reason> Each(bool only, bool want) => from.Index().Where(q => q.Item != null && (!only || i.ElementAtOrDefault(q.Index) == 1 == want)).SelectMany(q => Why(q.Item!.Value, depth + 1)).ToList();
        return n.Kind switch
        {
            "all" => Each(!on, false), "any" => Each(on, true),
            "start" => on ? Line(true, "running") : v == 1 ? Line(false, "waits for a person to press Start") : [.. Line(false, "can't start yet"), .. Up()],
            "range" => Line(e.Port == 0 == on, $"{val}, allowed {n["lo"]} to {n["hi"]}"),
            "switch" => Line(on, $"{val}, on below {n["on"]}, off above {n["off"]}"),
            "entry" => e.Port == 0 ? Line(true, "entered by the operator") : Line(e.Port == 1 ? on : !on, o[1] == 1 ? "test in date" : "test is late"),
            "shed" => Line(on, $"battery {val}, {new[] { "pumps", "shops", "homes" }[e.Port]} off below {n.Num(new[] { "pumps", "shops", "homes" }[e.Port]).ToString(System.Globalization.CultureInfo.InvariantCulture)} %"),
            "hold" => [.. Line(on, on ? "on" : "off"), .. on ? [] : Up()],
            "dose" => Line(e.Port == 0 ? !s.Fault : on, s.Say),
            "alarm" => on ? s.Why.Select(t => new Reason(false, t)).ToList() : Line(true, "quiet"),
            _ => Line(on, on ? "on" : "off")
        };
    }
    /// <summary>The reasons to show beside a machine, a gauge or the Start button, each one once.</summary>
    public List<Reason> WhyOf(PlantItem it)
    {
        if (it.Command != null && Doc.Find(it.Command) is { } c && c.Num("held") != 0) return [new(false, "Someone is holding it off by hand")];
        End? from = it.Command != null && Source(it.Command) is { Count: > 0 } s ? s[0] : it.Band != null ? new End(it.Band, 0) : it.Type == "start" && it.Node != null ? new End(it.Node, 0) : null; return from is { } e ? Why(e).DistinctBy(r => r.Text).ToList() : [];
    }
}
