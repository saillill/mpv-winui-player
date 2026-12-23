using System;
using System.Collections.Generic;
using System.Linq;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// UI28 presentation projection. Stored source categories, option keys and
/// settings-layout.json keep their old meaning; only the in-memory view is
/// partitioned into the eleven top-level classes and re-labelled. Legacy
/// category/page addresses are normalized here as well.
/// </summary>
public sealed partial class SettingsPage
{
    private readonly Dictionary<string, string> _presentationCategoryByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _legacyCategoryByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _customSectionPresentation = new(StringComparer.Ordinal);

    /// <summary>UI-only remembered-category preference, outside the mpv config folder.</summary>
    private static string SettingsLastCategoryPath =>
        AppData.Current.ResolveLocalData("settings-navigation.txt");

    private void RememberLastCategory(string? categoryKey)
    {
        if (_customizeMode || string.IsNullOrWhiteSpace(categoryKey))
        {
            return;
        }

        var normalized = SettingsTopNavigation.NormalizeStoredCategoryKey(categoryKey);
        if (normalized is not null && _displayedCategoryKeys.Contains(normalized))
        {
            SettingsLastCategoryStore.TrySaveTo(SettingsLastCategoryPath, normalized);
        }
    }

    /// <summary>
    /// The old ScopeCategoryKey logic before the UI28 projection. Descriptor
    /// overrides win, exactly as before; localized captions are mapped back to
    /// their stable legacy category and program/window/input stay in the old
    /// merged desktop bucket. Custom top-level category ids pass through.
    /// </summary>
    private string BaseLegacyCategoryKey(Option option)
    {
        if (option.Descriptor?.CategoryOverride is { } overridden)
        {
            return SettingDescriptor.BrowseCategoryKey(overridden);
        }

        var key = SettingsSections.CategoryKeyFor(option.Category);
        if (key is null)
        {
            var custom = _layout.CustomCategories.FirstOrDefault(category =>
                string.Equals(category.DisplayFor(ActiveLanguageKey), option.Category, StringComparison.Ordinal));
            if (custom is not null)
            {
                return custom.Id;
            }
        }

        return key switch
        {
            "program" or "window" or "input" => "desktop",
            "screenshot" => "video",
            null => "tools",
            _ => key,
        };
    }

    private string LegacyScopeCategoryKey(Option option) =>
        _legacyCategoryByKey.TryGetValue(option.Key, out var legacy)
            ? legacy
            : BaseLegacyCategoryKey(option);

    private string? SourcePage(Option option) =>
        option.Key.StartsWith("Shortcut:", StringComparison.Ordinal)
            ? SettingsBrowsePages.ShortcutPageForGroup(option.ShortcutGroupKey)
            : SettingsTopNavigation.SourcePageFor(LegacyScopeCategoryKey(option), option.Key, option.SectionId);

    private void BuildPresentationCategoryMap(IReadOnlyList<Option> options)
    {
        _presentationCategoryByKey.Clear();
        _legacyCategoryByKey.Clear();
        _customSectionPresentation.Clear();

        var baseTop = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            var legacy = BaseLegacyCategoryKey(option);
            _legacyCategoryByKey[option.Key] = legacy;
            var page = option.Key.StartsWith("custom-section:", StringComparison.Ordinal)
                ? null
                : SettingsTopNavigation.PageForLegacy(legacy, option.Key, option.SectionId);
            var top = page is null ? null : SettingsTopNavigation.CategoryForPage(page);
            top ??= SettingsTopNavigation.CategoryForLegacy(legacy);
            baseTop[option.Key] = top ?? SettingsTopNavigation.GeneralCategory;
        }

        // A custom folder is one unit. New folders store their UI28 class key;
        // old folders store a legacy key. For an old folder choose the dominant
        // UI28 class of its actual member rows so the folder never splits or
        // disappears when the top-level map changed around it. An empty old
        // folder falls back to its legacy key's primary successor.
        foreach (var section in _layout.CustomSections)
        {
            var memberTargets = options
                .Where(option => string.Equals(option.SectionId, section.Id, StringComparison.Ordinal)
                    && !option.Key.StartsWith("custom-section:", StringComparison.Ordinal))
                .Select(option => baseTop[option.Key])
                .ToList();
            string target;
            if (memberTargets.Count > 0)
            {
                target = memberTargets
                    .Select((key, index) => (key, index))
                    .GroupBy(item => item.key, StringComparer.Ordinal)
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.Min(item => item.index))
                    .First().Key;
            }
            else
            {
                target = SettingsTopNavigation.NormalizeStoredCategoryKey(section.CategoryKey)
                    ?? SettingsTopNavigation.GeneralCategory;
            }

            _customSectionPresentation[section.Id] = target;
        }

        foreach (var option in options)
        {
            var top = baseTop[option.Key];
            if (option.SectionId is { } sectionId
                && _layout.FindSection(sectionId) is not null
                && _customSectionPresentation.TryGetValue(sectionId, out var sectionTop))
            {
                top = sectionTop;
            }

            _presentationCategoryByKey[option.Key] = top;
        }
    }

    /// <summary>The UI28 class that owns a custom folder after projection.</summary>
    private string? SectionPresentationCategory(string sectionId)
    {
        if (_customSectionPresentation.TryGetValue(sectionId, out var mapped))
        {
            return mapped;
        }

        var custom = _layout.FindSection(sectionId);
        return custom is null
            ? null
            : SettingsTopNavigation.NormalizeStoredCategoryKey(custom.CategoryKey);
    }
}
