using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Glcd.Core;

public readonly record struct IntRect(int X, int Y, int W, int H)
{
    public bool Contains(int px, int py) => px >= X && px < X + W && py >= Y && py < Y + H;
}

/// <summary>Proyecto: conjunto de pantallas que se empaquetan juntas.</summary>
public sealed class GlcdProject
{
    /// <summary>Proyecto abierto en el editor (lo usan los conversores del PropertyGrid).</summary>
    [JsonIgnore] public static GlcdProject? Current { get; set; }

    public string Name { get; set; } = "Proyecto";
    public int Version { get; set; } = 1;
    public List<GlcdScreen> Screens { get; set; } = [];

    /// <summary>Valores de prueba para la vista previa (variable → valor).</summary>
    public Dictionary<string, int> SimValues { get; set; } = [];
    /// <summary>Textos de prueba para la vista previa.</summary>
    public Dictionary<string, string> SimStrings { get; set; } = [];

    public int ScreenIndex(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return -1;
        return Screens.FindIndex(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Variables numéricas en orden de aparición (su posición es el id en el firmware).</summary>
    public List<string> NumericVariables() => Collect(e => e switch
    {
        ValueElement v => v.Variable,
        BarElement b => b.Variable,
        GaugeElement g => g.Variable,
        ChartElement c => c.Variable,
        _ => null
    });

    /// <summary>Variables de texto en orden de aparición.</summary>
    public List<string> StringVariables() => Collect(e => (e as StringElement)?.Variable);

    private List<string> Collect(Func<GlcdElement, string?> pick)
    {
        var list = new List<string>();
        foreach (var s in Screens)
            foreach (var e in s.Elements)
            {
                var n = pick(e);
                if (!string.IsNullOrWhiteSpace(n) && !list.Contains(n, StringComparer.OrdinalIgnoreCase)) list.Add(n);
            }
        return list;
    }

    public string UniqueScreenName(string baseName)
    {
        string n = baseName; int i = 2;
        while (ScreenIndex(n) >= 0) n = $"{baseName}{i++}";
        return n;
    }
}

public sealed class GlcdScreen
{
    [Category("Pantalla"), DisplayName("Nombre")]
    public string Name { get; set; } = "Pantalla";

    [Category("Pantalla"), DisplayName("Fondo invertido"), Description("Invierte toda la pantalla después de dibujar.")]
    public bool Inverted { get; set; }

    [Category("Navegación"), DisplayName("Volver a"), Description("Pantalla que se muestra con la tecla ATRÁS."),
     TypeConverter(typeof(ScreenNameConverter))]
    public string BackScreen { get; set; } = "";

    [Browsable(false)]
    public List<GlcdElement> Elements { get; set; } = [];

    public override string ToString() => Name;
}

// ---------------------------------------------------------------------------
// Elementos
// ---------------------------------------------------------------------------

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextElement), "text")]
[JsonDerivedType(typeof(LineElement), "line")]
[JsonDerivedType(typeof(RectElement), "rect")]
[JsonDerivedType(typeof(CircleElement), "circle")]
[JsonDerivedType(typeof(BitmapElement), "bitmap")]
[JsonDerivedType(typeof(ValueElement), "value")]
[JsonDerivedType(typeof(BarElement), "bar")]
[JsonDerivedType(typeof(GaugeElement), "gauge")]
[JsonDerivedType(typeof(ChartElement), "chart")]
[JsonDerivedType(typeof(MenuElement), "menu")]
[JsonDerivedType(typeof(StringElement), "string")]
public abstract class GlcdElement
{
    private int _x, _y;

    [Category("General"), DisplayName("Nombre")]
    public string Name { get; set; } = "";

    [Category("Posición"), DisplayName("X")]
    public int X { get => _x; set => _x = Math.Clamp(value, 0, 127); }

    [Category("Posición"), DisplayName("Y")]
    public int Y { get => _y; set => _y = Math.Clamp(value, 0, 63); }

    [Category("Apariencia"), DisplayName("Modo"), Description("On = encender, Off = apagar, Xor = invertir.")]
    public PxMode Mode { get; set; } = PxMode.On;

    [Browsable(false), JsonIgnore] public abstract byte TypeCode { get; }
    [Browsable(false), JsonIgnore] public abstract string Kind { get; }
    [Browsable(false), JsonIgnore] public abstract IntRect Bounds { get; }

    public abstract void Render(MonoCanvas c, RenderContext ctx);
    public abstract void WritePayload(List<byte> o, PackContext ctx);

    public virtual void Move(int dx, int dy) { X += dx; Y += dy; }
    /// <summary>Cambia el tamaño con el teclado (Shift + flechas).</summary>
    public virtual void Resize(int dw, int dh) { }

    public override string ToString() => string.IsNullOrEmpty(Name) ? Kind : $"{Kind}: {Name}";

    protected static byte B(int v) => (byte)Math.Clamp(v, 0, 255);
    protected static void I16(List<byte> o, int v) { short s = (short)Math.Clamp(v, short.MinValue, short.MaxValue); o.Add((byte)s); o.Add((byte)(s >> 8)); }
    protected static void Str(List<byte> o, string s, int max)
    {
        var bytes = Ascii(s, max);
        o.Add((byte)bytes.Length); o.AddRange(bytes);
    }
    public static byte[] Ascii(string s, int max) =>
        s.Take(max).Select(ch => ch is >= ' ' and <= '~' ? (byte)ch : (byte)'?').ToArray();
}

public sealed class TextElement : GlcdElement
{
    private int _scale = 1;
    public override byte TypeCode => 1;
    public override string Kind => "Texto";

    [Category("Contenido"), DisplayName("Texto")] public string Text { get; set; } = "Texto";
    [Category("Apariencia"), DisplayName("Escala"), Description("1 a 4")]
    public int Scale { get => _scale; set => _scale = Math.Clamp(value, 1, 4); }

    public override IntRect Bounds => new(X, Y, Math.Max(1, MonoCanvas.TextWidth(Text.Length, Scale)), 7 * Scale);
    public override void Render(MonoCanvas c, RenderContext ctx) => c.Print(X, Y, Text, Scale, Mode);
    public override void WritePayload(List<byte> o, PackContext ctx)
    { o.Add(B(X)); o.Add(B(Y)); o.Add(B(Scale)); Str(o, Text, 64); }
    public override void Resize(int dw, int dh) => Scale += dw != 0 ? dw : dh;
}

public sealed class LineElement : GlcdElement
{
    private int _x2 = 40, _y2 = 20;
    public override byte TypeCode => 2;
    public override string Kind => "Línea";

    [Category("Posición"), DisplayName("X2")] public int X2 { get => _x2; set => _x2 = Math.Clamp(value, 0, 127); }
    [Category("Posición"), DisplayName("Y2")] public int Y2 { get => _y2; set => _y2 = Math.Clamp(value, 0, 63); }

    public override IntRect Bounds => new(Math.Min(X, X2), Math.Min(Y, Y2), Math.Abs(X2 - X) + 1, Math.Abs(Y2 - Y) + 1);
    public override void Render(MonoCanvas c, RenderContext ctx) => c.Line(X, Y, X2, Y2, Mode);
    public override void WritePayload(List<byte> o, PackContext ctx) { o.Add(B(X)); o.Add(B(Y)); o.Add(B(X2)); o.Add(B(Y2)); }
    public override void Move(int dx, int dy) { X += dx; Y += dy; X2 += dx; Y2 += dy; }
    public override void Resize(int dw, int dh) { X2 += dw; Y2 += dh; }
}

public sealed class RectElement : GlcdElement
{
    private int _w = 30, _h = 16;
    public override byte TypeCode => 3;
    public override string Kind => "Rectángulo";

    [Category("Tamaño"), DisplayName("Ancho")] public int W { get => _w; set => _w = Math.Clamp(value, 1, 128); }
    [Category("Tamaño"), DisplayName("Alto")] public int H { get => _h; set => _h = Math.Clamp(value, 1, 64); }
    [Category("Apariencia"), DisplayName("Relleno")] public bool Filled { get; set; }

    public override IntRect Bounds => new(X, Y, W, H);
    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        if (Filled) c.FillRect(X, Y, W, H, Mode); else c.Rect(X, Y, W, H, Mode);
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    { o.Add(B(X)); o.Add(B(Y)); o.Add(B(W)); o.Add(B(H)); o.Add((byte)(Filled ? 1 : 0)); }
    public override void Resize(int dw, int dh) { W += dw; H += dh; }
}

public sealed class CircleElement : GlcdElement
{
    private int _r = 10;
    public override byte TypeCode => 4;
    public override string Kind => "Círculo";

    [Category("Tamaño"), DisplayName("Radio")] public int R { get => _r; set => _r = Math.Clamp(value, 1, 63); }
    [Category("Apariencia"), DisplayName("Relleno")] public bool Filled { get; set; }

    public override IntRect Bounds => new(X - R, Y - R, 2 * R + 1, 2 * R + 1);
    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        if (Filled) c.FillCircle(X, Y, R, Mode); else c.Circle(X, Y, R, Mode);
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    { o.Add(B(X)); o.Add(B(Y)); o.Add(B(R)); o.Add((byte)(Filled ? 1 : 0)); }
    public override void Resize(int dw, int dh) => R += dw != 0 ? dw : dh;
}

public sealed class BitmapElement : GlcdElement
{
    public override byte TypeCode => 5;
    public override string Kind => "Imagen";

    [Category("Tamaño"), DisplayName("Ancho"), ReadOnly(true)] public int W { get; set; } = 16;
    [Category("Tamaño"), DisplayName("Alto"), ReadOnly(true)] public int H { get; set; } = 16;
    [Category("Apariencia"), DisplayName("Opaco"), Description("Si es verdadero también dibuja los píxeles apagados.")]
    public bool Opaque { get; set; }
    [Browsable(false)] public byte[] Data { get; set; } = new byte[32];

    public override IntRect Bounds => new(X, Y, W, H);
    public override void Render(MonoCanvas c, RenderContext ctx) => c.Bitmap(X, Y, W, H, Data, Opaque, Mode);
    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(B(X)); o.Add(B(Y)); o.Add(B(W)); o.Add(B(H)); o.Add((byte)(Opaque ? 1 : 0));
        int need = (W + 7) / 8 * H;
        for (int i = 0; i < need; i++) o.Add(i < Data.Length ? Data[i] : (byte)0);
    }
}

public sealed class ValueElement : GlcdElement
{
    private int _scale = 1, _digits = 4, _dec;
    public override byte TypeCode => 6;
    public override string Kind => "Valor";

    [Category("Datos"), DisplayName("Variable"), TypeConverter(typeof(NumericVarConverter))]
    public string Variable { get; set; } = "valor";
    [Category("Datos"), DisplayName("Dígitos"), Description("Ancho mínimo en caracteres (relleno con espacios).")]
    public int Digits { get => _digits; set => _digits = Math.Clamp(value, 1, 12); }
    [Category("Datos"), DisplayName("Decimales"), Description("El valor entero se divide por 10^decimales.")]
    public int Decimals { get => _dec; set => _dec = Math.Clamp(value, 0, 6); }
    [Category("Datos"), DisplayName("Sufijo"), Description("Unidad, por ejemplo \" C\" o \"%\".")]
    public string Suffix { get; set; } = "";
    [Category("Apariencia"), DisplayName("Escala")]
    public int Scale { get => _scale; set => _scale = Math.Clamp(value, 1, 4); }

    public static string Format(int v, int decimals, int digits)
    {
        long u = Math.Abs((long)v);
        long p = 1; for (int i = 0; i < decimals; i++) p *= 10;
        string s = (v < 0 ? "-" : "") + (u / p).ToString(CultureInfo.InvariantCulture);
        if (decimals > 0) s += "." + (u % p).ToString(CultureInfo.InvariantCulture).PadLeft(decimals, '0');
        return s.PadLeft(digits);
    }

    public override IntRect Bounds => new(X, Y, Math.Max(6, MonoCanvas.TextWidth(Digits + Suffix.Length, Scale)), 7 * Scale);
    public override void Render(MonoCanvas c, RenderContext ctx) =>
        c.Print(X, Y, Format(ctx.Value(Variable), Decimals, Digits) + Suffix, Scale, Mode);
    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(ctx.VarId(Variable)); o.Add(B(X)); o.Add(B(Y)); o.Add(B(Scale)); o.Add(B(Digits)); o.Add(B(Decimals));
        Str(o, Suffix, 16);
    }
    public override void Resize(int dw, int dh) { if (dw != 0) Digits += dw; else Scale += dh; }
}

public sealed class BarElement : GlcdElement
{
    private int _w = 60, _h = 8;
    public override byte TypeCode => 7;
    public override string Kind => "Barra";

    [Category("Datos"), DisplayName("Variable"), TypeConverter(typeof(NumericVarConverter))]
    public string Variable { get; set; } = "valor";
    [Category("Datos"), DisplayName("Mínimo")] public int Min { get; set; }
    [Category("Datos"), DisplayName("Máximo")] public int Max { get; set; } = 100;
    [Category("Tamaño"), DisplayName("Ancho")] public int W { get => _w; set => _w = Math.Clamp(value, 5, 128); }
    [Category("Tamaño"), DisplayName("Alto")] public int H { get => _h; set => _h = Math.Clamp(value, 5, 64); }
    [Category("Apariencia"), DisplayName("Vertical")] public bool Vertical { get; set; }

    public override IntRect Bounds => new(X, Y, W, H);
    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        c.Rect(X, Y, W, H, Mode);
        long range = Max - Min; if (range <= 0) range = 1;
        long v = Math.Clamp((long)ctx.Value(Variable), Min, Math.Max(Min, Max)) - Min;
        if (Vertical)
        {
            int fh = (int)((H - 4) * v / range);
            c.FillRect(X + 2, Y + H - 2 - fh, W - 4, fh, Mode);
        }
        else
        {
            int fw = (int)((W - 4) * v / range);
            c.FillRect(X + 2, Y + 2, fw, H - 4, Mode);
        }
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(ctx.VarId(Variable)); o.Add(B(X)); o.Add(B(Y)); o.Add(B(W)); o.Add(B(H));
        I16(o, Min); I16(o, Max); o.Add((byte)(Vertical ? 1 : 0));
    }
    public override void Resize(int dw, int dh) { W += dw; H += dh; }
}

public sealed class GaugeElement : GlcdElement
{
    private int _r = 20;
    public override byte TypeCode => 8;
    public override string Kind => "Medidor";

    public GaugeElement() { X = 64; Y = 40; }

    [Category("Datos"), DisplayName("Variable"), TypeConverter(typeof(NumericVarConverter))]
    public string Variable { get; set; } = "valor";
    [Category("Datos"), DisplayName("Mínimo")] public int Min { get; set; }
    [Category("Datos"), DisplayName("Máximo")] public int Max { get; set; } = 100;
    [Category("Tamaño"), DisplayName("Radio")] public int R { get => _r; set => _r = Math.Clamp(value, 6, 63); }

    public override IntRect Bounds => new(X - R, Y - R, 2 * R + 1, R + 3);

    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        for (int k = 0; k < 60; k++)
            c.Line(X + Trig.Scale(R, Trig.Cos[k]), Y - Trig.Scale(R, Trig.Sin[k]),
                   X + Trig.Scale(R, Trig.Cos[k + 1]), Y - Trig.Scale(R, Trig.Sin[k + 1]), Mode);
        for (int k = 0; k <= 60; k += 15)
            c.Line(X + Trig.Scale(R - 3, Trig.Cos[k]), Y - Trig.Scale(R - 3, Trig.Sin[k]),
                   X + Trig.Scale(R, Trig.Cos[k]), Y - Trig.Scale(R, Trig.Sin[k]), Mode);
        long range = Max - Min; if (range <= 0) range = 1;
        long v = Math.Clamp((long)ctx.Value(Variable), Min, Math.Max(Min, Max)) - Min;
        int n = 60 - (int)(60 * v / range);
        c.Line(X, Y, X + Trig.Scale(R - 4, Trig.Cos[n]), Y - Trig.Scale(R - 4, Trig.Sin[n]), Mode);
        c.FillCircle(X, Y, 2, Mode);
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(ctx.VarId(Variable)); o.Add(B(X)); o.Add(B(Y)); o.Add(B(R)); I16(o, Min); I16(o, Max);
    }
    public override void Resize(int dw, int dh) => R += dw != 0 ? dw : dh;
}

public sealed class ChartElement : GlcdElement
{
    private int _w = 100, _h = 40;
    public override byte TypeCode => 9;
    public override string Kind => "Gráfico";

    [Category("Datos"), DisplayName("Variable"), TypeConverter(typeof(NumericVarConverter))]
    public string Variable { get; set; } = "valor";
    [Category("Datos"), DisplayName("Mínimo")] public int Min { get; set; }
    [Category("Datos"), DisplayName("Máximo")] public int Max { get; set; } = 100;
    [Category("Tamaño"), DisplayName("Ancho")] public int W { get => _w; set => _w = Math.Clamp(value, 8, 128); }
    [Category("Tamaño"), DisplayName("Alto")] public int H { get => _h; set => _h = Math.Clamp(value, 6, 64); }

    public override IntRect Bounds => new(X, Y, W, H);
    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        c.Rect(X, Y, W, H, Mode);
        var hist = ctx.History(Variable);
        int n = Math.Min(hist.Count, W - 2);
        int start = hist.Count - n;
        long range = Max - Min; if (range <= 0) range = 1;
        int px = 0, py = 0;
        for (int i = 0; i < n; i++)
        {
            long v = Math.Clamp((long)hist[start + i], Min, Math.Max(Min, Max)) - Min;
            int x = X + 1 + i, y = Y + H - 2 - (int)((H - 3) * v / range);
            if (i == 0) c.Pixel(x, y, Mode); else c.Line(px, py, x, y, Mode);
            px = x; py = y;
        }
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(ctx.VarId(Variable)); o.Add(B(X)); o.Add(B(Y)); o.Add(B(W)); o.Add(B(H)); I16(o, Min); I16(o, Max);
    }
    public override void Resize(int dw, int dh) { W += dw; H += dh; }
}

public sealed class MenuItem
{
    [DisplayName("Texto")] public string Text { get; set; } = "Opción";
    [DisplayName("Ir a pantalla"), TypeConverter(typeof(ScreenNameConverter)),
     Description("Vacío = no cambia de pantalla (el firmware llama a GUI_OnSelect).")]
    public string Target { get; set; } = "";
    public override string ToString() => string.IsNullOrEmpty(Target) ? Text : $"{Text} → {Target}";
}

public sealed class MenuElement : GlcdElement
{
    public const int RowHeight = 9;
    private int _w = 100, _rows = 4;
    public override byte TypeCode => 10;
    public override string Kind => "Menú";

    [Category("Tamaño"), DisplayName("Ancho")] public int W { get => _w; set => _w = Math.Clamp(value, 12, 128); }
    [Category("Tamaño"), DisplayName("Filas visibles")] public int VisibleRows { get => _rows; set => _rows = Math.Clamp(value, 1, 7); }
    [Category("Contenido"), DisplayName("Ítems")]
    public List<MenuItem> Items { get; set; } = [new() { Text = "Opción 1" }, new() { Text = "Opción 2" }, new() { Text = "Opción 3" }];

    public override IntRect Bounds => new(X, Y, W, VisibleRows * RowHeight);

    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        var (sel, top) = ctx.MenuState(this);
        int count = Items.Count;
        bool scroll = count > VisibleRows;
        int textW = W - (scroll ? 3 : 0);
        int maxChars = Math.Max(0, (textW - 3) / 6);
        for (int r = 0; r < VisibleRows; r++)
        {
            int idx = top + r;
            if (idx >= count) break;
            int ty = Y + r * RowHeight;
            string t = Items[idx].Text;
            if (t.Length > maxChars) t = t[..maxChars];
            c.Print(X + 2, ty + 1, t, 1, Mode);
            if (idx == sel) c.FillRect(X, ty, textW, RowHeight, PxMode.Xor);
        }
        if (scroll)
        {
            int h = VisibleRows * RowHeight;
            c.VLine(X + W - 1, Y, h, Mode);
            int th = Math.Max(3, h * VisibleRows / count);
            int ty = Y + (h - th) * top / (count - VisibleRows);
            c.FillRect(X + W - 2, ty, 2, th, Mode);
        }
    }

    public override void WritePayload(List<byte> o, PackContext ctx)
    {
        o.Add(B(X)); o.Add(B(Y)); o.Add(B(W)); o.Add(B(VisibleRows));
        var items = Items.Take(32).ToList();
        o.Add((byte)items.Count);
        foreach (var it in items)
        {
            o.Add(ctx.ScreenRef(it.Target, $"menú \"{Name}\" → \"{it.Text}\""));
            Str(o, it.Text, 21);
        }
    }
    public override void Resize(int dw, int dh) { W += dw; VisibleRows += dh; }
}

public sealed class StringElement : GlcdElement
{
    private int _scale = 1, _max = 16;
    public override byte TypeCode => 11;
    public override string Kind => "Cadena";

    [Category("Datos"), DisplayName("Variable"), TypeConverter(typeof(StringVarConverter))]
    public string Variable { get; set; } = "texto";
    [Category("Datos"), DisplayName("Largo máximo")] public int MaxLength { get => _max; set => _max = Math.Clamp(value, 1, 21); }
    [Category("Apariencia"), DisplayName("Escala")] public int Scale { get => _scale; set => _scale = Math.Clamp(value, 1, 4); }

    public override IntRect Bounds => new(X, Y, MonoCanvas.TextWidth(MaxLength, Scale), 7 * Scale);
    public override void Render(MonoCanvas c, RenderContext ctx)
    {
        string s = ctx.Text(Variable);
        if (s.Length > MaxLength) s = s[..MaxLength];
        c.Print(X, Y, s, Scale, Mode);
    }
    public override void WritePayload(List<byte> o, PackContext ctx)
    { o.Add(ctx.StrId(Variable)); o.Add(B(X)); o.Add(B(Y)); o.Add(B(Scale)); o.Add(B(MaxLength)); }
    public override void Resize(int dw, int dh) { if (dw != 0) MaxLength += dw; else Scale += dh; }
}

// ---------------------------------------------------------------------------
// Conversores para el PropertyGrid (listas desplegables)
// ---------------------------------------------------------------------------

public class ScreenNameConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? c) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? c) => false;
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? c) =>
        new(new[] { "" }.Concat(GlcdProject.Current?.Screens.Select(s => s.Name) ?? []).ToArray());
}

public class NumericVarConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? c) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? c) => false;
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? c) =>
        new(GlcdProject.Current?.NumericVariables().ToArray() ?? []);
}

public class StringVarConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? c) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? c) => false;
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? c) =>
        new(GlcdProject.Current?.StringVariables().ToArray() ?? []);
}
