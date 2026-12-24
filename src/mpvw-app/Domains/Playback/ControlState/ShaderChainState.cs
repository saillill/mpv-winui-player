using System;
using System.Collections.Generic;
using System.IO;

namespace mpv_winui.Domains.Playback;

/// <summary>One entry of mpv's glsl-shaders chain.</summary>
internal readonly record struct ShaderChainEntry(string Path, bool Enabled);

/// <summary>
/// The value of mpv's <c>glsl-shaders</c> list as the runtime reports it: paths
/// joined with <c>;</c>, where a leading <c>!</c> marks a disabled entry.
///
/// <para>The settings page owns the stored chain. The quick panel reads the
/// live chain and toggles one entry file-locally, so every other entry — a
/// hand-written shader, a path the component catalogue never shipped, a
/// duplicate — must round-trip unchanged and in its original position.</para>
/// </summary>
internal sealed class ShaderChainSnapshot
{
    public static ShaderChainSnapshot Empty { get; } = new([]);

    private ShaderChainSnapshot(IReadOnlyList<ShaderChainEntry> entries) => Entries = entries;

    public IReadOnlyList<ShaderChainEntry> Entries { get; }

    public int Count => Entries.Count;

    internal static ShaderChainSnapshot FromEntries(IEnumerable<ShaderChainEntry> entries)
    {
        var list = new List<ShaderChainEntry>();
        foreach (var entry in entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Path) && list.Count < 4096) list.Add(entry);
        }

        return list.Count == 0 ? Empty : new ShaderChainSnapshot(list);
    }

    public static ShaderChainSnapshot Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        var entries = new List<ShaderChainEntry>();
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith('!'))
            {
                if (part.Length > 1)
                {
                    entries.Add(new ShaderChainEntry(part[1..], false));
                }
            }
            else
            {
                entries.Add(new ShaderChainEntry(part, true));
            }
        }

        return entries.Count == 0 ? Empty : new ShaderChainSnapshot(entries);
    }

    public string Compose()
    {
        var parts = new string[Entries.Count];
        for (var i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i];
            parts[i] = (entry.Enabled ? string.Empty : "!") + entry.Path;
        }

        return string.Join(";", parts);
    }

    public ShaderChainSnapshot WithEnabled(int index, bool enabled)
    {
        if (index < 0 || index >= Entries.Count)
        {
            return this;
        }

        var next = new List<ShaderChainEntry>(Entries.Count);
        for (var i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i];
            next.Add(i == index ? entry with { Enabled = enabled } : entry);
        }

        return new ShaderChainSnapshot(next);
    }

    /// <summary>Value comparison: paths, order, duplicates and enabled flags all matter.</summary>
    public bool SameEntries(ShaderChainSnapshot other)
    {
        if (Entries.Count != other.Entries.Count)
        {
            return false;
        }

        for (var i = 0; i < Entries.Count; i++)
        {
            if (Entries[i] != other.Entries[i])
            {
                return false;
            }
        }

        return true;
    }

    public static string DisplayName(string path)
    {
        try
        {
            var name = Path.GetFileName(path.Replace('/', '\\'));
            return string.IsNullOrWhiteSpace(name) ? path : name;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }
}
