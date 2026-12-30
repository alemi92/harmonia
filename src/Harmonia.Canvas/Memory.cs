using System.Text.Json.Nodes;

namespace Harmonia.Canvas;

// What the rules must still know after the program or the computer restarts. Everything is kept as an age, so that a clock that was wrong can't make an old test look fresh.
public partial class Engine
{
    public JsonObject Save()
    {
        double? Age(double? at) => at is { } t && double.IsFinite(t) && t > -1e17 ? Math.Round(Time - t, 3) : null; var parts = new JsonObject();
        foreach (var n in flat.Order)
        {
            var s = state[n.Id]; var o = new JsonObject { ["kind"] = n.Kind };
            if (s.Held) o["held"] = true; if (s.Manual is { } m) o["manual"] = m; if (s.On) o["on"] = true; if (s.Fault) o["fault"] = true; if (s.Lost) o["lost"] = true;
            if (s.Count != 0) o["count"] = s.Count; if (n.Kind == "dose" && s.Phase != 0) o["phase"] = s.Phase; if (Age(s.Since) is { } since) o["since"] = since;
            if (s.Tested is { } t) { o["tested"] = t; o["testAge"] = Age(s.TestedAt); } if (s.AlarmUp.Any(u => u)) o["up"] = new JsonArray(s.AlarmUp.Select(u => (JsonNode)JsonValue.Create(u)).ToArray());
            if (o.Count > 1) parts[n.Id] = o;
        }
        return new JsonObject
        {
            ["parts"] = parts, ["bad"] = new JsonObject(watch.Where(w => w.Value.Bad != "").Select(w => KeyValuePair.Create(w.Key, (JsonNode?)JsonValue.Create(w.Value.Bad)))),
            ["alarms"] = new JsonArray(Alarms.Select(a => (JsonNode)new JsonObject { ["key"] = a.Key, ["text"] = a.Text, ["level"] = a.Level, ["from"] = a.From, ["age"] = Age(a.Time), ["active"] = a.Active, ["seen"] = a.Seen, ["aside"] = Math.Max(0, Math.Round(a.AsideUntil - Time, 3)), ["event"] = a.EventId }).ToArray())
        };
    }

    /// <summary>Brings back what was known before a restart. A Start button is never brought back: a person has to press it again. A dose that was under way isn't repeated at once.</summary>
    /// <param name="away">How many seconds passed meanwhile, or null when nobody knows. Then every hand test counts as late.</param>
    public void Restore(JsonObject saved, double? away)
    {
        double? N(JsonNode? j) => j is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null; bool B(JsonNode? j) => j is JsonValue v && v.TryGetValue<bool>(out var b) && b; var gone = away ?? 0;
        foreach (var (id, j) in saved["parts"] as JsonObject ?? [])
        {
            if (Find(id) is not { } n || j is not JsonObject o || Diagram.Str(o["kind"]) != n.Kind) continue; var s = state[id];
            s.Held = B(o["held"]); s.Manual = N(o["manual"]); s.On = B(o["on"]); s.Fault = B(o["fault"]); s.Lost = B(o["lost"]); s.Count = (int)(N(o["count"]) ?? 0);
            if (N(o["since"]) is { } since) s.Since = Time - since - gone; if (n.Kind == "dose" && N(o["phase"]) is > 0) { s.Phase = 2; s.Since = Time; }
            if (N(o["tested"]) is { } t && away != null && N(o["testAge"]) is >= 0 and var age) { s.Tested = t; s.TestedAt = Time - age - gone; }
            if (o["up"] is JsonArray up && up.Count == s.AlarmUp.Length) for (var k = 0; k < up.Count; k++) if (B(up[k]) && flat.Feeds[id][k] != null) { s.AlarmUp[k] = true; s.AlarmSince[k] = -1e17; }
        }
        foreach (var (id, bad) in saved["bad"] as JsonObject ?? []) if (Doc.View.Find(id) != null) watch[id] = new Watch { Bad = Diagram.Str(bad), Since = -1e17 };
        Alarms.Clear();
        foreach (var j in saved["alarms"] as JsonArray ?? [])
        {
            if (j is not JsonObject a) continue; var (key, from) = (Diagram.Str(a["key"]), Diagram.Str(a["from"])); if (key == "" || !(from == "system" || Find(from) != null || Doc.View.Find(from) != null)) continue;
            Alarms.Add(new AlarmLine { Key = key, Text = Diagram.Str(a["text"]), Level = (int)Math.Clamp(N(a["level"]) ?? 2, 1, 3), From = from, Time = Time - (N(a["age"]) ?? 0) - gone, Active = B(a["active"]), Seen = B(a["seen"]), AsideUntil = N(a["aside"]) is > 0 and var left ? Time + Math.Max(0, left - gone) : 0, EventId = (long)(a["event"] is JsonValue e && e.TryGetValue<long>(out var l) ? l : 0) });
        }
    }

    /// <summary>Sets the clock right. Whatever happened stays as long ago as it was.</summary>
    public void Shift(double by)
    {
        Time += by; IEnumerable<PartState> all = state.Values.Concat(watch.Values.Select(w => w.Trend));
        foreach (var s in all)
        {
            s.Since += by; s.LostAt += by; s.MovedAt += by; s.LastAt += by; if (s.TestedAt is { } t) s.TestedAt = t + by; s.Day = null; for (var k = 0; k < s.AlarmSince.Length; k++) s.AlarmSince[k] += by;
            for (var k = 0; k < s.History.Count; k++) s.History[k] = (s.History[k].T + by, s.History[k].V);
        }
        foreach (var w in watch.Values) if (w.Since is { } at) w.Since = at + by; foreach (var a in Alarms) { a.Time += by; if (a.AsideUntil > 0) a.AsideUntil += by; }
    }

    /// <summary>What a part shows about itself, in the order of PointMap.DetailsOf.</summary>
    public double?[] Details(string id)
    {
        var n = flat.All[id]; var s = state[id];
        return n.Kind switch { "reading" => [s.Say == NoSignal ? 1 : s.Phase], "entry" => [s.Due], "dose" => [s.Phase, s.Count, Math.Max(0, n.Num("wait") - (Time - s.Since))], "hold" => [s.Left], "command" => [s.Sent is { } b ? b ? 1 : 0 : null, Math.Max(0, s.Changes)], _ => [] };
    }
    public AlarmBits BitsOf(string key) => Alarms.Find(a => a.Key == key) is not { } a ? AlarmBits.None : AlarmBits.Listed | (a.Active ? AlarmBits.Active : 0) | (a.Seen ? AlarmBits.Seen : 0) | (a.AsideUntil > Time ? AlarmBits.Aside : 0);
}
