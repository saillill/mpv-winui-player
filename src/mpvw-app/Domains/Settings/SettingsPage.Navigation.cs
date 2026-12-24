using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.Settings.Shell;
using mpv_winui.Domains.SettingsModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    private readonly SettingsNavigationHistory _navigationHistory = new();
    private bool _restoringNavigation;
    /// <summary>
    /// Set while <see cref="ShowBrowseLocation"/> selects a category itself.
    /// The SelectionChanged branch would otherwise clear the section, rebuild
    /// the page and push an extra history step before the caller sets the
    /// section it actually wants.
    /// </summary>
    private string? _programmaticCategory;
    private ComponentCenterControl? _componentDetail;
    private double? _pendingComponentOffset;

    // The component list is populated asynchronously. Its first layout can
    // clamp a valid history offset to zero while the catalogue is still empty.
    internal void ComponentListReady()
    {
        if (_pendingComponentOffset is not { } offset || CurrentCategoryKey != SettingsTopNavigation.ComponentsCategory)
            return;
        _pendingComponentOffset = null;
        BrowseHost.UpdateLayout();
        BrowseHost.ChangeView(null, offset, null, true);
    }

    internal bool CanGoBack => !_customizeMode && (_componentDetail is not null || _navigationHistory.CanGoBack);

    internal void ComponentDetailChanged(ComponentCenterControl sender, bool open)
    {
        if (!open && _componentDetail != sender) return;
        _componentDetail = open ? sender : null;
        SettingsWindow.Instance?.UpdateNavigationState(CanGoBack);
    }

    private void TrackBrowseNavigation()
    {
        if (!_restoringNavigation) _pendingComponentOffset = null;
        if (!_customizeMode && !_restoringNavigation && CurrentCategoryKey is { } category)
        {
            _navigationHistory.Visit(new(category, _selectedSection, _browsingAdvanced,
                SearchBox?.Text?.Trim() ?? string.Empty), BrowseHost.VerticalOffset);
        }
        SettingsWindow.Instance?.UpdateNavigationState(CanGoBack);
    }

    internal void GoBack()
    {
        if (!_customizeMode && _componentDetail is { } detail
            && (!detail.OpenedFromDlss5 || !_navigationHistory.CanGoBack))
        {
            detail.ReturnToList();
            return;
        }
        if (!CanGoBack || _navigationHistory.Back() is not { } previous) return;
        _restoringNavigation = true;
        try
        {
            _searchDebounceTimer.Stop();
            _pendingSearchQuery = previous.Query;
            if (SearchBox is { } search)
            {
                search.Text = previous.Query;
                search.IsSuggestionListOpen = false;
            }
            var restored = SettingsTopNavigation.ResolveRoute(previous.Category, previous.Anchor);
            _pendingComponentOffset = restored.Category == SettingsTopNavigation.ComponentsCategory
                && previous.Query.Length == 0 && previous.Offset > 0 ? previous.Offset : null;
            CategoryNav.SelectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>()
                .FirstOrDefault(item => Equals(item.Tag, restored.Category)) ?? CategoryNav.SelectedItem;
            _selectedSection = restored.Section;
            _browsingAdvanced = previous.Advanced;
            UpdateOptions();
            RememberLastCategory(restored.Category);
            BrowseHost.UpdateLayout();
            BrowseHost.ChangeView(null, previous.Offset, null, true);
        }
        finally
        {
            _restoringNavigation = false;
            SettingsWindow.Instance?.UpdateNavigationState(CanGoBack);
        }
    }

    private const string AdvancedBrowseTarget = "navigation:advanced";

    private bool HasCustomBrowseSection(Option option) => option.IsCustomSection
        || _layout.Entries.TryGetValue(option.Key, out var entry) && entry.SectionId is not null
        || option.SectionId is { } sectionId && _layout.Entries.ContainsKey(SectionEntryKey(sectionId));

    private bool IsAdvancedBrowseRow(Option option)
    {
        // The old "advanced" partition belonged to the legacy browse classes.
        // Evaluate it against that source class, not the new sidebar key: UI28
        // is a top-level projection and must not turn old rows into a second
        // advanced branch under Appearance/General/etc.
        var category = LegacyScopeCategoryKey(option);
        return SettingsTopNavigation.PageForLegacy(category, option.Key, option.SectionId) is null
            && option.AdvancedSection
            && category is not ("desktop" or "network" or "osd" or "shortcuts")
            && SettingsBrowsePages.SemanticGroupFor(category, option.Key) is null
            && !HasCustomBrowseSection(option);
    }

    /// <summary>
    /// The row's browse group id, which is also the id of the page it lands on.
    ///
    /// It is an id, not a caption: the video pages keep their table id, a custom
    /// folder keeps its section id, and everything else falls back to the section
    /// id (advanced rows) or the localized caption (ordinary rows), exactly as
    /// before. See <see cref="SettingsBrowsePages.GroupOverride"/>.
    /// </summary>
    private string BrowseGroupId(Option option, string caption, bool advanced, bool custom)
    {
        if (custom)
        {
            return option.SectionId ?? option.Key;
        }

        var legacy = LegacyScopeCategoryKey(option);
        if (legacy == "shortcuts")
        {
            if (option.Key.StartsWith("Shortcut:", StringComparison.Ordinal))
            {
                return SettingsBrowsePages.ShortcutInputPage;
            }
            if (option.SectionId == "SectionGenWindowInput")
            {
                return SettingsBrowsePages.ShortcutInputPage;
            }
        }

        return SettingsTopNavigation.PageForLegacy(legacy, option.Key, option.SectionId)
            ?? SettingsBrowsePages.GroupOverride(legacy, option.Key, option.SectionId)
            ?? (advanced ? option.SectionId ?? option.Key : caption);
    }

    /// <summary>
    /// B01 adds one preference page whose body is custom content rather than a
    /// row in the generated option tree. Keep it out of BrowsePages.Build so
    /// all existing page tables and tests keep their exact shape.
    /// </summary>
    private static void IncludeHomeNavigationPage(
        string? categoryKey,
        List<SettingsBrowsePage> pages)
    {
        if (!string.Equals(categoryKey, SettingsTopNavigation.AppearanceCategory, StringComparison.Ordinal)
            || pages.Any(page => string.Equals(
                page.GroupId, SettingsTopNavigation.HomeNavigationPage, StringComparison.Ordinal)))
        {
            return;
        }

        var meta = SettingsTopNavigationText.NewPageMeta(SettingsTopNavigation.HomeNavigationPage);
        var page = new SettingsBrowsePage(
            meta.Caption,
            false,
            new[] { nameof(AppSettings.HomeNavigationPreferences) },
            false,
            SettingsTopNavigation.HomeNavigationPage);
        var controlIndex = pages.FindIndex(existing => string.Equals(
            existing.GroupId, SettingsTopNavigation.ControlBarPage, StringComparison.Ordinal));
        pages.Insert(controlIndex >= 0 ? controlIndex + 1 : pages.Count, page);
    }
    private List<SettingsBrowsePage> BrowsePages()
    {
        var rows = CurrentCategoryRows()
            .Where(option => !option.IsHiddenByUser)
            .Select(option =>
            {
                var advanced = IsAdvancedBrowseRow(option);
                var caption = BrowseSectionCaption(option) ?? CurrentCategory ?? string.Empty;
                var custom = HasCustomBrowseSection(option) || option.Type == OptionType.Components;
                // A runtime-added desktop row has no table page yet. Keep it a
                // page (never a direct row) so the designed overview can still
                // offer it as a card and the classic fallback can render it.
                var keepPage = custom
                    || (CurrentCategoryKey == "desktop" && SettingsBrowsePages.DesktopGroupFor(option.Key) is null);
                return new SettingsBrowseRow(option.Key, BrowseGroupId(option, caption, advanced, custom),
                    caption, advanced, keepPage, option.IsVisible);
            });

        // Designed categories are ordered by their semantic tables, not by
        // whichever row happens to sort first. OrderBy is stable, so every
        // other category (including custom folders) keeps its row order.
        // The UI28 page table owns each top class's card order. It preserves
        // the existing video/playback/... order inside unchanged classes and
        // places the legacy desktop pages at their new functional home.
        rows = rows.OrderBy(row => SettingsTopNavigation.PageOrder(CurrentCategoryKey, row.GroupId));

        var pages = SettingsBrowsePages.Build(rows);
        IncludeHomeNavigationPage(CurrentCategoryKey, pages);
        return pages;
    }

    private SectionCardItem BrowseCard(SettingsBrowsePage page)
    {
        var meta = SettingsSections.MetaFor(page.Caption);
        if (SettingsSections.IdFor(page.Caption) is null)
        {
            var members = Settings.Where(option => page.Keys.Contains(option.Key)).ToList();
            var source = SettingsSections.MetaFor(members.FirstOrDefault()?.Section);
            meta = (source.Icon, string.Join(" · ", members.Take(3).Select(option => option.Label)));
        }

        // Metadata follows the page, not the old owning category: UI28 moves
        // pages between top classes without changing their stable ids.
        var projected = SettingsTopNavigationText.NewPageMeta(page.GroupId);
        if (projected.Caption.Length != 0)
        {
            return new SectionCardItem
            {
                SectionId = page.Address, Caption = projected.Caption,
                Icon = projected.Glyph, Description = projected.Description,
            };
        }
        if (page.GroupId == SettingsTopNavigation.ComponentsPage)
        {
            var componentMeta = SettingsSections.MetaFor(AppContext.AppLang.SectionComponents);
            return new SectionCardItem
            {
                SectionId = page.Address,
                Caption = AppContext.AppLang.SettingsComponentCenterTitle,
                Icon = componentMeta.Icon,
                Description = componentMeta.Description,
            };
        }
        if (SettingsBrowsePages.IsVideoPage(page.GroupId))
        {
            meta = (VideoPageText.Glyph(page.GroupId), VideoPageText.Description(page.GroupId));
        }
        else if (SettingsBrowsePages.IsDesktopPage(page.GroupId))
        {
            meta = (SettingsDesktopText.Glyph(page.GroupId), SettingsDesktopText.Description(page.GroupId));
        }
        else if (SettingsBrowsePages.IsSemanticPage(page.GroupId))
        {
            meta = (SettingsSemanticText.Glyph(page.GroupId), SettingsSemanticText.Description(page.GroupId));
        }
        if (CurrentCategoryKey == "network")
        {
            var group = SettingsBrowsePages.GroupOverride("network", page.AnchorKey, null);
            meta = (group switch { "cache" => "\uE74E", "http" => "\uE774", "connection" => "\uE71B", _ => "\uE714" }, meta.Description);
        }
        return new SectionCardItem
        {
            SectionId = page.Address,
            Caption = page.Caption,
            Icon = meta.Icon,
            Description = meta.Description,
        };
    }

    /// <summary>
    /// The design that renders the current location, or null for the classic
    /// list. Search and customize deliberately fall through: a flat ranked result
    /// list and an editable tree are different shapes from a designed page.
    /// </summary>
    private string? DesignForLocation(SettingsBrowsePage? current)
    {
        if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))
        {
            return null;
        }

        if (current is not null)
        {
            return SettingsShellDesigns.DesignFor(current.GroupId);
        }

        // Every category shares one overview design. Keeping the old handful
        // of category-specific homes was what let a category fall through to
        // the classic list and expose its editors directly on the root.
        return SettingsShellDesigns.NavigationHome;
    }

    private void UpdateBrowseNavigation()
    {
        // Leaving the flat search branch always restores the ordinary list
        // rendering, whether the destination is a designed page, a classic
        // leaf or a category overview.
        OptionsControl.IsSearchResultList = false;
        OptionsControl.SearchGroups = [];
        var pages = BrowsePages();
        // Resolved once: the status line asks this page whether it carries its
        // own row, and a page that renders as a single row on the overview
        // still shows that row, so the timer is told about the resolved page
        // rather than the one the leaf branch drills into.
        // Components and About each have one built-in destination.
        // A customized category with other destinations must still show its cards.
        var directComponents = CurrentCategoryKey == SettingsTopNavigation.ComponentsCategory
            && pages.Count == 1 && pages[0].GroupId == SettingsTopNavigation.ComponentsPage;
        var direct = directComponents || (CurrentCategoryKey == SettingsTopNavigation.AboutCategory
            && pages.Count == 1 && pages[0].GroupId == SettingsTopNavigation.AboutUpdatePage);
        var resolved = direct ? pages[0] : SettingsBrowsePages.Find(pages, _selectedSection);
        var current = resolved?.IsDirect == true ? null : resolved;
        _selectedSection = current is null ? null : _selectedSection;
        if (current is not null)
        {
            _browsingAdvanced = current.IsAdvanced;
        }
        if (!pages.Any(page => page.IsAdvanced))
        {
            _browsingAdvanced = false;
        }

        var category = CurrentCategory ?? string.Empty;
        var design = DesignForLocation(current);
        var lang = AppContext.AppLang;
        UpdateSupportLinks(current);
        ShowAppearancePreview(current);
        PageMenuButton.Visibility = _customizeMode ? Visibility.Collapsed : Visibility.Visible;
        BreadcrumbBar.Visibility = Visibility.Visible;
        var parentCaption = current is not null
            && SettingsBrowsePages.DetailParent(current.GroupId) is { } parentId
                ? VideoPageText.Caption(parentId)
                : null;
        var trail = SettingsRouting.Trail(category, direct ? null : current?.Caption, parentCaption,
            _browsingAdvanced, lang.AdvancedSettings);
        BrowseBreadcrumb.ItemsSource = trail;
        AutomationProperties.SetName(BrowseBreadcrumb, string.Join(" > ", trail));

        // A leaf owns exactly its projected rows. Search has a separate flat
        // result branch and customization keeps the original editable tree.
        OptionsControl.SetSectionCards([]);
        OptionsControl.ShowAdvancedRows = true;
        OptionsControl.CategoryCaption = current?.Caption;
        // The NVIDIA status line is live while - and only while - the row it
        // writes into is on screen. Decided from the resolved page's own keys,
        // so search, customize mode, back and the language rebuild all pass
        // through this one place and none of them can leave it running. A page
        // that renders as one ordinary row on the overview counts too: the row
        // is visible either way.
        SyncNvidiaStatusTimer(resolved);

        if (design is not null && ShowDesignedPage(design, current))
        {
            return;
        }

        HideDesignedPage();

        if (current is not null)
        {
            SectionsHost.Visibility = Visibility.Collapsed;
            OptionsControl.Visibility = Visibility.Visible;
            var rows = CurrentCategoryRows().Where(option => current.Keys.Contains(option.Key)).ToList();
            rows = rows.GroupBy(BrowseContentGroupCaption)
                .OrderBy(group => CurrentCategoryKey == "desktop"
                    && group.First().Key is "ControlBarLayout" or "PlayerStyle" ? 1 : 0)
                .SelectMany(group => group).ToList();
            ResetButton.IsEnabled = rows.Any(CanResetOption);
            OptionsControl.SectionCaptionSelector = BrowseContentGroupCaption;
            ShowScopedOptions(rows);
            return;
        }

        OptionsControl.Visibility = Visibility.Collapsed;
        OptionsControl.OptionList = [];
        var overviewPages = pages
            .Where(page => page.IsAdvanced == _browsingAdvanced)
            // A detail-only page is reached from another page's row; it is not
            // a section of its own on the overview, and a card for it would offer
            // a second way in beside the control that already owns it.
            .Where(page => !SettingsBrowsePages.IsDetailGroup(page.GroupId))
            .ToList();
        var cards = new List<object>();
        foreach (var page in overviewPages)
        {
            cards.Add(BrowseCard(page));
        }
        if (!_browsingAdvanced && pages.Any(page => page.IsAdvanced))
        {
            cards.Add(new SectionCardItem
            {
                SectionId = AdvancedBrowseTarget,
                Caption = lang.AdvancedSettings,
                Icon = "\uE713",
                Description = string.Join(" · ", pages.Where(page => page.IsAdvanced).Select(page => page.Caption)),
            });
        }
        // Single ordinary settings use the same row editors as leaf pages.
        // User folders and advanced leaves keep their explicit navigation card.
        SectionsHost.ItemTemplate = null;
        SectionsHost.ItemTemplateSelector = (DataTemplateSelector)OptionsControl.Resources["TemplateSelector"];
        SectionsHost.ItemsSource = cards;
        SectionsHost.Visibility = Visibility.Visible;
        SettingsEmpty.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResetButton.IsEnabled = CurrentCategoryRows()
            .Where(option => !_browsingAdvanced || IsAdvancedBrowseRow(option)).Any(CanResetOption);
    }

    /// <summary>
    /// A breadcrumb segment was clicked: back to the category, or up one level
    /// from a detail page. The rule lives in <see cref="SettingsRouting"/> so the
    /// same sequence can be tested without a window.
    /// </summary>
    private void BrowseBreadcrumb_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        var pages = BrowsePages();
        var current = SettingsBrowsePages.Find(pages, _selectedSection);
        switch (SettingsRouting.BreadcrumbTarget(current, _browsingAdvanced, args.Index))
        {
            case SettingsBreadcrumbTarget.Root:
                _selectedSection = null;
                _browsingAdvanced = false;
                break;
            case SettingsBreadcrumbTarget.Parent:
                _selectedSection = SettingsRouting.ParentOf(pages, current)?.Address;
                _browsingAdvanced = false;
                break;
            default:
                return;
        }
        UpdateOptions();
    }

    private int DesktopSectionOrder(Option option) => SettingsBrowsePages.GroupOverride("desktop", option.Key, option.SectionId) == "appearance" ? 0
        : option.Key is "CurrentLanguage" or "CheckForUpdates" ? 4 : option.SectionId switch
    {
        "SectionPlayerAppearance" => 0,
        "SectionLibraryFolders" => 3,
        "SectionProgramLanguageLog" or "SectionProgramAssociations" => 4,
        _ => 2,
    };

    private SettingsAppearancePreview? _appearancePreview;

    private void ShowAppearancePreview(SettingsBrowsePage? page)
    {
        _appearancePreview?.Dispose();
        _appearancePreview = null;
        FeaturedHost.Children.Clear();
        var kind = SettingsPreviewPolicy.Resolve(CurrentCategoryKey, page?.Keys);
        FeaturedHeading.Visibility = Visibility.Collapsed;
        FeaturedHost.Visibility = kind is null ? Visibility.Collapsed : Visibility.Visible;
        if (kind is null) return;
        _appearancePreview = new SettingsAppearancePreview(kind);
        Grid.SetColumnSpan(_appearancePreview, 2);
        FeaturedHost.Children.Add(_appearancePreview);
        _appearancePreview.SetAvailableWidth(FeaturedHost.ActualWidth);
    }


    private void PreviewHost_SizeChanged(object sender, SizeChangedEventArgs e)
        => _appearancePreview?.SetAvailableWidth(e.NewSize.Width);

    private void UpdateSupportLinks(SettingsBrowsePage? page)
    {
        SupportHost.Children.Clear();
        // Keep the end of every browse page clear, even for an unlisted custom page.
        SupportHost.Visibility = Visibility.Visible;
        SupportHost.Margin = new Thickness(0, 0, 0, 72);
        if (page is null) return;

        var lang = AppContext.AppLang;
        var heading = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        foreach (var id in SettingsTopNavigation.RelatedPagesFor(page.GroupId))
        {
            var category = SettingsTopNavigation.CategoryForPage(id);
            if (category is null || !_displayedCategoryKeys.Contains(category)
                || SettingsRouting.PageFor(BrowsePagesForCategory(category), id) is not { } target)
                continue;

            if (SupportHost.Children.Count == 0)
                SupportHost.Children.Add(new TextBlock { Text = lang.SettingsRelatedGroup, Style = heading });
            var label = BrowseCard(target).Caption;
            var link = new HyperlinkButton
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                Padding = new Thickness(0, 4, 0, 4),
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(link, label);
            AutomationProperties.SetAutomationId(link, "Related_" + id);
            link.Click += (_, _) => ShowBrowseLocation(category, target.Address);
            SupportHost.Children.Add(link);
        }

        var help = page.GroupId switch
        {
            SettingsTopNavigation.GeneralApplicationPage => lang.PageHelpLanguage,
            SettingsTopNavigation.MusicLibraryPage => lang.LibraryFoldersHelp,
            SettingsTopNavigation.AssociationsPage => lang.PageHelpAssociations,
            SettingsBrowsePages.DesktopSystemPage => lang.PageHelpShell,
            SettingsBrowsePages.DesktopConfigPage => lang.PageHelpConfig,
            SettingsBrowsePages.ToolsDiagnosticsPage => lang.PageHelpTroubleshooting,
            SettingsBrowsePages.DesktopAppearancePage => lang.PageHelpPreview,
            SettingsTopNavigation.ControlBarPage => lang.PageHelpControls,
            SettingsTopNavigation.HomeNavigationPage => lang.PageHelpHomeNavigation,
            SettingsBrowsePages.DesktopWindowPage => lang.PageHelpWindow,
            SettingsBrowsePages.DesktopPipPage => lang.PageHelpWindow,
            SettingsBrowsePages.OsdBehaviorPage => lang.PageHelpOsd,
            SettingsBrowsePages.PlaybackControlsPage => lang.PageHelpRepeat,
            SettingsBrowsePages.PlaybackSeekingPage => lang.PageHelpSeeking,
            SettingsBrowsePages.PlaybackPlaylistPage => lang.PageHelpQueue,
            SettingsBrowsePages.PlaybackStoragePage => lang.PageHelpHistory,
            SettingsBrowsePages.PlaybackPreviewPage => lang.PageHelpSeeking,
            SettingsBrowsePages.PlaybackTracksPage => lang.PageHelpTracks,
            SettingsBrowsePages.DesktopMediaPage => lang.PageHelpTracks,
            SettingsBrowsePages.VideoDecodePage => lang.PageHelpDecode,
            SettingsBrowsePages.VideoOutputPage => lang.PageHelpOutput,
            SettingsBrowsePages.VideoImagePage => lang.PageHelpPicture,
            SettingsBrowsePages.VideoScalePage => lang.PageHelpPicture,
            SettingsBrowsePages.VideoHdrPage => lang.PageHelpHDR,
            SettingsBrowsePages.VideoFiltersShadersGroup => lang.ComponentsChainHelp,
            SettingsBrowsePages.VideoNvidiaGroup => lang.PageHelpNvidia,
            SettingsBrowsePages.VideoInterpolationGroup => lang.PageHelpMotion,
            SettingsBrowsePages.VideoSyncPage => lang.PageHelpMotion,
            SettingsBrowsePages.VideoScreenshotPage => lang.PageHelpScreenshot,
            SettingsBrowsePages.DesktopEncodingPage => lang.PageHelpEncode,
            SettingsBrowsePages.VideoShaderSettingsGroup => lang.SettingsHelpGpuShaderCache,
            SettingsBrowsePages.VideoDlss5Group => lang.SettingsDlss5UseDesc,
            SettingsBrowsePages.AudioOutputPage => lang.PageHelpSound,
            SettingsBrowsePages.AudioVolumePage => lang.PageHelpGain,
            SettingsTopNavigation.ChannelsPage => lang.PageHelpSound,
            SettingsBrowsePages.AudioQualityPage => lang.PageHelpSound,
            SettingsBrowsePages.AudioExternalPage => lang.PageHelpExternal,
            SettingsTopNavigation.AudioSyncPage => lang.PageHelpSync,
            SettingsBrowsePages.SubtitlesBehaviorPage => lang.PageHelpExternal,
            SettingsBrowsePages.SubtitlesStylePage => lang.PageHelpSubStyle,
            SettingsBrowsePages.SubtitlesPositionPage => lang.SettingsHelpSubMarginYOffset,
            SettingsBrowsePages.SubtitlesFilterPage => lang.PageHelpSubTiming,
            SettingsBrowsePages.SubtitlesImagePage => lang.PageHelpBitmap,
            SettingsBrowsePages.SubtitlesAssPage => lang.PageHelpSubStyle,
            SettingsBrowsePages.AudioOnlinePage => lang.PageHelpMusic,
            SettingsTopNavigation.RecognitionPage => lang.PageHelpMusic,
            SettingsBrowsePages.AudioCoverPage => lang.PageHelpCover,
            "connection" => lang.PageHelpConnection,
            "cache" => lang.PageHelpBuffer,
            "http" => lang.PageHelpConnection,
            "stream" => lang.PageHelpNetwork,
            "demuxer" => lang.PageHelpBuffer,
            SettingsBrowsePages.DesktopInputPage => lang.PageHelpKeys,
            SettingsTopNavigation.MousePage => lang.PageHelpPointer,
            SettingsTopNavigation.TouchPage => lang.PageHelpPointer,
            SettingsBrowsePages.ShortcutInputPage => lang.PageHelpKeys,
            SettingsTopNavigation.ComponentsPage => lang.ComponentsTasksContinue,
            SettingsTopNavigation.AboutUpdatePage => lang.PageHelpUpdates,
            _ => null,
        };
        if (!string.IsNullOrWhiteSpace(help))
        {
            SupportHost.Children.Add(new TextBlock
            {
                Text = lang.SettingsSupportGroup,
                Style = heading,
                Margin = new Thickness(0, SupportHost.Children.Count == 0 ? 0 : 16, 0, 0),
            });
            var note = new TextBlock
            {
                Text = help,
                Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
                TextWrapping = TextWrapping.Wrap,
            };
            AutomationProperties.SetAutomationId(note, "SettingsPageHelp");
            SupportHost.Children.Add(note);
        }
        if (SupportHost.Children.Count != 0)
            SupportHost.Margin = new Thickness(0, 32, 0, 72);
    }
}
