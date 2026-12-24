using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace mpv_winui.Domains.SettingsModel;

/// <summary>Stable ids shared by the home page, the shell sidebar and settings.</summary>
internal static class HomeNavigationIds
{
    internal const string Watched = "watched";
    internal const string Listened = "listened";
    internal const string OpenFile = "open-file";
    internal const string OpenFolder = "open-folder";
    internal const string OpenUrl = "open-url";
    internal const string Home = "home";
    internal const string Music = "music";
    internal const string Videos = "videos";
    internal const string Queue = "queue";
    internal const string Playlists = "playlists";

    internal static readonly string[] HomeSections = [Watched, Listened];
    internal static readonly string[] QuickActions = [OpenFile, OpenFolder, OpenUrl];
    internal static readonly string[] NavigationItems = [Home, Music, Videos, Queue, Playlists];
}

internal sealed record HomeSectionPreference(
    string Id,
    bool Visible = true,
    int Rows = 0,
    string Source = HomeNavigationPreferences.LocalSource,
    JsonObject? Extra = null);

internal sealed record HomeQuickActionPreference(
    string Id,
    bool Visible = true,
    JsonObject? Extra = null);

internal sealed record HomeNavigationItemPreference(
    string Id,
    bool Visible = true,
    JsonObject? Extra = null);

/// <summary>
/// Versioned home and navigation preferences. The type is pure BCL so the same
/// normalization rules run in the app, settings UI and the configuration tests.
///
/// Unknown ids and unknown JSON fields are retained on read/save. That keeps a
/// newer build's entries from being erased merely because this build does not
/// render them yet. "Restore defaults" is the one operation that intentionally
/// drops them.
/// </summary>
internal sealed record HomeNavigationPreferences(
    int Version,
    IReadOnlyList<HomeSectionPreference> HomeSections,
    IReadOnlyList<HomeQuickActionPreference> QuickActions,
    IReadOnlyList<HomeNavigationItemPreference> NavigationItems,
    JsonObject? AdditionalData = null)
{
    internal const int CurrentVersion = 1;
    internal const int MaxSectionRows = 6;
    internal const string LocalSource = "local";
    internal const string AllSources = "all";
    internal const string RemoteSourcePrefix = "remote:";

    private static readonly HashSet<string> SectionFields =
        new HashSet<string>(new[] { "id", "visible", "rows", "source" }, StringComparer.Ordinal);
    private static readonly HashSet<string> ActionFields =
        new HashSet<string>(new[] { "id", "visible" }, StringComparer.Ordinal);
    private static readonly HashSet<string> TopLevelFields =
        new HashSet<string>(new[] { "version", "homeSections", "quickActions", "navigationItems" }, StringComparer.Ordinal);

    internal static HomeNavigationPreferences CreateDefault()
    {
        var sections = HomeNavigationIds.HomeSections
            .Select(id => new HomeSectionPreference(id, true, 0, LocalSource))
            .ToList();
        var actions = HomeNavigationIds.QuickActions
            .Select(id => new HomeQuickActionPreference(id, true))
            .ToList();
        var navigation = HomeNavigationIds.NavigationItems
            .Select(id => new HomeNavigationItemPreference(id, true))
            .ToList();
        return new HomeNavigationPreferences(CurrentVersion, sections, actions, navigation, null);
    }

    internal static HomeNavigationPreferences Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return CreateDefault();
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject root)
            {
                return CreateDefault();
            }

            var sections = ReadObjects(root, "homeSections")
                .Select(item => new HomeSectionPreference(
                    ReadString(item, "id") ?? string.Empty,
                    ReadBool(item, "visible", true),
                    ReadInt(item, "rows", 0),
                    ReadString(item, "source") ?? LocalSource,
                    CloneExcept(item, SectionFields)))
                .ToList();

            var actions = ReadObjects(root, "quickActions")
                .Select(item => new HomeQuickActionPreference(
                    ReadString(item, "id") ?? string.Empty,
                    ReadBool(item, "visible", true),
                    CloneExcept(item, ActionFields)))
                .ToList();

            var navigation = ReadObjects(root, "navigationItems")
                .Select(item => new HomeNavigationItemPreference(
                    ReadString(item, "id") ?? string.Empty,
                    ReadBool(item, "visible", true),
                    CloneExcept(item, ActionFields)))
                .ToList();

            return new HomeNavigationPreferences(
                CurrentVersion,
                sections,
                actions,
                navigation,
                CloneExcept(root, TopLevelFields)).Normalize();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException
            or FormatException or OverflowException or ArgumentException)
        {
            return CreateDefault();
        }
    }

    /// <summary>Repairs malformed values, removes duplicate known ids and restores required rows.</summary>
    internal HomeNavigationPreferences Normalize()
    {
        var sections = NormalizeSections(HomeSections);
        var actions = NormalizeActions(QuickActions);
        var navigation = NormalizeNavigation(NavigationItems);
        return this with
        {
            Version = CurrentVersion,
            HomeSections = sections,
            QuickActions = actions,
            NavigationItems = navigation,
        };
    }

    private static List<HomeSectionPreference> NormalizeSections(
        IReadOnlyList<HomeSectionPreference>? stored)
    {
        var result = new List<HomeSectionPreference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in stored ?? [])
        {
            if (raw is null)
            {
                continue;
            }

            var id = (raw.Id ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                continue;
            }

            var known = HomeNavigationIds.HomeSections.FirstOrDefault(
                candidate => string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase));
            if (known is not null)
            {
                id = known;
            }

            if (!seen.Add(id))
            {
                continue;
            }

            var rows = Math.Clamp(raw.Rows, 0, MaxSectionRows);
            var source = known is null
                ? raw.Source ?? LocalSource
                : HomeNavigationPolicy.NormalizeSource(raw.Source);
            result.Add(raw with { Id = id, Rows = rows, Source = source });
        }

        foreach (var id in HomeNavigationIds.HomeSections)
        {
            if (seen.Add(id))
            {
                result.Add(new HomeSectionPreference(id, true, 0, LocalSource));
            }
        }

        return result;
    }

    private static List<HomeQuickActionPreference> NormalizeActions(
        IReadOnlyList<HomeQuickActionPreference>? stored)
    {
        var result = new List<HomeQuickActionPreference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in stored ?? [])
        {
            if (raw is null)
            {
                continue;
            }

            var id = (raw.Id ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                continue;
            }

            var known = HomeNavigationIds.QuickActions.FirstOrDefault(
                candidate => string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase));
            if (known is not null)
            {
                id = known;
            }

            if (seen.Add(id))
            {
                result.Add(raw with { Id = id });
            }
        }

        foreach (var id in HomeNavigationIds.QuickActions)
        {
            if (seen.Add(id))
            {
                result.Add(new HomeQuickActionPreference(id, true));
            }
        }

        return result;
    }

    private static List<HomeNavigationItemPreference> NormalizeNavigation(
        IReadOnlyList<HomeNavigationItemPreference>? stored)
    {
        var result = new List<HomeNavigationItemPreference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in stored ?? [])
        {
            if (raw is null)
            {
                continue;
            }

            var id = (raw.Id ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                continue;
            }

            var known = HomeNavigationIds.NavigationItems.FirstOrDefault(
                candidate => string.Equals(candidate, id, StringComparison.OrdinalIgnoreCase));
            if (known is not null)
            {
                id = known;
            }

            if (seen.Add(id))
            {
                result.Add(raw with { Id = id });
            }
        }

        foreach (var id in HomeNavigationIds.NavigationItems)
        {
            if (seen.Add(id))
            {
                result.Add(new HomeNavigationItemPreference(id, true));
            }
        }

        for (var index = 0; index < result.Count; index++)
        {
            if (string.Equals(result[index].Id, HomeNavigationIds.Home, StringComparison.Ordinal))
            {
                result[index] = result[index] with { Visible = true };
            }
        }

        return result;
    }

    internal HomeNavigationPreferences SetHomeSectionVisible(string id, bool visible)
    {
        var normalized = Normalize();
        var list = normalized.HomeSections.ToList();
        var index = FindKnown(list, HomeNavigationIds.HomeSections, id, item => item.Id);
        if (index < 0)
        {
            return normalized;
        }

        list[index] = list[index] with { Visible = visible };
        return normalized with { HomeSections = list };
    }

    internal HomeNavigationPreferences SetHomeSectionRows(string id, int rows)
    {
        var normalized = Normalize();
        var list = normalized.HomeSections.ToList();
        var index = FindKnown(list, HomeNavigationIds.HomeSections, id, item => item.Id);
        if (index < 0)
        {
            return normalized;
        }

        list[index] = list[index] with { Rows = Math.Clamp(rows, 0, MaxSectionRows) };
        return normalized with { HomeSections = list };
    }

    internal HomeNavigationPreferences SetHomeSectionSource(string id, string source)
    {
        var normalized = Normalize();
        var list = normalized.HomeSections.ToList();
        var index = FindKnown(list, HomeNavigationIds.HomeSections, id, item => item.Id);
        if (index < 0)
        {
            return normalized;
        }

        list[index] = list[index] with { Source = HomeNavigationPolicy.NormalizeSource(source) };
        return normalized with { HomeSections = list };
    }

    internal HomeNavigationPreferences MoveHomeSection(string id, int delta)
    {
        var normalized = Normalize();
        return normalized with
        {
            HomeSections = MoveKnown(normalized.HomeSections, HomeNavigationIds.HomeSections, id, delta, item => item.Id),
        };
    }

    internal HomeNavigationPreferences SetQuickActionVisible(string id, bool visible)
    {
        var normalized = Normalize();
        var list = normalized.QuickActions.ToList();
        var index = FindKnown(list, HomeNavigationIds.QuickActions, id, item => item.Id);
        if (index < 0)
        {
            return normalized;
        }

        list[index] = list[index] with { Visible = visible };
        return normalized with { QuickActions = list };
    }

    internal HomeNavigationPreferences MoveQuickAction(string id, int delta)
    {
        var normalized = Normalize();
        return normalized with
        {
            QuickActions = MoveKnown(normalized.QuickActions, HomeNavigationIds.QuickActions, id, delta, item => item.Id),
        };
    }

    internal HomeNavigationPreferences SetNavigationVisible(string id, bool visible)
    {
        var normalized = Normalize();
        if (string.Equals(id, HomeNavigationIds.Home, StringComparison.Ordinal))
        {
            return normalized;
        }

        var list = normalized.NavigationItems.ToList();
        var index = FindKnown(list, HomeNavigationIds.NavigationItems, id, item => item.Id);
        if (index < 0)
        {
            return normalized;
        }

        list[index] = list[index] with { Visible = visible };
        return normalized with { NavigationItems = list };
    }

    internal HomeNavigationPreferences MoveNavigationItem(string id, int delta)
    {
        var normalized = Normalize();
        return normalized with
        {
            NavigationItems = MoveKnown(
                normalized.NavigationItems, HomeNavigationIds.NavigationItems, id, delta, item => item.Id),
        };
    }

    internal string Serialize()
    {
        var normalized = Normalize();
        var root = new JsonObject
        {
            ["version"] = CurrentVersion,
        };

        var sections = new JsonArray();
        foreach (var item in normalized.HomeSections)
        {
            var node = new JsonObject
            {
                ["id"] = item.Id,
                ["visible"] = item.Visible,
                ["rows"] = item.Rows,
                ["source"] = item.Source,
            };
            CopyExtra(node, item.Extra);
            sections.Add((JsonNode)node);
        }

        root["homeSections"] = sections;

        var actions = new JsonArray();
        foreach (var item in normalized.QuickActions)
        {
            var node = new JsonObject
            {
                ["id"] = item.Id,
                ["visible"] = item.Visible,
            };
            CopyExtra(node, item.Extra);
            actions.Add((JsonNode)node);
        }

        root["quickActions"] = actions;

        var navigation = new JsonArray();
        foreach (var item in normalized.NavigationItems)
        {
            var node = new JsonObject
            {
                ["id"] = item.Id,
                ["visible"] = item.Visible,
            };
            CopyExtra(node, item.Extra);
            navigation.Add((JsonNode)node);
        }

        root["navigationItems"] = navigation;
        CopyExtra(root, normalized.AdditionalData);
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static int FindKnown<T>(
        IReadOnlyList<T> list,
        string[] knownIds,
        string id,
        Func<T, string> idOf)
    {
        var index = 0;
        foreach (var item in list)
        {
            if (knownIds.Contains(idOf(item), StringComparer.Ordinal)
                && string.Equals(idOf(item), id, StringComparison.Ordinal))
            {
                return index;
            }

            index++;
        }

        return -1;
    }

    private static List<T> MoveKnown<T>(
        IReadOnlyList<T> source,
        string[] knownIds,
        string id,
        int delta,
        Func<T, string> idOf)
    {
        var list = source.ToList();
        var slots = new List<int>();
        for (var index = 0; index < list.Count; index++)
        {
            if (knownIds.Contains(idOf(list[index]), StringComparer.Ordinal))
            {
                slots.Add(index);
            }
        }

        var position = slots.FindIndex(index =>
            string.Equals(idOf(list[index]), id, StringComparison.Ordinal));
        if (position < 0)
        {
            return list;
        }

        var target = position + delta;
        if (target < 0 || target >= slots.Count)
        {
            return list;
        }

        var first = slots[position];
        var second = slots[target];
        (list[first], list[second]) = (list[second], list[first]);
        return list;
    }

    private static IEnumerable<JsonObject> ReadObjects(JsonObject root, string property)
    {
        if (root[property] is not JsonArray array)
        {
            yield break;
        }

        foreach (var node in array)
        {
            if (node is JsonObject item)
            {
                yield return item;
            }
        }
    }

    private static string? ReadString(JsonObject item, string property) =>
        item[property] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool ReadBool(JsonObject item, string property, bool fallback) =>
        item[property] is JsonValue value && value.TryGetValue<bool>(out var parsed) ? parsed : fallback;

    private static int ReadInt(JsonObject item, string property, int fallback) =>
        item[property] is JsonValue value && value.TryGetValue<int>(out var parsed) ? parsed : fallback;

    private static JsonObject? CloneExcept(JsonObject source, HashSet<string> known)
    {
        JsonObject? result = null;
        foreach (var pair in source)
        {
            if (known.Contains(pair.Key))
            {
                continue;
            }

            result ??= new JsonObject();
            result[pair.Key] = pair.Value?.DeepClone();
        }

        return result;
    }

    private static void CopyExtra(JsonObject target, JsonObject? extra)
    {
        if (extra is null)
        {
            return;
        }

        foreach (var pair in extra)
        {
            if (!target.ContainsKey(pair.Key))
            {
                target[pair.Key] = pair.Value?.DeepClone();
            }
        }
    }
}

/// <summary>Pure home filtering and responsive helpers shared by the page and tests.</summary>
internal static class HomeNavigationPolicy
{
    internal static string NormalizeSource(string? source)
    {
        if (string.Equals(source, HomeNavigationPreferences.LocalSource, StringComparison.OrdinalIgnoreCase))
        {
            return HomeNavigationPreferences.LocalSource;
        }

        if (string.Equals(source, HomeNavigationPreferences.AllSources, StringComparison.OrdinalIgnoreCase))
        {
            return HomeNavigationPreferences.AllSources;
        }

        return TryGetRemoteSourceId(source, out var id)
            ? SourceForRemote(id)
            : HomeNavigationPreferences.LocalSource;
    }

    internal static bool TryGetRemoteSourceId(string? source, out Guid id)
    {
        id = Guid.Empty;
        if (string.IsNullOrWhiteSpace(source)
            || !source.StartsWith(HomeNavigationPreferences.RemoteSourcePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var text = source[HomeNavigationPreferences.RemoteSourcePrefix.Length..];
        return Guid.TryParse(text, out id) && id != Guid.Empty;
    }

    internal static string SourceForRemote(Guid id) =>
        HomeNavigationPreferences.RemoteSourcePrefix + id.ToString("D");

    /// <summary>
    /// A section filters the combined candidate pool. A specific remote source
    /// never falls back to local or to another source when it is missing.
    /// </summary>
    internal static bool MatchesSource(Guid remoteSourceId, bool isRemoteSource, string? source)
    {
        source = NormalizeSource(source);
        if (string.Equals(source, HomeNavigationPreferences.LocalSource, StringComparison.Ordinal))
        {
            return remoteSourceId == Guid.Empty && !isRemoteSource;
        }

        if (string.Equals(source, HomeNavigationPreferences.AllSources, StringComparison.Ordinal))
        {
            return true;
        }

        return TryGetRemoteSourceId(source, out var id) && remoteSourceId == id;
    }

    internal static bool IsListened(bool isRemote, bool isVideo, bool isAudioByPath) =>
        isRemote ? !isVideo : isAudioByPath;

    /// <summary>Zero means all rows; no width information also means no cap yet.</summary>
    internal static int TakeCount(int rows, int columns, int total)
    {
        if (total <= 0)
        {
            return 0;
        }

        if (rows <= 0 || columns <= 0)
        {
            return total;
        }

        return Math.Min(total, rows * columns);
    }
}