namespace Harmonia.Canvas;

/// <summary>Where readings come from and commands go. Rapid SCADA is one; the two simulated plants are others.
/// A null reading means "no good value".</summary>
public interface IPlant
{
    double? Read(int channel);
    /// <summary>What a person would measure by hand. A real plant answers null, and the operator types it in.</summary>
    double? HandTest(int channel);
    void Command(int channel, bool on);
    void Step(double seconds, double time);
}

/// <summary>A plant whose past readings are kept somewhere. Rapid SCADA's archives are one such place.</summary>
public interface IHistorian
{
    /// <summary>One channel over the last hours, oldest first, or null while it's still on its way. A null value marks a stretch with no good reading.</summary>
    IReadOnlyList<PastPoint>? Past(int channel, double hours);
}
/// <param name="Lasts">How long this value stands for when nothing newer is stored.</param>
public readonly record struct PastPoint(double SecondsAgo, double? Value, double Lasts);

/// <summary>A plant with faults to try.</summary>
public interface ISimulated : IPlant
{
    /// <summary>Whether the simulation has this channel. One that it hasn't shows its pretend value.</summary>
    bool Knows(int channel);
    IReadOnlyList<(string Id, string Label)> Faults { get; } string Fault { get; set; }
}

/// <summary>The simulations that a diagram can name. A diagram for anything else runs with pretend values, so it needs no code of its own.</summary>
public static class Simulations
{
    static readonly Dictionary<string, Func<ISimulated>> known = new() { ["leach"] = () => new LeachPlant(), ["water"] = () => new WaterPlant() };
    public static ISimulated For(string plant) => known.TryGetValue(plant, out var make) ? make() : new PretendPlant();
    public static void Add(string plant, Func<ISimulated> make) => known[plant] = make;
}

public sealed class PretendPlant : ISimulated
{
    public IReadOnlyList<(string, string)> Faults { get; } = [("", "Nothing wrong"), ("silent", "Every reading goes dead"), ("deaf", "Machines don't obey")];
    public string Fault { get; set; } = "";
    public bool Knows(int channel) => false; public double? Read(int channel) => null; public double? HandTest(int channel) => null; public void Command(int channel, bool on) { } public void Step(double seconds, double time) { }
}

/// <summary>The same small random numbers as the web page, so that both give the same run.</summary>
sealed class Noise(long seed) { long s = seed; public double Next() { s = s * 16807 % 2147483647; return s / 2147483647.0 - 0.5; } }

public sealed class LeachPlant : ISimulated
{
    double ph = 10.62, ox = 5.5, cn = 192, phSeen = 10.62, oxSeen = 5.5; string fault = "";
    readonly Queue<double> lag = new(new double[15]); readonly Dictionary<int, bool> cmd = []; readonly Dictionary<int, double?> val = []; readonly Noise n = new(7);
    public LeachPlant() => Measure(0);
    public IReadOnlyList<(string, string)> Faults { get; } = [("", "Nothing wrong"), ("probe", "pH probe fails"), ("empty", "Lime tank runs empty"), ("blower", "Blower stops working"), ("acid", "Acid gets into the tank")];
    public string Fault { get => fault; set { fault = value; if (value == "acid") ph -= 1.2; } }
    public void Command(int channel, bool on) => cmd[channel] = on;
    public void Step(double dt, double t)
    {
        bool lime = cmd.GetValueOrDefault(201) && fault != "empty", air = cmd.GetValueOrDefault(202) && fault != "blower";
        lag.Enqueue(lime ? 0.03 * Math.Max(0, 1 - (ph - 10) / 2.5) : 0);
        ph = Math.Clamp(ph + (lag.Dequeue() - (0.0001 + (air ? 0.0004 : 0))) * dt, 6, 12.4);
        ox = Math.Max(0, ox + ((air ? 0.4 : 0.04) / 60 * (7.2 - ox) - 0.35 / 60 * ox / (1 + ox)) * dt);
        cn = 190 + 7 * Math.Sin(t / 5400);
        phSeen += (ph - phSeen) / 12 * dt; oxSeen += (ox - oxSeen) / 25 * dt; Measure(t);
    }
    void Measure(double t)
    {
        double? On(int c) => cmd.GetValueOrDefault(c) ? 1 : 0; val[211] = On(201); val[212] = fault == "blower" ? 0 : On(202); val[213] = On(203); val[214] = 1; // what the machines report back
        val[101] = fault == "probe" ? null : phSeen + 0.012 * n.Next();
        val[102] = oxSeen + 0.03 * n.Next(); val[103] = cn + 1.5 * n.Next(); val[105] = 81 + 1.4 * Math.Sin(t / 1800); val[106] = 41 + 2 * Math.Sin(t / 2600);
    }
    public bool Knows(int channel) => val.ContainsKey(channel);
    public double? Read(int channel) => val.GetValueOrDefault(channel);
    public double? HandTest(int channel) => channel switch { 101 => ph, 102 => ox, 103 => cn, _ => Read(channel) };
}

public sealed class WaterPlant : ISimulated
{
    double kwh = 34, m3 = 17, ntu = 0.6, cl = 0.36, kw, use;
    readonly Dictionary<int, bool> cmd = []; readonly Dictionary<int, double?> val = []; readonly Noise n = new(11);
    public WaterPlant() => Step(0, 0);
    public IReadOnlyList<(string, string)> Faults { get; } = [("", "Nothing wrong"), ("mud", "River turns muddy"), ("cloud", "Heavy cloud"), ("sensor", "Cloudiness sensor fails"), ("pump", "River pump won't start"), ("valve", "Fill valve sticks shut"), ("chlorine", "Chlorine runs out")];
    public string Fault { get; set; } = "";
    public void Command(int channel, bool on) => cmd[channel] = on;
    static double Bump(double h, double at, double width) => Math.Exp(-Math.Pow((h - at) / width, 2));
    public void Step(double dt, double t)
    {
        double h = t / 3600 % 24, sky = Fault == "cloud" ? 0.1 : 0.82 + 0.1 * Math.Sin(t / 7000);
        kw = h > 6.5 && h < 18.7 ? 40 * 0.78 * sky * Math.Pow(Math.Sin(Math.PI * (h - 6.5) / 12.2), 1.3) : 0;
        double homes = cmd.GetValueOrDefault(301) ? 0.8 + 4.4 * Bump(h, 20, 1.9) + 1.3 * Bump(h, 6.8, 1.2) : 0, shops = cmd.GetValueOrDefault(302) && h > 8 && h < 20 ? 2 : 0;
        bool pump = cmd.GetValueOrDefault(303) && Fault != "pump", open = cmd.GetValueOrDefault(304) && Fault != "valve", fill = pump && open;
        use = homes + shops; double net = kw * 0.95 - (use + (pump ? 2.6 : 0) + 0.25) / 0.93, before = kwh; kwh = Math.Clamp(before + net * dt / 3600, 0, 60);
        var demand = 0.25 + 1.5 * Bump(h, 7.5, 1.8) + 1.8 * Bump(h, 18, 2);
        m3 = Math.Clamp(m3 + ((fill ? 4 : 0) - demand) * dt / 3600, 0, 25); var drawn = m3 > 0 ? demand : 0;
        ntu += ((Fault == "mud" ? 6 : 0.6 + 0.12 * Math.Sin(t / 9000)) - ntu) * Math.Min(1, dt / 900);
        cl += ((Fault == "chlorine" ? 0.02 : 0.36 + 0.05 * Math.Sin(t / 8000)) - cl) * Math.Min(1, dt / 900);
        val[111] = Math.Max(0, kw * (1 + 0.05 * n.Next())); val[112] = kwh / 60 * 100; val[113] = Math.Max(0, use * (1 + 0.06 * n.Next()));
        val[114] = m3 / 25 * 100; val[115] = Fault == "sensor" ? null : Math.Max(0, ntu + 0.5 * n.Next()); val[116] = cl; val[117] = net > 0 && before >= 60 || net < 0 && before <= 0 ? 0 : net; val[118] = drawn;
        val[401] = cmd.GetValueOrDefault(301) ? 1 : 0; val[402] = cmd.GetValueOrDefault(302) ? 1 : 0; val[403] = pump ? 1 : 0; val[404] = open ? 1 : 0; // what the machines report back
    }
    public bool Knows(int channel) => val.ContainsKey(channel);
    public double? Read(int channel) => val.GetValueOrDefault(channel);
    public double? HandTest(int channel) => channel == 115 ? ntu : Read(channel);
}
