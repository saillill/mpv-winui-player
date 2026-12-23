using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The RenoDX DLSS5 Generic keys that the settings page owns. This is a
/// deliberately small, named subset of [RenoDX.DLSS5]; every key and range was
/// taken from DLSS5-Feeder's v10.8.0 settings table and checked against the
/// installed add-on's string table. It is not a general INI editor.
/// </summary>
internal static class Dlss5RenoDxConfig
{
    internal sealed record Field(string Key, double Default, double Min, double Max);

    // v10.8.0 ranges. NRIntensity stops at 1.0 in 10.8 (the old 0..2 range is
    // intentionally not used). NRSkinStructure and NRLocal* are the model-side
    // controls; NRTransferStrength/NRColorStrength are final-picture controls.
    internal static readonly Field[] ManagedFields =
    [
        new("NRIntensity", 1.0, 0.0, 1.0),
        new("NRAutoMask", 1.0, 0.0, 1.0),
        new("NRSkinStructure", -1.0, -1.0, 1.0),
        new("NRLocalTone", 1.0, 0.0, 2.0),
        new("NRLocalStructure", 1.0, 0.0, 2.0),
        new("NRTransferStrength", 1.0, 0.0, 1.0),
        new("NRColorStrength", 1.0, 0.0, 1.0),
        new("NRDetailStability", 0.0, 0.0, 2.0),
        new("NRPasses", 1.0, 1.0, 4.0),
        new("NRResolutionScale", 1.0, 0.33, 1.0),
    ];

    private static readonly Dictionary<string, Field> ByKey =
        ManagedFields.ToDictionary(field => field.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly object Gate = new();
    private static readonly Dictionary<string, string> Values = new(StringComparer.OrdinalIgnoreCase);
    private static string? _path;

    internal static event Action? Changed;

    internal static bool IsManaged(string key) => ByKey.ContainsKey(key);

    internal static Field FieldFor(string key) =>
        ByKey.TryGetValue(key, out var field) ? field : throw new KeyNotFoundException(key);

    internal static double GetDouble(string key)
    {
        var field = FieldFor(key);
        lock (Gate)
        {
            EnsureLoaded();
            return Values.TryGetValue(key, out var raw)
                && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? Math.Clamp(value, field.Min, field.Max)
                : field.Default;
        }
    }

    internal static bool GetBool(string key) => GetDouble(key) >= 0.5;

    internal static bool SetDouble(string key, double value)
    {
        var field = FieldFor(key);
        value = Math.Clamp(value, field.Min, field.Max);
        lock (Gate)
        {
            EnsureLoaded();
            var raw = Format(value);
            // Only this target key is touched, never the rest of ReShade.ini.
            try
            {
                PatchFile(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [key] = raw });
                Values[key] = raw;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppContext.AppLogger.Warn(ex, "DLSS 5 RenoDX configuration could not be written");
                return false;
            }
            Changed?.Invoke();
            return true;
        }
    }

    internal static bool SetBool(string key, bool value) => SetDouble(key, value ? 1.0 : 0.0);

    /// <summary>Writes the stock v10.8.0 defaults for the managed keys only.</summary>
    internal static bool ResetDefaults()
    {
        lock (Gate)
        {
            EnsureLoaded();
            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in ManagedFields)
            {
                var raw = Format(field.Default);
                updates[field.Key] = raw;
            }
            try
            {
                PatchFile(updates);
                foreach (var pair in updates) Values[pair.Key] = pair.Value;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppContext.AppLogger.Warn(ex, "DLSS 5 RenoDX defaults could not be written");
                return false;
            }
            Changed?.Invoke();
            return true;
        }
    }

    /// <summary>Reloads the cached view, e.g. after the host is started from settings.</summary>
    internal static void Reload()
    {
        lock (Gate)
        {
            _path = null;
            Values.Clear();
            EnsureLoaded();
        }
    }

    private static void EnsureLoaded()
    {
        var path = IniPath(Dlss5HostFolder.Resolve(Dlss5PreviewHub.Settings.RuntimeFolder));
        if (string.Equals(_path, path, StringComparison.OrdinalIgnoreCase) && Values.Count > 0)
        {
            return;
        }

        _path = path;
        Values.Clear();
        try
        {
            if (File.Exists(path))
            {
                var parsed = Dlss5RenoDxIni.ParseSection(ReadPreservingEncoding(path));
                foreach (var field in ManagedFields)
                {
                    if (parsed.TryGetValue(field.Key, out var raw))
                    {
                        Values[field.Key] = raw;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 RenoDX configuration could not be read");
        }
    }

    private static void PatchFile(IReadOnlyDictionary<string, string> updates)
    {
        var path = _path ?? IniPath(Dlss5HostFolder.Resolve(Dlss5PreviewHub.Settings.RuntimeFolder));
        var text = File.Exists(path) ? ReadPreservingEncoding(path) : string.Empty;
        var updated = Dlss5RenoDxIni.PatchIniText(text, updates);
        var hadBom = File.Exists(path) && HasUtf8Bom(path);
        File.WriteAllText(path, updated, new UTF8Encoding(hadBom));
        _path = path;
    }

    /// <summary>
    /// Pure, line-preserving [RenoDX.DLSS5] patch. Exposed to the conf tests so
    /// the "only target keys" guarantee is checked without touching a user's
    /// ReShade.ini.
    /// </summary>
    internal static string PatchIniText(string text, IReadOnlyDictionary<string, string> updates)
    {
        if (updates.Count == 0)
        {
            return text;
        }

        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Split('\n').ToList();
        var sectionStart = -1;
        var sectionEnd = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var content = lines[i].TrimEnd('\r').Trim();
            if (sectionStart < 0)
            {
                if (content.Equals("[RenoDX.DLSS5]", StringComparison.OrdinalIgnoreCase))
                {
                    sectionStart = i;
                }
            }
            else if (content.StartsWith('[') && content.EndsWith(']'))
            {
                sectionEnd = i;
                break;
            }
        }

        if (sectionStart < 0)
        {
            if (text.Length > 0 && !text.EndsWith('\n'))
            {
                lines.Add(string.Empty);
            }
            lines[^1] = lines[^1].TrimEnd('\r');
            if (lines.Count > 0 && lines[^1].Length > 0)
            {
                lines.Add(string.Empty);
            }
            lines.Add("[RenoDX.DLSS5]" + newline.TrimEnd('\n'));
            foreach (var pair in updates)
            {
                lines.Add($"{pair.Key}={pair.Value}" + newline.TrimEnd('\n'));
            }
            return string.Join('\n', lines);
        }

        var remaining = new Dictionary<string, string>(updates, StringComparer.OrdinalIgnoreCase);
        for (var i = sectionStart + 1; i < sectionEnd && remaining.Count > 0; i++)
        {
            var content = lines[i].TrimEnd('\r');
            var equals = content.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }
            var key = content[..equals].Trim();
            if (!remaining.TryGetValue(key, out var value))
            {
                continue;
            }
            var carriage = lines[i].EndsWith('\r') ? "\r" : string.Empty;
            lines[i] = content[..(equals + 1)] + value + carriage;
            remaining.Remove(key);
        }

        var insertAt = sectionEnd;
        foreach (var pair in remaining)
        {
            var carriage = newline == "\r\n" ? "\r" : string.Empty;
            lines.Insert(insertAt++, $"{pair.Key}={pair.Value}{carriage}");
        }
        return string.Join('\n', lines);
    }

    internal static Dictionary<string, string> ParseSection(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inSection = false;
        foreach (var raw in text.Split('\n'))
        {
            var content = raw.TrimEnd('\r').Trim();
            if (content.StartsWith('[') && content.EndsWith(']'))
            {
                inSection = content.Equals("[RenoDX.DLSS5]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inSection || content.Length == 0 || content.StartsWith(';') || content.StartsWith('#'))
            {
                continue;
            }
            var equals = content.IndexOf('=');
            if (equals > 0)
            {
                result[content[..equals].Trim()] = content[(equals + 1)..].Trim();
            }
        }
        return result;
    }

    internal static string IniPath(string hostFolder) => Path.Combine(hostFolder, "ReShade.ini");

    private static string Format(double value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture);

    private static bool HasUtf8Bom(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[3];
        return stream.Read(head) == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
    }

    private static string ReadPreservingEncoding(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
    }
}
