namespace Glcd.Core;

public static class Crc16
{
    /// <summary>CRC16 CCITT-FALSE (poly 0x1021, init 0xFFFF).</summary>
    public static ushort Compute(ReadOnlySpan<byte> data, ushort crc = 0xFFFF)
    {
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }
}

/// <summary>Resuelve nombres (pantallas, variables) a índices durante el empaquetado.</summary>
public sealed class PackContext
{
    public GlcdProject Project { get; }
    public List<string> Variables { get; }
    public List<string> Strings { get; }
    public List<string> Warnings { get; } = [];

    public PackContext(GlcdProject p)
    {
        Project = p;
        Variables = p.NumericVariables();
        Strings = p.StringVariables();
    }

    public byte VarId(string name)
    {
        int i = Variables.FindIndex(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? (byte)0xFF : (byte)i;
    }

    public byte StrId(string name)
    {
        int i = Strings.FindIndex(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? (byte)0xFF : (byte)i;
    }

    public byte ScreenRef(string? name, string where)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0xFF;
        int i = Project.ScreenIndex(name);
        if (i < 0) { Warnings.Add($"Pantalla \"{name}\" no existe ({where})."); return 0xFF; }
        return (byte)i;
    }
}

public sealed record PackResult(byte[] Data, PackContext Context)
{
    public List<string> Warnings => Context.Warnings;
}

/// <summary>Genera el paquete binario descrito en FORMATO.md.</summary>
public static class PackWriter
{
    public const int Version = 1;
    public const int MaxFirmwareVars = 32;
    public const int MaxFirmwareStrings = 8;

    public static PackResult Build(GlcdProject p)
    {
        if (p.Screens.Count == 0) throw new InvalidOperationException("El proyecto no tiene pantallas.");
        if (p.Screens.Count > 64) throw new InvalidOperationException("Máximo 64 pantallas por paquete.");

        var ctx = new PackContext(p);
        if (ctx.Variables.Count > MaxFirmwareVars)
            ctx.Warnings.Add($"Hay {ctx.Variables.Count} variables numéricas; el firmware admite {MaxFirmwareVars} (GUI_MAX_VARS).");
        if (ctx.Strings.Count > MaxFirmwareStrings)
            ctx.Warnings.Add($"Hay {ctx.Strings.Count} variables de texto; el firmware admite {MaxFirmwareStrings} (GUI_MAX_STRS).");

        var o = new List<byte> { (byte)'G', (byte)'P', Version, (byte)p.Screens.Count,
                                 (byte)Math.Min(255, ctx.Variables.Count), (byte)Math.Min(255, ctx.Strings.Count),
                                 0, 0, 0, 0 };
        int table = o.Count;
        for (int i = 0; i < p.Screens.Count; i++) { o.Add(0); o.Add(0); }

        for (int si = 0; si < p.Screens.Count; si++)
        {
            var s = p.Screens[si];
            int start = o.Count;
            Put16(o, table + si * 2, start);
            if (s.Elements.Count > 255) throw new InvalidOperationException($"La pantalla \"{s.Name}\" tiene más de 255 elementos.");
            o.Add((byte)'S');
            o.Add((byte)(s.Inverted ? 1 : 0));
            o.Add(ctx.ScreenRef(s.BackScreen, $"pantalla \"{s.Name}\""));
            o.Add((byte)s.Elements.Count);
            o.Add(0); o.Add(0);
            foreach (var e in s.Elements)
            {
                var payload = new List<byte>();
                e.WritePayload(payload, ctx);
                bool bound = e is ValueElement or BarElement or GaugeElement or ChartElement or StringElement;
                if (bound && payload[0] == 0xFF)
                    ctx.Warnings.Add($"\"{e}\" en \"{s.Name}\" no tiene variable asignada.");
                o.Add(e.TypeCode);
                o.Add((byte)e.Mode);
                o.Add((byte)payload.Count); o.Add((byte)(payload.Count >> 8));
                o.AddRange(payload);
            }
            Put16(o, start + 4, o.Count - start);
        }

        if (o.Count > 65535) throw new InvalidOperationException("El paquete supera 64 KB.");
        Put16(o, 6, o.Count);
        var data = o.ToArray();
        ushort crc = Crc16.Compute(data.AsSpan(10));
        data[8] = (byte)crc; data[9] = (byte)(crc >> 8);
        return new PackResult(data, ctx);
    }

    private static void Put16(List<byte> o, int at, int v) { o[at] = (byte)v; o[at + 1] = (byte)(v >> 8); }
}
