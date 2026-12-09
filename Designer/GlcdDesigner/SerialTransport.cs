using System.IO.Ports;
using Glcd.Core;

namespace GlcdDesigner;

/// <summary>Canal de bytes sobre un puerto serie (USB-serie conectado a USART1 del CH32V307).</summary>
public sealed class SerialTransport : IByteTransport
{
    private readonly SerialPort _port;

    public event Action<byte[]>? Received;
    public string Name => _port.PortName;
    public bool IsOpen => _port.IsOpen;

    public SerialTransport(string port, int baud = 115200)
    {
        _port = new SerialPort(port, baud, Parity.None, 8, StopBits.One) { WriteTimeout = 1000, DtrEnable = false, RtsEnable = false };
        _port.DataReceived += (_, _) =>
        {
            try
            {
                int n = _port.BytesToRead;
                if (n <= 0) return;
                var buf = new byte[n];
                n = _port.Read(buf, 0, n);
                Received?.Invoke(n == buf.Length ? buf : buf[..n]);
            }
            catch (Exception) { /* puerto cerrado durante la lectura */ }
        };
    }

    public static string[] Ports() => SerialPort.GetPortNames().Distinct().OrderBy(p => p.Length).ThenBy(p => p).ToArray();

    public void Open() { _port.Open(); _port.DiscardInBuffer(); }
    public void Close() { if (_port.IsOpen) _port.Close(); }
    public void Write(byte[] data) => _port.Write(data, 0, data.Length);
    public void Dispose() { Close(); _port.Dispose(); }
}
