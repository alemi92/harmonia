namespace Harmonia.Canvas;

/// <summary>What the rules found, when they run somewhere else, such as in Rapid SCADA's server.</summary>
public interface IMirror : IPlant
{
    /// <summary>The value of a point by its key, such as "o:go.0", or null when nobody knows it now.</summary>
    double? Get(string key);
    /// <summary>How the alarm on this key started, or null when that isn't known.</summary>
    (string Text, double SecondsAgo, long EventId)? AlarmStart(string key);
    /// <summary>What happened lately, newest first, with its age in the plant's own time.</summary>
    IEnumerable<(double SecondsAgo, string Text, bool Bad)> News { get; }
    /// <summary>Why nothing is known now, or null while there is contact.</summary>
    string? NoContact { get; }
}

public partial class Engine
{
    /// <summary>True when this one only shows what other rules work out.</summary>
    public bool Following { get; private set; }
    bool cutOff;
    /// <summary>Shows what the rules in Rapid SCADA found, instead of working it out here. A screen never has an opinion of its own: when something isn't known there, it isn't known here.</summary>
    /// <param name="gone">Real seconds since the last call. Only used to let the clock go on while there is no contact.</param>
    public void Follow(IMirror m, double gone)
    {
        Following = true; var dark = m.NoContact; Time = m.Get(PointMap.Sys.Clock) ?? Time + gone;
        // When the rules have lost the controller, its last values may look good for some seconds more. The screen trusts them no longer than the rules do.
        var cut = dark != null || ((AlarmBits)(int)(m.Get("a:sys.link") ?? 0)).HasFlag(AlarmBits.Active); double? Field(double channel) => cut ? null : m.Read((int)channel);
        // After a break in the contact, the plots are read from history again, so that the break doesn't stay as a hole.
        if (dark == null && cutOff) foreach (var s in state.Values.Concat(watch.Values.Select(w => w.Trend))) { s.History.Clear(); s.Filled = false; s.LastAt = -1e18; } cutOff = dark != null;
        foreach (var n in flat.Order) outs[n.Id] = cat.Kinds[n.Kind].Out.Select((_, k) => dark != null ? null : m.Get($"o:{n.Id}.{k}")).ToArray();
        foreach (var n in flat.Order)
        {
            var from = flat.Feeds[n.Id]; var i = from.Select(e => e is { } f ? Value(f) : null).ToArray(); ins[n.Id] = i; var s = state[n.Id]; var o = outs[n.Id]; double? D(int k) => dark != null ? null : m.Get($"d:{n.Id}.{k}"); var v = i.Length > 0 ? i[0] : null;
            switch (n.Kind)
            {
                case "reading": s.Phase = (int)(D(0) ?? 1); s.Say = s.Phase == 1 ? NoSignal : ReadingSays(n, s.Phase, Field(n.Num("channel")) ?? double.NaN); break;
                case "number" or "toggle": s.Manual = o[0]; break;
                case "entry": s.Tested = o[0]; s.Due = D(0) ?? 0; s.TestedAt = o[0] == null ? null : Time - (n.Num("every") * 3600 - s.Due); break;
                case "switch": s.On = o[0] == 1; break;
                case "hold": s.On = o[0] == 1; s.Left = D(0) ?? 0; break;
                case "start": s.Running = o[0] == 1; break;
                case "dose": s.Fault = o[1] == 1; s.Phase = (int)(D(0) ?? 0); s.Count = (int)(D(1) ?? 0); s.Since = Time - (n.Num("wait") - (D(2) ?? 0)); s.Say = dark != null ? "Not known" : DoseSays(n, v, from[1] == null || i[1] == 1, s, Time); break;
                case "command": s.Sent = D(0) is { } sent ? sent != 0 : null; s.Changes = (int)(D(1) ?? 0); s.Held = dark == null && m.Get("h:" + n.Id) == 1; break;
            }
        }
        Listen(m, dark);
        foreach (var n in flat.Order)
        {
            var s = state[n.Id]; if (n.Kind is "plot" or "screen") Record(s, ins[n.Id], flat.Feeds[n.Id], n.Num("hours"));
            if (n.Kind == "alarm") s.Why = flat.Wired[n.Id].Index().Where(q => q.Item != null && ins[n.Id][q.Index] == 1 && Alarms.Exists(a => a.Active && a.Key == $"{n.Id}.{q.Index}")).Select(q => NameOf(q.Item!.Value)).ToList();
        }
        ShowMade();
        foreach (var it in Doc.View.Items)
        {
            var w = TrendOf(it); w.Asked = it.Command != null && state.TryGetValue(it.Command, out var c) ? c.Sent : null; w.Ran = it.Run is not > 0 ? null : Field(it.Run.Value);
            w.Bad = w.Asked is { } asked && Alarms.Exists(a => a.Active && a.Key == "eq." + it.Id) ? Verb(it, asked) : "";
        }
        Log.Clear(); Log.AddRange(m.News.Take(60).Select(e => new LogLine(Time - e.SecondsAgo, e.Text, e.Bad)));
    }
    // The alarm list, from the alarm channels. Without contact there is one alarm, and it says just that.
    void Listen(IMirror m, string? dark)
    {
        if (dark != null)
        {
            if (Alarms is not [{ Key: "contact" }]) { Alarms.Clear(); Alarms.Add(new AlarmLine { Key = "contact", Text = "No contact with Rapid SCADA, so nothing on this screen is known now. " + dark, Level = 1, From = "system", Time = Time }); } return;
        }
        var now = new List<AlarmLine>();
        foreach (var (key, _) in Doc.Points.Numbers.Where(p => p.Key.StartsWith("a:")))
        {
            if (m.Get(key) is not { } v || ((AlarmBits)(int)v & AlarmBits.Listed) == 0) continue; var bits = (AlarmBits)(int)v; var name = key[2..]; var start = m.AlarmStart(key); var old = Alarms.Find(a => a.Key == name && a.EventId == (start?.EventId ?? 0));
            var line = old ?? new AlarmLine { Key = name, Text = start?.Text ?? TextOf(name), Level = LevelOfKey(name), From = FromOf(name), Time = start is { } at ? Time - at.SecondsAgo : Time, EventId = start?.EventId ?? 0 };
            line.Active = bits.HasFlag(AlarmBits.Active); line.Seen = bits.HasFlag(AlarmBits.Seen); line.AsideUntil = bits.HasFlag(AlarmBits.Aside) ? Math.Max(line.AsideUntil, Time + 1) : 0; now.Add(line);
        }
        Alarms.Clear(); Alarms.AddRange(now.OrderByDescending(a => a.Time).ThenByDescending(a => a.EventId));
    }
    (Node Alarm, End Seen)? Watched(string key) => key.LastIndexOf('.') is > 0 and var i && Find(key[..i]) is { Kind: "alarm" } n && int.TryParse(key[(i + 1)..], out var j) && flat.Wired[n.Id].ElementAtOrDefault(j) is { } e ? (n, e) : null;
    string FromOf(string key) => key.StartsWith("sys.") ? "system" : key.StartsWith("eq.") || key.StartsWith("rd.") ? key[3..] : Watched(key) is { } w ? flat.Real(w.Seen).Node : key;
    int LevelOfKey(string key) => key.StartsWith("eq.") ? 1 : key.StartsWith("rd.") ? 2 : key.StartsWith("sys.") ? PointMap.Sys.Alarms.FirstOrDefault(a => a.Key == key).Level : Watched(key) is { } w ? LevelOf(w.Alarm) : 2;
    string TextOf(string key) => key.StartsWith("eq.") ? Doc.View.Find(key[3..]) is { } it ? it.Label + " " + (it.Command != null && state.TryGetValue(it.Command, out var c) && c.Sent is { } asked ? Verb(it, asked) : "doesn't obey") : key : key.StartsWith("rd.") ? Find(key[3..])?.Title + ": no reading" : key.StartsWith("sys.") ? PointMap.Sys.Alarms.FirstOrDefault(a => a.Key == key).Text ?? key : Watched(key) is { } w ? NameOf(w.Seen) : key;
}
