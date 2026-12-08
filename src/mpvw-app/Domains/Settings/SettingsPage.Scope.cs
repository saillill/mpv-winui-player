using Microsoft.UI.Xaml;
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
    private IEnumerable<Option> ScopedSettings() => Settings;

    private string ScopeCategoryKey(Option option)
    {
        if (_layout.FindSection(option.SectionId ?? string.Empty) is { } custom)
        {
            return SettingDescriptor.BrowseCategoryKey(custom.CategoryKey);
        }

        if (option.Descriptor?.CategoryOverride is { } category)
        {
            return SettingDescriptor.BrowseCategoryKey(category);
        }

        var index = Categories.IndexOf(option.Category);
        var key = index >= 0 ? ActiveCategoryKeys[index] : CategoryKeys.FirstOrDefault(candidate =>
            string.Equals(SettingsSections.CategoryCaptionFor(candidate), option.Category, StringComparison.Ordinal));
        return key switch
        {
            "program" or "window" or "input" => "desktop",
            "screenshot" => "video",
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
            "desktop" => lang.SettingsDesktopCategory,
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
        var order = _layout.CategoryOrder.Concat(SettingDescriptor.BrowseCategoryOrder)
            .Concat(_layout.CustomCategories.Select(category => category.Id));
        return order.Select(SettingDescriptor.BrowseCategoryKey).Distinct(StringComparer.Ordinal)
            .Where(key => represented.Contains(key) && !_layout.HiddenCategories.Contains(key))
            .Select(key => (key, ScopeCategoryCaption(key)));
    }

    private IEnumerable<string> BrowseCategoryCaptions() =>
        BrowseCategories().Select(item => item.Caption);

    private List<Option> CurrentCategoryRows() => ScopedSettings()
        .Where(option => ScopeCategoryKey(option) == CurrentCategoryKey)
        .GroupBy(BrowseSectionCaption)
        .OrderBy(group => CurrentCategoryKey == "desktop" && _layout.SectionOrder.Count == 0
            ? DesktopSectionOrder(group.First()) : 1)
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
        if (option.Type == OptionType.Components) return lang.SectionComponents;
        if (ScopeCategoryKey(option) == "subtitles" && option.SectionId == "SectionSubtitlePosition")
            return lang.SectionSubtitlePosition;
        if (option.SectionId == "SectionScreenshotLocation")
        {
            return lang.SettingsGroupScreenshotLocation;
        }
        if (option.SectionId == "SectionScreenshotQuality")
        {
            return lang.SettingsGroupScreenshotQuality;
        }
        if (ScopeCategoryKey(option) == "network")
        {
            return SettingsBrowsePages.GroupOverride("network", option.Key, option.SectionId) switch
            {
                "cache" => lang.SectionGenStreamCache,
                "http" => lang.SectionNetworkHttp,
                "connection" => lang.SectionNetworkCurl,
                "stream" => lang.SectionGenStreamNetwork,
                _ => option.Section,
            };
        }
        // Checked before the advanced early-return below so the leaf keeps its own name.
        if (ScopeCategoryKey(option) == "video"
            && SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId)
                == SettingsBrowsePages.VideoFiltersShadersGroup)
        {
            return lang.SettingsFiltersShadersSection;
        }
        if (IsAdvancedBrowseRow(option))
        {
            return option.Section;
        }

        if (ScopeCategoryKey(option) == "desktop")
        {
            if (option.Key is "CurrentLanguage" or "CheckForUpdates") return lang.SettingsApplicationSection;
            if (SettingsBrowsePages.GroupOverride("desktop", option.Key, option.SectionId) == "appearance")
                return lang.SectionPlayerAppearance;
            if (option.Key == "InputIme") return lang.SectionGenInputBehavior;
            return option.SectionId switch
            {
                "SectionLibraryFolders" => lang.SectionLibraryFolders,
                "SectionPlayerAppearance" => lang.SectionPlayerAppearance,
                "SectionProgramLanguageLog" => lang.SettingsApplicationSection,
                _ => option.Section,
            };
        }

        return option.Descriptor?.CategoryOverride switch
        {
            "program" when option.SectionId == "SectionLibraryFolders" => option.Section,
            "program" => lang.SettingsApplicationSection,
            "playback" when option.Key is "ResumePlayback" or "SavePositionOnQuit" => lang.SettingsResumeSection,
            "playback" when option.Key == "EnableVideoPreview" => lang.SettingsSeekBarSection,
            "playback" when option.Key == "Speed" => lang.SectionPlayback,
            "playback" => lang.SettingsPlaybackOrderSection,
            "video" when option.Key == "Hwdec" => lang.SectionVideoDecode,
            // The rows keep their own stable sections; the leaf itself is this browse group.
            "video" when SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId)
                == SettingsBrowsePages.VideoFiltersShadersGroup => lang.SettingsFiltersShadersSection,
            "video" when option.Key == "Mpv_video_crop" => lang.SectionVideoGeometry,
            "video" => lang.SectionVideoImage,
            "audio" when option.Key is "AudioDelay" or "AudioPitchCorrection" or "Replaygain" => lang.SettingsAudioSyncSection,
            "audio" => lang.SectionAudioOutput,
            "subtitles" when option.Key is "SubDelay" or "Mpv_sub_speed" => lang.SettingsSubtitleSyncSection,
            "subtitles" when option.Key is "SubtitleLanguage" or "SubAuto" or "SubFilePaths" => lang.SectionSubtitleBehavior,
            "subtitles" => lang.SectionSubtitleStyle,
            "window" when option.Key == "ControlBarLayout" => lang.SettingsPlaybackControlsSection,
            "window" when option.Key is "AlwaysOnTop" or "WindowStartMaximized" or "WindowRememberSize" or "StartFullscreen" => lang.SectionWindowBehavior,
            "window" when option.Key == "InputIme" => lang.SectionGenInputBehavior,
            "osd" when option.Key == "TestOsdMessage" => lang.SectionOsdBehavior,
            "window" => lang.SectionPlayerAppearance,
            "shortcuts" => BrowseShortcutSection(option.Section),
            "tools" when option.Key is "EnableDebugLog" or "TestMpvCommandLog" => lang.SettingsDiagnosticsSection,
            "tools" => lang.SectionProgramConfig,
            _ => option.Section,
        };
    }

    private string? BrowseContentGroupCaption(Option option)
    {
        if (HasCustomBrowseSection(option)) return option.Section;
        var lang = AppContext.AppLang;

        // The 滤镜与着色器 leaf holds two content groups under one title, the
        // way the network groups divide cache, HTTP and connection: the RTX
        // rows under the NVIDIA section's caption and the shader chain under
        // the shader section's. Both keep their own stable section id, so a
        // stored layout still addresses them, and each row appears once.
        if (CurrentCategoryKey == "video"
            && SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId)
                == SettingsBrowsePages.VideoFiltersShadersGroup)
        {
            return NvidiaEnhanceKeys.Contains(option.Key)
                ? lang.SectionVideoFilters
                : lang.SectionGpuShaders;
        }

        if (SettingsBrowsePages.GroupOverride(CurrentCategoryKey, option.Key, option.SectionId) == "appearance")
        {
            return option.Key is "ControlBarLayout" or "PlayerStyle"
                ? lang.SettingsPlaybackControlsSection : lang.SettingsAppearanceGroup;
        }
        if (CurrentCategoryKey == "network")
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

    private static string BrowseShortcutSection(string? section)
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

    private void ApplyScopeLabels()
    {
        var lang = AppContext.AppLang;
        ResetButton.Content = lang.Reset;
        ToolTipService.SetToolTip(ResetButton, lang.ResetCurrentCategory);

        SettingsEmpty.Text = lang.SettingsNoMatchingOptions;
    }

    internal void ShowPlaybackDefaults() => ShowBrowseLocation("playback");

    internal void ShowComponentCenter() => ShowBrowseLocation("tools", "ComponentCenter");

    private void ShowBrowseLocation(string category, string? section = null)
    {
        _searchDebounceTimer.Stop();
        _pendingSearchQuery = string.Empty;
        if (SearchBox is { } search)
        {
            search.Text = string.Empty;
            search.IsSuggestionListOpen = false;
        }

        CategoryNav.SelectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>()
            .FirstOrDefault(item => Equals(item.Tag, category)) ?? CategoryNav.SelectedItem;
        _selectedSection = section;
        _browsingAdvanced = false;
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

        if (SettingsBrowsePages.Find(BrowsePages(), _selectedSection) is { } page)
        {
            Add($"{lang.Reset} {page.Caption}", rows.Where(o => page.Keys.Contains(o.Key)), page.Caption);
        }
        else if (_browsingAdvanced)
        {
            Add($"{lang.Reset} {lang.AdvancedSettings}", rows.Where(IsAdvancedBrowseRow), lang.AdvancedSettings);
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

    private static bool HasChangedShortcut(Option option) =>
        option.KeyCaptureEditable && option.KeyCaptureDefault is { } original
        && !string.Equals(option.Getter?.Invoke()?.ToString(), original, StringComparison.Ordinal);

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
            foreach (var shortcut in resettable.Where(HasChangedShortcut))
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
        SettingsEmpty.Visibility = options.Any(o => o.IsVisible)
            ? Visibility.Collapsed : Visibility.Visible;
    }
}
