using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Harmonia.Canvas;
using Scada.Data.Const;
using Scada.Data.Models;
using Scada.Lang;
using Scada.Log;
using Scada.Protocol;
using Scada.Storages;

namespace Scada.Server.Modules.ModHarmonia.Logic;

/// <summary>Runs a Harmonia diagram inside Rapid SCADA's server. Readings, results, orders, alarms and history are all channels and events of the server.
/// This class only passes them on. What happens when something fails is decided in RuleHost, which the checks can break without a server.</summary>
public class ModHarmoniaLogic(IServerContext context) : ModuleLogic(context), IHost
{
    static readonly TimeSpan Turn = TimeSpan.FromMilliseconds(500);
    readonly HashSet<TeleCommand> ours = new(ReferenceEqualityComparer.Instance); readonly Stopwatch clock = new(); RuleHost? rules; int user, beat; bool given; string folder = "";

    public override string Code => "ModHarmonia";
    public override string Version => typeof(ModHarmoniaLogic).Assembly.GetName().Version?.ToString() ?? "";

    public override void OnServiceReady()
    {
        try
        {
            folder = Path.Combine(AppDirs.StorageDir, Code); Directory.CreateDirectory(folder);
            var set = XDocument.Parse(Storage.ReadText(DataCategory.Config, Code + ".xml")).Root ?? throw new ScadaException("ModHarmonia.xml is empty."); string Get(string k) => set.Element(k)?.Value.Trim() ?? "";
            double Num(string k, double d) => double.TryParse(Get(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : d;
            user = (int)Num("User", 0); var text = Storage.ReadText(DataCategory.View, Get("Diagram")); var cat = Catalog.Load(); var doc = Diagram.Read(text, cat); var points = doc.Points.Build(doc, cat);
            beat = points.First(p => p.Key == PointMap.Sys.Beat).Channel; var practice = Get("Practice") == "true";
            rules = new RuleHost(doc, cat, this, new() { Speed = practice ? Math.Clamp(Num("Speed", 1), 0.1, 200) : 1, Practice = practice, Live = Get("Live") == "true", Clock = Num("Clock", 0) }, Mismatch(points, text, Get("Hash")));
            clock.Start(); Note($"Rules of \"{doc.Name}\": {doc.Nodes.Count} parts, {points.Count} channels. {(rules.State == RuleState.Running ? rules.Live ? "They may switch machines." : "They only watch until a person says otherwise." : "")}", false);
        }
        catch (Exception e) { rules = null; Log.WriteError(e, "ModHarmonia: the rules can't start. No machine is switched, and the controller goes to its safe state"); }
    }

    // The diagram and the channels are made together. If one was changed without the other, a rule could switch the wrong machine, so then nothing runs.
    string? Mismatch(List<Signal> points, string text, string hash)
    {
        if (!Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Equals(hash, StringComparison.OrdinalIgnoreCase)) return "The diagram was changed after it was put to work. Put it to work again.";
        foreach (var p in points)
        {
            if (ServerContext.ConfigDatabase.CnlTable.GetItem(p.Channel) is not { Active: true } c) return $"Channel {p.Channel} for \"{p.Name}\" is missing.";
            if (c.Code != p.Key) return $"Channel {p.Channel} belongs to \"{c.Name}\", but the diagram uses it for \"{p.Name}\"."; if (p.Orders && !CnlTypeID.IsOutput(c.CnlTypeID)) return $"Channel {p.Channel} for \"{p.Name}\" doesn't take commands.";
        }
        return ServerContext.ConfigDatabase.UserTable.GetItem(user) is { Enabled: true } ? null : "The user that gives the rules' orders is missing.";
    }

    public override void OnIteration() { if (rules == null || clock.Elapsed < Turn) return; var gone = clock.Elapsed.TotalSeconds; clock.Restart(); rules.Step(gone); KeepSeen(); }
    public override void OnServiceStop() { KeepSeen(); rules?.Stop(); rules = null; }
    public override void OnEventAck(EventAck ack) => rules?.Accepted(ack.EventID, NameOf(ack.UserID));

    public override void OnCommand(TeleCommand command, CommandResult result)
    {
        lock (ours) if (ours.Remove(command)) return; // one of our own orders, on its way to the controller
        if (rules == null) { if (command.CnlNum > 0) { result.IsSuccessful = false; result.TransmitToClients = false; result.ErrorMessage = "The rules aren't running, so no machine takes orders."; } return; }
        if (!rules.Owns(command.CnlNum)) return;
        var no = rules.Take(command.CnlNum, command.CmdVal, command.UserID, NameOf(command.UserID), command.CommandID); if (no != null) { result.IsSuccessful = false; result.ErrorMessage = no; }
        result.TransmitToClients = no == null && Key(command.CnlNum) == PointMap.Sys.Fault; // only a practice fault goes on, to the pretend controller
    }
    string? Key(int channel) => ServerContext.ConfigDatabase.CnlTable.GetItem(channel)?.Code;
    string NameOf(int id) => ServerContext.ConfigDatabase.UserTable.GetItem(id)?.Name is { Length: > 0 } n ? n : "User " + id;

    // What RuleHost needs from the server.
    public DateTime UtcNow => DateTime.UtcNow; public DateTime Local => DateTime.Now;
    public double? Read(int channel) => ServerContext.GetCurrentData(channel) is var d && Status.Live(d.Stat) && double.IsFinite(d.Val) ? d.Val : null;
    public string? Order(int channel, double value)
    {
        var command = new TeleCommand(channel, value, user) { ClientName = Code }; lock (ours) { if (ours.Count > 1000) ours.Clear(); ours.Add(command); }
        var result = ServerContext.SendCommand(command, Key(channel) == PointMap.Sys.Order ? WriteCommandFlags.None : WriteCommandFlags.EnableEvents); if (result.IsSuccessful) return null; lock (ours) ours.Remove(command); return result.ErrorMessage;
    }
    public void Publish(IReadOnlyList<(int Channel, double? Value)> values)
    {
        var slice = new Slice(DateTime.UtcNow, values.Count); for (var i = 0; i < values.Count; i++) { slice.CnlNums[i] = values[i].Channel; slice.CnlData[i] = values[i].Value is { } v ? new CnlData(v) : CnlData.Empty; }
        ServerContext.WriteCurrentData(slice, WriteDataFlags.EnableEvents);
    }
    public long Record(HostEvent e)
    {
        var ev = new Event { Timestamp = DateTime.UtcNow, CnlNum = e.Channel, CnlVal = e.Value, CnlStat = CnlStatusID.Defined, Severity = e.Level switch { 1 => Data.Const.Severity.Critical, 2 => Data.Const.Severity.Major, 3 => Data.Const.Severity.Minor, _ => Data.Const.Severity.Info }, AckRequired = e.Alarm, TextFormat = EventTextFormat.CustomText, Text = e.Text, Data = e.CommandId == 0 ? null : [e.Refused ? (byte)1 : (byte)0, .. BitConverter.GetBytes(e.CommandId)] };
        ev.EventID = ScadaUtils.GenerateUniqueID(ev.Timestamp); ServerContext.WriteEvent(ArchiveMask.Default, ev); return ev.EventID;
    }
    // Rapid SCADA writes an event down a moment after it's given, and drops an acceptance without a word when the event isn't written yet.
    // So the acceptance waits here until the event itself says who accepted it.
    readonly List<(long Event, int User, DateTime At)> seen = [];
    public void Seen(long eventId, int userId) { lock (seen) if (!seen.Exists(s => s.Event == eventId)) seen.Add((eventId, userId, DateTime.UtcNow)); }
    void KeepSeen()
    {
        (long Event, int User, DateTime At)[] now; lock (seen) { if (seen.Count == 0) return; now = [.. seen]; }
        foreach (var s in now)
        {
            var written = ServerContext.GetEventByID(ArchiveBit.Event, s.Event); var done = written is { Ack: true }; var late = DateTime.UtcNow - s.At > TimeSpan.FromMinutes(1);
            if (written is { Ack: false }) ServerContext.SendCommand(new TeleCommand { CmdCode = ServerCmdCode.AckEvent, CmdVal = BitConverter.Int64BitsToDouble(s.Event), UserID = s.User, CreationTime = s.At });
            if (!done && late) Note($"{NameOf(s.User)} accepted an alarm, but Rapid SCADA's events couldn't keep that.", true); if (done || late) lock (seen) seen.Remove(s);
        }
    }
    public long? FreeSpace() { try { return new DriveInfo(AppDirs.InstanceDir).AvailableFreeSpace; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; } }
    public DateTime? LastStored() { var now = DateTime.UtcNow; try { return ServerContext.GetTrend(ArchiveBit.Minute, new TimeRange(now.AddMinutes(-10), now, true), beat).Points is { Count: > 0 } p ? p[^1].Timestamp : null; } catch (Exception) { return null; } }

    // Two copies, each written in full and pushed to the disk before it takes its name, so that a power cut can't leave half of one.
    string File(bool older) => Path.Combine(folder, older ? "memory-before.json" : "memory.json");
    public string? Recall(bool older) => System.IO.File.Exists(File(older)) ? System.IO.File.ReadAllText(File(older)) : null;
    public void Keep(string state)
    {
        var fresh = File(false) + ".new"; using (var f = new FileStream(fresh, FileMode.Create, FileAccess.Write)) { f.Write(Encoding.UTF8.GetBytes(state)); f.Flush(true); }
        if (System.IO.File.Exists(File(false)) && given) System.IO.File.Move(File(false), File(true), true); System.IO.File.Move(fresh, File(false), true); given = true;
    }
    public void Note(string text, bool bad) { if (bad) Log.WriteError("ModHarmonia: " + text); else Log.WriteAction("ModHarmonia: " + text); }
}
