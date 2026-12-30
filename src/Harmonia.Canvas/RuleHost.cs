using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Harmonia.Canvas;

/// <param name="CommandId">The order that this answers, so that the person who gave it learns what became of it. 0 when it answers none.</param>
/// <param name="Text">What a person reads.</param>
/// <param name="Alarm">True for an alarm that starts, which a person must accept.</param>
public record HostEvent(int Channel, string Text, int Level, bool Alarm = false, double Value = 0, int UserId = 0, long CommandId = 0, bool Refused = false);

/// <summary>What the rules need from the system that they run in. Rapid SCADA's server is the real one. The checks use a pretend one, to break it in every way.</summary>
public interface IHost
{
    DateTime UtcNow { get; }
    /// <summary>The same moment on the clock of the site.</summary>
    DateTime Local { get; }
    /// <summary>The last value of a channel, or null unless it is a live and good one.</summary>
    double? Read(int channel);
    /// <summary>Hands an order to the link with the controller. Answers why not, or null when it's on its way. That it's on its way is no proof that it arrived.</summary>
    string? Order(int channel, double value);
    void Publish(IReadOnlyList<(int Channel, double? Value)> values);
    /// <summary>Keeps an event, and answers its number.</summary>
    long Record(HostEvent e);
    /// <summary>Marks a kept event as seen by a person.</summary>
    void Seen(long eventId, int userId, DateTime at);
    /// <summary>Whether that mark has arrived in the kept event. Null when nobody can tell now.</summary>
    bool? WasSeen(long eventId);
    /// <summary>Free space where history is kept, in bytes, or null when it can't be told.</summary>
    long? FreeSpace();
    /// <summary>When history last stored something, or null when it stored nothing lately.</summary>
    DateTime? LastStored();
    /// <summary>What was kept before the last restart. "older" asks for the copy before that.</summary>
    string? Recall(bool older);
    void Keep(string state);
    void Note(string text, bool bad);
}

public enum RuleState { Stopped = 0, Running = 1, Refused = 2, Failed = 3 }

/// <summary>Runs a diagram without a screen, all day and all night, and never quietly stops. It looks after everything around the rules:
/// the link with the controller, orders that aren't obeyed, history that isn't kept, a full disk, a clock that jumps, and its own faults.
/// While anything makes it unsure, it stops its heartbeat. The controller then takes every machine to its safe side by itself.</summary>
public sealed class RuleHost : IPlant
{
    public record Settings
    {
        /// <summary>How many times faster than real time a practice plant runs. A real one always runs at 1.</summary>
        public double Speed { get; init; } = 1;
        /// <summary>A pretend plant, on which a person may also try faults.</summary>
        public bool Practice { get; init; }
        /// <summary>The clock at the start of a practice plant, in seconds, when nothing is remembered.</summary>
        public double Clock { get; init; }
        /// <summary>Whether machines may be switched before a person has said so once.</summary>
        public bool Live { get; init; }
        public double LinkPatience { get; init; } = 10;
        public double BeatEvery { get; init; } = 2;
        public long LowDisk { get; init; } = 500L << 20;
    }

    readonly Diagram doc; readonly Catalog cat; readonly IHost host; readonly Settings set; readonly List<Signal> points; readonly Dictionary<int, Signal> byChannel; readonly Dictionary<string, int> channel;
    readonly Dictionary<int, bool> wanted = []; readonly Dictionary<int, (bool On, double At)> sent = []; readonly Dictionary<int, double> differs = []; readonly object gate = new();
    Engine? engine; JsonObject? lastGood; double up, beat, beatAt = -1e9, keptAt, lookedAt = -1e9, failedAt, ctlMovedAt, obeyedAt, clockAt = -1e9, safeAt, unsafeAt; double? ctlClock; int failures; bool live, dirty, wired; DateTime? wall; string? kept; string? refusal;

    public RuleState State { get; private set; } = RuleState.Stopped;
    public string Reason => refusal ?? "";
    public IReadOnlyList<Signal> Points => points;
    public Engine? Rules => engine;
    public bool Live => live;

    /// <param name="mismatch">What doesn't fit between the diagram and the channels it runs on, or null when all is well. The rules don't start with a mismatch.</param>
    public RuleHost(Diagram diagram, Catalog catalog, IHost system, Settings settings, string? mismatch = null)
    {
        doc = diagram; cat = catalog; host = system; set = settings; points = doc.Points.Build(doc, cat); byChannel = points.ToDictionary(p => p.Channel); channel = points.ToDictionary(p => p.Key, p => p.Channel); live = settings.Live;
        refusal = mismatch ?? Safety.Inspect(doc, cat).Find(f => f.Refuse)?.Text;
        if (refusal != null) { State = RuleState.Refused; host.Note("The rules don't run: " + refusal, true); host.Record(new(channel["a:sys.diagram"], "The rules aren't running. " + refusal, 1, true, 9)); return; }
        Begin(true);
    }

    // Starts the rules, with what was known before. Whatever is wrong with that, the rules start, and an alarm says what was lost.
    void Begin(bool fresh)
    {
        var lost = false; engine = null;
        if (!fresh) try { engine = Known(lastGood, 0); } catch (Exception e) { lost = true; host.Note("What was known before the fault can't be used: " + e.Message, true); }
        else foreach (var older in new[] { false, true })
        {
            try { if (host.Recall(older) is not { } text) continue; engine = Known(JsonNode.Parse(text) as JsonObject ?? throw new JsonException("not an object"), null); break; }
            catch (Exception e) { lost = true; host.Note($"The {(older ? "older" : "newest")} copy of what was known before the restart can't be used: {e.Message}", true); }
        }
        engine ??= New(Clock); if (lost) engine.SystemAlarm("sys.memory", true); State = RuleState.Running; ctlMovedAt = obeyedAt = safeAt = unsafeAt = up; sent.Clear(); differs.Clear(); wanted.Clear();
    }
    // A real plant goes by the clock on the wall, because hand tests and the start of the day do.
    double Clock => set.Practice ? set.Clock : (host.Local - new DateTime(2000, 1, 1)).TotalSeconds;
    Engine New(double time) { var e = new Engine(doc, cat, this, time) { SimulateOperator = false, Patience = Math.Max(15, 8 * set.Speed) }; e.AlarmChanged += Tell; return e; }
    Engine? Known(JsonObject? saved, double? away)
    {
        if (saved == null) return null; double? Number(string k) => saved[k] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;
        // How long was it off? If the clock says less than nothing, or months, nobody knows, and then no hand test counts.
        if (away == null && DateTime.TryParse(Diagram.Str(saved["at"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)) away = (host.UtcNow - at).TotalSeconds; if (away is < -5 or > 90 * 86400) { away = null; clockAt = up; }
        var e = New(set.Practice && Number("time") is { } time ? time + Math.Max(0, away ?? 0) * set.Speed : Clock); e.Restore(saved["engine"] as JsonObject ?? throw new JsonException("it has no engine in it"), away is { } a ? Math.Max(0, a) * set.Speed : null);
        live = saved["live"] is JsonValue l && l.TryGetValue<bool>(out var was) ? was : live; beat = Number("beat") ?? beat; host.Note($"The rules carry on after a restart{(away is { } s ? $", {s:0} seconds later" : "")}. Every Start button waits for a person.", false); return e;
    }

    double? IPlant.Read(int ch) => wired ? host.Read(ch) : null;
    double? IPlant.HandTest(int ch) => null;
    void IPlant.Command(int ch, bool on) => wanted[ch] = on;
    void IPlant.Step(double seconds, double time) { }

    /// <summary>One turn. Call it about twice a second with the real seconds since the last one, measured by a clock that can't jump.</summary>
    public void Step(double seconds)
    {
        lock (gate)
        {
            up += seconds; if (State == RuleState.Refused) { Show(); return; }
            if (engine == null) { if (failures <= 3 && up - failedAt >= 10) { try { Begin(false); engine!.SystemAlarm("sys.rules", true); } catch (Exception e) { Fail(e); } } if (engine == null) { Show(); return; } }
            try { Turn(seconds); } catch (Exception e) { Fail(e); }
            Marks();
        }
    }
    // Who accepted an alarm belongs in its event. The server drops that mark without a word when the event itself is still on its way to the disk, so it's looked up afterwards and made again until it's there.
    readonly List<(long Event, int User, DateTime At, double Since, double Tried)> marks = [];
    void Mark(long id, int user) { var at = host.UtcNow; host.Seen(id, user, at); marks.Add((id, user, at, up, up)); }
    void Marks()
    {
        for (var k = marks.Count - 1; k >= 0; k--)
        {
            var m = marks[k]; if (up - m.Tried < 1) continue; var there = host.WasSeen(m.Event); if (there == true) { marks.RemoveAt(k); continue; }
            if (up - m.Since > 600) { marks.RemoveAt(k); host.Note($"Who accepted event {m.Event} couldn't be kept in the history.", true); continue; } if (there == false) host.Seen(m.Event, m.User, m.At); marks[k] = m with { Tried = up };
        }
    }
    void Fail(Exception e)
    {
        failures++; failedAt = up; engine = null; State = RuleState.Failed; host.Note("The rules stopped: " + e, true);
        try { host.Record(new(channel["a:sys.rules"], $"The rules stopped because of a fault in the program: {e.Message} " + (failures <= 3 ? "They try again in 10 seconds." : "They stay off until the server starts again."), 1, true, 9)); Show(); } catch (Exception again) { host.Note("And that couldn't be recorded: " + again.Message, true); }
    }

    void Turn(double seconds)
    {
        var e = engine!;
        // The controller's own clock shows that the whole way to it and back is alive. When it stands still, no reading counts, however good it looks.
        var tick = host.Read(channel[PointMap.Sys.ControllerClock]); if (tick != null && tick != ctlClock) ctlMovedAt = up; ctlClock = tick; wired = tick != null && up - ctlMovedAt < set.LinkPatience;
        if (up - ctlMovedAt >= set.LinkPatience) e.SystemAlarm("sys.link", true); else if (wired) e.SystemAlarm("sys.link", false);

        for (var left = seconds * set.Speed; left > 1e-9;) { var dt = Math.Min(left, Math.Max(doc.Step, 1)); e.Step(dt); left -= dt; }
        if (failures > 0 && up - failedAt > 60) e.SystemAlarm("sys.rules", false); if (up - failedAt > 3600) failures = 0; // a fault now and then, months apart, must not add up to a stop

        // Orders go out only while the controller is heard. Orders into a dead line would pile up on the way, and arrive late, when nobody means them any more.
        if (live && wired && up - ctlMovedAt < 3) SendOrders(e); else { if (!wired || !live) { sent.Clear(); differs.Clear(); } obeyedAt = up; }
        e.SystemAlarm("sys.watch", !live);
        // The controller must leave its safe state soon after it hears the heartbeat.
        if (live && wired && host.Read(channel[PointMap.Sys.Safe]) == 1) { if (up - safeAt > 20) e.SystemAlarm("sys.safe", true); } else { safeAt = up; if (wired) e.SystemAlarm("sys.safe", false); }

        Watch(e, seconds); beat = beat >= 60000 ? 1 : beat + 1; Show(); Remember(e);
    }

    // Sends what changed, sends it again when the controller doesn't take it, and says so when it still doesn't.
    void SendOrders(Engine e)
    {
        var late = false;
        foreach (var (ch, on) in wanted)
        {
            var taken = host.Read(ch); var same = taken is { } t && t != 0 == on; if (same) differs.Remove(ch); else { differs.TryAdd(ch, up); late |= up - differs[ch] >= 3 && (taken != null || up - ctlMovedAt < 2); }
            if (sent.TryGetValue(ch, out var last) && last.On == on && up - last.At < (same ? 60 : 4)) continue;
            if (host.Order(ch, on ? 1 : 0) is { } no) { late = true; host.Note($"Channel {ch} didn't take an order: {no}", true); } sent[ch] = (on, up);
        }
        if (!late) obeyedAt = up; e.SystemAlarm("sys.obey", up - obeyedAt > 8);
        // A machine that should be on its safe side and isn't: with the heartbeat gone, the controller takes it there by itself.
        if (wanted.Any(w => byChannel.TryGetValue(w.Key, out var p) && p.SafeOn == w.Value && host.Read(w.Key) is { } has && has != 0 != w.Value)) { if (up - unsafeAt > 6) return; } else unsafeAt = up;
        if (up - beatAt >= set.BeatEvery) { beatAt = up; if (host.Order(channel[PointMap.Sys.Order], Registers.BeatFor(ctlClock ?? 0)) is { } no) host.Note("The heartbeat wasn't sent: " + no, true); }
    }

    // History, disk and clock.
    void Watch(Engine e, double seconds)
    {
        var now = host.UtcNow; if (wall is { } w && Math.Abs((now - w).TotalSeconds - seconds) > 30) { clockAt = up; host.Note($"The computer's clock jumped by {(now - w).TotalSeconds - seconds:0} seconds.", true); } wall = now;
        // Keep up with the wall clock, also when it's put right by years. Every age stays what it was, because those are counted without it.
        if (!set.Practice && Math.Abs(Clock - e.Time) > 2) e.Shift(Clock - e.Time);
        e.SystemAlarm("sys.clock", up - clockAt < 300); if (up - lookedAt < 20) return; lookedAt = up;
        if (host.FreeSpace() is { } free) e.SystemAlarm("sys.disk", free < set.LowDisk);
        e.SystemAlarm("sys.store", unsaved || up > 240 && !(host.LastStored() is { } at && (now - at).TotalSeconds < 210)); // the first minutes are too early to miss a minute
    }
    bool unsaved, twice;
    void Remember(Engine e)
    {
        // What a person did is saved at once, and again a turn later, so that both copies know it.
        if (!dirty && !twice && up - keptAt < 10) return; keptAt = up; twice = dirty; dirty = false; lastGood = new JsonObject { ["at"] = host.UtcNow.ToString("o", CultureInfo.InvariantCulture), ["time"] = e.Time, ["live"] = live, ["beat"] = beat, ["engine"] = e.Save() };
        try { host.Keep(lastGood.ToJsonString()); unsaved = false; } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { unsaved = true; e.SystemAlarm("sys.store", true); if (kept != x.Message) host.Note("What the rules must remember couldn't be saved: " + x.Message, true); kept = x.Message; }
    }

    /// <summary>The value of every channel that the rules own. Anything that isn't known is null, never an old value.</summary>
    void Show()
    {
        var list = new List<(int, double?)>();
        foreach (var p in points)
        {
            if (p.Use is PointUse.Sensor or PointUse.Machine) continue; var body = p.Key[2..];
            list.Add((p.Channel, engine is { } e ? p.Use switch
            {
                PointUse.Output => body.LastIndexOf('.') is var i ? e.Out(body[..i]).ElementAtOrDefault(int.Parse(body[(i + 1)..], CultureInfo.InvariantCulture)) : null,
                PointUse.Detail => body.LastIndexOf('.') is var i ? e.Details(body[..i])[int.Parse(body[(i + 1)..], CultureInfo.InvariantCulture)] : null,
                PointUse.Held => e.State(body).Held ? 1 : 0, PointUse.Alarm => (int)e.BitsOf(body), _ => OwnValue(p.Key)
            } : p.Use == PointUse.Alarm ? p.Key == (State == RuleState.Refused ? "a:sys.diagram" : "a:sys.rules") ? 9 : 0 : OwnValue(p.Key)));
        }
        list.RemoveAll(q => !Mine(byChannel[q.Item1].Key)); host.Publish(list);
    }
    // These come back from the controller, so the rules don't write them.
    static bool Mine(string key) => key is not (PointMap.Sys.Safe or PointMap.Sys.ControllerClock or PointMap.Sys.Order or PointMap.Sys.Fault);
    double? OwnValue(string key) => key switch { PointMap.Sys.Beat => State == RuleState.Running ? beat : null, PointMap.Sys.State => (int)State, PointMap.Sys.Clock => engine?.Time, PointMap.Sys.Live => live ? 1 : 0, PointMap.Sys.Speed => set.Speed, _ => null };

    void Tell(AlarmLine line, bool started)
    {
        dirty = true; if (!channel.TryGetValue("a:" + line.Key, out var ch)) return;
        var id = host.Record(new(ch, started ? line.Text : "Over: " + line.Text, line.Level, started, started ? 9 : 0)); if (started) line.EventId = id;
    }
    /// <summary>A person accepted an event. When it belongs to an alarm, that alarm counts as seen.</summary>
    public void Accepted(long eventId, string who) { lock (gate) { if (engine?.Alarms.Find(a => a.EventId == eventId) is not { } a) return; engine.Operate(new(Do.Accept, a.Key), who); dirty = true; } }

    /// <summary>Takes an order that a person gave on one of our channels. Answers why not, or null when it's done. Either way the outcome is kept as an event.</summary>
    public string? Take(int ch, double value, int userId, string who, long commandId)
    {
        lock (gate)
        {
            if (!byChannel.TryGetValue(ch, out var p)) return "That channel isn't in this diagram."; string? no; var what = p.Name;
            if (p.Use == PointUse.Machine) no = "Only the rules switch this machine. Hold it off, or change the rules.";
            else if (p.Key == PointMap.Sys.Order) no = "Only the rules send the heartbeat.";
            else if (p.Key == PointMap.Sys.Fault) { no = set.Practice ? null : "Faults can only be tried on a pretend plant."; what = "tries a fault on the pretend plant"; }
            else if (engine == null) no = "The rules aren't running. " + Reason;
            else if (p.Key == PointMap.Sys.Live) { live = value != 0; no = null; what = live ? "machines may be switched" : "watching only"; }
            else if (Acts.Decode(p.Key, value, engine) is not { } act) no = "That can't be ordered.";
            else { var line = act.What == Do.Accept ? engine.Alarms.Find(a => a.Key == act.On) : null; what = Acts.Say(act, engine, p); no = engine.Operate(act, who); if (no == null) { if (line is { EventId: > 0 } seen) Mark(seen.EventId, userId); dirty = true; Remember(engine); Remember(engine); } }
            dirty = true; host.Record(new(ch, no == null ? $"{who}: {what}" : $"Refused for {who}, {p.Name}: {no}", no == null ? 4 : 3, false, value, userId, commandId, no != null)); return no;
        }
    }
    public bool Owns(int ch) => byChannel.ContainsKey(ch);
    /// <summary>Saves and lets go. Without a heartbeat, the controller takes its machines to their safe side.</summary>
    public void Stop() { lock (gate) { foreach (var m in marks) if (host.WasSeen(m.Event) == false) host.Seen(m.Event, m.User, m.At); if (engine != null) { dirty = true; Remember(engine); Remember(engine); } if (State == RuleState.Running) State = RuleState.Stopped; Show(); } }
}

/// <summary>What a person does, as a command on a channel, and back.</summary>
public static class Acts
{
    /// <summary>The key and the value that stand for an act.</summary>
    public static (string Key, double Value)? Encode(Act a) => a.What switch
    {
        Do.Start => ($"o:{a.On}.0", 1), Do.Stop => ($"o:{a.On}.0", 0), Do.Retry => ($"o:{a.On}.1", 0), Do.Test => ($"o:{a.On}.0", a.Value), Do.Set => ($"o:{a.On}.0", a.Value),
        Do.Hold => ($"h:{a.On}", 1), Do.Release => ($"h:{a.On}", 0), Do.Aside => ($"a:{a.On}", a.Value), Do.Back => ($"a:{a.On}", 0), Do.Accept => ($"a:{a.On}", -1), _ => null
    };
    public static Act? Decode(string key, double value, Engine e)
    {
        var body = key[2..]; if (key.StartsWith("h:")) return new(value != 0 ? Do.Hold : Do.Release, body); if (key.StartsWith("a:")) return new(value > 0 ? Do.Aside : value < 0 ? Do.Accept : Do.Back, body, value);
        if (!key.StartsWith("o:") || body.LastIndexOf('.') is not (> 0 and var i) || e.Find(body[..i]) is not { } n) return null; var port = body[(i + 1)..];
        return (n.Kind, port) switch { ("start", "0") => new(value > 0 ? Do.Start : Do.Stop, n.Id), ("dose", "1") => new(Do.Retry, n.Id), ("entry", "0") => new(Do.Test, n.Id, value), ("number" or "toggle", "0") => new(Do.Set, n.Id, value), _ => null };
    }
    public static string Say(Act a, Engine e, Signal p)
    {
        var name = e.Find(a.On)?.Title ?? p.Name; string V(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        return a.What switch { Do.Start => "started " + name, Do.Stop => "stopped " + name, Do.Retry => "reset " + name, Do.Test => $"tested {name}: {V(a.Value)} {e.Find(a.On)?["unit"]}".Trim(), Do.Hold => "holds off " + name, Do.Release => "let go of " + name, Do.Set => $"set {name} to {V(a.Value)}", Do.Aside => $"set aside for {V(a.Value)} h: {p.Name}", Do.Back => "brought back: " + p.Name, Do.Accept => "accepted: " + p.Name, _ => name };
    }
}
