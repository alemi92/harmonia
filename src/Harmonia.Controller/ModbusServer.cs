using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Harmonia.Controller;

/// <summary>The registers that a controller shows to the outside.</summary>
public interface IRegisters
{
    bool ReadCoil(int address, out bool on); bool WriteCoil(int address, bool on);
    bool ReadInput(int address, out ushort value); bool ReadHolding(int address, out ushort value); bool WriteHolding(int address, ushort value);
}

/// <summary>A small Modbus TCP server: functions 1, 3, 4, 5, 6, 15 and 16. Anything it doesn't understand gets the error that the standard asks for, and a broken message ends the connection.</summary>
public sealed class ModbusServer : IDisposable
{
    readonly TcpListener listener; readonly CancellationTokenSource stop = new(); readonly IRegisters registers;
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public ModbusServer(IRegisters registers, IPAddress address, int port) { this.registers = registers; listener = new TcpListener(address, port); listener.Start(); _ = Accept(); }

    async Task Accept()
    {
        while (!stop.IsCancellationRequested)
        {
            try { var client = await listener.AcceptTcpClientAsync(stop.Token); client.NoDelay = true; _ = Serve(client); }
            catch (OperationCanceledException) { return; } catch (ObjectDisposedException) { return; } catch (SocketException) { await Task.Delay(100); }
        }
    }
    async Task Serve(TcpClient client)
    {
        using var _ = client; var head = new byte[7]; var stream = client.GetStream();
        try
        {
            while (true)
            {
                await stream.ReadExactlyAsync(head, stop.Token); var length = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4)); if (BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(2)) != 0 || length is < 2 or > 254) return;
                var body = new byte[length - 1]; await stream.ReadExactlyAsync(body, stop.Token); byte[] answer; lock (registers) answer = Answer(body);
                var reply = new byte[7 + answer.Length]; head.AsSpan(0, 4).CopyTo(reply); BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(4), (ushort)(answer.Length + 1)); reply[6] = head[6]; answer.CopyTo(reply, 7); await stream.WriteAsync(reply, stop.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    /// <summary>The answer to one request, both without address and length.</summary>
    public byte[] Answer(ReadOnlySpan<byte> q)
    {
        var f = q[0]; byte[] No(byte why) => [(byte)(f | 0x80), why]; const byte function = 1, address = 2, value = 3; if (q.Length < 5) return No(value);
        int at = BinaryPrimitives.ReadUInt16BigEndian(q[1..]), n = BinaryPrimitives.ReadUInt16BigEndian(q[3..]);
        switch (f)
        {
            case 1:
            {
                if (n is 0 or > 2000) return No(value); var r = new byte[2 + (n + 7) / 8]; r[0] = f; r[1] = (byte)((n + 7) / 8);
                for (var k = 0; k < n; k++) { if (!registers.ReadCoil(at + k, out var on)) return No(address); if (on) r[2 + k / 8] |= (byte)(1 << k % 8); } return r;
            }
            case 3 or 4:
            {
                if (n is 0 or > 125) return No(value); var r = new byte[2 + n * 2]; r[0] = f; r[1] = (byte)(n * 2);
                for (var k = 0; k < n; k++) { if (!(f == 3 ? registers.ReadHolding(at + k, out var v) : registers.ReadInput(at + k, out v))) return No(address); BinaryPrimitives.WriteUInt16BigEndian(r.AsSpan(2 + k * 2), v); } return r;
            }
            case 5: return n is not (0 or 0xFF00) ? No(value) : registers.WriteCoil(at, n != 0) ? q[..5].ToArray() : No(address);
            case 6: return registers.WriteHolding(at, (ushort)n) ? q[..5].ToArray() : No(address);
            case 15:
                if (n is 0 or > 1968 || q.Length < 6 + (n + 7) / 8 || q[5] != (n + 7) / 8) return No(value); for (var k = 0; k < n; k++) if (!registers.ReadCoil(at + k, out _)) return No(address);
                for (var k = 0; k < n; k++) registers.WriteCoil(at + k, (q[6 + k / 8] >> k % 8 & 1) == 1); return q[..5].ToArray();
            case 16:
                if (n is 0 or > 123 || q.Length < 6 + n * 2 || q[5] != n * 2) return No(value); for (var k = 0; k < n; k++) if (!registers.ReadHolding(at + k, out _)) return No(address);
                for (var k = 0; k < n; k++) registers.WriteHolding(at + k, BinaryPrimitives.ReadUInt16BigEndian(q[(6 + k * 2)..])); return q[..5].ToArray();
            default: return No(function);
        }
    }
    public void Dispose() { stop.Cancel(); listener.Stop(); }
}
