using Harmonia.Canvas;

namespace Harmonia.Controller;

/// <summary>Stands in for the box at the site. Behind its registers runs a simulated plant. It does what every real controller must do:
/// it starts with each machine on its safe side, and goes back there by itself when the heartbeat from Rapid SCADA stops.</summary>
public sealed class PretendController : IRegisters
{
    readonly Diagram doc; readonly ISimulated plant; readonly double speed; readonly Dictionary<int, Signal> readings, machines; readonly Dictionary<int, int> runs = []; readonly Dictionary<int, double> pretend = [];
    readonly Dictionary<int, bool> coils = []; ushort beat, fault; double sinceBeat, up, owed; uint Clock => (uint)up + 1;

    /// <summary>The plant's own time of day, in seconds.</summary>
    public double Time { get; private set; }
    public bool Safe { get; private set; } = true;
    public ISimulated Plant => plant;
    public bool IsOn(int channel) => machines.Values.FirstOrDefault(m => m.Channel == channel) is { } m && coils[m.Slot];

    public PretendController(Diagram diagram, Catalog cat, double speed, double start)
    {
        doc = diagram; this.speed = speed; Time = start; plant = Simulations.For(doc.Plant); var points = doc.Points.Build(doc, cat);
        readings = points.Where(p => p.Use == PointUse.Sensor).ToDictionary(p => p.Slot); machines = points.Where(p => p.Use == PointUse.Machine).ToDictionary(p => p.Slot);
        foreach (var i in doc.View.Items) if (i is { Run: { } run, Command: { } c } && Flat(cat).All.TryGetValue(c, out var n)) runs[(int)run] = (int)n.Num("channel");
        foreach (var n in Flat(cat).Order) { if (n.Kind == "reading") pretend[(int)n.Num("channel")] = n.Num("pretend"); if (n.Kind.StartsWith("own-")) foreach (var (k, v) in n.Set) if (k[0] == 'c') pretend[(int)Diagram.Num(v)] = n.Num("p" + k[1..]); }
        GoSafe();
    }
    Flat? flat; Flat Flat(Catalog cat) => flat ??= new Flat(doc, cat.With(doc));
    void GoSafe() { Safe = true; foreach (var (slot, m) in machines) Switch(slot, m.SafeOn); }
    void Switch(int slot, bool on) { coils[slot] = on; plant.Command(machines[slot].Channel, on); }

    /// <summary>Call it often, with the real seconds since the last call.</summary>
    public void Step(double seconds)
    {
        lock (this)
        {
            up += seconds; sinceBeat += seconds; if (!Safe && sinceBeat > Registers.BeatTimeout) GoSafe();
            for (owed += seconds * speed; owed > 0;) { var dt = Math.Min(owed, doc.Step); Time += dt; plant.Step(dt, Time); owed -= dt; }
        }
    }
    double? Reading(Signal p)
    {
        if (plant.Knows(p.Channel)) return plant.Read(p.Channel); if (runs.TryGetValue(p.Channel, out var machine)) return plant.Fault == "deaf" ? 0 : IsOn(machine) ? 1 : 0;
        return plant.Fault == "silent" ? null : pretend.GetValueOrDefault(p.Channel);
    }

    public bool ReadCoil(int a, out bool on) => coils.TryGetValue(a, out on);
    // An order that comes before the first heartbeat doesn't count, because nobody would notice if its sender died.
    public bool WriteCoil(int a, bool on) { if (!coils.ContainsKey(a)) return false; if (!Safe) Switch(a, on); return true; }
    public bool ReadInput(int a, out ushort v)
    {
        v = 0; if (a is Registers.Clock or Registers.Clock + 1) { var s = Clock; v = (ushort)(a == Registers.Clock ? s >> 16 : s); return true; } if (a == Registers.Safe) { v = Safe ? (ushort)1 : (ushort)0; return true; } if (a == Registers.HeardBeat) { v = beat; return true; } if (a < Registers.FirstReading) return true;
        if (!readings.TryGetValue((a - Registers.FirstReading) / 2, out var p)) return false; var bits = BitConverter.SingleToUInt32Bits(Reading(p) is { } x ? (float)x : float.NaN); v = (ushort)((a - Registers.FirstReading) % 2 == 0 ? bits >> 16 : bits); return true;
    }
    public bool ReadHolding(int a, out ushort v) { v = a == Registers.Beat ? beat : fault; return a is Registers.Beat or Registers.Fault; }
    public bool WriteHolding(int a, ushort v)
    {
        if (a == Registers.Beat) { beat = v; var age = Registers.AgeOf(v, Clock); if (age < Registers.BeatTimeout) { sinceBeat = Math.Min(sinceBeat, age); Safe = false; } return true; } // an old one, stuck on the way, counts for nothing
        if (a != Registers.Fault || v >= plant.Faults.Count) return false; fault = v; plant.Fault = plant.Faults[v].Id; return true;
    }
}
