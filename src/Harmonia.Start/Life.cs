using System.Net.Sockets;
using System.Text;

namespace Harmonia.Start;

/// <summary>Tells the computer's own service manager (systemd on Linux) that this program is alive. When the signs stop coming, for example because it hangs, the service manager starts it afresh.
/// See harmonia.service. Without a service manager this does nothing.</summary>
static class Life
{
    static readonly string? address = Environment.GetEnvironmentVariable("NOTIFY_SOCKET");
    public static void Sign(string text = "WATCHDOG=1")
    {
        if (string.IsNullOrEmpty(address)) return;
        try { using var s = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified); s.SendTo(Encoding.UTF8.GetBytes(text), new UnixDomainSocketEndPoint(address[0] == '@' ? "\0" + address[1..] : address)); }
        catch (SocketException) { } // then no sign arrives, and the service manager does what it does when none comes
    }
}
