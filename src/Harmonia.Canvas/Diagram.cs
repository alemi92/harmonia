using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Harmonia.Canvas;

/// <summary>What a wire carries: a number, on or off, or (for screens) either.</summary>
public enum PortType { Number, OnOff, Any }

public record Port(string Label, PortType Type);
/// <param name="Tag">"in" for the channel of a reading, "out" for the channel of a machine. Those get a number by themselves.</param>
public record SettingInfo(string Key, string Label, string Default, string Tag = "");
public record Kind(string Id, string Group, string Name, string About, double Width, double Height, Port[] In, Port[] Out, SettingInfo[] Settings) 
{
    public OwnKind? Own { get; init; } public MadePart? Part { get; init; }
    /// <summary>How wide the words on one row may be, so that an input and an output share it without running into each other.</summary>
    public (double In, double Out) Room(int row) { double all = Width - 30, a = row < In.Length ? In[row].Label.Length : 0, b = row < Out.Length ? Out[row].Label.Length : 0; return a == 0 || b == 0 ? (all, all) : (all * a / (a + b) - 4, all * b / (a + b) - 4); }
}

public record OwnReading(string Label, PortType Type, string Unit = "", double Digits = 1);
/// <summary>A kind of equipment that a person defined in a diagram: what it measures, and what can be switched on it.</summary>
public record OwnKind(string Id, string Name, string Shape, OwnReading[] Reads, string[] Switches)
{
    public static readonly string[] Shapes = ["pump", "valve", "blower", "vessel", "tank", "meter", "box"];
    /// <summary>The same, as a part for the canvas. Its readings come out, its switches go in.</summary>
    public Kind AsKind() => new(Id, "Equipment", Name, "Your own equipment", 206, Math.Max(84, 26 + 14 + Math.Max(Reads.Length, Switches.Length) * 22 + 6), Switches.Select(s => new Port(s, PortType.OnOff)).ToArray(), Reads.Select(r => new Port(r.Label, r.Type)).ToArray(),
        [.. Reads.SelectMany((r, j) => new SettingInfo[] { new("c" + j, "Channel for " + r.Label, "0", "in"), new("p" + j, "Pretend value for " + r.Label, "0") }), .. Switches.Select((s, j) => new SettingInfo("w" + j, "Command channel for " + s, "0", "out"))]) { Own = this };
}

/// <summary>The parts a diagram can use, read from shared/catalog.json, which the web page uses too.</summary>
public class Catalog
{
    public string[] Groups { get; }
    public IReadOnlyDictionary<string, Kind> Kinds { get; }

    Catalog(string[] groups, Dictionary<string, Kind> kinds) { Groups = groups; Kinds = kinds; }

    public static Catalog Load()
    {
        using var doc = JsonDocument.Parse(Text("catalog.json"));
        var root = doc.RootElement;
        static Port[] Ports(JsonElement e) => e.EnumerateArray().Select(p => new Port(p[0].GetString()!, p[1].GetString() switch { "num" => PortType.Number, "bit" => PortType.OnOff, _ => PortType.Any })).ToArray();
        var kinds = root.GetProperty("kinds").EnumerateObject().ToDictionary(k => k.Name, k => new Kind(k.Name, k.Value.GetProperty("group").GetString()!, k.Value.GetProperty("name").GetString()!,
            k.Value.GetProperty("about").GetString()!, k.Value.GetProperty("w").GetDouble(), k.Value.GetProperty("h").GetDouble(), Ports(k.Value.GetProperty("in")), Ports(k.Value.GetProperty("out")),
            k.Value.GetProperty("set").EnumerateArray().Select(s => new SettingInfo(s[0].GetString()!, s[1].GetString()!, s[2].ToString(), s.GetArrayLength() > 3 ? s[3].GetString()! : "")).ToArray()));
        return new Catalog(root.GetProperty("groups").EnumerateArray().Select(g => g.GetString()!).ToArray(), kinds);
    }

    /// <summary>This catalog plus the equipment and the parts that a diagram defines for itself.</summary>
    public Catalog With(IReadOnlyCollection<OwnKind> own, IReadOnlyCollection<MadePart>? made = null)
    {
        if (own.Count == 0 && made is null or { Count: 0 }) return this;
        var all = new Dictionary<string, Kind>(Kinds); foreach (var o in own) all[o.Id] = o.AsKind(); foreach (var p in made ?? []) all[p.Id] = p.AsKind();
        return new Catalog([.. Groups, "Equipment", "My parts"], all);
    }
    public Catalog With(Diagram d) => With(d.Types, d.Parts);

    /// <summary>The example diagrams built into this library.</summary>
    public static IEnumerable<string> Examples => Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.EndsWith(".json") && n != "catalog.json").Order();

    /// <summary>One of the files built into this library: the catalog or an example.</summary>
    public static string Text(string file)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(file) ?? throw new FileNotFoundException(file);
        using var r = new StreamReader(s); return r.ReadToEnd();
    }
}

/// <summary>One box on the canvas. Settings are kept as text, just as a person typed them.</summary>
public class Node
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public string Title { get; set; } = "";
    public Dictionary<string, string> Set { get; init; } = [];
    public string this[string key] => Set.TryGetValue(key, out var v) ? v : "";
    public double Num(string key) => Diagram.Num(this[key]);
}

public readonly record struct End(string Node, int Port);
public record Wire(End From, End To);

/// <summary>One symbol on the plant view, and the signals it shows. Blank text or null means "not set".</summary>
public class PlantItem
{
    public required string Id { get; init; } public required string Type { get; init; } public double X { get; set; } public double Y { get; set; } public string Label { get; set; } = "";
    /// <summary>The reading it shows, the rule or part it belongs to, the command that switches it, and the rule that gives its normal range.</summary>
    public End? Value { get; set; } public string? Node { get; set; } public string? Command { get; set; } public string? Band { get; set; }
    /// <summary>The Start button it's run from, the item its leader line points at, and the machine that puts air into it.</summary>
    public string? Acts { get; set; } public string? At { get; set; } public string? Bubbles { get; set; }
    /// <summary>The channel on which the machine says that it's running.</summary>
    public double? Run { get; set; } public double? Min { get; set; } public double? Max { get; set; } public double? Low { get; set; } public double? High { get; set; }
    /// <summary>The reading that says how fast it goes, or how much power runs into a battery, and what that reading is at full speed.</summary>
    public End? Rate { get; set; } public double? Full { get; set; }
    public bool Stir { get; set; } public bool Slurry { get; set; } public List<string> Alarms { get; init; } = [];
}
/// <summary>A pipe or cable between two sides of two items, like "pump.r". It shows flow while everything in Flow is on; "!valve" means while the valve is shut.</summary>
public class PlantPipe
{
    public static readonly string[] Kinds = ["water", "power", "air", "lime", "slurry"];
    public required string From { get; init; } public required string To { get; init; } public string Kind { get; set; } = "water"; public List<string> Flow { get; init; } = [];
    /// <summary>The reading that says how much runs through it, below 0 for the other way, and what that reading is at full flow.</summary>
    public End? Rate { get; set; } public double? Full { get; set; }
    public static (string Item, char Side)? Side(string end) => end.Length > 2 && end[^2] == '.' && "lrtb".Contains(end[^1]) ? (end[..^2], end[^1]) : null;
    public bool Touches(string item) => Side(From)?.Item == item || Side(To)?.Item == item;
}
public class PlantScreen
{
    public List<PlantItem> Items { get; } = []; public List<PlantPipe> Pipes { get; } = [];
    /// <summary>How many hours the small trends beside the equipment go back.</summary>
    public double Hours { get; set; } = 24;
    public PlantItem? Find(string? id) => Items.Find(i => i.Id == id);
    public void Remove(Predicate<PlantItem> which)
    {
        foreach (var i in Items.Where(i => which(i)).ToList()) { Items.Remove(i); Pipes.RemoveAll(p => p.Touches(i.Id)); foreach (var p in Pipes) p.Flow.RemoveAll(f => f.TrimStart('!') == i.Id); }
    }
    public PlantItem Add(string type, string label, double x, double y, string? node = null)
    {
        var k = 1; while (Find("e" + k) != null) k++; var i = new PlantItem { Id = "e" + k, Type = type, Label = label, X = x, Y = y, Node = node }; if (type == "gauge") { i.Min = 0; i.Max = 100; } Items.Add(i); return i;
    }
}

public class Diagram
{
    public const string Format = "harmonia-canvas/1";
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Name { get; set; } = "Diagram";
    public string Plant { get; init; } = "water";
    public double Step { get; init; } = 1;
    public double Speed { get; set; } = 1;
    public double Start { get; init; }
    public double Warm { get; init; }
    public List<Node> Nodes { get; } = [];
    public List<Wire> Wires { get; } = [];
    public List<OwnKind> Types { get; } = [];
    /// <summary>Parts that a person made by wiring other parts together.</summary>
    public List<MadePart> Parts { get; } = [];
    /// <summary>The channel number of everything the rules work out. Kept with the diagram, so that a number never changes its meaning.</summary>
    public PointMap Points { get; } = new();
    public PlantScreen View { get; } = new();

    public Node? Find(string? id) => Nodes.Find(n => n.Id == id);
    /// <summary>A plant with nothing in it yet.</summary>
    public static Diagram Fresh() => new() { Name = "New plant", Plant = "", Start = 8 * 3600 };
    /// <summary>Text to number. Blank or odd text counts as 0, as in the web page.</summary>
    public static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : 0;

    /// <summary>Reads a diagram. Unknown parts, repeated ids, wires that don't fit and loops are left out.</summary>
    public static Diagram Read(string json, Catalog cat)
    {
        JsonNode? o; try { o = JsonNode.Parse(json); } catch (JsonException e) { throw new FormatException("That file isn't a complete diagram.", e); }
        if (o is not JsonObject || Str(o["format"]) != Format) throw new FormatException("This isn't a Harmonia diagram.");
        var plant = Cut(Str(o["plant"]), 40);
        double N(string k, double d) => o[k] is { } v ? Num(Str(v)) : d;
        var speed = N("speed", 20);
        var d = new Diagram { Name = o["name"] is { } nm ? Str(nm) : "Diagram", Plant = plant, Step = Math.Clamp(N("step", 1) is var st && st > 0 ? st : 1, 0.1, 60), Speed = speed > 0 ? speed : 20, Start = N("start", 0), Warm = Math.Min(N("warm", 0), 400000) };
        foreach (var t in o["types"] as JsonArray ?? []) if (t is JsonObject && ReadType(t) is { } own && d.Types.Count < 40 && d.Types.All(q => q.Id != own.Id)) d.Types.Add(own);
        foreach (var p in o["parts"] as JsonArray ?? []) if (p is JsonObject && MadePart.Read(p, cat.With(d.Types, d.Parts)) is { } made && d.Parts.Count < 200 && d.Parts.All(q => q.Id != made.Id)) d.Parts.Add(made);
        cat = cat.With(d);
        foreach (var n in o["nodes"] as JsonArray ?? [])
        {
            if (n is null || !cat.Kinds.TryGetValue(Str(n["kind"]), out var kind)) continue;
            if (ReadNode(n, kind) is { } node && d.Find(node.Id) == null) d.Nodes.Add(node);
        }
        foreach (var w in o["wires"] as JsonArray ?? [])
            if (w is JsonArray { Count: 2 } && Parse(Str(w[0])) is { } a && Parse(Str(w[1])) is { } b && d.WhyNot(a, b, cat) == null) d.Join(a, b);
        // A diagram saved before there was a plant view gets the one its plant came with.
        d.ReadView(o["view"] ?? Catalog.Examples.Select(f => JsonNode.Parse(Catalog.Text(f))!).FirstOrDefault(e => Str(e["plant"]) == plant && plant != "")?["view"]);
        d.Points.Read(o["points"]);
        return d;
    }
    internal static Node? ReadNode(JsonNode n, Kind kind)
    {
        var id = Str(n["id"]); if (!Word(id)) return null;
        var node = new Node { Id = id, Kind = kind.Id, X = Num(Str(n["x"])), Y = Num(Str(n["y"])), Title = n["title"] is { } t ? Str(t) : kind.Name };
        foreach (var s in kind.Settings) node.Set[s.Key] = n["set"]?[s.Key] is { } v ? Str(v) : s.Default;
        return node;
    }
    internal static JsonNode WriteNode(Node n) => new JsonObject { ["id"] = n.Id, ["kind"] = n.Kind, ["x"] = n.X, ["y"] = n.Y, ["title"] = n.Title, ["set"] = new JsonObject(n.Set.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)Val(s.Value)))) };
    internal static JsonNode Val(string s) => s != "" && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? JsonValue.Create(v) : JsonValue.Create(s)!;
    internal static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
    internal static bool Word(string s) => s != "" && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    static OwnKind? ReadType(JsonNode t)
    {
        var id = Str(t["id"]); if (!id.StartsWith("own-") || id.Length < 5 || !Word(id)) return null; static string Or(string s, string d) => s == "" ? d : s;
        var reads = (t["reads"] as JsonArray ?? []).OfType<JsonObject>().Take(5).Select(r => new OwnReading(Or(Cut(Str(r["label"]), 30), "reading"), Str(r["type"]) == "bit" ? PortType.OnOff : PortType.Number, Cut(Str(r["unit"]), 12), Math.Clamp(r["digits"] is { } g ? Num(Str(g)) : 1, 0, 4))).ToArray();
        var shape = Str(t["shape"]); return new(id, Or(Cut(Str(t["name"]), 60), "Equipment"), OwnKind.Shapes.Contains(shape) ? shape : "box", reads, (t["cmds"] as JsonArray ?? []).Take(3).Select(c => Cut(Str(c), 30)).ToArray());
    }
    void ReadView(JsonNode? v)
    {
        if (Num(Str((v as JsonObject)?["hours"])) is > 0 and var hours) View.Hours = hours;
        foreach (var i in (v as JsonObject)?["items"] as JsonArray ?? [])
        {
            if (i is not JsonObject) continue; string id = Str(i["id"]), type = Str(i["type"]); string? Ref(string k) => Str(i[k]) is var s && s.Length > 0 && s.All(c => c is '.' or '/' || Word(c.ToString())) ? s : null; double? Opt(string k) => i[k] is { } q && Str(q) != "" ? Num(Str(q)) : null;
            if (!Word(id) || View.Find(id) != null || !(type == "own" ? Find(Ref("node")) != null : PlantView.Sizes.ContainsKey(type))) continue;
            View.Items.Add(new PlantItem { Id = id, Type = type, X = Num(Str(i["x"])), Y = Num(Str(i["y"])), Label = Cut(Str(i["label"]), 60), Value = Ref("value") is { } r ? Parse(r) : null, Node = Ref("node"), Command = Ref("cmd"), Band = Ref("band"), Acts = Ref("acts"), At = Ref("at"), Bubbles = Ref("bubbles"),
                Rate = Ref("rate") is { } q ? Parse(q) : null, Full = Opt("full"), Run = Opt("run"), Min = Opt("min"), Max = Opt("max"), Low = Opt("lo"), High = Opt("hi"), Stir = Opt("stir") is > 0, Slurry = Opt("slurry") is > 0, Alarms = (i["alarms"] as JsonArray ?? []).Select(Str).ToList() });
        }
        // Symbols grew in December 2026. In a diagram from before, each one moves so that its pipes stay straight.
        if (Num(Str((v as JsonObject)?["look"])) < 2) foreach (var i in View.Items) PlantView.Regrow(i, i.Type == "own" ? Types.FirstOrDefault(t => t.Id == Find(i.Node)?.Kind)?.Shape ?? "" : i.Type);
        bool Ok(string end) => PlantPipe.Side(end) is { } s && View.Find(s.Item) != null;
        foreach (var p in (v as JsonObject)?["pipes"] as JsonArray ?? []) if (p is JsonObject && Str(p["a"]) is var a && Str(p["b"]) is var b && Ok(a) && Ok(b)) View.Pipes.Add(new PlantPipe { From = a, To = b, Kind = PlantPipe.Kinds.Contains(Str(p["kind"])) ? Str(p["kind"]) : "water", Flow = (p["flow"] as JsonArray ?? []).Select(Str).ToList(), Rate = Str(p["rate"]) is { Length: > 0 } r ? Parse(r) : null, Full = Num(Str(p["full"])) is > 0 and var full ? full : null });
    }
    internal static string Str(JsonNode? v) => v is JsonValue x ? x.TryGetValue<string>(out var s) ? s : x.ToString() : "";
    internal static End? Parse(string s) { var i = s.LastIndexOf('.'); return i > 0 && int.TryParse(s[(i + 1)..], out var p) ? new End(s[..i], p) : null; }

    public string Write()
    {
        var o = new JsonObject { ["format"] = Format, ["name"] = Name, ["plant"] = Plant, ["step"] = Step, ["speed"] = Speed, ["start"] = Start, ["warm"] = Warm,
            ["nodes"] = new JsonArray(Nodes.Select(WriteNode).ToArray()),
            ["wires"] = new JsonArray(Wires.Select(w => (JsonNode)new JsonArray($"{w.From.Node}.{w.From.Port}", $"{w.To.Node}.{w.To.Port}")).ToArray()),
            ["types"] = new JsonArray(Types.Select(t => (JsonNode)new JsonObject { ["id"] = t.Id, ["name"] = t.Name, ["shape"] = t.Shape, ["reads"] = new JsonArray(t.Reads.Select(r => (JsonNode)new JsonObject { ["label"] = r.Label, ["type"] = r.Type == PortType.OnOff ? "bit" : "num", ["unit"] = r.Unit, ["digits"] = r.Digits }).ToArray()), ["cmds"] = Texts(t.Switches) }).ToArray()),
            ["parts"] = new JsonArray(Parts.Select(p => p.Write()).ToArray()), ["points"] = Points.Write(),
            ["view"] = new JsonObject { ["look"] = 2, ["hours"] = View.Hours, ["items"] = new JsonArray(View.Items.Select(Item).ToArray()), ["pipes"] = new JsonArray(View.Pipes.Select(Pipe).ToArray()) } };
        static JsonNode Pipe(PlantPipe p) { var j = new JsonObject { ["a"] = p.From, ["b"] = p.To, ["kind"] = p.Kind, ["flow"] = Texts(p.Flow) }; if (p.Rate is { } r) j["rate"] = $"{r.Node}.{r.Port}"; if (p.Full is { } f) j["full"] = f; return j; }
        static JsonArray Texts(IEnumerable<string> l) => new(l.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        static JsonNode Item(PlantItem i)
        {
            var j = new JsonObject { ["id"] = i.Id, ["type"] = i.Type, ["x"] = i.X, ["y"] = i.Y, ["label"] = i.Label };
            foreach (var (k, t) in new[] { ("value", i.Value is { } v ? $"{v.Node}.{v.Port}" : null), ("node", i.Node), ("cmd", i.Command), ("band", i.Band), ("acts", i.Acts), ("at", i.At), ("bubbles", i.Bubbles), ("rate", i.Rate is { } r ? $"{r.Node}.{r.Port}" : null) }) if (t != null) j[k] = t;
            foreach (var (k, n) in new[] { ("run", i.Run), ("min", i.Min), ("max", i.Max), ("lo", i.Low), ("hi", i.High), ("full", i.Full), ("stir", i.Stir ? 1 : null), ("slurry", i.Slurry ? 1 : (double?)null) }) if (n != null) j[k] = n;
            if (i.Alarms.Count > 0) j["alarms"] = Texts(i.Alarms); return j;
        }
        return o.ToJsonString(Pretty);
    }

    /// <summary>Why two ends can't be joined, or null when they can.</summary>
    public string? WhyNot(End from, End to, Catalog cat)
    {
        if (Find(from.Node) is not { } m || Find(to.Node) is not { } n) return "Those two don't join.";
        cat = cat.With(this); var outs = cat.Kinds[m.Kind].Out; var ins = cat.Kinds[n.Kind].In;
        if (from.Port < 0 || from.Port >= outs.Length || to.Port < 0 || to.Port >= ins.Length) return "Those two don't join.";
        var (o, i) = (outs[from.Port].Type, ins[to.Port].Type);
        if (i != PortType.Any && i != o) return i == PortType.OnOff ? "That input takes on or off, not a number." : "That input takes a number, not on or off.";
        return Upstream(from.Node, to.Node, []) ? "That would make a loop." : null;
    }
    bool Upstream(string id, string target, HashSet<string> seen) => id == target || seen.Add(id) && Wires.Any(w => w.To.Node == id && Upstream(w.From.Node, target, seen));

    /// <summary>Joins two ends. An input holds one wire, so the old one goes.</summary>
    public void Join(End from, End to) { Wires.RemoveAll(w => w.To == to); Wires.Add(new Wire(from, to)); }

    public Node Add(Kind kind, double x, double y)
    {
        var i = 1; var stem = kind.Part != null ? kind.Id + "-" : kind.Id; while (Find(stem + i) != null) i++;
        var n = new Node { Id = stem + i, Kind = kind.Id, X = x, Y = y, Title = kind.Name };
        foreach (var s in kind.Settings) n.Set[s.Key] = s.Tag != "" ? NewChannel(n).ToString(CultureInfo.InvariantCulture) : s.Default;
        Nodes.Add(n); return n;
    }
    /// <summary>The next free channel for a sensor or a machine. Nobody has to think of one.</summary>
    public int NewChannel(Node? also = null)
    {
        var used = Nodes.Append(also).OfType<Node>().SelectMany(n => n.Set.Where(s => IsChannel(n, s.Key)).Select(s => (int)Num(s.Value))).Concat(View.Items.Select(i => (int)(i.Run ?? 0))).Concat(Points.Numbers.Values).ToHashSet();
        var c = Math.Max(Points.LastField, used.Where(u => u < PointMap.First).DefaultIfEmpty(100).Max()); do c++; while (used.Contains(c) || c == PointMap.First); return Points.LastField = c;
    }
    bool IsChannel(Node n, string key) => key == "channel" || n.Kind.StartsWith("own-") && key[0] is 'c' or 'w' || Parts.Find(p => p.Id == n.Kind)?.Settings.FirstOrDefault(s => s.Key == key) is { Tag: "in" or "out" };
    public void Remove(string id) { Points.Forget(id); Nodes.RemoveAll(n => n.Id == id); Wires.RemoveAll(w => w.From.Node == id || w.To.Node == id); View.Remove(i => i.Type == "own" && i.Node == id); }
    /// <summary>Adds a kind of equipment that this diagram didn't know, and answers it ready to place.</summary>
    public OwnKind Define(string name, string shape, OwnReading[] reads, string[] switches)
    {
        var i = 1; while (Types.Exists(t => t.Id == "own-" + i)) i++; var k = new OwnKind("own-" + i, name, shape, reads, switches); Types.Add(k); return k;
    }
}
