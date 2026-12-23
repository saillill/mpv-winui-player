using System;
using System.Collections.Generic;
using System.Linq;
using mpv_winui.Lexicon.Language;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>One click-to-rebind row parsed from the live input.conf text.</summary>
internal sealed record ShortcutBindingRow(
    string Key,
    string Command,
    string Label,
    string? MenuSectionKey,
    int Occurrence)
{
    /// <summary>The purpose group used by the redesigned shortcut pages.</summary>
    internal string GroupKey => MenuSectionKey ?? "other";
}

internal enum ShortcutRebindResult
{
    NoChange,
    Updated,
}

/// <summary>
/// Pure parsing and rebinding rules for the shortcut editor. The settings page
/// owns file I/O and the observable Option objects; keeping the text transforms
/// here lets the conf suite drive custom, duplicate, unknown and conflict samples
/// without a window or the user's real input.conf.
/// </summary>
internal static class ShortcutBindingCatalog
{
    /// <summary>
    /// Recovers the stable numeric suffix of a Shortcut:N option key. The shared
    /// settings tree sorts rows by localized section captions, so dynamic pages
    /// use this original index instead of the tree's current row order.
    /// </summary>
    internal static int OriginalIndex(string optionKey)
    {
        const string prefix = "Shortcut:";
        return optionKey.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(optionKey.AsSpan(prefix.Length), out var index)
            ? index
            : int.MaxValue;
    }

    internal static List<ShortcutBindingRow> Parse(IEnumerable<string> lines)
    {
        var rows = new List<ShortcutBindingRow>();
        var occurrences = new Dictionary<(string Key, string Command), int>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var hash = line.IndexOf('#');
            var binding = (hash >= 0 ? line[..hash] : line).Trim();
            var comment = hash >= 0 ? line[hash..].TrimStart('#').Trim() : string.Empty;
            var parts = binding.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || parts[0].Contains('='))
            {
                continue;
            }

            var key = parts[0];
            var command = string.Join(' ', parts.Skip(1));
            var identity = (key, command);
            occurrences.TryGetValue(identity, out var occurrence);
            occurrences[identity] = occurrence + 1;

            // Menu-only rows use the "_" placeholder key or an "ignore" command
            // and are not real key bindings, so they do not belong in the list.
            if (key == "_" || string.Equals(command, "ignore", StringComparison.Ordinal))
            {
                continue;
            }

            var label = comment;
            string? menuSection = null;
            if (label.StartsWith("menu:", StringComparison.OrdinalIgnoreCase))
            {
                label = label["menu:".Length..].Trim();
                var stateHash = label.IndexOf('#');
                if (stateHash >= 0)
                {
                    label = label[..stateHash].Trim();
                }
                menuSection = SectionKey(label);

                // The group heading already carries the menu's top-level name.
                // Keep the remaining path so "Volume > Raise" still reads as a
                // specific action after the rows are grouped.
                var separator = label.IndexOf('>');
                if (separator >= 0 && separator < label.Length - 1)
                {
                    label = label[(separator + 1)..].Trim();
                }
            }
            else if (label.Length > 0)
            {
                // Non-menu rows use "#键描述 功能描述"; keep only the function
                // part so the row name is not bound to a key name.
                var space = label.IndexOf(' ');
                if (space > 0 && space < label.Length - 1)
                {
                    label = label[(space + 1)..].Trim();
                }
            }

            rows.Add(new ShortcutBindingRow(
                key, command, string.IsNullOrEmpty(label) ? command : label, menuSection, occurrence));
        }

        return rows;
    }

    /// <summary>Maps the first path segment of a "#menu:" comment to a shortcut group.</summary>
    internal static string SectionKey(string menuLabel)
    {
        var top = menuLabel;
        var gt = menuLabel.IndexOf('>');
        if (gt >= 0)
        {
            top = menuLabel[..gt].Trim();
        }

        return top switch
        {
            "播放" or "暂停" or "停止" or "播放列表" or "章节" or "版本" or "轨道" => "playback",
            "导航" => "navigation",
            "视频" => "video",
            "音频" => "audio",
            "字幕" => "subtitle",
            "速度" => "speed",
            "音量" => "volume",
            "滤镜与增强" => "filters",
            "工具" => "tools",
            "查看" => "view",
            "截屏" => "screenshot",
            _ => "other",
        };
    }

    internal static string SectionCaption(AppLang lang, string? key)
    {
        return key switch
        {
            "playback" => lang.ShortcutSectionPlayback,
            "navigation" => lang.ShortcutSectionNavigation,
            "video" => lang.ShortcutSectionVideo,
            "audio" => lang.ShortcutSectionAudio,
            "subtitle" => lang.ShortcutSectionSubtitle,
            "speed" => lang.ShortcutSectionSpeed,
            "volume" => lang.ShortcutSectionVolume,
            "filters" => lang.ShortcutSectionFilters,
            "tools" => lang.ShortcutSectionTools,
            "view" => lang.ShortcutSectionView,
            "screenshot" => lang.ShortcutSectionScreenshot,
            _ => lang.ShortcutSectionOther,
        };
    }

    /// <summary>
    /// Applies one captured key to a copy of the input lines. The row identity is
    /// key + command + occurrence, so duplicate lines for a key remain distinct
    /// rows. The last existing line for the new key is dropped so the file never
    /// keeps two bindings for it, and comments/whitespace on the edited line are
    /// preserved apart from the key token itself.
    /// </summary>
    internal static ShortcutRebindResult TryRebind(
        IReadOnlyList<string> lines,
        string oldKey,
        string oldCommand,
        int oldOccurrence,
        string newKey,
        out List<string> updated,
        out int newOccurrence)
    {
        updated = lines.ToList();
        newOccurrence = oldOccurrence;
        if (string.IsNullOrWhiteSpace(newKey) || newKey == oldKey)
        {
            return ShortcutRebindResult.NoChange;
        }

        var work = lines.ToList();
        var targetIndex = -1;
        var conflictIndex = -1;
        var matchingOldSeen = 0;
        for (var i = 0; i < work.Count; i++)
        {
            if (!TryParseBindingLine(work[i], out var lineKey, out var lineCommand))
            {
                continue;
            }

            // Match by identity (key + command), not by command alone:
            // the same command is often bound to several keys, and a
            // command-string match would rewrite the wrong row.
            if (lineKey == oldKey && lineCommand == oldCommand)
            {
                if (targetIndex < 0 && matchingOldSeen == oldOccurrence)
                {
                    targetIndex = i;
                }
                matchingOldSeen++;
            }
            if (lineKey == newKey)
            {
                conflictIndex = i;
            }
        }

        if (targetIndex < 0)
        {
            // The clicked row no longer exists verbatim (the file changed
            // outside the app); leave both the file and the in-memory key
            // untouched.
            return ShortcutRebindResult.NoChange;
        }

        // The rebind wins over whatever was already bound to the new key:
        // drop the conflicting row so input.conf never has two bindings
        // for the same key (mpv would let the last one win by line order).
        if (conflictIndex >= 0)
        {
            work.RemoveAt(conflictIndex);
            if (conflictIndex < targetIndex)
            {
                targetIndex--;
            }
        }

        var trimmed = work[targetIndex].Trim();
        var hash = trimmed.IndexOf('#');
        var bindingText = (hash >= 0 ? trimmed[..hash] : trimmed).Trim();
        var parts = bindingText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return ShortcutRebindResult.NoChange;
        }

        var firstToken = parts[0];
        var tokenIndex = work[targetIndex].IndexOf(firstToken, StringComparison.Ordinal);
        if (tokenIndex < 0)
        {
            return ShortcutRebindResult.NoChange;
        }

        work[targetIndex] = work[targetIndex][..tokenIndex] + newKey + work[targetIndex][(tokenIndex + firstToken.Length)..];
        newOccurrence = 0;
        for (var i = 0; i < targetIndex; i++)
        {
            if (TryParseBindingLine(work[i], out var priorKey, out var priorCommand)
                && priorKey == newKey && priorCommand == oldCommand)
            {
                newOccurrence++;
            }
        }
        updated = work;
        return ShortcutRebindResult.Updated;
    }

    /// <summary>Parses a key binding line into its key token and command text.</summary>
    internal static bool TryParseBindingLine(string line, out string key, out string command)
    {
        key = string.Empty;
        command = string.Empty;

        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith('#'))
        {
            return false;
        }

        var hash = trimmed.IndexOf('#');
        var bindingText = (hash >= 0 ? trimmed[..hash] : trimmed).Trim();
        var parts = bindingText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        key = parts[0];
        command = string.Join(' ', parts.Skip(1));
        return true;
    }
}
