using System.Collections.Concurrent;
using Harmonia.Canvas;
using Scada.Client;
using Scada.Data.Const;
using Scada.Data.Models;
using Scada.Protocol;

namespace Harmonia.RapidScada;

/// <summary>Connects a diagram to a Rapid SCADA server: readings come from its channels, and commands go to its channels.
/// It starts by watching only. Nothing is sent until a person turns commands on.</summary>
/// <remarks>ScadaClient isn't thread-safe, so one background loop does all the talking.</remarks>
public sealed class RapidScadaPlant : IPlant, IHistorian, IDisposable
{
    static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);
    readonly ScadaClient client; readonly ConcurrentDictionary<int, bool> asked = new(); readonly CancellationTokenSource stop = new(); readonly Task loop;
    readonly ConcurrentDictionary<int, bool> wanted = new(); readonly Dictionary<int, bool> sent = []; readonly Dictionary<int, (bool On, DateTime At, string Why)> tried = [];
    readonly ConcurrentDictionary<(int Channel, double Hours), (DateTime At, List<(DateTime Utc, double? Value)> Points, double Lasts)?> past = new(); // null while it's still on its way
    volatile Snapshot? latest; volatile string status = "Connecting"; volatile bool commandsOn;
    sealed record Snapshot(DateTime At, Dictionary<int, double?> Values);

    public RapidScadaPlant(ConnectionOptions options) { client = new ScadaClient(options); loop = Task.Run(Loop); }

    public string Status => status;
    /// <summary>Off at first. Turning it on sends what the diagram asks for now, and every change after that.</summary>
    public bool CommandsOn { get => commandsOn; set => commandsOn = value; }

    /// <summary>The last value, or null when Rapid SCADA marks it undefined or it is more than ten seconds old.</summary>
    public double? Read(int channel) { if (channel > 0) asked.TryAdd(channel, true); return latest is { } s && DateTime.UtcNow - s.At < Stale ? s.Values.GetValueOrDefault(channel) : null; }
    public double? HandTest(int channel) => null;
    public void Command(int channel, bool on) { if (channel > 0) wanted[channel] = on; }
    public void Step(double seconds, double time) { }

    /// <summary>What Rapid SCADA stored for one channel. The first ask starts the reading, and later asks get the answer.</summary>
    public IReadOnlyList<PastPoint>? Past(int channel, double hours)
    {
        var key = (channel, hours); if (!past.TryAdd(key, null) && past[key] is { } got)
        {
            if (DateTime.UtcNow - got.At > TimeSpan.FromMinutes(1)) { past[key] = null; return null; } // too old to join on to live readings, so it's read again
            var now = DateTime.UtcNow; return got.Points.Select(p => new PastPoint((now - p.Utc).TotalSeconds, p.Value, got.Lasts)).ToList();
        }
        return null;
    }
    // Tries the minute archive for up to three days, then the hourly one. Two missed points in a row show as a hole.
    void ReadPast()
    {
        foreach (var (key, had) in past)
        {
            if (had != null) continue; var to = DateTime.UtcNow; var span = new TimeRange(to.AddHours(-key.Hours), to, true); var points = new List<(DateTime, double?)>(); double lasts = 0;
            foreach (var (archive, seconds) in key.Hours > 72 ? new[] { (ArchiveBit.Hourly, 3600.0) } : new[] { (ArchiveBit.Minute, 60.0), (ArchiveBit.Hourly, 3600.0) })
            {
                try { points = client.GetTrend(archive, span, key.Channel).Points.Select(p => (p.Timestamp, p.Stat > 0 ? p.Val : (double?)null)).ToList(); } catch (ProtocolException) { continue; } // the server is there, but refuses this archive
                lasts = seconds * 2; if (points.Count > 0) break;
            }
            past[key] = (DateTime.UtcNow, points, lasts);
        }
    }

    async Task Loop()
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var channels = asked.Keys.Order().ToArray(); // whatever the diagram has read so far
                var data = client.GetCurrentData(channels, false, out _); var values = new Dictionary<int, double?>();
                for (var i = 0; i < channels.Length; i++) values[channels[i]] = data[i].IsDefined ? data[i].Val : null;
                latest = new Snapshot(DateTime.UtcNow, values);
                ReadPast();
                if (!commandsOn) { sent.Clear(); status = "Connected, watching only"; }
                else { var refused = SendChanges(); status = refused ?? "Connected, commands on"; }
            }
            catch (Exception e) { status = "Not connected: " + e.Message; }
            try { await Task.Delay(1000, stop.Token); } catch (OperationCanceledException) { }
        }
    }
    /// <summary>Sends what has changed. A refused command is tried again after half a minute, not every second.</summary>
    string? SendChanges()
    {
        string? refused = null;
        foreach (var (channel, on) in wanted)
        {
            if (sent.TryGetValue(channel, out var was) && was == on) continue;
            if (tried.TryGetValue(channel, out var last) && last.On == on && DateTime.UtcNow - last.At < TimeSpan.FromSeconds(30)) { refused ??= last.Why; continue; }
            var result = client.SendCommand(new TeleCommand(channel, on ? 1 : 0, 0), WriteCommandFlags.ApplyFormulas | WriteCommandFlags.EnableEvents);
            if (result.IsSuccessful) { sent[channel] = on; tried.Remove(channel); } else { var why = $"Channel {channel} refused the command: {result.ErrorMessage}"; tried[channel] = (on, DateTime.UtcNow, why); refused ??= why; }
        }
        return refused;
    }

    public void Dispose() { stop.Cancel(); try { loop.Wait(3000); } catch (AggregateException) { } client.Close(); stop.Dispose(); }
}
