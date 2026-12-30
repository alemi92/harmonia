using System.Text.Json.Nodes;

namespace Harmonia.Canvas;

public record MadePort(string Label, PortType Type, End[] To);
public record MadeOutput(string Label, PortType Type, End From);
public record MadeSetting(string Key, string Label, string Default, (string Node, string Key)[] To, string Tag = "");

/// <summary>A part that a person made by wiring other parts together. From outside it looks like any other part.</summary>
public class MadePart
{
    public required string Id { get; init; }
    public string Name { get; set; } = "My part";
    public string About { get; set; } = "";
    public List<MadePort> In { get; } = [];
    public List<MadeOutput> Out { get; } = [];
    public List<MadeSetting> Settings { get; } = [];
    public List<Node> Nodes { get; } = [];
    public List<Wire> Wires { get; } = [];

    public Kind AsKind() => new(Id, "My parts", Name, About == "" ? "Made of other parts" : About, Wide(), Math.Max(84, 26 + 14 + Math.Max(In.Count, Out.Count) * 22 + 6),
        In.Select(i => new Port(i.Label, i.Type)).ToArray(), Out.Select(o => new Port(o.Label, o.Type)).ToArray(), Settings.Select(s => new SettingInfo(s.Key, s.Label, s.Default, s.Tag)).ToArray()) { Part = this };

    // Wide enough for the longest row, within reason. The rest is cut short.
    double Wide() { var row = 0; for (var k = 0; k < Math.Max(In.Count, Out.Count); k++) row = Math.Max(row, (k < In.Count ? In[k].Label.Length : 0) + (k < Out.Count ? Out[k].Label.Length : 0)); return Math.Clamp(Math.Ceiling(row * 6.5) + 46, 216, 400); }

    static string Dot(End e) => $"{e.Node}.{e.Port}";
    static string TypeName(PortType t) => t switch { PortType.Number => "num", PortType.OnOff => "bit", _ => "any" };
    static PortType TypeOf(string s) => s switch { "num" => PortType.Number, "bit" => PortType.OnOff, _ => PortType.Any };

    /// <summary>Reads one made part. It may hold parts made earlier, never itself, and nothing that this version doesn't know.</summary>
    internal static MadePart? Read(JsonNode j, Catalog cat)
    {
        var id = Diagram.Str(j["id"]); if (!id.StartsWith("part-") || id.Length < 6 || !Diagram.Word(id)) return null;
        var p = new MadePart { Id = id, Name = Diagram.Cut(Diagram.Str(j["name"]), 60) is var n && n != "" ? n : "My part", About = Diagram.Cut(Diagram.Str(j["about"]), 200) };
        foreach (var q in j["nodes"] as JsonArray ?? [])
            if (q != null && cat.Kinds.TryGetValue(Diagram.Str(q["kind"]), out var kind) && kind.Group != "Screens" && Diagram.ReadNode(q, kind) is { } node && p.Nodes.All(m => m.Id != node.Id)) p.Nodes.Add(node);
        PortType? OutType(End e) => p.Nodes.Find(m => m.Id == e.Node) is { } m && e.Port >= 0 && e.Port < cat.Kinds[m.Kind].Out.Length ? cat.Kinds[m.Kind].Out[e.Port].Type : null;
        PortType? InType(End e) => p.Nodes.Find(m => m.Id == e.Node) is { } m && e.Port >= 0 && e.Port < cat.Kinds[m.Kind].In.Length ? cat.Kinds[m.Kind].In[e.Port].Type : null;
        bool Up(string from, string target) => from == target || p.Wires.Any(w => w.To.Node == from && Up(w.From.Node, target));
        foreach (var w in j["wires"] as JsonArray ?? [])
            if (w is JsonArray { Count: 2 } && Diagram.Parse(Diagram.Str(w[0])) is { } a && Diagram.Parse(Diagram.Str(w[1])) is { } b && OutType(a) is { } o && InType(b) is { } i && (i == PortType.Any || i == o) && !Up(a.Node, b.Node) && p.Wires.All(x => x.To != b)) p.Wires.Add(new(a, b));
        foreach (var i in j["in"] as JsonArray ?? [])
            if (i is JsonArray { Count: >= 3 }) p.In.Add(new(Diagram.Cut(Diagram.Str(i[0]), 60), TypeOf(Diagram.Str(i[1])), (i[2] as JsonArray ?? []).Select(t => Diagram.Parse(Diagram.Str(t))).OfType<End>().Where(t => InType(t) != null).ToArray()));
        foreach (var o in j["out"] as JsonArray ?? [])
            if (o is JsonArray { Count: >= 3 } && Diagram.Parse(Diagram.Str(o[2])) is { } from && OutType(from) is { } type) p.Out.Add(new(Diagram.Cut(Diagram.Str(o[0]), 60), type, from));
        foreach (var s in j["set"] as JsonArray ?? [])
        {
            if (s is not JsonArray { Count: >= 4 } || Diagram.Str(s[0]) is var key && p.Settings.Exists(q => q.Key == key)) continue;
            var to = (s[3] as JsonArray ?? []).Select(t => Diagram.Str(t)).Select(t => (At: t.LastIndexOf('.'), Text: t)).Where(t => t.At > 0).Select(t => (t.Text[..t.At], t.Text[(t.At + 1)..])).ToArray();
            p.Settings.Add(new(key, Diagram.Cut(Diagram.Str(s[1]), 160), Diagram.Str(s[2]), to, s.AsArray().Count > 4 ? Diagram.Str(s[4]) : ""));
        }
        return p;
    }

    internal JsonNode Write() => new JsonObject
    {
        ["id"] = Id, ["name"] = Name, ["about"] = About,
        ["in"] = new JsonArray(In.Select(i => (JsonNode)new JsonArray(i.Label, TypeName(i.Type), new JsonArray(i.To.Select(t => (JsonNode?)JsonValue.Create(Dot(t))).ToArray()))).ToArray()),
        ["out"] = new JsonArray(Out.Select(o => (JsonNode)new JsonArray(o.Label, TypeName(o.Type), Dot(o.From))).ToArray()),
        ["set"] = new JsonArray(Settings.Select(s => { var a = new JsonArray(s.Key, s.Label, Diagram.Val(s.Default), new JsonArray(s.To.Select(t => (JsonNode?)JsonValue.Create(t.Node + "." + t.Key)).ToArray())); if (s.Tag != "") a.Add(s.Tag); return (JsonNode)a; }).ToArray()),
        ["nodes"] = new JsonArray(Nodes.Select(Diagram.WriteNode).ToArray()),
        ["wires"] = new JsonArray(Wires.Select(w => (JsonNode)new JsonArray(Dot(w.From), Dot(w.To))).ToArray())
    };
}

/// <summary>A diagram with every made part opened up, so that only basic parts are left. What was inside "pump1" is called "pump1/name".</summary>
public class Flat
{
    /// <summary>Every part by name, the made ones and what's inside them included.</summary>
    public Dictionary<string, Node> All { get; } = [];
    /// <summary>The basic parts, each one after the parts that feed it.</summary>
    public List<Node> Order { get; } = [];
    /// <summary>What a person sees at each input.</summary>
    public Dictionary<string, End?[]> Wired { get; } = [];
    /// <summary>The basic output that really drives each input.</summary>
    public Dictionary<string, End?[]> Feeds { get; } = [];
    readonly Catalog cat;

    public Flat(Diagram doc, Catalog catalog)
    {
        cat = catalog; var basic = new List<string>(); var wires = new List<Wire>();
        void Open(IEnumerable<Node> nodes, IEnumerable<Wire> links, string at)
        {
            foreach (var n in nodes)
            {
                if (All.Count > 20000) throw new FormatException("This diagram is too large to open.");
                var id = at + n.Id; var m = at == "" ? n : new Node { Id = id, Kind = n.Kind, X = n.X, Y = n.Y, Title = n.Title, Set = new(n.Set) }; All[id] = m;
                if (cat.Kinds[n.Kind].Part is not { } part) { basic.Add(id); continue; }
                var inner = part.Nodes.Select(q => new Node { Id = q.Id, Kind = q.Kind, X = q.X, Y = q.Y, Title = q.Title, Set = new(q.Set) }).ToList();
                foreach (var s in part.Settings) foreach (var (node, key) in s.To) if (inner.Find(q => q.Id == node) is { } q) q.Set[key] = m[s.Key];
                Open(inner, part.Wires, id + "/");
            }
            foreach (var w in links) wires.Add(new(w.From with { Node = at + w.From.Node }, w.To with { Node = at + w.To.Node }));
        }
        Open(doc.Nodes, doc.Wires, "");
        foreach (var (id, n) in All) { Wired[id] = new End?[cat.Kinds[n.Kind].In.Length]; Feeds[id] = new End?[cat.Kinds[n.Kind].In.Length]; }
        void Reach(End to, End from)
        {
            if (!Wired.TryGetValue(to.Node, out var w) || to.Port < 0 || to.Port >= w.Length) return;
            w[to.Port] = from; Feeds[to.Node][to.Port] = Real(from);
            foreach (var t in cat.Kinds[All[to.Node].Kind].Part?.In[to.Port].To ?? []) Reach(new(to.Node + "/" + t.Node, t.Port), from);
        }
        foreach (var w in wires) if (All.ContainsKey(w.From.Node)) Reach(w.To, w.From);
        var seen = new HashSet<string>();
        void Visit(string id) { if (!seen.Add(id)) return; foreach (var s in Feeds[id]) if (s is { } e && All.ContainsKey(e.Node)) Visit(e.Node); Order.Add(All[id]); }
        foreach (var id in basic) Visit(id);
    }

    /// <summary>The basic output behind an output of a made part.</summary>
    public End Real(End e)
    {
        while (All.TryGetValue(e.Node, out var n) && cat.Kinds[n.Kind].Part is { } p && e.Port >= 0 && e.Port < p.Out.Count) e = new(e.Node + "/" + p.Out[e.Port].From.Node, p.Out[e.Port].From.Port);
        return e;
    }
    public Kind KindOf(Node n) => cat.Kinds[n.Kind];
    /// <summary>Everything that this part has a say in, itself included.</summary>
    public HashSet<string> Below(string id) { var hit = new HashSet<string> { id }; foreach (var n in Order) if (Feeds[n.Id].Any(s => s is { } e && hit.Contains(e.Node))) hit.Add(n.Id); return hit; }
    public (string Unit, double Digits) UnitOf(End e)
    {
        e = Real(e); if (!All.TryGetValue(e.Node, out var m)) return ("", 1);
        if (KindOf(m).Own is { } own) return e.Port < own.Reads.Length ? (own.Reads[e.Port].Unit, own.Reads[e.Port].Digits) : ("", 1);
        return (m["unit"], m.Set.ContainsKey("digits") ? m.Num("digits") : 1);
    }
    /// <summary>An output as a person would call it.</summary>
    public string NameOf(End e) { var m = All[e.Node]; var o = KindOf(m).Out; return m.Title + (o.Length > 1 ? $" ({o[e.Port].Label})" : ""); }
}
