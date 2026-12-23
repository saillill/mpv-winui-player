using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Dlss5;

/// <summary>Pure line-preserving patch/read helpers for [RenoDX.DLSS5].</summary>
internal static class Dlss5RenoDxIni
{
    internal static string PatchIniText(string text, IReadOnlyDictionary<string, string> updates)
    {
        if (updates.Count == 0) return text;
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Split('\n').ToList();
        var sectionStart = -1;
        var sectionEnd = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var content = lines[i].TrimEnd('\r').Trim();
            if (sectionStart < 0)
            {
                if (content.Equals("[RenoDX.DLSS5]", StringComparison.OrdinalIgnoreCase)) sectionStart = i;
            }
            else if (content.StartsWith('[') && content.EndsWith(']'))
            {
                sectionEnd = i;
                break;
            }
        }
        if (sectionStart < 0)
        {
            if (text.Length > 0 && !text.EndsWith('\n')) lines.Add(string.Empty);
            lines[^1] = lines[^1].TrimEnd('\r');
            lines.Add("[RenoDX.DLSS5]" + newline.TrimEnd('\n'));
            foreach (var pair in updates) lines.Add($"{pair.Key}={pair.Value}" + newline.TrimEnd('\n'));
            return string.Join('\n', lines);
        }
        var remaining = new Dictionary<string, string>(updates, StringComparer.OrdinalIgnoreCase);
        for (var i = sectionStart + 1; i < sectionEnd && remaining.Count > 0; i++)
        {
            var content = lines[i].TrimEnd('\r');
            var equals = content.IndexOf('=');
            if (equals <= 0) continue;
            var key = content[..equals].Trim();
            if (!remaining.TryGetValue(key, out var value)) continue;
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
            if (!inSection || content.Length == 0 || content.StartsWith(';') || content.StartsWith('#')) continue;
            var equals = content.IndexOf('=');
            if (equals > 0) result[content[..equals].Trim()] = content[(equals + 1)..].Trim();
        }
        return result;
    }
}
