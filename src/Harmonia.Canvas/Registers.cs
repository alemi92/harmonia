using System.Text;

namespace Harmonia.Canvas;

/// <summary>Where everything lies in the site controller's Modbus registers. The same map is used by the pretend controller, by Rapid SCADA and by whoever programs the real one.</summary>
public static class Registers
{
    /// <summary>Input registers. The clock takes two, high word first.</summary>
    public const int Clock = 0, Safe = 2, HeardBeat = 3, FirstReading = 10;
    /// <summary>Holding registers.</summary>
    public const int Beat = 0, Fault = 1;
    /// <summary>Without a new heartbeat for this many seconds, the controller takes every machine to its safe side.</summary>
    public const int BeatTimeout = 12;
    public static int ReadingAt(int slot) => FirstReading + slot * 2;

    /// <summary>The sheet for whoever programs the controller.</summary>
    public static string Sheet(Diagram doc, IReadOnlyList<Signal> points)
    {
        var t = new StringBuilder(); void L(string s = "") => t.Append(s).Append('\n');
        L($"# What the controller of \"{doc.Name}\" must do"); L();
        L("Modbus TCP, unit 1, port 502. Addresses count from 0. Numbers are 32-bit floats, high word first."); L();
        L("## Duties that can't wait for a computer"); L();
        L($"1. Rapid SCADA writes a new number to holding register {Beat} about every 2 seconds. When {BeatTimeout} seconds pass without a new one, take every machine to the safe side in the table below, and set input register {Safe} to 1. Set it back to 0 when the numbers move again, and leave every machine on its safe side until a new order comes.");
        L("2. After a power cut or a restart, start with every machine on its safe side.");
        L("3. Send \"not a number\" (NaN) for a reading that you can't trust, such as a broken wire. Never send the last good value.");
        L($"4. Count seconds in input registers {Clock} and {Clock + 1} (unsigned, 32 bits), and repeat the last heartbeat in input register {HeardBeat}. When the clock stands still, Rapid SCADA trusts none of the readings.");
        L("5. Anything that must stop a machine at once to protect people, water or the machine itself has to be in the controller's own program or in the wiring. The rules in Rapid SCADA come on top of that. They don't replace it."); L();
        L("## Readings, in input registers"); L(); L("| Register | Channel | What | Unit |"); L("|---|---|---|---|");
        foreach (var p in points.Where(p => p.Use == PointUse.Sensor)) L($"| {ReadingAt(p.Slot)}, {ReadingAt(p.Slot) + 1} | {p.Channel} | {Clean(p.Name)} | {(p.OnOff ? "1 for on, 0 for off" : Clean(p.Unit))} |");
        L(); L("## Machines, as coils"); L(); L("| Coil | Channel | Machine | Safe side |"); L("|---|---|---|---|");
        foreach (var p in points.Where(p => p.Use == PointUse.Machine)) L($"| {p.Slot} | {p.Channel} | {Clean(p.Name)} | {(p.SafeOn ? "On" : "Off")} |");
        return t.ToString();
    }
    static string Clean(string s) => s.Replace('|', '/').Replace('\n', ' ');
}
