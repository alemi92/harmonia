using Harmonia.Canvas;
using Scada.Data.Entities;
using Scada.Data.Const;
using Scada.Data.Models;

namespace Harmonia.RapidScada;

/// <summary>Shows a diagram the way Rapid SCADA's server runs it: every value, alarm and event is the server's.</summary>
public sealed class ServerMirror : IMirror, IHistorian
{
    readonly Dictionary<string, int> channel; readonly HashSet<int> known; readonly Dictionary<int, Signal> points;
    public ServerLink Link { get; }
    public IReadOnlyList<Signal> Points { get; }
    /// <summary>Told what came of an order: what was asked, and why it wasn't done, or null when it was.</summary>
    public event Action<Act, string?>? Answered;

    public ServerMirror(ServerLink link, Diagram doc, Catalog cat)
    {
        Link = link; Points = doc.Points.Build(doc, cat); channel = Points.ToDictionary(p => p.Key, p => p.Channel); known = [.. Points.Select(p => p.Channel)]; points = Points.DistinctBy(p => p.Channel).ToDictionary(p => p.Channel); link.AlarmChannels = Points.Where(p => p.Use == PointUse.Alarm).Select(p => p.Channel).ToHashSet(); link.Follow(known);
    }
    /// <summary>An engine that shows this diagram. Call Follow on it. What a person does goes to the server, and the answer comes through Answered.</summary>
    public Engine Show(Diagram doc, Catalog cat) => new(doc, cat, this, 0) { SimulateOperator = false, Elsewhere = Send };
    string? Send(Act a)
    {
        if (Link.Who is not { } who) return "Sign in first."; if (!who.MayRun) return who.Name + " may only look."; if (Acts.Encode(a) is not { } order || !channel.TryGetValue(order.Key, out var ch)) return "That can't be ordered.";
        Order(ch, order.Value).ContinueWith(t => Answered?.Invoke(a, t.IsFaulted ? t.Exception!.GetBaseException().Message : t.Result), TaskScheduler.Default); return null;
    }
    Task<string?> Order(int ch, double value) => Link.Send(ch, value);
    /// <summary>Sends an order to one of the system's own points, such as whether the rules may switch machines.</summary>
    public Task<string?> Order(string key, double value) => Link.Send(channel[key], value);

    double Speed => Get(PointMap.Sys.Speed) is > 0 and var s ? s : 1;
    public double? Get(string key) => channel.TryGetValue(key, out var ch) ? Link.Read(ch) : null;
    public double? Read(int ch) => Link.Read(ch);
    public double? HandTest(int ch) => null;
    public void Command(int ch, bool on) { }
    public void Step(double seconds, double time) { }
    public (string Text, double SecondsAgo, long EventId)? AlarmStart(string key) => channel.TryGetValue(key, out var ch) && Link.AlarmEvent(ch) is { } e ? (e.Text ?? "", Age(e.Timestamp), e.EventID) : null;
    double Age(DateTime at) => Math.Max(0, (DateTime.UtcNow - at).TotalSeconds) * Speed;
    public IEnumerable<(double SecondsAgo, string Text, bool Bad)> News => Link.Events.Where(e => !string.IsNullOrEmpty(e.Text) && known.Contains(e.CnlNum)).Select(e => (Age(e.Timestamp), InWords(e), e.AckRequired));
    // Rapid SCADA says only who sent an order. A person needs to know which machine it was, and which way it went.
    string InWords(Event e) => e.TextFormat == EventTextFormat.Command && points.TryGetValue(e.CnlNum, out var p) ? p.Use == PointUse.Machine ? $"{p.Name}: asked to go {(e.CnlVal != 0 ? "on" : "off")}" : $"{p.Name}. {e.Text}" : e.Text;
    public string? NoContact => Link.Lost is { } since ? $"{Link.Problem}. Lost at {since.ToLocalTime():HH:mm:ss}." : null;
    // A practice plant can run faster than real time, and history is kept in real time.
    public IReadOnlyList<PastPoint>? Past(int ch, double hours) { var s = Speed; return Link.Past(ch, Math.Round(hours / s, 6))?.Select(p => new PastPoint(p.SecondsAgo * s, p.Value, p.Lasts * s)).ToList(); }
}
