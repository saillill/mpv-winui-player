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
    private bool _resetDialogOpen;

    // DLSS runtime commands are exposed by the component entry, never twice as raw actions.
    private IEnumerable<Option> ScopedSettings() => _customizeMode ? Settings
        : Settings.Where(option => !SettingsComponentCenter.IsDlss5Moved(option.Key));

    private string ScopeCategoryKey(Option option)
    {
        if (_presentationCategoryByKey.TryGetValue(option.Key, out var presentation))
        {
            return presentation;
        }

        var legacy = LegacyScopeCategoryKey(option);
        return SettingsTopNavigation.CategoryForLegacy(legacy) ?? legacy;
    }

    private string ScopeCategoryCaption(string key) =>
        CategoryCaptionForKey(key) ?? key;

    private IEnumerable<(string Key, string Caption)> BrowseCategories()
    {
        if (_customizeMode)
        {
            return ActiveCategoryKeys.Zip(Categories);
        }

        // The rebuild already applied UI28 defaults and any stored/layout
        // compatibility projection. Reading that result keeps every surface
        // (sidebar, tree, search categories) on one order.
        return _displayedCategoryKeys
            .Select(key => (key, CategoryCaptionForKey(key) ?? key));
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
        if (option.Type == OptionType.Components) return lang.SettingsComponentCenterTitle;
        var legacy = LegacyScopeCategoryKey(option);

        if (!HasCustomBrowseSection(option)
            && SettingsTopNavigation.PageForLegacy(legacy, option.Key, option.SectionId) is { } page)
        {
            var meta = SettingsTopNavigationText.NewPageMeta(page);
            if (meta.Caption.Length > 0) return meta.Caption;
            if (SettingsBrowsePages.IsVideoPage(page)) return VideoPageCaption(page);
        }
        if (legacy == "shortcuts" && !HasCustomBrowseSection(option)) return lang.BrowseBindings;

        // The playback/audio/subtitle detail pages are semantic collections,
        // not their old sections. Their stable ids own the caption used by the
        // overview card, breadcrumb, reset menu and navigation history.
        if (SettingsBrowsePages.SemanticGroupFor(legacy, option.Key) is { } semantic
            && SettingsSemanticText.Caption(semantic) is { Length: > 0 } semanticCaption)
        {
            return semanticCaption;
        }
        if (legacy == "subtitles" && option.SectionId == "SectionSubtitlePosition")
            return lang.SectionSubtitlePosition;
        if (option.SectionId == "SectionScreenshotLocation")
        {
            return lang.SettingsGroupScreenshotLocation;
        }
        if (option.SectionId == "SectionScreenshotQuality")
        {
            return lang.SettingsGroupScreenshotQuality;
        }
        if (legacy == "network")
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
        if (legacy == "video"
            && SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId) is { } videoPage
            && SettingsBrowsePages.IsVideoPage(videoPage))
        {
            return VideoPageCaption(videoPage);
        }
        if (IsAdvancedBrowseRow(option))
        {
            return option.Section;
        }

        if (legacy == "desktop")
        {
            if (SettingsBrowsePages.DesktopPageFor(
                    SettingsBrowsePages.GroupOverride("desktop", option.Key, option.SectionId)) is { } desktopPage)
            {
                return SettingsDesktopText.Caption(desktopPage.Id);
            }
            if (option.Key is "CurrentLanguage" or "CheckForUpdates") return lang.SettingsApplicationSection;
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

    /// <summary>
    /// The caption of one video page.
    ///
    /// <para>The pages are not sections: the RTX switches and the DLSS 5 rows both
    /// live in <c>SectionVideoFilters</c> and the shader chain in
    /// <c>SectionGpuShaders</c>, which is what a stored layout and the row
    /// grouping key on. The page they are now split across needs its own name, and
    /// it is the name the breadcrumb, the section card and the designed page title
    /// all read -- from the one table in
    /// <see cref="SettingsBrowsePages.VideoPages"/>.</para>
    /// </summary>
    private static string VideoPageCaption(string group) => VideoPageText.Caption(group);

    private string? BrowseContentGroupCaption(Option option)
    {
        if (HasCustomBrowseSection(option)) return option.Section;
        var lang = AppContext.AppLang;

        // Each video page is one subject now, so its rows are not split again
        // inside the page: the designed pages group them, and the classic list
        // would otherwise print a caption for every row family the leaf used to
        // mix. The page caption is the same one the breadcrumb shows.
        if (CurrentCategoryKey == "video"
            && SettingsBrowsePages.GroupOverride("video", option.Key, option.SectionId) is { } videoPage
            && SettingsBrowsePages.IsVideoPage(videoPage))
        {
            return VideoPageCaption(videoPage);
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
        AutomationProperties.SetName(PageMenuButton, lang.ShellMoreActions);
        ToolTipService.SetToolTip(PageMenuButton, lang.ShellMoreActions);

        SettingsEmpty.Text = lang.SettingsNoMatchingOptions;
    }

    internal void ShowPlaybackDefaults() => ShowBrowseLocation("playback");

    /// <summary>Opens the existing DLSS 5 detail directly, for the playback panel's gear.</summary>
    internal void ShowDlss5Detail() => ShowBrowseLocation("video", SettingsBrowsePages.VideoDlss5Group);

    /// <summary>Opens the existing filters-and-shaders page, for the quick panel's manage button.</summary>
    internal void ShowFilterShaders() => ShowBrowseLocation("video", SettingsBrowsePages.VideoFiltersShadersGroup);

    /// <summary>Opens the music category for the music page's right-click entry.</summary>
    internal void ShowMusicSettings() => ShowBrowseLocation(SettingsTopNavigation.MusicCategory);

    /// <summary>
    /// Opens the existing component centre. <paramref name="focusDlss5"/> is
    /// true only for the DLSS 5 detail's navigation card; a normal open (the
    /// player's menu, the shader dialog) leaves the page exactly where the user
    /// left it.
    /// </summary>
    internal void ShowComponentCenter(bool focusDlss5 = false)
    {
        var centre = Settings.FirstOrDefault(option =>
            string.Equals(option.Key, SettingsComponentCenter.PageKey, StringComparison.Ordinal));
        if (centre is not null)
        {
            centre.PendingComponentCenterFocus = SettingsComponentCenter.FocusId(focusDlss5);
        }

        ShowBrowseLocation(SettingsTopNavigation.ComponentsCategory, SettingsTopNavigation.ComponentsPage);
        OptionsControl.WithRowControl<ComponentCenterControl>(
            SettingsComponentCenter.PageKey,
            control => control.ApplyPendingFocus());
    }

    /// <summary>
    /// Drops a focus request that has not been consumed yet. Called whenever the
    /// page leaves the component centre, so a Back before the first layout pass
    /// cannot make a later normal open jump to the DLSS 5 entry.
    /// </summary>
    private void ClearComponentCenterFocusRequest()
    {
        Settings.FirstOrDefault(option =>
            string.Equals(option.Key, SettingsComponentCenter.PageKey, StringComparison.Ordinal))
            ?.PendingComponentCenterFocus = null;
    }

    private void ShowBrowseLocation(string category, string? section = null)
    {
        // External callers and old history use pre-UI28 category/page keys.
        // Normalize those without changing any stored address; UI28 callers
        // already pass a top-level key and still get their live page's owner.
        (category, section) = SettingsTopNavigation.ResolveRoute(category, section);
        _searchDebounceTimer.Stop();
        _pendingSearchQuery = string.Empty;
        if (SearchBox is { } search)
        {
            search.Text = string.Empty;
            search.IsSuggestionListOpen = false;
        }

        var target = CategoryNav.MenuItems.OfType<NavigationViewItem>()
            .FirstOrDefault(item => Equals(item.Tag, category)) ?? CategoryNav.SelectedItem;
        if (target is not null)
        {
            // Picking the category programmatically would otherwise run the
            // SelectionChanged branch, which clears the section and rebuilds the
            // page once before this method sets it. That produced two history
            // entries and made Back land on the category overview instead of the
            // page the user came from.
            if (SettingsBrowsePages.ChangesCategory(_browseCategoryKey, category))
            {
                _programmaticCategory = category;
                try
                {
                    CategoryNav.SelectedItem = target;
                }
                finally
                {
                    _programmaticCategory = null;
                }
            }
            else
            {
                CategoryNav.SelectedItem = target;
            }
        }

        _selectedSection = section;
        _browsingAdvanced = false;
        UpdateOptions();
        RememberLastCategory(category);
    }

    private void ResetSections_Opening(object sender, object args)
    {
        if (sender is not MenuFlyout menu)
        {
            return;
        }

        menu.Items.Clear();
        AddResetItems(menu.Items);
    }

    /// <summary>
    /// Fills a menu with the reset scopes the current location allows: the page
    /// itself (when one is open), the advanced branch, or the category plus its
    /// sections. Shared by the page menu and the footer's reset flyout so the two
    /// cannot drift into offering different scopes.
    /// </summary>
    private void AddResetItems(IList<MenuFlyoutItemBase> items)
    {
        var rows = CurrentCategoryRows();
        var lang = AppContext.AppLang;
        var blocked = _customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text);
        var scopes = SettingsResetScopes.Build(
            rows,
            BrowsePages(),
            _selectedSection,
            _browsingAdvanced,
            CurrentCategory,
            option => option.Key,
            BrowseSectionCaption,
            IsAdvancedBrowseRow,
            blocked,
            lang.Reset,
            lang.ResetCurrentCategory,
            lang.AdvancedSettings,
            CanResetOption);

        foreach (var scope in scopes)
        {
            var targets = scope.Targets.ToList();
            var item = new MenuFlyoutItem { Text = scope.Caption };
            item.Click += async (_, _) => await ResetOptionsAsync(targets, scope.Label);
            items.Add(item);
        }

        if (blocked || _selectedSection is null || !DesignedPageShowing || _shellHost is null) return;
        var pageKeys = scopes.SelectMany(scope => scope.Targets).Select(row => row.Key)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var group in _shellHost.CurrentGroups)
        {
            if (string.IsNullOrWhiteSpace(group.Caption)) continue;
            var targets = group.Items.Where(item => item.NavigationTag is null)
                .Select(item => item.Setting).OfType<Option>()
                .Where(row => pageKeys.Contains(row.Key) && row.IsVisible && CanResetOption(row))
                .ToList();
            if (targets.Count == 0 || targets.Count == pageKeys.Count) continue;
            var item = new MenuFlyoutItem { Text = $"{lang.Reset} {group.Caption}" };
            item.Click += async (_, _) => await ResetOptionsAsync(targets, group.Caption);
            items.Add(item);
        }
    }

    private static SettingsResetDecision ResetDecisionFor(Option option) => new(
        option.Key,
        option.Type == OptionType.Action,
        AppContext.AppSetting.IsStoredProperty(option.Key),
        IsOverriddenByConfigFile(option.Key),
        option.KeyCaptureEditable,
        option.KeyCaptureReset is not null,
        !string.IsNullOrWhiteSpace(option.KeyCaptureDefault));

    private static bool CanResetOption(Option option) =>
        SettingsResetPolicy.CanReset(ResetDecisionFor(option));

    private static bool HasChangedShortcut(Option option) =>
        option.KeyCaptureEditable && option.KeyCaptureDefault is { } original
        && !string.Equals(option.Getter?.Invoke()?.ToString(), original, StringComparison.Ordinal);

    private async System.Threading.Tasks.Task<ContentDialogResult> ShowResetDialogAsync(
        ContentDialog dialog)
    {
        if (_resetDialogOpen || _customizeDialogOpen || _shaderDialogOpen)
        {
            return ContentDialogResult.None;
        }

        // DefaultButton selects the Enter action. Explicit focus also protects keyboard users.
        dialog.Opened += (sender, _) =>
        {
            if (sender.FindName("CloseButton") is Button cancel) cancel.Focus(FocusState.Programmatic);
        };
        _resetDialogOpen = true;
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            _resetDialogOpen = false;
        }
    }

    private async System.Threading.Tasks.Task ResetOptionsAsync(
        List<Option> options, string label, bool confirm = true)
    {
        var lang = AppContext.AppLang;
        try
        {
            var resettable = options.Where(CanResetOption).ToList();
            if (resettable.Count == 0)
            {
                return;
            }

            var keys = SettingsResetPolicy.StoredKeys(resettable.Select(ResetDecisionFor))
                .ToHashSet(StringComparer.Ordinal);
            Func<System.Threading.Tasks.Task<bool>>? confirmAction = null;
            if (confirm)
            {
                confirmAction = async () =>
                {
                    var dialog = new ContentDialog
                    {
                        XamlRoot = XamlRoot,
                        Title = $"{lang.Reset} {label}",
                        Content = string.Format(lang.SettingsResetScopeConfirm, label),
                        PrimaryButtonText = lang.Reset,
                        CloseButtonText = lang.Cancel,
                        DefaultButton = ContentDialogButton.Close,
                    };
                    return await ShowResetDialogAsync(dialog) == ContentDialogResult.Primary;
                };
            }

            await SettingsResetRunner.RunAsync(
                confirmAction,
                apply: () =>
                {
                    foreach (var shortcut in resettable.Where(HasChangedShortcut))
                    {
                        shortcut.KeyCaptureReset?.Invoke(shortcut);
                    }

                    AppContext.AppSetting.ResetKeys(keys);
                },
                afterApply: () => ApplyAfterReset(keys),
                persist: AppContext.WriteManagedMpvConfig,
                success: () =>
                {
                    RebuildLocalizedContent();
                    ShowResetStatus($"{lang.Reset} {label}", isError: false);
                },
                failure: ex =>
                {
                    AppContext.AppLogger.Error(ex, "reset settings section failed");
                    ShowPageError(lang.SettingsResetFailed);
                });
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "reset settings section failed");
            ShowPageError(lang.SettingsResetFailed);
        }
    }

    private void ShowScopedOptions(List<Option> options, bool searchResults = false)
    {
        OptionsControl.SearchGroups = searchResults ? OptionsControl.SearchGroups : [];
        OptionsControl.IsSearchResultList = searchResults;
        OptionsControl.OptionList = options;
        SettingsEmpty.Visibility = options.Any(o => o.IsVisible)
            ? Visibility.Collapsed : Visibility.Visible;
    }
}
