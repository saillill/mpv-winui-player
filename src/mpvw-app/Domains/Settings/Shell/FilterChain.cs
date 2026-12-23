using mpv_winui.Domains.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// The value of <c>glsl-shaders</c> as a list of entries.
///
/// <para>The stored form is one string: absolute paths or mpv aliases joined by
/// ';', with a leading '!' on an entry the user switched off. That is exactly
/// what <c>MpvSettings</c> builds and what the classic editor parses, so this
/// type does not invent a second format -- it reproduces the same split, and a
/// round trip has to return the identical string for an untouched list.</para>
///
/// <para>An entry whose path matches nothing in the component catalog is kept
/// and shown by its file name. Dropping it would silently delete part of a
/// user's chain the first time this page was opened, which is the failure mode
/// a redesigned list must not introduce.</para>
/// </summary>
internal sealed class FilterChainEntry
{
    internal FilterChainEntry(string path, bool enabled)
    {
        Path = path;
        Enabled = enabled;
    }

    /// <summary>The entry's path exactly as stored (no '!' prefix).</summary>
    internal string Path { get; set; }

    internal bool Enabled { get; set; }

    /// <summary>Library preset this path belongs to, when one claims it.</summary>
    internal string? PresetId { get; set; }

    internal string? ComponentId { get; set; }

    /// <summary>Canonical position of this path inside its preset, or -1.</summary>
    internal int PresetIndex { get; set; } = -1;
}

/// <summary>Parses and writes the chain string.</summary>
internal static class FilterChain
{
    /// <summary>Same separator the classic editor and MpvSettings use.</summary>
    internal const char Separator = ';';

    internal static List<FilterChainEntry> Parse(string? value)
    {
        var entries = new List<FilterChainEntry>();
        if (string.IsNullOrWhiteSpace(value))
        {
            return entries;
        }

        foreach (var part in value.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith('!'))
            {
                if (part.Length > 1)
                {
                    entries.Add(new FilterChainEntry(part[1..], false));
                }
            }
            else
            {
                entries.Add(new FilterChainEntry(part, true));
            }
        }

        return entries;
    }

    internal static string Serialize(IEnumerable<FilterChainEntry> entries) =>
        string.Join(Separator, entries.Select(entry => (entry.Enabled ? string.Empty : "!") + entry.Path));
}

/// <summary>
/// One thing the add dialog can offer: a library preset (its files, in the
/// preset's own order) or a path the user picked.
/// </summary>
internal sealed record FilterCatalogEntry(
    string Category,
    string Name,
    string Description,
    bool Available,
    string? UnavailableReason,
    string? ComponentId,
    string? PresetId,
    IReadOnlyList<string> Files)
{
    /// <summary>True when the whole preset is already in the chain.</summary>
    internal bool IsAdded(IReadOnlyCollection<string> chain) =>
        Files.Count > 0 && Files.All(file => chain.Contains(file, StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// The real filter library: the shader components in the component catalog,
/// their presets, and nothing invented.
///
/// <para>A preset is only offered when its component is installed and every one
/// of its files is present on disk. Offering a path mpv cannot open would put a
/// broken entry in the chain that the user has to find and delete by hand, and
/// offering a download this app has no authorization to perform is exactly what
/// the design rules forbid -- so an unavailable preset says why and points at the
/// existing component centre.</para>
/// </summary>
internal static class FilterLibrary
{
    internal static async System.Threading.Tasks.Task<IReadOnlyList<FilterCatalogEntry>> CollectAsync()
    {
        var entries = new List<FilterCatalogEntry>();
        try
        {
            await AppContext.Components.EnsureLoadedAsync();
            var rows = await AppContext.Components.GetRowsAsync();
            foreach (var row in rows.Where(row => ComponentAdapters.IsShader(row.Definition)))
            {
                var installed = row.Inspection.Status == ComponentInstallStatus.Installed;
                foreach (var preset in ComponentAdapters.GetPresets(row.Definition.Adapter))
                {
                    var files = new List<string>();
                    var complete = installed;
                    foreach (var file in preset.Files)
                    {
                        try
                        {
                            var path = AppContext.Components.Manager.GetInstalledPath(row.Definition.Id, file);
                            if (!System.IO.File.Exists(path))
                            {
                                complete = false;
                                break;
                            }
                            files.Add(path);
                        }
                        catch (Exception)
                        {
                            // Not installed, or the receipt does not list that
                            // file: the preset cannot be added, and the reason is
                            // the component's state, not an error worth showing.
                            complete = false;
                            break;
                        }
                    }

                    entries.Add(new FilterCatalogEntry(
                        Category: row.Definition.Name,
                        Name: preset.Name,
                        Description: preset.Description,
                        Available: complete && files.Count == preset.Files.Count,
                        UnavailableReason: complete ? null : AppContext.AppLang.FiltersAddNeedsComponent,
                        ComponentId: row.Definition.Id,
                        PresetId: preset.Id,
                        Files: complete ? files : []));
                }
            }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "filter library could not be read");
        }

        return entries;
    }

    /// <summary>
    /// Matches a chain entry against the library, so a row can show a readable
    /// name instead of a 90 character path. Returns null for a path no preset
    /// claims, which is the normal case for a shader the user wrote themselves.
    /// </summary>
    internal static (FilterCatalogEntry Preset, int Index)? Match(
        IReadOnlyList<FilterCatalogEntry> library, string path)
    {
        foreach (var preset in library)
        {
            for (var index = 0; index < preset.Files.Count; index++)
            {
                if (string.Equals(
                    preset.Files[index].Replace('/', '\\'),
                    path.Replace('/', '\\'),
                    StringComparison.OrdinalIgnoreCase))
                {
                    return (preset, index);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Re-orders one preset's entries into the preset's own order, leaving every
    /// other entry where it is.
    ///
    /// A shader chain is a pipeline: the clamping pass has to run before the
    /// upscalers, and the preset declares that order. This is what the row menu's
    /// reset restores -- a single file has no "previous value" to go back to, but
    /// its position does.
    /// </summary>
    internal static bool RestorePresetOrder(
        IReadOnlyList<FilterCatalogEntry> library, List<FilterChainEntry> entries, string? presetId)
    {
        if (presetId is null)
        {
            return false;
        }

        var preset = library.FirstOrDefault(item => item.PresetId == presetId);
        if (preset is null || preset.Files.Count == 0)
        {
            return false;
        }

        var positions = entries
            .Select((entry, index) => (entry, index))
            .Where(pair => string.Equals(pair.entry.PresetId, presetId, StringComparison.Ordinal))
            .ToList();
        if (positions.Count == 0)
        {
            return false;
        }

        var ordered = positions
            .OrderBy(pair => pair.entry.PresetIndex < 0 ? int.MaxValue : pair.entry.PresetIndex)
            .ToList();
        for (var index = 0; index < positions.Count; index++)
        {
            var target = positions[index].index;
            entries[target] = ordered[index].entry;
        }

        return true;
    }
}
