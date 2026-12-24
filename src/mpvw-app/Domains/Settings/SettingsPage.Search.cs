using Microsoft.UI.Xaml;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.Settings.Shell;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    /// <summary>Each option's actual rendered location, rebuilt with the tree.</summary>
    private readonly Dictionary<string, SettingsSearchPath> _searchPaths =
        new(StringComparer.Ordinal);

    /// <summary>The one target a clicked search path asked the next page to reveal.</summary>
    private string? _pendingSearchRevealKey;

    /// <summary>
    /// Derives search paths from the rendered pages, never from a hard-coded
    /// caption. Designed pages use their real group model (including the
    /// diagnostics expander); classic fallback pages keep their real grouping.
    /// A page key that is not rendered stays non-navigable so search never
    /// claims it can locate a row that the page no longer shows.
    /// </summary>
    private void RebuildSearchPaths()
    {
        _searchPaths.Clear();
        var tree = Settings
            .GroupBy(option => option.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var visibleCategories = _displayedCategoryKeys.ToHashSet(StringComparer.Ordinal);
        var representedCategories = ScopedSettings()
            .Select(ScopeCategoryKey)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var categoryKey in representedCategories)
        {
            var categoryCaption = ScopeCategoryCaption(categoryKey);
            foreach (var page in BrowsePagesForCategory(categoryKey))
            {
                if (string.IsNullOrEmpty(page.Address))
                {
                    continue;
                }

                var leafRows = Settings
                    .Where(option => page.Keys.Contains(option.Key, StringComparer.Ordinal))
                    .ToList();
                var design = SettingsShellDesigns.DesignFor(page.GroupId);
                if (design is not null && design != SettingsShellDesigns.NavigationHome)
                {
                    var model = SettingsShellDesigns.BuildProjected(
                        design, tree, leafRows, [], CanResetOption, null, SourcePage, page.Caption);
                    if (model is not null)
                    {
                        var rendered = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var group in model.Groups)
                        {
                            foreach (var item in group.Items)
                            {
                                if (item.NavigationTag is not null || item.Setting is not { } setting
                                    || !rendered.Add(setting.Key))
                                {
                                    continue;
                                }

                                _searchPaths[setting.Key] = new SettingsSearchPath(
                                    categoryKey, categoryCaption,
                                    page.Address, SettingsBrowsePages.DetailParent(page.GroupId) is { } parent
                                        ? VideoPageCaption(parent) + " › " + page.Caption : page.Caption,
                                    group.Caption ?? string.Empty, group.IsExpander,
                                    CanNavigate: visibleCategories.Contains(categoryKey)
                                        && !setting.IsHiddenByUser
                                        && setting.IsVisible);
                            }
                        }

                        // A moved or user-hidden row is still a searchable
                        // Option (and stays directly editable in the result
                        // card), but the designed page cannot locate it.
                        foreach (var option in leafRows.Where(option => !rendered.Contains(option.Key)))
                        {
                            _searchPaths.TryAdd(option.Key, new SettingsSearchPath(
                                categoryKey, categoryCaption,
                                page.Address, page.Caption,
                                string.Empty, false, false));
                        }
                        continue;
                    }
                }

                // Classic fallback: user-created/runtime pages and the special
                // component-centre host. The classic list groups these by the
                // same helper, so the path reports exactly what it draws.
                foreach (var option in leafRows)
                {
                    if (option.IsHiddenByUser)
                    {
                        continue;
                    }

                    _searchPaths[option.Key] = new SettingsSearchPath(
                        categoryKey, categoryCaption,
                        page.Address, page.Caption,
                        BrowseContentGroupCaptionFor(option, categoryKey) ?? string.Empty,
                        false,
                        CanNavigate: visibleCategories.Contains(categoryKey)
                            && option.IsVisible
                            && page.Keys.Contains(option.Key, StringComparer.Ordinal));
                }
            }
        }
    }

    /// <summary>The path for one option, or a truthful category-only fallback.</summary>
    private SettingsSearchPath SearchPathFor(Option option)
    {
        if (_searchPaths.TryGetValue(option.Key, out var path))
        {
            return path;
        }

        var categoryKey = ScopeCategoryKey(option);
        return new SettingsSearchPath(
            categoryKey, ScopeCategoryCaption(categoryKey),
            string.Empty, string.Empty, string.Empty, false, false);
    }

    /// <summary>
    /// Returns ranked entries in one path group. Group order follows the best
    /// match; the path header points at the first (best ranked) row in it.
    /// </summary>
    private List<SettingsSearchResultGroup> BuildSearchGroups(string query)
    {
        var byKey = Settings
            .GroupBy(option => option.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        return SettingsSearch.BuildGroups(RankedSearchEntries(query))
            .Select(group => new SettingsSearchResultGroup(
                group.Path,
                group.Entries
                    .Select(entry => byKey.GetValueOrDefault(entry.Key))
                    .OfType<Option>()
                    .Where(option => option.IsVisible)
                    .ToList()))
            .Where(group => group.Options.Count > 0)
            .ToList();
    }

    /// <summary>
    /// A path caption was activated. The stored path is only a request: it is
    /// resolved again against the current real pages and checked to own the
    /// target key before search is cleared. Failure leaves the results intact.
    /// </summary>
    private void SearchPathRequested(SettingsSearchPath path, string targetKey)
    {
        if (_customizeMode || string.IsNullOrWhiteSpace(SearchBox?.Text))
        {
            return;
        }

        var page = SettingsSearch.ResolvePage(
            BrowsePagesForCategory(path.CategoryKey), path, targetKey);
        var option = Settings.FirstOrDefault(candidate =>
            string.Equals(candidate.Key, targetKey, StringComparison.Ordinal));
        if (page is null || option?.IsVisible is not true)
        {
            AppContext.AppLogger.Warn(
                "settings search: no live page target for '{Key}'", targetKey);
            return;
        }

        _pendingSearchRevealKey = targetKey;
        if (page.Keys.Contains(SettingsComponentCenter.PageKey, StringComparer.Ordinal))
        {
            // Only an exact request for a moved command opens its owning detail.
            // Ordinary component searches stay on the list and never run an action.
            var query = SettingsSearch.Canonical(SearchBox.Text);
            var moved = Settings.Any(row => SettingsComponentCenter.IsDlss5Moved(row.Key)
                && !row.IsHiddenByUser && (SettingsSearch.Canonical(row.Key) == query
                    || SettingsSearch.Canonical(row.Label) == query));
            ShowComponentCenter(focusDlss5: moved);
        }
        else
        {
            ShowBrowseLocation(path.CategoryKey, page.Address);
        }
        RevealPendingSearchTarget();
    }

    /// <summary>
    /// Brings the matched row into view on the destination. Designed pages
    /// expand the owning diagnostics block when needed inside the shared host;
    /// classic fallback pages scroll their live option list. The pending key is
    /// consumed once so an unrelated later rebuild cannot jump again.
    /// </summary>
    private void RevealPendingSearchTarget()
    {
        if (_pendingSearchRevealKey is not { Length: > 0 } key)
        {
            return;
        }

        _pendingSearchRevealKey = null;
        if (_shellHost is not null && ShellHost.Visibility == Visibility.Visible)
        {
            if (!_shellHost.RevealKey(key))
            {
                AppContext.AppLogger.Warn(
                    "settings search: designed page does not render '{Key}'", key);
            }
            return;
        }

        OptionsControl.ScrollToOption(key);
    }

    /// <summary>Same category scoping as CurrentCategoryRows, for any category.</summary>
    private List<Option> CategoryRowsFor(string categoryKey) => ScopedSettings()
        .Where(option => ScopeCategoryKey(option) == categoryKey)
        .GroupBy(BrowseSectionCaption)
        .SelectMany(group => group)
        .ToList();

    /// <summary>
    /// Browse pages for a category other than the selected one. This mirrors
    /// BrowsePages (layout order, custom folders, advanced/hidden flags and
    /// stable addresses) so search paths match what the real page will show
    /// without switching the navigation pane.
    /// </summary>
    private List<SettingsBrowsePage> BrowsePagesForCategory(string categoryKey)
    {
        var rows = CategoryRowsFor(categoryKey)
            .Where(option => !option.IsHiddenByUser)
            .Select(option =>
            {
                var advanced = IsAdvancedBrowseRow(option);
                var caption = BrowseSectionCaption(option) ?? categoryKey;
                var custom = HasCustomBrowseSection(option) || option.Type == OptionType.Components;
                var keepPage = custom
                    || (categoryKey == "desktop" && SettingsBrowsePages.DesktopGroupFor(option.Key) is null);
                return new SettingsBrowseRow(option.Key,
                    BrowseGroupId(option, caption, advanced, custom),
                    caption, advanced, keepPage, option.IsVisible);
            });

        // Same UI28 page order as BrowsePages: search paths must describe the
        // real card order even though they are built for unselected classes.
        rows = rows.OrderBy(row => SettingsTopNavigation.PageOrder(categoryKey, row.GroupId));
        var pages = SettingsBrowsePages.Build(rows);
        IncludeHomeNavigationPage(categoryKey, pages);
        return pages;
    }

    /// <summary>Classic-list content grouping for an arbitrary category.</summary>
    private string? BrowseContentGroupCaptionFor(Option option, string categoryKey)
    {
        if (HasCustomBrowseSection(option))
        {
            return option.Section;
        }

        var lang = AppContext.AppLang;
        if (categoryKey == "video"
            && SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId) is { } videoPage
            && SettingsBrowsePages.IsVideoPage(videoPage))
        {
            return VideoPageCaption(videoPage);
        }

        if (SettingsBrowsePages.GroupOverride(categoryKey, option.Key, option.SectionId) == "appearance")
        {
            return option.Key is "ControlBarLayout" or "PlayerStyle"
                ? lang.SettingsPlaybackControlsSection : lang.SettingsAppearanceGroup;
        }
        if (categoryKey == "network")
        {
            return SettingsBrowsePages.GroupOverride("network", option.Key, option.SectionId) switch
            {
                "cache" => option.Key.StartsWith("Demuxer", StringComparison.Ordinal)
                    || option.Key is "Mpv_demuxer_seekable_cache" or "Mpv_stream_buffer_size"
                        ? lang.SectionDemuxerBuffering : lang.SectionCache,
                _ => BrowseSectionCaption(option),
            };
        }
        return option.Section;
    }
}
