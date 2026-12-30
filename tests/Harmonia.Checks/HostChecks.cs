using System.Text.Json.Nodes;
using Harmonia.Canvas;
using Harmonia.Controller;

/// <summary>Stands in for Rapid SCADA's server, and can break in every way that a real one can. The controller behind it is the pretend one, with its own registers and its own safe state.</summary>
sealed class PretendServer : IHost
{
    readonly List<Signal> points; readonly Dictionary<int, (double Value, double At)> image = []; readonly Dictionary<int, Signal> by; double up; public readonly PretendController Box; public readonly Dictionary<string, double?> Shown = []; public readonly List<(long Id, HostEvent E, double At)> Events = []; public readonly List<string> Notes = [], Errors = []; public readonly HashSet<long> SeenEvents = [];
    public string? Newest, Older; public bool Cut, Late, LoseOrders, LoseBeats, NoArchive, NoSave, Throws; public long Free = 10L << 30; public DateTime Clock = new(2027, 1, 4, 6, 0, 0, DateTimeKind.Utc); long id; int saves;
    public PretendServer(Diagram doc, Catalog cat, double speed, double start) { Box = new(doc, cat, speed, start); points = doc.Points.Build(doc, cat); by = points.ToDictionary(p => p.Channel); }
    // What was sent into a dead line and arrives when it comes back, as TCP and the communicator do.
    readonly Queue<(int Channel, double Value)> stuck = new(); public int Orders, Beats, ToMachines;
    int Of(string key) => points.First(p => p.Key == key).Channel; public int Channel(string key) => Of(key);

    /// <summary>The controller's side, and the wire to it. The rules take their own turn.</summary>
    public void Pass(double seconds)
    {
        up += seconds; Clock = Clock.AddSeconds(seconds); Box.Step(seconds); if (Cut) return; while (stuck.TryDequeue(out var o)) Order(o.Channel, o.Value); ushort hi, lo;
        double Float(int a) { Box.ReadInput(a, out hi); Box.ReadInput(a + 1, out lo); return BitConverter.UInt32BitsToSingle((uint)hi << 16 | lo); }
        foreach (var p in points)
        {
            double? v = null; if (p.Use == PointUse.Sensor) v = Float(Registers.ReadingAt(p.Slot)); else if (p.Use == PointUse.Machine) { Box.ReadCoil(p.Slot, out var on); v = on ? 1 : 0; }
            else if (p.Key == PointMap.Sys.Safe) { Box.ReadInput(Registers.Safe, out hi); v = hi; } else if (p.Key == PointMap.Sys.ControllerClock) { Box.ReadInput(0, out hi); Box.ReadInput(1, out lo); v = (uint)hi << 16 | lo; }
            if (v is { } x) image[p.Channel] = (x, up);
        }
    }
    DateTime IHost.UtcNow => Clock; DateTime IHost.Local => Clock.AddHours(3);
    // Like the real one: a value that nobody renews keeps looking good for 15 seconds.
    public double? Read(int ch) { if (Throws) throw new InvalidOperationException("a fault made for this check"); return image.TryGetValue(ch, out var v) && up - v.At <= 15 && double.IsFinite(v.Value) ? v.Value : null; }
    public string? Order(int ch, double value)
    {
        Orders++; if (by[ch].Key != PointMap.Sys.Order) ToMachines++; if (Cut) { if (Late) stuck.Enqueue((ch, value)); return null; } var p = by[ch]; if (p.Key == PointMap.Sys.Order) { if (!LoseBeats) { Beats++; Box.WriteHolding(Registers.Beat, (ushort)value); } return null; } // "sent" says nothing about "arrived"
        if (!LoseOrders) Box.WriteCoil(p.Slot, value != 0); return null;
    }
    public void Publish(IReadOnlyList<(int Channel, double? Value)> values) { foreach (var (c, v) in values) Shown[by[c].Key] = v; }
    public long Record(HostEvent e) { Events.Insert(0, (++id, e, up)); return id; }
    // Like the real one: a mark on an event that isn't on the disk yet is dropped without a word.
    public void Seen(long eventId, int userId, DateTime at) { if (!SlowEvents) { SeenEvents.Add(eventId); SeenBy[eventId] = (userId, at); } }
    public bool? WasSeen(long eventId) => SeenEvents.Contains(eventId); public bool SlowEvents; public readonly Dictionary<long, (int User, DateTime At)> SeenBy = [];
    public long? FreeSpace() => Free;
    public DateTime? LastStored() => NoArchive ? Clock.AddMinutes(-9) : Clock.AddSeconds(-30);
    public string? Recall(bool older) => older ? Older : Newest;
    public void Keep(string state) { if (NoSave) throw new IOException("No space left on device"); saves++; Older = Newest; Newest = state; }
    public void Note(string text, bool bad) => (bad ? Errors : Notes).Add(text);
    public bool Alarm(string key) => Shown.GetValueOrDefault("a:" + key) is { } v && ((AlarmBits)(int)v).HasFlag(AlarmBits.Active);
    public double Up => up;
}

/// <summary>What a screen gets to see of that server.</summary>
sealed class PretendMirror(PretendServer server, RuleHost rules) : IMirror
{
    public bool Dark; readonly Dictionary<string, int> field = rules.Points.ToDictionary(p => p.Key, p => p.Channel);
    public double? Get(string key) => server.Shown.TryGetValue(key, out var v) ? v : field.TryGetValue(key, out var c) ? server.Read(c) : null;
    public (string Text, double SecondsAgo, long EventId)? AlarmStart(string key) => server.Events.Find(e => e.E.Alarm && e.E.Channel == field.GetValueOrDefault(key)) is { Id: > 0 } e ? (e.E.Text, server.Up - e.At, e.Id) : null;
    public IEnumerable<(double, string, bool)> News => server.Events.Select(e => (server.Up - e.At, e.E.Text, e.E.Alarm)); public string? NoContact => Dark ? "Not there." : null;
    public double? Read(int channel) => server.Read(channel); public double? HandTest(int channel) => null; public void Command(int channel, bool on) { } public void Step(double seconds, double time) { }
}

static class HostChecks
{
    public static void Run(Catalog cat, Action<string, bool, string> ok)
    {
        void Ok(string name, bool good, string why = "") => ok(name, good, why); Diagram Load(string f) => Diagram.Read(Catalog.Text(f), cat); const int Admin = 11; var ids = 1000L;
        (PretendServer S, RuleHost R) Make(string file, double speed, double hour, bool live = true, string? mismatch = null) { var s = new PretendServer(Load(file), cat, speed, hour * 3600); return (s, new RuleHost(Load(file), cat, s, new() { Speed = speed, Practice = true, Clock = hour * 3600, Live = live }, mismatch)); }
        RuleHost Again(string file, PretendServer s, double speed, double hour) => new(Load(file), cat, s, new() { Speed = speed, Practice = true, Clock = hour * 3600, Live = true });
        void For(PretendServer s, RuleHost r, double seconds) { for (var t = 0.0; t < seconds; t += 0.5) { s.Pass(0.5); r.Step(0.5); } }
        string? Do(PretendServer s, RuleHost r, string key, double v) => r.Take(s.Channel(key), v, Admin, "admin", ++ids); bool On(PretendServer s, int ch) => s.Box.IsOn(ch);
        void Tests(PretendServer s, RuleHost r) { Do(s, r, "o:tntu.0", 0.5); Do(s, r, "o:tcl.0", 0.35); For(s, r, 1); }

        // The normal way, with a person who does what a person must do.
        {
            var (s, r) = Make("water-power.json", 20, 9); For(s, r, 10); var early = Do(s, r, "o:go.0", 1); Tests(s, r); var start = Do(s, r, "o:go.0", 1); For(s, r, 6);
            Ok("in the server, the pump runs after the tests and a press on Start, and not before", early != null && start == null && On(s, 303) && On(s, 304) && s.Shown["o:go.0"] == 1, $"{early} / {start} / {On(s, 303)}");
            var last = s.Events[0]; var direct = Do(s, r, "f:303", 1); Ok("  a person can't switch a machine past the rules, and is told why", direct != null && s.Events[0].E is { Refused: true } e && e.CommandId == ids && e.Text.Contains(direct));
            Ok("  each order is answered by an event with its number", last.E.CommandId > 1000 || s.Events.Exists(q => q.E.CommandId == ids - 1 && !q.E.Refused));
            Do(s, r, "h:cpump", 1); For(s, r, 4); var off = !On(s, 303); var kept = s.Newest!.Contains("\"held\"") && s.Older!.Contains("\"held\""); r.Stop(); var r2 = Again("water-power.json", s, 20, 9); For(s, r2, 6);
            Ok("  a machine held off stays off through a restart, and both copies know it at once", off && kept && !On(s, 303) && s.Shown["h:cpump"] == 1); Ok("  Start isn't brought back after a restart: a person has to press it", s.Shown["o:go.0"] == 0 && !On(s, 304));
            Do(s, r2, "h:cpump", 0); Do(s, r2, "o:go.0", 1); For(s, r2, 4); Ok("  and then it runs again, because the hand tests are still in date", On(s, 303), string.Join(" ", s.Events.Take(3).Select(q => q.E.Text)));
            s.Clock = s.Clock.AddDays(200); r2.Stop(); s.Clock = s.Clock.AddDays(-400); var r3 = Again("water-power.json", s, 20, 9); For(s, r3, 4); Ok("  when nobody can tell how long it was off, every hand test counts as late", s.Shown["o:tntu.1"] == 0 && Do(s, r3, "o:go.0", 1) != null && s.Alarm("sys.clock"));
        }
        // Alarms and what is remembered of them.
        {
            var (s, r) = Make("water-power.json", 20, 9); For(s, r, 6); Tests(s, r); Do(s, r, "o:go.0", 1); For(s, r, 6); s.Box.WriteHolding(Registers.Fault, 4); For(s, r, 20); var up = s.Alarm("eq.pump"); var ev = s.Events.Find(q => q.E.Alarm && q.E.Text.Contains("pump"));
            var no = Do(s, r, "a:eq.pump", -1); For(s, r, 1); Ok("an alarm is an event, and accepting it marks that event", up && ev.Id > 0 && no == null && s.SeenEvents.Contains(ev.Id) && ((AlarmBits)(int)s.Shown["a:eq.pump"]!).HasFlag(AlarmBits.Seen));
            var (t2, q2) = Make("water-power.json", 20, 9); For(t2, q2, 6); Tests(t2, q2); Do(t2, q2, "o:go.0", 1); For(t2, q2, 6); t2.Box.WriteHolding(Registers.Fault, 4); For(t2, q2, 20); var slow = t2.Events.Find(q => q.E.Alarm && q.E.Text.Contains("pump")); t2.SlowEvents = true; Do(t2, q2, "a:eq.pump", -1); var when = t2.Clock; For(t2, q2, 5); var none = !t2.SeenEvents.Contains(slow.Id); t2.SlowEvents = false; For(t2, q2, 2);
            Ok("  and when the history is slow, the mark still arrives, with the right person and time", none && t2.SeenBy.TryGetValue(slow.Id, out var by) && by.User == Admin && by.At == when);
            Do(s, r, "o:tntu.0", 5); For(s, r, 8); Do(s, r, "a:alm.1", -1); int Raised() => s.Events.Count(q => q.E.Alarm && q.E.Channel == s.Channel("a:alm.1")); var count = Raised(); r.Stop(); var r2 = Again("water-power.json", s, 20, 9); For(s, r2, 5); Ok("  one that still stands is listed and accepted after a restart, and isn't raised twice", count == 1 && ((AlarmBits)(int)s.Shown["a:alm.1"]!) == (AlarmBits.Seen | AlarmBits.Listed | AlarmBits.Active) && Raised() == 1, $"{count} {s.Shown["a:alm.1"]} {Raised()}");
        }
        // What is remembered is broken.
        {
            var (s, r) = Make("water-power.json", 20, 9); For(s, r, 4); Do(s, r, "h:cshop", 1); For(s, r, 3); s.Newest = s.Newest![..200]; var r2 = Again("water-power.json", s, 20, 9); For(s, r2, 2); Ok("half a memory file: the copy before it is used, and an alarm says so", s.Shown["h:cshop"] == 1 && s.Alarm("sys.memory"));
            s.Newest = "{"; s.Older = ""; var r3 = Again("water-power.json", s, 20, 9); For(s, r3, 2); Ok("  both broken: it starts without them, and an alarm says so", r3.State == RuleState.Running && s.Alarm("sys.memory"));
        }
        // The controller alone. These two hold even when everything before it is wrong.
        {
            var box = Make("water-power.json", 1, 9).S.Box; var slot = Load("water-power.json").Points.Build(Load("water-power.json"), cat).First(p => p.Key == "f:303").Slot; box.Step(60); box.ReadInput(1, out var now);
            box.WriteHolding(Registers.Beat, (ushort)(now - 20)); box.WriteCoil(slot, true); var old = box.IsOn(303); box.WriteHolding(Registers.Beat, (ushort)(now + 5)); box.WriteCoil(slot, true); var ahead = box.IsOn(303); box.WriteHolding(Registers.Beat, now); box.WriteCoil(slot, true);
            Ok("the controller takes no order after a heartbeat that is 20 s old, or one from the future, and takes it after a fresh one", !old && !ahead && box.IsOn(303), $"{old} {ahead} {box.IsOn(303)}");
            var doc = Load("water-power.json"); var e1 = new Engine(doc, cat, null, 9 * 3600) { SimulateOperator = false }; e1.Step(20); e1.EnterTest("tntu", 0.5); e1.EnterTest("tcl", 0.35); e1.Step(20); e1.Operate(new(Harmonia.Canvas.Do.Start, "go")); e1.Step(20); e1.Step(20); var ran = e1.State("go").Running; var saved = e1.Save(); saved["parts"]!["go"] = new JsonObject { ["kind"] = "start", ["running"] = true, ["order"] = 1, ["on"] = true };
            var e2 = new Engine(doc, cat, e1.Plant, e1.Time) { SimulateOperator = false }; e2.Restore(saved, 2); var back = false; for (var i = 0; i < 20; i++) { e2.Step(20); back |= e2.State("go").Running || e2.Out("go")[0] == 1; }
            Ok("a Start is never read back from memory, even if the file says so and every reading is there at once", ran && !back, $"{ran} {back}");
        }
        // The line to the controller.
        {
            var (s, r) = Make("water-power.json", 1, 9); For(s, r, 6); Tests(s, r); Do(s, r, "o:go.0", 1); For(s, r, 8); var ran = On(s, 303); s.Cut = true; var offAt = -1.0; var toldAt = -1.0; for (var t = 0.0; t < 40; t += 0.5) { s.Pass(0.5); r.Step(0.5); if (offAt < 0 && !On(s, 303)) offAt = t; if (toldAt < 0 && s.Alarm("sys.link")) toldAt = t; }
            Ok($"cable cut: the controller stops the pump by itself after {offAt:0} s and leaves the homes on, and the alarm comes after {toldAt:0} s", ran && offAt is > 0 and <= 13 && toldAt is > 0 and <= 15 && On(s, 301)); Ok("  no reading counts then", s.Shown["o:bat.0"] == null && s.Shown["o:sun.0"] == null);
            s.Cut = false; For(s, r, 10); Ok("  back on the line, the alarm ends and the pump waits for a person", !s.Alarm("sys.link") && !On(s, 303) && s.Shown["o:go.0"] == 0);
            Do(s, r, "o:go.0", 1); For(s, r, 5); s.Cut = true; For(s, r, 5); var before = s.ToMachines; Do(s, r, "h:cshop", 1); For(s, r, 5); Do(s, r, "h:cshop", 0); For(s, r, 20); Ok("  and no order to a machine goes out while nobody can say whether the controller hears", s.ToMachines == before, $"{s.ToMachines - before} orders"); s.Cut = false; For(s, r, 10);
            Do(s, r, "o:go.0", 1); For(s, r, 5); s.Late = s.Cut = true; Do(s, r, "h:cshop", 1); Do(s, r, "h:cshop", 0); For(s, r, 40); s.Cut = false; var blip = false; for (var t = 0.0; t < 20; t += 0.5) { s.Pass(0.5); blip |= On(s, 303); r.Step(0.5); blip |= On(s, 303); } Ok("  orders that were stuck on the way arrive late, and start nothing", !blip && !s.Alarm("sys.link")); s.Late = false;
            Do(s, r, "o:go.0", 1); For(s, r, 5); var again = On(s, 303); s.LoseOrders = true; Do(s, r, "o:go.0", 0); offAt = -1; toldAt = -1; for (var t = 0.0; t < 30; t += 0.5) { s.Pass(0.5); r.Step(0.5); if (offAt < 0 && !On(s, 303)) offAt = t; if (toldAt < 0 && s.Alarm("sys.obey")) toldAt = t; }
            Ok($"orders get lost on the way: the rules stop the heartbeat, so the controller stops the pump after {offAt:0} s; the alarm comes after {toldAt:0} s", again && offAt is > 0 and <= 22 && toldAt is > 0 and <= 20);
        }
        // The computer around it.
        {
            var (s, r) = Make("water-power.json", 1, 9); For(s, r, 260); var calm = !s.Alarm("sys.store") && !s.Alarm("sys.disk") && !s.Alarm("sys.clock"); s.NoArchive = true; s.Free = 1000; For(s, r, 22); Ok("history that stops and a disk that fills each raise an alarm, and neither does before", calm && s.Alarm("sys.store") && s.Alarm("sys.disk"));
            s.NoArchive = false; s.Free = 10L << 30; For(s, r, 22); var over = !s.Alarm("sys.store") && !s.Alarm("sys.disk"); s.NoSave = true; For(s, r, 12); var saves = s.Alarm("sys.store") && r.State == RuleState.Running; s.NoSave = false; For(s, r, 40); Ok("  they end by themselves, and a memory that can't be saved raises one too while the rules go on", over && saves && !s.Alarm("sys.store"));
            s.Clock = s.Clock.AddHours(3); For(s, r, 1); Ok("  a clock that jumps raises an alarm", s.Alarm("sys.clock"));
        }
        // A real plant goes by the clock on the wall. A small computer without a battery starts in the wrong year, and is put right later.
        {
            var s = new PretendServer(Load("water-power.json"), cat, 1, 9 * 3600) { Clock = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc) }; var r = new RuleHost(Load("water-power.json"), cat, s, new() { Live = true }); For(s, r, 6); Tests(s, r); Do(s, r, "o:go.0", 1); For(s, r, 8); var ran = On(s, 303); var left = s.Shown["d:tntu.0"];
            s.Clock = new(2027, 1, 4, 6, 0, 0, DateTimeKind.Utc); For(s, r, 5); var hour = s.Shown[PointMap.Sys.Clock] / 3600 % 24; Ok("the clock is put right by 27 years: the rules follow it, the pump runs on, and no test turns late or fresh", ran && On(s, 303) && hour is > 9 and < 9.01 && Math.Abs(left!.Value - 5 - s.Shown["d:tntu.0"]!.Value) < 1.5, $"{ran} {On(s, 303)} {hour} {left} {s.Shown["d:tntu.0"]}");
        }
        // The rules themselves.
        {
            var (s, r) = Make("water-power.json", 1, 9); For(s, r, 6); Tests(s, r); Do(s, r, "o:go.0", 1); For(s, r, 8); var ran = On(s, 303); s.Throws = true; For(s, r, 1); var state = r.State; var beats = s.Beats; For(s, r, 13); var off = !On(s, 303) && s.Beats == beats && s.Alarm("sys.rules") && s.Shown["o:bat.0"] == null; s.Throws = false; For(s, r, 12);
            Ok("a fault in the program: the rules stop, no old value stays, the controller goes safe, and an alarm says so", ran && state == RuleState.Failed && off); Ok("  they come back by themselves with the alarm still up, and Start waits for a person", r.State == RuleState.Running && s.Alarm("sys.rules") && s.Shown["o:go.0"] == 0 && s.Shown["o:tntu.1"] == 1);
            s.Throws = true; For(s, r, 60); s.Throws = false; For(s, r, 60); Ok("  a fault that keeps coming back stops them for good, which the alarm says", r.State == RuleState.Failed && s.Events[0].E.Text.Contains("stay off"), s.Events[0].E.Text);
        }
        {
            var (s, r) = Make("water-power.json", 1, 9, true, "Channel 303 is missing."); For(s, r, 20); Ok("a diagram that doesn't fit its channels never runs, gives no order, and says why", r.State == RuleState.Refused && s.Orders == 0 && s.Alarm("sys.diagram") && s.Events.Exists(q => q.E.Text.Contains("303")) && Do(s, r, "o:go.0", 1) != null);
            (s, r) = Make("water-power.json", 1, 9, false); For(s, r, 30); var quiet = s.Orders == 0 && s.Alarm("sys.watch") && s.Shown["o:bat.0"] != null; Do(s, r, PointMap.Sys.Live, 1); For(s, r, 6); Ok("a new site only watches, and gives orders once a person allows it", quiet && s.Orders > 0 && !s.Alarm("sys.watch") && On(s, 302)); r.Stop(); s.Orders = 0; var r2 = new RuleHost(Load("water-power.json"), cat, s, new() { Practice = true }); For(s, r2, 5); Ok("  and that is remembered", s.Orders > 0);
        }
        // The screen shows what the server knows, and nothing else.
        foreach (var file in Catalog.Examples)
        {
            var rnd = new Random(7); var (s, r) = Make(file, 20, 9); var m = new PretendMirror(s, r); var doc = Load(file); doc.Points.Build(doc, cat); var shown = new Engine(doc, cat, m, 0) { SimulateOperator = false }; string? odd = null; var looks = 0; var keys = r.Points.Where(p => p.Orders && p.Use is PointUse.Held or PointUse.Alarm or PointUse.Output && p.Orders).ToList(); var alarms = 0;
            string Draw(Engine e, bool plant) { var p = new SvgPainter(); if (plant) new PlantView(e).Draw(p, Palette.Light, 0); else new Scene(e).Draw(p, Palette.Light); return p.Finish((0, 0, 9, 9), "#fff"); }
            for (var k = 0; k < 3000 && odd == null; k++)
            {
                if (rnd.Next(60) == 0) s.Box.WriteHolding(Registers.Fault, (ushort)rnd.Next(s.Box.Plant.Faults.Count)); if (rnd.Next(25) == 0) { var p = keys[rnd.Next(keys.Count)]; r.Take(p.Channel, p.Key.StartsWith("a:") ? rnd.Next(-1, 3) : p.Unit != "" ? rnd.NextDouble() : rnd.Next(2), Admin, "admin", ++ids); } if (rnd.Next(400) == 0) s.Cut = !s.Cut;
                s.Pass(0.5); r.Step(0.5); if (r.Rules is not { } truth) continue; m.Dark = false; shown.Follow(m, 0.5); if (k % 10 != 0) continue; looks++; alarms += truth.Alarms.Count;
                var (v, w) = (new PlantView(truth), new PlantView(shown)); if (Plain(Draw(truth, true)) is var g && Plain(Draw(shown, true)) is var h && g != h) odd = $"plant view at step {k}: " + Differ(g, h); else if (truth.Doc.View.Pipes.Zip(shown.Doc.View.Pipes).Any(q => v.Flows(q.First) != w.Flows(q.Second))) odd = $"a pipe at step {k}"; else if (Plain(Draw(truth, false)) is var a && Plain(Draw(shown, false)) is var b && a != b) odd = $"rules view at step {k}: " + Differ(a, b);
                var (x, y) = (truth.Alarms.Select(q => $"{q.Key}|{q.Text}|{q.Level}|{q.From}|{q.Active}|{q.Seen}").Order(), shown.Alarms.Select(q => $"{q.Key}|{q.Text}|{q.Level}|{q.From}|{q.Active}|{q.Seen}").Order()); if (!x.SequenceEqual(y)) odd ??= $"alarms at step {k}: {string.Join("; ", x.Except(y))} // {string.Join("; ", y.Except(x))}";
            }
            Ok($"a screen that only reads the server draws the same as the rules in it: {file} ({looks} looks at both views, {alarms} alarm lines)", odd == null && looks > 200 && alarms > 100, odd ?? "");
            m.Dark = true; shown.Follow(m, 1); Ok("  and without contact it shows no value at all, and one alarm that says so", shown.Doc.Nodes.All(n => shown.Out(n.Id).All(v => v == null)) && shown.Alarms is [{ Key: "contact", Level: 1 }] && shown.Doc.View.Items.All(i => i.Command == null || new PlantView(shown).StateOf(i).Key == "lost"));
        }
        // Everything breaks at random, for days. The truth is asked of the pretend plant itself, not of the rules.
        {
            var runs = Enumerable.Range(1, 12).AsParallel().Select(seed => Chaos(cat, seed, 40000)).ToList(); var bad = runs.Find(q => q.Broke != null).Broke; Ok($"in {runs.Sum(q => q.Hours):0} hours with the line, the orders, the server, its memory and the program failing {runs.Sum(q => q.Trouble):N0} times, no machine stayed on its unsafe side for more than 25 s, and nothing failed without a sign", bad == null && runs.All(q => q.Air > 100) && runs.Sum(q => q.Trouble) > 1000, bad ?? $"air {string.Join(",", runs.Select(q => q.Air))}");
            Ok("  and this check notices when the controller doesn't go safe by itself", Enumerable.Range(1, 6).AsParallel().Select(seed => Chaos(cat, seed, 40000, true)).Any(q => q.Broke != null));
        }
    }
    // The line and the scale of a plot depend on when its points were taken, which is a turn apart. Everything else must be the same.
    static string Plain(string svg) => System.Text.RegularExpressions.Regex.Replace(svg, "<(polyline|path)[^>]*>|<rect [^>]*height=\"8\"[^>]*>|<text [^>]*font-size=\"11\"[^>]*text-anchor=\"end\">[^<]*</text>", "");
    static string Differ(string a, string b) { var i = 0; while (i < Math.Min(a.Length, b.Length) && a[i] == b[i]) i++; return $"{a[Math.Max(0, i - 80)..Math.Min(a.Length, i + 80)]} <> {b[Math.Max(0, i - 40)..Math.Min(b.Length, i + 80)]}"; }

    static (string? Broke, double Hours, int Trouble, int Air) Chaos(Catalog cat, int seed, int turns, bool numb = false)
    {
        var rnd = new Random(seed); var doc = Diagram.Read(Catalog.Text("leach-tank.json"), cat); var s = new PretendServer(doc, cat, 1, 9 * 3600); RuleHost New() => new(Diagram.Read(Catalog.Text("leach-tank.json"), cat), cat, s, new() { Practice = true, Clock = 9 * 3600, Live = true }); var r = New();
        double airBad = 0, limeBad = 0, limeOn = 0, heldOn = 0, dead = 0, cutFor = 0; double frozen = 0, offFor = 0; var wasOn = false; var trouble = 0; var air = 0; var held = false; var ph = 0.0; const double Most = 25;
        for (var k = 0; k < turns; k++)
        {
            switch (rnd.Next(1500))
            {
                case 0: s.Cut = !s.Cut; s.Late = rnd.Next(2) == 0; trouble++; break; case 1: s.LoseOrders = !s.LoseOrders; trouble++; break; case 2: s.LoseBeats = !s.LoseBeats; trouble++; break; case 3: frozen = rnd.Next(1, 120); trouble++; break; // the server hangs, or is off
                case 4: s.Throws = !s.Throws; trouble++; break; case 5: s.NoSave = !s.NoSave; trouble++; break; case 6: s.Clock = s.Clock.AddHours(rnd.Next(-50, 50)); trouble++; break;
                case 7: if (rnd.Next(2) == 0) r.Stop(); if (rnd.Next(3) == 0 && s.Newest != null && !s.NoSave) s.Newest = s.Newest[..rnd.Next(s.Newest.Length)]; s.Throws = false; r = New(); trouble++; break; // a restart, sometimes in good order, sometimes with a broken file
                case 8: case 9: s.Box.WriteHolding(Registers.Fault, (ushort)rnd.Next(s.Box.Plant.Faults.Count)); trouble++; break; case 10: case 11: case 12: case 13: s.Cut = s.LoseOrders = s.LoseBeats = s.Throws = s.NoSave = false; break;
                case 14: if (!s.NoSave && r.Take(s.Channel("h:cb"), held ? 0 : 1, 11, "admin", k) == null) held = !held; break; case 15: r.Take(s.Channel("o:lime.1"), 0, 11, "admin", k); break;
            }
            if (numb) { s.Box.ReadInput(Registers.Clock + 1, out var c); s.Box.WriteHolding(Registers.Beat, c); } s.Pass(0.5); var alive = frozen <= 0; if (alive) r.Step(0.5); else frozen -= 0.5;
            // What really happens at the plant.
            var truth = s.Box.Plant.Read(101); if (truth is { } p) ph = p; bool on = s.Box.IsOn(202), lime = s.Box.IsOn(201); if (on) air++; airBad = on && truth != null && ph is < 10.3 or > 11.8 && on ? airBad + 0.5 : 0; limeBad = lime && truth != null && ph > 11.8 ? limeBad + 0.5 : 0; limeOn = lime ? limeOn + 0.5 : 0; heldOn = held && on ? heldOn + 0.5 : 0;
            offFor = alive && r.Rules is { } e && e.State("cb").Sent == false ? offFor + 0.5 : 0; if (on && !wasOn && offFor > 6) return ($"an old order started the air after the rules had wanted it off for {offFor} s (seed {seed}, turn {k})", 0, trouble, air); wasOn = on;
            dead = !alive || r.State != RuleState.Running ? dead + 0.5 : 0; cutFor = s.Cut ? cutFor + 0.5 : 0; string At(string what) => $"{what} (seed {seed}, turn {k}, cut {s.Cut}, orders lost {s.LoseOrders}, throws {s.Throws}, frozen {frozen}, {r.State})";
            if (airBad > Most) return (At($"air on for {airBad} s at pH {ph:0.0}"), 0, trouble, air); if (limeBad > Most) return (At($"lime on for {limeBad} s at pH {ph:0.0}"), 0, trouble, air); if (limeOn > 5 + Most) return (At($"lime on for {limeOn} s without a pause"), 0, trouble, air); if (heldOn > Most) return (At("a held machine is on"), 0, trouble, air);
            if (dead > Most && (on || lime || !s.Box.IsOn(203))) return (At("the rules are gone, and a machine isn't on its safe side"), 0, trouble, air); if (alive && cutFor > Most && r.State == RuleState.Running && dead == 0 && !s.Alarm("sys.link") && r.Rules!.Time > 0 && ++quiet > 60) return (At("the line is cut without an alarm"), 0, trouble, air); if (cutFor == 0 || s.Alarm("sys.link")) quiet = 0;
        }
        return (null, turns * 0.5 / 3600, trouble, air);
    }
    [ThreadStatic] static int quiet;
}
