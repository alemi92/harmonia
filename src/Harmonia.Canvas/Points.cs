using System.Text.Json.Nodes;

namespace Harmonia.Canvas;

/// <summary>What a channel in Rapid SCADA stands for.</summary>
public enum PointUse
{
    /// <summary>A sensor or a running signal, read from the site's controller.</summary>
    Sensor,
    /// <summary>A machine that the controller switches. Its value is the order that the controller has taken.</summary>
    Machine,
    /// <summary>What a part of the diagram works out.</summary>
    Output,
    /// <summary>What a part shows about itself, such as the time left.</summary>
    Detail,
    /// <summary>Whether a person holds a machine off.</summary>
    Held,
    /// <summary>One line of the alarm list. See AlarmBits.</summary>
    Alarm,
    /// <summary>The health of the system itself.</summary>
    System
}

/// <param name="Key">Its name inside the diagram, such as "o:go.0".</param>
/// <param name="Slot">Its place in the controller's registers, or -1 when it isn't in the controller.</param>
/// <param name="Orders">Whether a person or the rules may send a command to it.</param>
/// <param name="SafeOn">For a machine: whether "on" is its safe side.</param>
public record Signal(string Key, int Channel, PointUse Use, string Name, bool OnOff, string Unit = "", double Digits = 1, bool Orders = false, int Slot = -1, bool SafeOn = false, int Level = 0);

/// <summary>The value of an alarm channel, as bits added together. 0 means that the alarm isn't in the list.</summary>
[Flags] public enum AlarmBits { None = 0, Active = 1, Seen = 2, Aside = 4, Listed = 8 }

/// <summary>Gives everything in a diagram its channel in Rapid SCADA and its register in the controller, so that nobody types one.
/// A number is given once. It stays with its part for good, and it isn't used again after the part is gone, so history never mixes two things.</summary>
public class PointMap
{
    /// <summary>Sensors and machines have channels below this one. Everything that the rules work out starts here.</summary>
    public const int First = 1000;
    public Dictionary<string, int> Numbers { get; } = [];
    /// <summary>The place of each channel in the controller's registers: "r111" for a reading, "m303" for a machine. The two are counted apart.</summary>
    public Dictionary<string, int> Slots { get; } = [];
    public int Last { get; private set; } = First;
    public int LastField { get; set; }

    public static class Sys
    {
        public const string Beat = "s:beat", State = "s:state", Clock = "s:clock", Live = "s:live", Order = "s:order", Speed = "s:speed", Safe = "s:safe", ControllerClock = "s:ctlclock", Fault = "s:fault";
        /// <summary>The alarms about the system itself, with the text that a person reads.</summary>
        public static readonly (string Key, string Text, int Level)[] Alarms =
        [
            ("sys.link", "No contact with the site's controller", 1), ("sys.safe", "The controller has gone to its safe state", 1), ("sys.watch", "Watching only: no machine is being switched", 2),
            ("sys.obey", "The controller isn't taking orders", 1), ("sys.store", "History isn't being saved", 2), ("sys.disk", "The disk is almost full", 2),
            ("sys.clock", "The computer's clock jumped", 2), ("sys.memory", "What was known before the restart couldn't be read", 2), ("sys.rules", "The rules stopped because of a fault in the program", 1), ("sys.diagram", "The diagram doesn't match its channels, so the rules aren't running", 1)
        ];
    }

    internal void Read(JsonNode? j)
    {
        if (j is not JsonObject o) return; int I(JsonNode? v) => (int)Diagram.Num(Diagram.Str(v));
        foreach (var (k, v) in o["map"] as JsonObject ?? []) if (I(v) is > First and < 60000 and var n && !Numbers.ContainsValue(n)) Numbers[k] = n;
        foreach (var (k, v) in o["slots"] as JsonObject ?? []) if (k.Length > 1 && k[0] is 'r' or 'm' && int.TryParse(k[1..], out _) && I(v) is >= 0 and < 2000 and var n && !Slots.Any(q => q.Key[0] == k[0] && q.Value == n)) Slots[k] = n;
        Last = Math.Max(Math.Max(First, I(o["last"])), Numbers.Values.DefaultIfEmpty(0).Max()); LastField = I(o["lastField"]);
    }
    internal JsonNode Write() => new JsonObject
    {
        ["last"] = Last, ["lastField"] = LastField,
        ["map"] = new JsonObject(Numbers.OrderBy(n => n.Value).Select(n => KeyValuePair.Create(n.Key, (JsonNode?)JsonValue.Create(n.Value)))),
        ["slots"] = new JsonObject(Slots.OrderBy(n => n.Value).Select(n => KeyValuePair.Create(n.Key, (JsonNode?)JsonValue.Create(n.Value))))
    };
    /// <summary>Lets go of the numbers of a part that was removed. They aren't given to anything else.</summary>
    public void Forget(string id)
    {
        foreach (var k in Numbers.Keys.Where(k => !k.StartsWith("s:")).Where(k => { var body = k[2..]; return body == id || body.StartsWith(id + ".") || body.StartsWith(id + "/") || body == "rd." + id || body.StartsWith("rd." + id + "/"); }).ToList()) Numbers.Remove(k);
    }
    /// <summary>Lets parts keep their numbers, and so their history, when they move inside a made part.</summary>
    internal void Move(IReadOnlySet<string> inside, string into)
    {
        foreach (var k in Numbers.Keys.Where(k => !k.StartsWith("s:")).ToList())
        {
            var (use, body) = (k[..2], k[2..]); var pre = body.StartsWith("rd.") ? "rd." : ""; body = body[pre.Length..]; if (!inside.Contains(body.Split('.', '/')[0])) continue;
            var number = Numbers[k]; Numbers.Remove(k); Numbers[use + pre + into + "/" + body] = number;
        }
    }
    int Give(string key) => Numbers.TryGetValue(key, out var n) ? n : Numbers[key] = ++Last;
    // A place is never given to another channel either, because the controller's program goes by it.
    int Slot(int channel, bool machine) { var key = (machine ? "m" : "r") + channel; return Slots.TryGetValue(key, out var s) ? s : Slots[key] = Slots.Where(q => q.Key[0] == key[0]).Select(q => q.Value).DefaultIfEmpty(-1).Max() + 1; }

    /// <summary>What each kind of part shows about itself, in the order that Engine.Details gives it.</summary>
    public static string[] DetailsOf(string kind) => kind switch { "reading" => ["state"], "entry" => ["time left"], "dose" => ["step", "doses given", "time left"], "hold" => ["time left"], "command" => ["asked", "changes"], _ => [] };

    /// <summary>Every point of a diagram. Points that have no number yet get one, which is kept in the diagram: save it after this.</summary>
    public List<Signal> Build(Diagram doc, Catalog basic)
    {
        var cat = basic.With(doc); var flat = new Flat(doc, cat); var all = new List<Signal>(); var field = new Dictionary<int, Signal>();
        string Full(Node n) => n.Id.LastIndexOf('/') is > 0 and var i ? flat.All[n.Id[..i]].Title + ", " + n.Title : n.Title;
        void Field(int channel, PointUse use, string name, bool bit, string unit = "", double digits = 1, bool safeOn = false)
        {
            if (channel is <= 0 or >= First || field.ContainsKey(channel)) return;
            field[channel] = new("f:" + channel, channel, use, name, bit, unit, digits, use == PointUse.Machine, Slot(channel, use == PointUse.Machine), safeOn);
        }
        void Own(string key, PointUse use, string name, bool bit, string unit = "", double digits = 1, bool orders = false, int level = 0) => all.Add(new(key, Give(key), use, name, bit, unit, digits, orders, -1, false, level));

        foreach (var n in flat.Order)
        {
            var name = Full(n); var kind = flat.KindOf(n); var (unit, digits) = (n["unit"], n.Set.ContainsKey("digits") ? n.Num("digits") : 1);
            if (n.Kind == "reading") Field((int)n.Num("channel"), PointUse.Sensor, name, false, unit, digits);
            if (n.Kind == "command") { Field((int)n.Num("channel"), PointUse.Machine, name, true, safeOn: n.Num("doubt") == 1); Own("h:" + n.Id, PointUse.Held, name + ": held off by hand", true, orders: true); }
            if (kind.Own is { } own)
            {
                for (var j = 0; j < own.Reads.Length; j++) Field((int)n.Num("c" + j), PointUse.Sensor, name + ", " + own.Reads[j].Label, own.Reads[j].Type == PortType.OnOff, own.Reads[j].Unit, own.Reads[j].Digits);
                for (var j = 0; j < own.Switches.Length; j++) Field((int)n.Num("w" + j), PointUse.Machine, name + ", " + own.Switches[j], true);
            }
            for (var p = 0; p < kind.Out.Length; p++)
            {
                var (u, d) = flat.UnitOf(new(n.Id, p)); var bit = kind.Out[p].Type == PortType.OnOff;
                Own($"o:{n.Id}.{p}", PointUse.Output, name + (kind.Out.Length > 1 ? ": " + kind.Out[p].Label : ""), bit, bit ? "" : u, d, n.Kind is "number" or "toggle" || n.Kind is "entry" or "start" && p == 0 || n.Kind == "dose" && p == 1);
            }
            var about = DetailsOf(n.Kind); for (var k = 0; k < about.Length; k++) Own($"d:{n.Id}.{k}", PointUse.Detail, name + ", " + about[k], false, about[k] == "time left" ? "s" : "", 0);
            if (n.Kind == "reading" || kind.Own is { Reads.Length: > 0 }) Own("a:rd." + n.Id, PointUse.Alarm, name + ": no reading", false, orders: true, level: 2);
            if (n.Kind == "alarm") for (var j = 0; j < flat.Wired[n.Id].Length; j++) if (flat.Wired[n.Id][j] is { } from) Own($"a:{n.Id}.{j}", PointUse.Alarm, name + ": " + flat.NameOf(from), false, orders: true, level: Engine.LevelOf(n));
        }
        foreach (var i in doc.View.Items) if (i.Run is > 0) { Field((int)i.Run.Value, PointUse.Sensor, i.Label + ": running", true); if (i.Command != null) Own("a:eq." + i.Id, PointUse.Alarm, i.Label + ": doesn't obey", false, orders: true, level: 1); }
        foreach (var (key, text, level) in Sys.Alarms) Own("a:" + key, PointUse.Alarm, text, false, orders: true, level: level);
        Own(Sys.Beat, PointUse.System, "Heartbeat of the rules", false, "", 0); Own(Sys.State, PointUse.System, "State of the rules", false, "", 0); Own(Sys.Clock, PointUse.System, "Clock of the rules", false, "s", 0);
        Own(Sys.Live, PointUse.System, "Rules may switch the machines", true, orders: true); Own(Sys.Order, PointUse.System, "Heartbeat to the controller", false, "", 0, true);
        Own(Sys.Safe, PointUse.System, "Controller is in its safe state", true); Own(Sys.ControllerClock, PointUse.System, "Clock of the controller", false, "s", 0); Own(Sys.Fault, PointUse.System, "Fault to practise on", false, "", 0, true);
        Own(Sys.Speed, PointUse.System, "Speed of the plant's clock", false, "", 0);
        return [.. field.Values.OrderBy(f => f.Channel), .. all];
    }
}
