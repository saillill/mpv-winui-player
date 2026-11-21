using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    private bool _scopeReady;

    private IEnumerable<Option> ScopedSettings() => Settings;

    private string ScopeCategoryKey(Option option)
    {
        if (_layout.FindSection(option.SectionId ?? string.Empty) is { } custom)
        {
            return custom.CategoryKey;
        }

        if (option.Descriptor?.BasicCategory is { } basic)
        {
            return basic;
        }

        var index = Categories.IndexOf(option.Category);
        var key = index >= 0 ? ActiveCategoryKeys[index] : CategoryKeys.FirstOrDefault(candidate =>
            string.Equals(SettingsSections.CategoryCaptionFor(candidate), option.Category, StringComparison.Ordinal));
        return key switch
        {
            "input" or "osd" => "window",
            "network" => "playback",
            null => "tools",
            _ => key,
        };
    }

    private string ScopeCategoryCaption(string key)
    {
        var lang = AppContext.AppLang;
        var original = CategoryCaptionForKey(key);
        if (original is not null && original != SettingsSections.CategoryCaptionFor(key))
        {
            return original;
        }

        return key switch
        {
            "program" => lang.SettingsBasicGeneral,
            "audio" => lang.SettingsBasicAudio,
            "video" => lang.SettingsBasicVideo,
            "subtitles" => lang.SettingsCategorySubtitles,
            "window" => lang.SettingsWindowCategory,
            _ => original ?? key,
        };
    }

    private IEnumerable<(string Key, string Caption)> BrowseCategories()
    {
        if (_customizeMode)
        {
            return ActiveCategoryKeys.Zip(Categories);
        }

        var represented = ScopedSettings().Select(ScopeCategoryKey).ToHashSet(StringComparer.Ordinal);
        var order = _layout.CategoryOrder.Concat(SettingDescriptor.BasicCategories)
            .Concat(_layout.CustomCategories.Select(category => category.Id));
        return order.Distinct(StringComparer.Ordinal)
            .Where(key => represented.Contains(key) && !_layout.HiddenCategories.Contains(key))
            .Select(key => (key, ScopeCategoryCaption(key)));
    }

    private IEnumerable<string> BrowseCategoryCaptions() =>
        BrowseCategories().Select(item => item.Caption);

    private List<Option> CurrentCategoryRows() => ScopedSettings()
        .Where(option => ScopeCategoryKey(option) == CurrentCategoryKey)
        .GroupBy(BrowseSectionCaption)
        .OrderBy(group => CurrentCategoryKey == "program" && _layout.SectionOrder.Count == 0
            && group.Key == AppContext.AppLang.SectionLibraryFolders ? 0 : 1)
        .SelectMany(group => group).ToList();

    private string? BrowseSectionCaption(Option option)
    {
        if (_customizeMode || option.IsCustomSection
            || _layout.Entries.TryGetValue(option.Key, out var entry)
                && entry.SectionId is { } id && SettingsSections.CaptionFor(id) is not null
            || option.SectionId is { } sectionId && _layout.Entries.ContainsKey(SectionEntryKey(sectionId)))
        {
            return option.Section;
        }

        var lang = AppContext.AppLang;
        return option.Descriptor?.BasicCategory switch
        {
            "program" when option.SectionId == "SectionLibraryFolders" => option.Section,
            "program" => lang.SettingsApplicationSection,
            "playback" when option.Key is "ResumePlayback" or "SavePositionOnQuit" => lang.SettingsResumeSection,
            "playback" when option.Key == "EnableVideoPreview" => lang.SettingsSeekBarSection,
            "playback" when option.Key == "Speed" => lang.SectionPlayback,
            "playback" => lang.SettingsPlaybackOrderSection,
            "video" when option.Key == "Hwdec" => lang.SectionVideoDecode,
            "video" when option.Key is "GlslShaders" or "GlslShadersAppend" => lang.SectionVideoFilters,
            "video" => lang.SectionVideoImage,
            "audio" when option.Key is "AudioDelay" or "AudioPitchCorrection" or "Replaygain" => lang.SettingsAudioSyncSection,
            "audio" => lang.SectionAudioOutput,
            "subtitles" when option.Key == "SubDelay" => lang.SettingsSubtitleSyncSection,
            "subtitles" when option.Key is "SubtitleLanguage" or "SubAuto" or "SubFilePaths" => lang.SectionSubtitleBehavior,
            "subtitles" => lang.SectionSubtitleStyle,
            "window" when option.Key == "ControlBarLayout" => lang.SettingsPlaybackControlsSection,
            "window" when option.Key is "AlwaysOnTop" or "WindowStartMaximized" or "WindowRememberSize" or "StartFullscreen" => lang.SectionWindowBehavior,
            "window" => lang.SectionPlayerAppearance,
            "shortcuts" => BasicShortcutSection(option.Section),
            "tools" when option.Key == "EnableDebugLog" => lang.SettingsDiagnosticsSection,
            "tools" => lang.SectionProgramConfig,
            _ => option.Section,
        };
    }

    private static string BasicShortcutSection(string? section)
    {
        var lang = AppContext.AppLang;
        if (section == lang.ShortcutSectionPlayback || section == lang.ShortcutSectionNavigation
            || section == lang.ShortcutSectionSpeed || section == lang.ShortcutSectionVolume)
        {
            return lang.ShortcutSectionPlayback;
        }
        return section == lang.ShortcutSectionVideo || section == lang.ShortcutSectionAudio
            || section == lang.ShortcutSectionSubtitle || section == lang.ShortcutSectionFilters
            ? lang.SettingsShortcutMediaGroup
            : lang.ShortcutSectionTools;
    }

    private IEnumerable<Option> ApplyModifiedFilter(IEnumerable<Option> rows)
    {
        if (ModifiedOnlySwitch.IsOn)
        {
            return rows.Where(option => option.IsVisible && IsModified(option));
        }
        return rows;
    }

    private static bool IsModified(Option option)
    {
        if (option.KeyCaptureEditable && option.KeyCaptureDefault is { } original)
        {
            return !string.Equals(option.Getter?.Invoke()?.ToString(), original, StringComparison.Ordinal);
        }

        return AppContext.AppSetting.IsModified(option.Key);
    }

    private void OnSettingCommitted(Option option)
    {
        if (ModifiedOnlySwitch.IsOn && !_customizeMode)
        {
            DispatcherQueue.TryEnqueue(UpdateOptions);
        }
    }

    private void ApplyScopeLabels()
    {
        var lang = AppContext.AppLang;
        ModifiedOnlySwitch.OnContent = lang.SettingsModifiedOnly;
        ModifiedOnlySwitch.OffContent = lang.SettingsModifiedOnly;
        AutomationProperties.SetName(ModifiedOnlySwitch, lang.SettingsModifiedOnly);
        ToolTipService.SetToolTip(ModifiedOnlySwitch, lang.SettingsModifiedOnly);
        AdvancedSettingsExpander.Header = lang.SettingsAdvancedMpv;
        ResetButton.Content = lang.Reset;
        ToolTipService.SetToolTip(ResetButton, lang.ResetCurrentCategory);
        ScopeHint.Text = lang.SettingsDefaultsScopeHint;
        SettingsEmpty.Text = lang.SettingsNoMatchingOptions;
    }

    private Visibility AdvancedRowsVisibility(bool expanded) =>
        expanded ? Visibility.Visible : Visibility.Collapsed;

    private void ModifiedOnly_Toggled(object sender, RoutedEventArgs e)
    {
        if (_scopeReady)
        {
            UpdateOptions();
        }
    }

    internal void ShowPlaybackDefaults()
    {
        _selectedSection = null;
        _searchDebounceTimer.Stop();
        if (SearchBox is { } search)
        {
            search.Text = string.Empty;
            search.IsSuggestionListOpen = false;
        }

        ModifiedOnlySwitch.IsOn = false;
        CategoryNav.SelectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>()
            .FirstOrDefault(item => Equals(item.Tag, "playback")) ?? CategoryNav.SelectedItem;
        UpdateOptions();
    }

    private void ResetSections_Opening(object sender, object args)
    {
        if (sender is not MenuFlyout menu)
        {
            return;
        }

        menu.Items.Clear();
        var rows = CurrentCategoryRows();
        var lang = AppContext.AppLang;
        void Add(string caption, IEnumerable<Option> scope, string label)
        {
            var targets = scope.ToList();
            if (!targets.Any(CanResetOption))
            {
                return;
            }

            var item = new MenuFlyoutItem { Text = caption };
            item.Click += async (_, _) => await ResetOptionsAsync(targets, label);
            menu.Items.Add(item);
        }

        if (_selectedSection is { } section)
        {
            Add($"{lang.Reset} {section}", rows.Where(o => o.Section == section), section);
        }
        else
        {
            Add(lang.ResetCurrentCategory, rows, CurrentCategory ?? string.Empty);
            foreach (var group in rows.GroupBy(BrowseSectionCaption).Where(group => !string.IsNullOrWhiteSpace(group.Key)))
            {
                Add($"{lang.Reset} {group.Key}", group, group.Key!);
            }
        }
    }

    private static bool CanResetOption(Option option) =>
        option.KeyCaptureEditable && option.KeyCaptureReset is not null
        || AppContext.AppSetting.IsStoredProperty(option.Key) && !IsOverriddenByConfigFile(option.Key);

    private async System.Threading.Tasks.Task ResetOptionsAsync(List<Option> options, string label)
    {
        var lang = AppContext.AppLang;
        try
        {
            var dialog = new ContentDialog
            {
                Title = $"{lang.Reset} {label}",
                Content = lang.SettingsResetConfirm,
                XamlRoot = XamlRoot,
                PrimaryButtonText = lang.Reset,
                CloseButtonText = lang.Cancel,
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            var resettable = options.Where(CanResetOption).ToList();
            var keys = resettable.Where(option => !option.KeyCaptureEditable)
                .Select(option => option.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var shortcut in resettable.Where(option => option.KeyCaptureEditable && IsModified(option)))
            {
                shortcut.KeyCaptureReset?.Invoke(shortcut);
            }
            AppContext.AppSetting.ResetKeys(keys);
            ApplyAfterReset(keys);
            await AppContext.WriteManagedMpvConfig();
            RebuildLocalizedContent();
            ShowResetStatus(lang.SettingsResetDone);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "reset settings section failed");
        }
    }

    private void ShowScopedOptions(List<Option> options)
    {
        OptionsControl.OptionList = options;
        SettingsEmpty.Visibility = options.Any(o => o.IsVisible) || AdvancedSettingsExpander.Visibility == Visibility.Visible
            ? Visibility.Collapsed : Visibility.Visible;
    }
}
