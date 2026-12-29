// Stands in for the System.IO.Ports package when Harmonia is built without nuget.org (NoPackages=true).
// It lets Rapid SCADA's channel driver compile. Opening a serial port then fails with a clear message; TCP and UDP are not affected.
using System;
using System.Text;

namespace System.IO.Ports
{
    public enum Parity { None, Odd, Even, Mark, Space }
    public enum StopBits { None, One, Two, OnePointFive }

    public class SerialPort
    {
        const string Missing = "Serial ports are left out of this build. Build again with nuget.org in reach.";
        public SerialPort(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits) { PortName = portName; }
        public string PortName { get; }
        public bool IsOpen => false;
        public int BytesToRead => 0;
        public int ReadTimeout { get; set; }
        public int WriteTimeout { get; set; }
        public bool DtrEnable { get; set; }
        public bool RtsEnable { get; set; }
        public string NewLine { get; set; } = "\n";
        public Encoding Encoding { get; set; } = Encoding.ASCII;
        public void Open() => throw new PlatformNotSupportedException(Missing);
        public void Close() { }
        public void DiscardInBuffer() { }
        public void DiscardOutBuffer() { }
        public int Read(byte[] buffer, int offset, int count) => throw new PlatformNotSupportedException(Missing);
        public string ReadLine() => throw new PlatformNotSupportedException(Missing);
        public void Write(byte[] buffer, int offset, int count) => throw new PlatformNotSupportedException(Missing);
        public void WriteLine(string text) => throw new PlatformNotSupportedException(Missing);
    }
}
