using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>
/// The real location of one search hit: the localized category, the detail
/// page address and caption, and the rendered group caption. <see cref="CanNavigate"/>
/// is true only when the option was found in an actually rendered host, so a
/// moved or user-hidden row can still be edited directly without pretending its
/// old detail page can reveal it.
/// </summary>
internal sealed record SettingsSearchPath(
    string CategoryKey,
    string CategoryCaption,
    string PageAddress,
    string PageCaption,
    string GroupCaption = "",
    bool GroupIsExpander = false,
    bool CanNavigate = false)
{
    /// <summary>The path parts without empty or consecutive repeated captions.</summary>
    internal IReadOnlyList<string> Parts
    {
        get
        {
            var parts = new List<string>(3);
            foreach (var part in new[] { CategoryCaption, PageCaption, GroupCaption })
            {
                if (string.IsNullOrWhiteSpace(part))
                {
                    continue;
                }

                if (parts.Count > 0
                    && string.Equals(parts[^1], part, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                parts.Add(part.Trim());
            }

            return parts;
        }
    }

    /// <summary>Short, truthful breadcrumb-like label for a result group.</summary>
    internal string DisplayText => string.Join(" › ", Parts);
}

/// <summary>
/// One option's searchable text, split into named fields so ranking can prefer
/// names over incidental mentions. It deliberately contains no getter, stored
/// value, credential, or live provider result: only authored labels and static
/// choice declarations enter the index.
/// </summary>
internal sealed class OptionSearchEntry
{
    public required string Key { get; init; }
    public string Label { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string MpvName { get; init; } = string.Empty;
    public SettingsSearchPath Path { get; init; } = new("", "", "", "", "", false, false);
    public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Values { get; init; } = Array.Empty<string>();
    public int Order { get; init; }
}

/// <summary>One path group of ranked search matches.</summary>
internal sealed record SettingsSearchGroup(
    SettingsSearchPath Path,
    IReadOnlyList<OptionSearchEntry> Entries);

/// <summary>
/// Pure search ranking and grouping. The page builds the entries from the real
/// option tree and rendered page models; this class only decides what matches,
/// what wins, and which hits share one truthful path.
/// </summary>
internal static class SettingsSearch
{
    internal const int RankLabelExact = 0;
    internal const int RankLabelPrefix = 1;
    internal const int RankLabelContains = 2;
    internal const int RankMpvExact = 3;
    internal const int RankMpvName = 4;
    internal const int RankKeyExact = 5;
    internal const int RankKeyContains = 6;
    internal const int RankPageExact = 7;
    internal const int RankPageContains = 8;
    internal const int RankGroupExact = 9;
    internal const int RankGroupContains = 10;
    internal const int RankCategoryExact = 11;
    internal const int RankCategoryContains = 12;
    internal const int RankAliasExact = 13;
    internal const int RankAliasContains = 14;
    internal const int RankDescription = 15;
    internal const int RankValues = 16;
    internal const int RankFuzzy = 17;
    internal const int RankNone = int.MaxValue;

    /// <summary>
    /// Lower is better. Labels dominate the tiers; identity (mpv name, raw key)
    /// comes next; location and aliases follow; description, static choices and
    /// the last-resort subsequence match are deliberately weaker.
    /// </summary>
    internal static readonly int[] OrderedRanks =
    [
        RankLabelExact, RankLabelPrefix, RankLabelContains,
        RankMpvExact, RankMpvName, RankKeyExact, RankKeyContains,
        RankPageExact, RankPageContains, RankGroupExact, RankGroupContains,
        RankCategoryExact, RankCategoryContains, RankAliasExact, RankAliasContains,
        RankDescription, RankValues, RankFuzzy,
    ];

    internal static int Rank(string? query, OptionSearchEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var normalized = Canonical(query);
        return normalized.Length == 0 ? RankNone : RankCanonical(normalized, entry);
    }

    private static int RankCanonical(string query, OptionSearchEntry entry)
    {
        var label = Canonical(entry.Label);
        if (label.Length > 0)
        {
            if (string.Equals(label, query, StringComparison.Ordinal))
            {
                return RankLabelExact;
            }
            if (label.StartsWith(query, StringComparison.Ordinal))
            {
                return RankLabelPrefix;
            }
            if (label.Contains(query, StringComparison.Ordinal))
            {
                return RankLabelContains;
            }
        }

        var mpv = Canonical(entry.MpvName);
        if (mpv.Length > 0)
        {
            if (string.Equals(mpv, query, StringComparison.Ordinal))
            {
                return RankMpvExact;
            }
            if (mpv.Contains(query, StringComparison.Ordinal))
            {
                return RankMpvName;
            }
        }

        var key = Canonical(entry.Key);
        if (key.Length > 0)
        {
            if (string.Equals(key, query, StringComparison.Ordinal))
            {
                return RankKeyExact;
            }
            if (key.Contains(query, StringComparison.Ordinal))
            {
                return RankKeyContains;
            }
        }

        var page = Canonical(entry.Path.PageCaption);
        if (page.Length > 0)
        {
            if (string.Equals(page, query, StringComparison.Ordinal))
            {
                return RankPageExact;
            }
            if (page.Contains(query, StringComparison.Ordinal))
            {
                return RankPageContains;
            }
        }

        var group = Canonical(entry.Path.GroupCaption);
        if (group.Length > 0)
        {
            if (string.Equals(group, query, StringComparison.Ordinal))
            {
                return RankGroupExact;
            }
            if (group.Contains(query, StringComparison.Ordinal))
            {
                return RankGroupContains;
            }
        }

        var category = Canonical(entry.Path.CategoryCaption);
        if (category.Length > 0)
        {
            if (string.Equals(category, query, StringComparison.Ordinal))
            {
                return RankCategoryExact;
            }
            if (category.Contains(query, StringComparison.Ordinal))
            {
                return RankCategoryContains;
            }
        }

        var aliasContains = false;
        foreach (var alias in entry.Aliases)
        {
            var normalizedAlias = Canonical(alias);
            if (normalizedAlias.Length == 0)
            {
                continue;
            }
            if (string.Equals(normalizedAlias, query, StringComparison.Ordinal))
            {
                return RankAliasExact;
            }
            aliasContains |= normalizedAlias.Contains(query, StringComparison.Ordinal);
        }

        if (aliasContains)
        {
            return RankAliasContains;
        }

        if (Canonical(entry.Description).Contains(query, StringComparison.Ordinal))
        {
            return RankDescription;
        }

        if (entry.Values.Any(value =>
                Canonical(value).Contains(query, StringComparison.Ordinal)))
        {
            return RankValues;
        }

        // Abbreviations only match within a name. Joining paths, help and choice
        // lists let one unrelated word match hundreds of expensive live editors.
        return ContainsSubsequence(query, label) || ContainsSubsequence(query, mpv)
            || ContainsSubsequence(query, key) || ContainsSubsequence(query, page)
            || ContainsSubsequence(query, group) || ContainsSubsequence(query, category)
            ? RankFuzzy : RankNone;
    }

    /// <summary>
    /// Deduplicates by stable option key (best rank wins), then sorts by rank
    /// and source order. The same per-key index is what keeps one option from
    /// appearing twice when its label is also its page caption.
    /// </summary>
    internal static List<OptionSearchEntry> Search(
        IEnumerable<OptionSearchEntry> entries, string? query)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var normalized = Canonical(query);
        if (normalized.Length == 0)
        {
            return [];
        }

        var best = new Dictionary<string, (OptionSearchEntry Entry, int Rank)>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (string.IsNullOrEmpty(entry.Key))
            {
                continue;
            }

            var rank = RankCanonical(normalized, entry);
            if (rank == RankNone)
            {
                continue;
            }

            if (!best.TryGetValue(entry.Key, out var current)
                || rank < current.Rank
                || rank == current.Rank && entry.Order < current.Entry.Order)
            {
                best[entry.Key] = (entry, rank);
            }
        }

        var literal = best.Values.Any(hit => hit.Rank != RankFuzzy);
        return best.Values
            .Where(hit => !literal || hit.Rank != RankFuzzy)
            .OrderBy(candidate => candidate.Rank)
            .ThenBy(candidate => candidate.Entry.Order)
            .ThenBy(candidate => candidate.Entry.Key, StringComparer.Ordinal)
            .Select(candidate => candidate.Entry)
            .ToList();
    }

    /// <summary>
    /// Keeps the ranked sequence inside one path contiguous so a path caption
    /// appears once; group order follows the best match in each group.
    /// </summary>
    internal static List<SettingsSearchGroup> BuildGroups(IEnumerable<OptionSearchEntry> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        var orderedPaths = new List<SettingsSearchPath>();
        var buckets = new Dictionary<SettingsSearchPath, List<OptionSearchEntry>>();
        foreach (var entry in matches)
        {
            if (!buckets.TryGetValue(entry.Path, out var bucket))
            {
                orderedPaths.Add(entry.Path);
                bucket = [];
                buckets[entry.Path] = bucket;
            }
            bucket.Add(entry);
        }

        return orderedPaths
            .Select(path => new SettingsSearchGroup(path, buckets[path]))
            .ToList();
    }

    /// <summary>
    /// Re-resolves a clicked path against the live page list. A path is only a
    /// destination when it is marked locatable, its stable address resolves to
    /// a real page, and that page actually owns the target option key.
    /// </summary>
    internal static SettingsBrowsePage? ResolvePage(
        IReadOnlyList<SettingsBrowsePage> pages,
        SettingsSearchPath path,
        string? targetKey)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(path);
        if (!path.CanNavigate
            || string.IsNullOrWhiteSpace(path.PageAddress)
            || string.IsNullOrWhiteSpace(targetKey))
        {
            return null;
        }

        var page = SettingsRouting.PageFor(pages, path.PageAddress);
        return page is not null
            && page.Keys.Contains(targetKey, StringComparer.Ordinal)
            ? page
            : null;
    }

    internal static string Canonical(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var separatorPending = false;
        foreach (var ch in text.Trim())
        {
            if (IsSeparator(ch))
            {
                separatorPending = builder.Length > 0;
                continue;
            }

            if (separatorPending)
            {
                if (builder[^1] != '-')
                {
                    builder.Append('-');
                }
                separatorPending = false;
            }
            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString().Trim('-');
    }

    private static bool IsSeparator(char ch) =>
        char.IsWhiteSpace(ch)
        || ch is '-' or '_' or '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212';

    private static bool ContainsSubsequence(string query, string target)
    {
        var targetIndex = 0;
        foreach (var queryChar in query)
        {
            var matched = false;
            while (targetIndex < target.Length)
            {
                if (target[targetIndex] == queryChar)
                {
                    targetIndex++;
                    matched = true;
                    break;
                }
                targetIndex++;
            }
            if (!matched)
            {
                return false;
            }
        }
        return true;
    }
}
