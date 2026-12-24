using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace mpv_winui.Domains.Playback;

/// <summary>One compatible shader reference inside a quality preset.</summary>
internal readonly record struct QualityPresetShader(
    string ComponentId,
    string PresetId,
    int FileIndex,
    bool Enabled);

/// <summary>
/// A user-authored picture-quality preset.
///
/// <para>A preset stores only portable, compatible filter choices: the
/// built-in sharpen/blur mode, deband, deinterlace, and references to installed
/// shader presets by component/preset ID. It never stores an absolute path,
/// a credential, a token, a per-machine GPU setting or a raw filter graph, so
/// exporting one cannot carry local paths or private data off the machine.</para>
/// </summary>
internal sealed record QualityPreset(
    string Id,
    string Name,
    VideoFilterMode Filter,
    bool Deband,
    bool Deinterlace,
    IReadOnlyList<QualityPresetShader> Shaders)
{
    internal const int MaxNameLength = 40;
    internal const int MaxPresets = 32;
    internal const int MaxShaders = 64;
    internal const int MaxStringLength = 128;
    internal const string LibrarySchema = "mpvw-quality-presets";
    internal const string ExportSchema = "mpvw-quality-preset";
    internal const int FormatVersion = 1;

    internal bool IsValid()
    {
        if (string.IsNullOrEmpty(Id) || Id.Length > 64) return false;
        if (!QualityPresetCodec.IsValidName(Name)) return false;
        if (!Enum.IsDefined(Filter)) return false;
        if (Shaders is null || Shaders.Count > MaxShaders) return false;
        foreach (var shader in Shaders)
        {
            if (!QualityPresetCodec.IsValidToken(shader.ComponentId)
                || !QualityPresetCodec.IsValidToken(shader.PresetId)
                || shader.FileIndex < 0 || shader.FileIndex > 4096)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Strict, reflection-free wire format for stored and exported presets.</summary>
internal static class QualityPresetCodec
{
    internal static bool IsValidName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > QualityPreset.MaxNameLength) return false;
        foreach (var c in trimmed)
        {
            if (char.IsControl(c)) return false;
        }

        return true;
    }

    internal static bool IsValidToken(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > QualityPreset.MaxStringLength) return false;
        foreach (var c in value)
        {
            if (char.IsControl(c)) return false;
        }

        return true;
    }

    internal static string SanitizeFileName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var c in name.Trim())
        {
            builder.Append(Array.IndexOf(invalid, c) >= 0 || c is ' ' or '.' ? '_' : c);
        }

        var result = builder.ToString().Trim('_');
        if (result.Length > 32) result = result[..32];
        return result.Length == 0 ? "preset" : result;
    }

    internal static string SerializeLibrary(IReadOnlyList<QualityPreset> presets)
    {
        if (presets.Count > QualityPreset.MaxPresets) throw new FormatException("too many presets");
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", QualityPreset.LibrarySchema);
            writer.WriteNumber("version", QualityPreset.FormatVersion);
            writer.WriteStartArray("presets");
            foreach (var preset in presets)
            {
                if (!preset.IsValid()) throw new FormatException("invalid preset");
                writer.WriteStartObject();
                writer.WriteString("id", preset.Id);
                writer.WriteString("name", preset.Name.Trim());
                writer.WriteString("filter", preset.Filter.ToString());
                writer.WriteBoolean("deband", preset.Deband);
                writer.WriteBoolean("deinterlace", preset.Deinterlace);
                WriteShaders(writer, preset.Shaders);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string Export(QualityPreset preset)
    {
        if (!preset.IsValid()) throw new FormatException("invalid preset");
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", QualityPreset.ExportSchema);
            writer.WriteNumber("version", QualityPreset.FormatVersion);
            writer.WritePropertyName("preset");
            WritePreset(writer, preset, includeId: false);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static IReadOnlyList<QualityPreset> ParseLibrary(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !TryString(root, "schema", out var schema) || schema != QualityPreset.LibrarySchema
            || !TryInt(root, "version", out var version) || version != QualityPreset.FormatVersion
            || !root.TryGetProperty("presets", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("not a quality preset library");
        }

        var list = new List<QualityPreset>();
        foreach (var item in array.EnumerateArray())
        {
            if (list.Count >= QualityPreset.MaxPresets) throw new FormatException("too many presets");
            var preset = ReadPreset(item, requireId: true);
            if (!list.Exists(p => string.Equals(p.Id, preset.Id, StringComparison.Ordinal)))
            {
                list.Add(preset);
            }
        }

        return list;
    }

    internal static QualityPreset ParseExport(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !TryString(root, "schema", out var schema) || schema != QualityPreset.ExportSchema
            || !TryInt(root, "version", out var version) || version != QualityPreset.FormatVersion
            || !root.TryGetProperty("preset", out var preset))
        {
            throw new FormatException("not an exported quality preset");
        }

        return ReadPreset(preset, requireId: false);
    }

    private static void WritePreset(Utf8JsonWriter writer, QualityPreset preset, bool includeId)
    {
        writer.WriteStartObject();
        if (includeId) writer.WriteString("id", preset.Id);
        writer.WriteString("name", preset.Name.Trim());
        writer.WriteString("filter", preset.Filter.ToString());
        writer.WriteBoolean("deband", preset.Deband);
        writer.WriteBoolean("deinterlace", preset.Deinterlace);
        WriteShaders(writer, preset.Shaders);
        writer.WriteEndObject();
    }

    private static void WriteShaders(Utf8JsonWriter writer, IReadOnlyList<QualityPresetShader> shaders)
    {
        writer.WriteStartArray("shaders");
        foreach (var shader in shaders)
        {
            writer.WriteStartObject();
            writer.WriteString("component", shader.ComponentId);
            writer.WriteString("preset", shader.PresetId);
            writer.WriteNumber("file", shader.FileIndex);
            writer.WriteBoolean("enabled", shader.Enabled);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static QualityPreset ReadPreset(JsonElement item, bool requireId)
    {
        if (item.ValueKind != JsonValueKind.Object) throw new FormatException("preset is not an object");
        var id = requireId ? (TryString(item, "id", out var rawId) ? rawId : string.Empty) : "export";
        if (!TryString(item, "name", out var name) || !IsValidName(name))
            throw new FormatException("invalid preset name");
        if (!TryString(item, "filter", out var filterText)
            || !Enum.TryParse<VideoFilterMode>(filterText, ignoreCase: false, out var filter)
            || !Enum.IsDefined(filter))
            throw new FormatException("invalid filter mode");
        var deband = ReadBool(item, "deband");
        var deinterlace = ReadBool(item, "deinterlace");
        var shaders = new List<QualityPresetShader>();
        if (item.TryGetProperty("shaders", out var array))
        {
            if (array.ValueKind != JsonValueKind.Array) throw new FormatException("shaders is not an array");
            foreach (var shader in array.EnumerateArray())
            {
                if (shaders.Count >= QualityPreset.MaxShaders) throw new FormatException("too many shader references");
                if (shader.ValueKind != JsonValueKind.Object
                    || !TryString(shader, "component", out var component) || !IsValidToken(component)
                    || !TryString(shader, "preset", out var presetId) || !IsValidToken(presetId)
                    || !TryInt(shader, "file", out var file) || file < 0 || file > 4096)
                {
                    throw new FormatException("invalid shader reference");
                }

                shaders.Add(new QualityPresetShader(component, presetId, file, ReadBool(shader, "enabled")));
            }
        }

        var result = new QualityPreset(id, name.Trim(), filter, deband, deinterlace, shaders);
        if (!result.IsValid()) throw new FormatException("invalid preset");
        return result;
    }

    private static bool TryString(JsonElement item, string name, out string value)
    {
        value = string.Empty;
        if (!item.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
            return false;
        value = property.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryInt(JsonElement item, string name, out int value)
    {
        value = 0;
        return item.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }

    private static bool ReadBool(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var property)) return false;
        return property.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new FormatException($"{name} is not a boolean"),
        };
    }
}
