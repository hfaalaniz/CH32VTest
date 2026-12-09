using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Glcd.Core;

/// <summary>Guardar y abrir proyectos (.glcd, JSON).</summary>
public static class ProjectIO
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string ToJson(GlcdProject p) => JsonSerializer.Serialize(p, Options);

    public static GlcdProject FromJson(string json) =>
        JsonSerializer.Deserialize<GlcdProject>(json, Options) ?? throw new InvalidDataException("Proyecto vacío.");

    public static void Save(GlcdProject p, string path) => File.WriteAllText(path, ToJson(p), Encoding.UTF8);
    public static GlcdProject Load(string path) => FromJson(File.ReadAllText(path, Encoding.UTF8));

    public static T Clone<T>(T obj) where T : class =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obj, Options), Options)!;
}

/// <summary>Genera gui_pack.c / gui_pack.h para compilar dentro del firmware.</summary>
public static class CCodeGenerator
{
    public static string Identifier(string prefix, string name)
    {
        var sb = new StringBuilder(prefix);
        foreach (char ch in name.Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsAsciiLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '_');
        }
        return sb.ToString();
    }

    public static (string Header, string Source) Generate(GlcdProject p, PackResult pack, string baseName = "gui_pack")
    {
        string guard = baseName.ToUpperInvariant().Replace('.', '_') + "_H";
        string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        var h = new StringBuilder();
        h.AppendLine("/********************************************************************");
        h.AppendLine($" * {baseName}.h - Pantallas del proyecto \"{p.Name}\"");
        h.AppendLine($" * Generado por GlcdDesigner el {stamp}. No editar a mano.");
        h.AppendLine(" ********************************************************************/");
        h.AppendLine($"#ifndef {guard}");
        h.AppendLine($"#define {guard}");
        h.AppendLine();
        h.AppendLine("#include <stdint.h>");
        h.AppendLine();
        h.AppendLine($"#define GUI_PACK_SIZE  {pack.Data.Length}");
        h.AppendLine("extern const uint8_t GUI_PACK[GUI_PACK_SIZE];");
        h.AppendLine();
        h.AppendLine("/* Pantallas (para GUI_Show) */");
        for (int i = 0; i < p.Screens.Count; i++)
            h.AppendLine($"#define {Identifier("SCR_", p.Screens[i].Name),-28} {i}");
        if (pack.Context.Variables.Count > 0)
        {
            h.AppendLine();
            h.AppendLine("/* Variables numéricas (para GUI_SetValue) */");
            for (int i = 0; i < pack.Context.Variables.Count; i++)
                h.AppendLine($"#define {Identifier("VAR_", pack.Context.Variables[i]),-28} {i}");
        }
        if (pack.Context.Strings.Count > 0)
        {
            h.AppendLine();
            h.AppendLine("/* Variables de texto (para GUI_SetString) */");
            for (int i = 0; i < pack.Context.Strings.Count; i++)
                h.AppendLine($"#define {Identifier("STR_", pack.Context.Strings[i]),-28} {i}");
        }
        h.AppendLine();
        h.AppendLine($"#endif /* {guard} */");

        var c = new StringBuilder();
        c.AppendLine("/********************************************************************");
        c.AppendLine($" * {baseName}.c - Paquete binario de pantallas ({pack.Data.Length} bytes)");
        c.AppendLine($" * Generado por GlcdDesigner el {stamp}. No editar a mano.");
        c.AppendLine(" ********************************************************************/");
        c.AppendLine($"#include \"{baseName}.h\"");
        c.AppendLine();
        c.AppendLine("const uint8_t GUI_PACK[GUI_PACK_SIZE] = {");
        var offsets = new Dictionary<int, string>();
        for (int i = 0; i < p.Screens.Count; i++)
            offsets[pack.Data[10 + i * 2] | pack.Data[11 + i * 2] << 8] = p.Screens[i].Name;
        offsets[0] = "Cabecera del paquete";
        for (int i = 0; i < pack.Data.Length;)
        {
            if (offsets.TryGetValue(i, out var title)) c.AppendLine($"    /* {i,5}: {title} */");
            int next = offsets.Keys.Where(k => k > i).DefaultIfEmpty(pack.Data.Length).Min();
            int end = Math.Min(Math.Min(i + 16, next), pack.Data.Length);
            c.Append("    ");
            for (int j = i; j < end; j++) c.Append($"0x{pack.Data[j]:X2},");
            c.AppendLine();
            i = end;
        }
        c.AppendLine("};");
        return (h.ToString(), c.ToString());
    }
}
