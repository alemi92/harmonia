namespace Harmonia.Canvas;

/// <param name="Refuse">True when real machines must not be switched like this. False when it can run, but a person should know.</param>
public record Finding(bool Refuse, string Node, string Text);

/// <summary>Looks a diagram over before it runs. Same steps as web/safety.js.</summary>
public static class Safety
{
    static bool Filled(string s) => s.Trim() != "";

    public static List<Finding> Inspect(Diagram doc, Catalog basic)
    {
        var cat = basic.With(doc); var f = new Flat(doc, cat); var found = new List<Finding>(); var items = doc.View.Items;
        void Add(bool refuse, string node, string text) { if (!found.Exists(x => x.Text == text)) found.Add(new(refuse, node, text)); }
        var commands = f.Order.Where(n => n.Kind == "command").ToList();

        // Channels: one rule for each machine, and no machine that reads its own order as proof.
        var reads = new SortedDictionary<int, List<(string Who, string Id)>>(); var writes = new SortedDictionary<int, List<(string Who, string Id)>>();
        void Use(SortedDictionary<int, List<(string, string)>> map, double channel, string who, string id) { var c = (int)channel; if (c <= 0) return; if (!map.TryGetValue(c, out var l)) map[c] = l = []; l.Add((who, id)); }
        foreach (var n in f.Order)
        {
            if (n.Kind == "reading") Use(reads, n.Num("channel"), n.Title, n.Id); if (n.Kind == "command") Use(writes, n.Num("channel"), n.Title, n.Id);
            if (f.KindOf(n).Own is { } own) { for (var j = 0; j < own.Reads.Length; j++) Use(reads, n.Num("c" + j), n.Title, n.Id); for (var j = 0; j < own.Switches.Length; j++) Use(writes, n.Num("w" + j), n.Title + ", " + own.Switches[j], n.Id); }
        }
        foreach (var i in items) if (i.Run is { } run) Use(reads, run, i.Label, i.Id);
        foreach (var (c, w) in writes)
        {
            if (w.Count > 1) Add(true, w[1].Id, $"{w[0].Who} and {w[1].Who} switch the same machine, on channel {c}. Give one of them another channel, or join the two rules into one command.");
            if (reads.TryGetValue(c, out var r)) Add(true, w[0].Id, $"{w[0].Who} switches channel {c}, and {r[0].Who} reads the same one. An order can't prove that a machine obeyed. Use the channel of its own running signal.");
        }

        // Settings that can't work.
        foreach (var n in f.Order)
        {
            void Bad(string t) => Add(true, n.Id, n.Title + ": " + t);
            if (n.Kind == "range" && n.Num("lo") > n.Num("hi")) Bad("the lowest allowed is above the highest, so nothing is ever in range.");
            if (n.Kind == "switch" && n.Num("on") == n.Num("off")) Bad("it turns on and off at the same level, so the machine would keep switching. Leave a gap between the two.");
            if (n.Kind == "dose" && n.Num("below") > n.Num("until")) Bad("it starts dosing above the level where it stops.");
            if (n.Kind == "dose" && n.Num("until") > n.Num("max")) Bad("it aims higher than the level it must never dose above.");
            if (n.Kind == "entry" && n.Num("every") <= 0) Bad("say how many hours may pass between two tests.");
            if (n.Kind == "reading" && Filled(n["least"]) && Filled(n["most"]) && n.Num("least") >= n.Num("most")) Bad("the lowest you'd believe isn't below the highest, so it could never read.");
        }

        // An alarm that rings because of the list that it stands in would never end.
        var lists = f.Order.Where(n => n.Kind == "alarms").ToList();
        foreach (var l in lists) if (f.Below(l.Id) is var fed && f.Order.Find(n => n.Kind == "alarm" && fed.Contains(n.Id) && Engine.LevelOf(n) <= Engine.LevelOf(l)) is { } self) Add(true, self.Id, $"{self.Title} hangs on {l.Title}, and it stands in that list itself, so it would never end. Wire {l.Title} to a beacon or a horn instead.");
        // A dead sensor or a late hand test must never move a machine to its unsafe side. Every such loss is tried against many mixes of everything else.
        var noise = new Noise(5); double Flip() => noise.Next() < 0 ? 1 : 0;
        foreach (var c in f.Order.Where(n => n.Kind is "reading" or "entry" || f.KindOf(n).Own is { Reads.Length: > 0 }))
        {
            var hit = f.Below(c.Id); if (c.Kind != "entry") foreach (var list in lists.Where(l => Engine.LevelOf(l) >= 2)) hit.UnionWith(f.Below(list.Id)); // a dead sensor raises an alarm by itself
            var mine = commands.Where(n => hit.Contains(n.Id)).ToList(); if (mine.Count == 0) continue; var told = new HashSet<string>();
            for (var k = 0; k < 96; k++)
            {
                var pick = new Dictionary<string, double[]>(); foreach (var n in f.Order) pick[n.Id] = [Flip(), Flip()]; var dead = Settle(f, c.Id, pick, null, null);
                for (var a = 0; a < 6; a++)
                {
                    var again = new Dictionary<string, double>(); foreach (var n in f.Order) { var b = Flip(); if (c.Kind != "entry" && hit.Contains(n.Id)) again[n.Id] = b; } var alive = Settle(f, null, pick, again, c.Id);
                    foreach (var n in mine)
                    {
                        var safe = n.Num("doubt") == 1; if (told.Contains(n.Id) || dead[n.Id] != !safe || alive[n.Id] != safe) continue; told.Add(n.Id);
                        Add(true, n.Id, $"{(c.Kind == "entry" ? $"If the test {c.Title} is late" : $"If {c.Title} stops reading")}, {n.Title} could be switched {(safe ? "off" : "on")}, and {(safe ? "on" : "off")} is its safe side. Unknown must never move a machine to its unsafe side.");
                    }
                }
            }
        }

        // Things a person should know.
        foreach (var n in commands)
            if (f.Feeds[n.Id][0] == null) Add(false, n.Id, n.Title + " has nothing wired to it, so nothing switches it.");
            else if (!items.Exists(i => i.Command == n.Id && i.Run is > 0)) Add(false, n.Id, $"Nothing tells us whether {n.Title} really runs. Give it a running signal on the plant screen.");
        // An urgent alarm that only lights up a screen helps nobody who stands at the plant.
        bool Rings(string id) => f.Below(id) is var hit && commands.Exists(c => hit.Contains(c.Id)); var heard = lists.Exists(l => Rings(l.Id));
        var mute = heard ? new List<PlantItem>() : items.Where(i => i.Run is > 0 && i.Command is { } c && commands.Exists(n => n.Id == c)).ToList();
        if (mute.Count > 0) Add(false, mute[0].Command!, $"If {mute[0].Label}{(mute.Count == 1 ? "" : mute.Count == 2 ? " or " + mute[1].Label : $" or one of {mute.Count - 1} other machines")} doesn't obey, only the screens say so. Wire an Alarm list to a beacon or a horn, so that people at the plant know too.");
        foreach (var n in f.Order.Where(n => n.Kind == "alarm" && Engine.LevelOf(n) == 1 && f.Feeds[n.Id].Any(s => s != null)))
            if (!heard && !Rings(n.Id)) Add(false, n.Id, $"{n.Title} is most urgent, and only the screens say so. Wire it to a beacon or a horn, so that people at the plant know too.");
        foreach (var n in f.Order.Where(n => n.Kind == "reading"))
            if (f.Below(n.Id) is var hit && commands.Exists(c => hit.Contains(c.Id)) && !(Filled(n["least"]) && Filled(n["most"]))) Add(false, n.Id, n.Title + " has no lowest and highest that you'd believe, so a broken wire could pass as a reading.");
        foreach (var n in f.Order)
        {
            if (n.Kind == "alarm" && f.Feeds[n.Id].All(s => s == null)) Add(false, n.Id, n.Title + " has nothing wired to it, so it never rings.");
            if (n.Kind is "range" or "switch" or "dose" or "hold" or "not" or "start" && f.Feeds[n.Id][0] == null) Add(false, n.Id, n.Title + " has nothing wired to it.");
            if (n.Kind != "maths" || n["op"] is not ("+" or "-")) continue;
            string Unit(End? e) => e is { } q ? f.UnitOf(q).Unit : ""; var (u, v) = (Unit(f.Feeds[n.Id][0]), Unit(f.Feeds[n.Id][1])); var plus = n["op"] == "+";
            if (u != "" && v != "" && u != v) Add(false, n.Id, $"{n.Title}{(plus ? " adds " : " subtracts ")}{v}{(plus ? " to " : " from ")}{u}, which are different units.");
        }
        return found.OrderBy(x => x.Refuse ? 0 : 1).ToList();
    }

    // Works a diagram out with yes, no and unknown only. Where a level decides, "pick" says which side it's on. 2 stands for any good number.
    static Dictionary<string, bool?> Settle(Flat f, string? lost, Dictionary<string, double[]> pick, Dictionary<string, double>? again, string? cause)
    {
        var o = new Dictionary<string, double?[]>(); var sent = new Dictionary<string, bool?>();
        foreach (var n in f.Order)
        {
            var from = f.Feeds[n.Id]; var i = from.Select(s => s is { } e && o.TryGetValue(e.Node, out var q) && e.Port < q.Length ? q[e.Port] : null).ToArray(); var v = i.Length > 0 ? i[0] : null; var p = pick[n.Id];
            double R() => again != null && again.TryGetValue(n.Id, out var b) ? b : p[0]; double? Bit(bool b) => b ? 1 : 0;
            if (f.KindOf(n).Own is { } own) { o[n.Id] = own.Reads.Select((r, j) => n.Id == lost ? null : r.Type == PortType.OnOff ? p[j % 2] : (double?)2).ToArray(); continue; }
            switch (n.Kind)
            {
                case "reading": o[n.Id] = [n.Id == lost ? null : 2]; break;
                case "number": o[n.Id] = [2]; break;
                case "toggle": o[n.Id] = [p[0]]; break;
                case "entry": { var fresh = n.Id == lost ? 0 : again != null && n.Id == cause ? 1 : p[0]; o[n.Id] = [2, fresh, 1 - fresh]; break; }
                case "alarms": o[n.Id] = lost != null && f.All[lost].Kind != "entry" && Engine.LevelOf(n) >= 2 ? [1, 1] : [p[0], p[1]]; break;
                case "range": if (v == null) o[n.Id] = [null, null]; else { var r = R(); o[n.Id] = [r, 1 - r]; } break;
                case "switch": { var way = n.Num("lost"); o[n.Id] = [v != null ? way == 2 ? p[0] : R() : way == 1 ? 1 : way == 2 ? p[0] : null]; break; }
                case "dose": o[n.Id] = [v != null && (from[1] == null || i[1] == 1) ? R() : 0, p[1]]; break;
                case "hold": o[n.Id] = [Bit(v == 1)]; break;
                case "all": o[n.Id] = [Engine.AllOf(i.Where((_, j) => from[j] != null))]; break;
                case "any": case "alarm": o[n.Id] = [Engine.AnyOf(i.Where((_, j) => from[j] != null))]; break;
                case "not": o[n.Id] = [v == null ? null : 1 - v]; break;
                case "maths": o[n.Id] = [v != null && i[1] != null ? 2 : null]; break;
                case "start": o[n.Id] = [v == 1 ? p[0] : 0]; break;
                case "command": o[n.Id] = []; sent[n.Id] = from[0] == null ? null : v == null ? n.Num("doubt") == 1 : v == 1; break;
                default: o[n.Id] = []; break;
            }
        }
        return sent;
    }

    /// <summary>Why two ends mustn't be joined, or null when they may. It changes nothing.</summary>
    public static string? WhyNotJoin(Diagram doc, Catalog basic, End from, End to)
    {
        if (doc.WhyNot(from, to, basic) is { } no) return no;
        var before = Inspect(doc, basic).Where(x => x.Refuse).Select(x => x.Text).ToHashSet(); var wires = doc.Wires.ToList(); doc.Join(from, to);
        try { return Inspect(doc, basic).Find(x => x.Refuse && !before.Contains(x.Text))?.Text; } finally { doc.Wires.Clear(); doc.Wires.AddRange(wires); }
    }
    /// <summary>Joins two ends if that is safe. Answers why not, or null when they're joined.</summary>
    public static string? TryJoin(Diagram doc, Catalog basic, End from, End to) { if (WhyNotJoin(doc, basic, from, to) is { } no) return no; doc.Join(from, to); return null; }

    /// <summary>Makes one part out of several that are wired together, and puts it in their place. Answers its name in the diagram, or why it can't be done.</summary>
    public static (string? Id, string? Why) MakePart(Diagram doc, Catalog basic, IReadOnlyCollection<string> ids, string name)
    {
        var cat = basic.With(doc); var inside = ids.ToHashSet(); var nodes = doc.Nodes.Where(n => inside.Contains(n.Id)).ToList(); Kind K(string id) => cat.Kinds[doc.Find(id)!.Kind];
        if (nodes.Count < 2) return (null, "Pick two parts or more to make one of them.");
        if (nodes.Find(n => K(n.Id).Group == "Screens") is { } screen) return (null, screen.Title + " is a screen, and screens stay outside. Leave it out and wire it to the new part.");
        // Something outside that sits between two parts inside would leave a loop behind.
        var back = new Dictionary<string, bool>(); IEnumerable<string> Next(string id) => doc.Wires.Where(w => w.From.Node == id).Select(w => w.To.Node);
        bool Reaches(string id) { if (inside.Contains(id)) return true; if (back.TryGetValue(id, out var known)) return known; back[id] = false; return back[id] = Next(id).Any(Reaches); }
        foreach (var n in nodes) foreach (var m in Next(n.Id)) if (!inside.Contains(m) && Reaches(m)) return (null, $"Pick {doc.Find(m)!.Title} as well. It sits between the parts you picked.");
        var k = 1; while (doc.Parts.Exists(q => q.Id == "part-" + k)) k++; double x0 = nodes.Min(n => n.X), y0 = nodes.Min(n => n.Y);
        var p = new MadePart { Id = "part-" + k, Name = name == "" ? "My part" : name, About = $"Made of {nodes.Count} parts" };
        p.Nodes.AddRange(nodes.Select(n => new Node { Id = n.Id, Kind = n.Kind, X = n.X - x0, Y = n.Y - y0, Title = n.Title, Set = new(n.Set) })); p.Wires.AddRange(doc.Wires.Where(w => inside.Contains(w.From.Node) && inside.Contains(w.To.Node)));
        string Label(End e) { var o = K(e.Node).Out; return doc.Find(e.Node)!.Title + (o.Length > 1 ? $" ({o[e.Port].Label})" : ""); }
        var t = 1; while (doc.Find($"{p.Id}-{t}") != null) t++; var id = $"{p.Id}-{t}"; var wires = new List<Wire>(); var ins = new List<(End From, PortType Type, List<End> To)>();
        foreach (var w in doc.Wires)
        {
            var (a, b) = (inside.Contains(w.From.Node), inside.Contains(w.To.Node)); if (a && b) continue;
            if (!a && !b) wires.Add(w);
            else if (b)
            {
                var type = K(w.To.Node).In[w.To.Port].Type; var at = ins.FindIndex(i => i.From == w.From && i.Type == type); if (at < 0) { at = ins.Count; ins.Add((w.From, type, [])); wires.Add(new(w.From, new(id, at))); }
                ins[at].To.Add(w.To);
            }
            else { var at = p.Out.FindIndex(o => o.From == w.From); if (at < 0) { at = p.Out.Count; p.Out.Add(new(Label(w.From), K(w.From.Node).Out[w.From.Port].Type, w.From)); } wires.Add(new(new(id, at), w.To)); }
        }
        p.In.AddRange(ins.Select(i => new MadePort(Label(i.From), i.Type, [.. i.To])));
        // Inputs and outputs that nothing uses yet stay reachable from outside.
        foreach (var n in nodes)
        {
            var kind = K(n.Id);
            for (var q = 0; q < kind.In.Length; q++) if (n.Kind is not ("all" or "any" or "alarm") && !doc.Wires.Exists(w => w.To == new End(n.Id, q))) p.In.Add(new(n.Title + ", " + kind.In[q].Label, kind.In[q].Type, [new(n.Id, q)]));
            for (var q = 0; q < kind.Out.Length; q++) if (new End(n.Id, q) is var e && !doc.Wires.Exists(w => w.From == e) && !p.Out.Exists(o => o.From == e)) p.Out.Add(new(Label(e), kind.Out[q].Type, e));
        }
        foreach (var n in nodes) foreach (var s in K(n.Id).Settings) p.Settings.Add(new("s" + (p.Settings.Count + 1), n.Title + ": " + char.ToLowerInvariant(s.Label[0]) + s.Label[1..], n[s.Key], [(n.Id, s.Key)], s.Tag));
        double Round(double v) => Math.Floor(v / 4 + 0.5) * 4;
        var made = new Node { Id = id, Kind = p.Id, X = Round(nodes.Average(n => n.X)), Y = Round(nodes.Average(n => n.Y)), Title = p.Name, Set = p.Settings.ToDictionary(s => s.Key, s => s.Default) };
        doc.Parts.Add(p); doc.Nodes.RemoveAll(n => inside.Contains(n.Id)); doc.Nodes.Add(made); doc.Wires.Clear(); doc.Wires.AddRange(wires);
        // The plant screen and the history keep following the same things, now inside the new part.
        string? Move(string? r) => r != null && inside.Contains(r.Split('/')[0]) ? id + "/" + r : r;
        foreach (var i in doc.View.Items) { if (i.Value is { } v) i.Value = v with { Node = Move(v.Node)! }; if (i.Rate is { } s) i.Rate = s with { Node = Move(s.Node)! }; i.Node = Move(i.Node); i.Command = Move(i.Command); i.Band = Move(i.Band); i.Acts = Move(i.Acts); for (var q = 0; q < i.Alarms.Count; q++) i.Alarms[q] = Move(i.Alarms[q])!; }
        foreach (var q in doc.View.Pipes) if (q.Rate is { } s) q.Rate = s with { Node = Move(s.Node)! };
        doc.Points.Move(inside, id); return (id, null);
    }
}
