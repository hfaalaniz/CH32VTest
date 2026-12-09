using System.Collections.Concurrent;
using System.Text;

namespace Glcd.Core;

public enum DeviceStatus : byte { Ok = 0, BadCrc = 1, TooBig = 2, BadPack = 3, NoFlash = 4, BadArg = 5 }

public sealed record DeviceInfo(int Version, bool FlashOk, int MaxPack);

public sealed class DeviceException(string msg) : Exception(msg);

/// <summary>Comandos del protocolo serie (ver FORMATO.md).</summary>
public static class Cmd
{
    public const byte Ping = 0x01, Begin = 0x10, Data = 0x11, End = 0x12,
                      Show = 0x20, SetVal = 0x21, SetStr = 0x22, Key = 0x23,
                      Save = 0x30, Load = 0x31;
}

/// <summary>Canal de bytes (puerto serie real, simulador, prueba).</summary>
public interface IByteTransport : IDisposable
{
    string Name { get; }
    bool IsOpen { get; }
    void Open();
    void Close();
    void Write(byte[] data);
    /// <summary>Se dispara con cada bloque de bytes recibido.</summary>
    event Action<byte[]>? Received;
}

/// <summary>
/// Cliente del protocolo GLCD sobre un canal de bytes. Los bytes que no forman tramas
/// (por ejemplo printf del firmware) se emiten como líneas de texto.
/// </summary>
public sealed class DeviceClient : IDisposable
{
    public const int ChunkSize = 240;

    private readonly IByteTransport _port;
    private readonly BlockingCollection<(byte Cmd, byte[] Payload)> _replies = new();
    private readonly StringBuilder _line = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly List<byte> _frame = [];
    private int _state;

    public event Action<string>? TextLine;
    public bool IsOpen => _port.IsOpen;
    public string PortName => _port.Name;
    public int TimeoutMs { get; set; } = 1500;

    public DeviceClient(IByteTransport transport)
    {
        _port = transport;
        _port.Received += OnData;
    }

    public void Open() => _port.Open();
    public void Close() { if (_port.IsOpen) _port.Close(); }
    public void Dispose() { Close(); _port.Dispose(); _replies.Dispose(); }

    // ---------------- recepción ----------------

    private void OnData(byte[] data)
    {
        lock (_frame) foreach (byte b in data) Feed(b);
    }

    private void Feed(byte b)
    {
        switch (_state)
        {
            case 0:
                if (b == 0xAA) { _state = 1; return; }
                Text(b); return;
            case 1:
                if (b == 0x55) { _state = 2; _frame.Clear(); return; }
                Text(0xAA); _state = 0; Feed(b); return;
            default:
                _frame.Add(b);
                // cmd, len, payload[len], crcL, crcH
                if (_frame.Count == 2 && _frame[1] > 250) { _state = 0; return; }
                if (_frame.Count >= 2 && _frame.Count == _frame[1] + 4)
                {
                    var f = _frame.ToArray();
                    _state = 0;
                    ushort crc = Crc16.Compute(f.AsSpan(0, f.Length - 2));
                    if ((f[^2] | f[^1] << 8) == crc) _replies.Add((f[0], f[2..^2]));
                    else TextLine?.Invoke("[trama con CRC incorrecto]");
                }
                return;
        }
    }

    private void Text(byte b)
    {
        if (b == '\n') { TextLine?.Invoke(_line.ToString().TrimEnd('\r')); _line.Clear(); }
        else if (b >= 32 || b == '\t') _line.Append((char)b);
    }

    // ---------------- envío ----------------

    public static byte[] BuildFrame(byte cmd, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > 250) throw new ArgumentException("Payload demasiado largo.");
        var f = new byte[payload.Length + 6];
        f[0] = 0xAA; f[1] = 0x55; f[2] = cmd; f[3] = (byte)payload.Length;
        payload.CopyTo(f.AsSpan(4));
        ushort crc = Crc16.Compute(f.AsSpan(2, payload.Length + 2));
        f[^2] = (byte)crc; f[^1] = (byte)(crc >> 8);
        return f;
    }

    public async Task<byte[]> RequestAsync(byte cmd, byte[] payload, int? timeoutMs = null, CancellationToken ct = default)
    {
        if (!IsOpen) throw new DeviceException("Puerto cerrado.");
        await _lock.WaitAsync(ct);
        try
        {
            while (_replies.TryTake(out _)) { }
            var f = BuildFrame(cmd, payload);
            _port.Write(f);
            int wait = timeoutMs ?? TimeoutMs;
            return await Task.Run(() =>
            {
                var until = DateTime.UtcNow.AddMilliseconds(wait);
                while (true)
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0 || !_replies.TryTake(out var r, left, ct))
                        throw new DeviceException($"Sin respuesta del dispositivo (comando 0x{cmd:X2}).");
                    if (r.Cmd == (cmd | 0x80)) return r.Payload;
                }
            }, ct);
        }
        finally { _lock.Release(); }
    }

    private async Task Expect(byte cmd, byte[] payload, int? timeout = null, CancellationToken ct = default)
    {
        var r = await RequestAsync(cmd, payload, timeout, ct);
        var st = r.Length > 0 ? (DeviceStatus)r[0] : DeviceStatus.BadArg;
        if (st != DeviceStatus.Ok) throw new DeviceException($"El dispositivo respondió: {Describe(st)}.");
    }

    public static string Describe(DeviceStatus s) => s switch
    {
        DeviceStatus.Ok => "OK",
        DeviceStatus.BadCrc => "CRC incorrecto",
        DeviceStatus.TooBig => "paquete demasiado grande",
        DeviceStatus.BadPack => "paquete inválido",
        DeviceStatus.NoFlash => "flash W25Q no detectada",
        _ => "argumento inválido",
    };

    public async Task<DeviceInfo> PingAsync(CancellationToken ct = default)
    {
        var r = await RequestAsync(Cmd.Ping, [], 800, ct);
        if (r.Length < 4) throw new DeviceException("Respuesta de PING inválida.");
        return new DeviceInfo(r[0], r[1] != 0, r[2] | r[3] << 8);
    }

    /// <summary>Envía el paquete completo a la RAM del dispositivo y lo activa.</summary>
    public async Task SendPackAsync(byte[] pack, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        await Expect(Cmd.Begin, [(byte)pack.Length, (byte)(pack.Length >> 8)], ct: ct);
        for (int off = 0; off < pack.Length; off += ChunkSize)
        {
            int n = Math.Min(ChunkSize, pack.Length - off);
            var p = new byte[n + 2];
            p[0] = (byte)off; p[1] = (byte)(off >> 8);
            Array.Copy(pack, off, p, 2, n);
            await Expect(Cmd.Data, p, ct: ct);
            progress?.Report((off + n) * 100 / pack.Length);
        }
        ushort crc = Crc16.Compute(pack);
        await Expect(Cmd.End, [(byte)crc, (byte)(crc >> 8)], 3000, ct);
    }

    public Task ShowAsync(int screen) => Expect(Cmd.Show, [(byte)screen]);
    public Task KeyAsync(GuiKey k) => Expect(Cmd.Key, [(byte)k]);

    public Task SetValueAsync(int id, int value) =>
        Expect(Cmd.SetVal, [(byte)id, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]);

    public Task SetStringAsync(int id, string s) =>
        Expect(Cmd.SetStr, [(byte)id, .. GlcdElement.Ascii(s, 21)]);

    /// <summary>Graba el paquete activo en la flash W25Q (puede tardar varios segundos).</summary>
    public Task SaveFlashAsync() => Expect(Cmd.Save, [], 15000);
    public Task LoadFlashAsync() => Expect(Cmd.Load, [], 5000);
}
