using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
    private readonly SettingsNavigationHistory _navigationHistory = new();
    private bool _restoringNavigation;
    internal bool CanGoBack => !_customizeMode && _navigationHistory.CanGoBack;

    private void TrackBrowseNavigation()
    {
        if (!_customizeMode && !_restoringNavigation && CurrentCategoryKey is { } category)
        {
            _navigationHistory.Visit(new(category, _selectedSection, _browsingAdvanced,
                SearchBox?.Text?.Trim() ?? string.Empty), BrowseHost.VerticalOffset);
        }
        SettingsWindow.Instance?.UpdateNavigationState(CanGoBack);
    }

    internal void GoBack()
    {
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
            CategoryNav.SelectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>()
                .FirstOrDefault(item => Equals(item.Tag, previous.Category)) ?? CategoryNav.SelectedItem;
            _selectedSection = previous.Anchor;
            _browsingAdvanced = previous.Advanced;
            UpdateOptions();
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

    private bool IsAdvancedBrowseRow(Option option) => option.AdvancedSection
        && ScopeCategoryKey(option) is not ("desktop" or "network") && !HasCustomBrowseSection(option);

    private List<SettingsBrowsePage> BrowsePages() => SettingsBrowsePages.Build(CurrentCategoryRows()
        .Where(option => !option.IsHiddenByUser)
        .Select(option =>
        {
            var advanced = IsAdvancedBrowseRow(option);
            var caption = BrowseSectionCaption(option) ?? CurrentCategory ?? string.Empty;
            var custom = HasCustomBrowseSection(option) || option.Type == OptionType.Components;
            var groupId = custom ? option.SectionId ?? option.Key
                : SettingsBrowsePages.GroupOverride(ScopeCategoryKey(option), option.Key, option.SectionId)
                    ?? (advanced ? option.SectionId ?? option.Key : caption);
            return new SettingsBrowseRow(option.Key, groupId, caption, advanced, custom, option.IsVisible);
        }));

    private SectionCardItem BrowseCard(SettingsBrowsePage page)
    {
        var meta = SettingsSections.MetaFor(page.Caption);
        if (SettingsSections.IdFor(page.Caption) is null)
        {
            var members = Settings.Where(option => page.Keys.Contains(option.Key)).ToList();
            var source = SettingsSections.MetaFor(members.FirstOrDefault()?.Section);
            meta = (source.Icon, string.Join(" · ", members.Take(3).Select(option => option.Label)));
        }
        // The 滤镜与着色器 leaf is one page over two sections, so it has no
        // catalog row of its own: the icon and the description come from the
        // shader half, and the description says what the leaf is rather than
        // listing the rows the fallback above would have named.
        if (SettingsBrowsePages.GroupOverride(CurrentCategoryKey, page.AnchorKey, null)
            == SettingsBrowsePages.VideoFiltersShadersGroup)
        {
            meta = (SettingsSections.IconFor(SettingsSections.CaptionFor("SectionGpuShaders")),
                AppContext.AppLang.SettingsFiltersShadersSectionDesc);
        }
        if (CurrentCategoryKey == "desktop" && page.Keys.Contains("ThemeType"))
        {
            meta = (meta.Icon, string.Join(" · ", Settings.Where(option => page.Keys.Contains(option.Key)).Select(option => option.Label)));
        }
        if (CurrentCategoryKey == "network")
        {
            var group = SettingsBrowsePages.GroupOverride("network", page.AnchorKey, null);
            meta = (group switch { "cache" => "\uE74E", "http" => "\uE774", "connection" => "\uE71B", _ => "\uE714" }, meta.Description);
        }
        return new SectionCardItem
        {
            SectionId = page.AnchorKey,
            Caption = page.Caption,
            Icon = meta.Icon,
            Description = meta.Description,
        };
    }

    private void UpdateBrowseNavigation()
    {
        var pages = BrowsePages();
        // Resolved once: the status line asks this page whether it carries its
        // own row, and a page that renders as a single row on the overview
        // still shows that row, so the timer is told about the resolved page
        // rather than the one the leaf branch drills into.
        var resolved = SettingsBrowsePages.Find(pages, _selectedSection);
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
        UpdateSupportLinks(current);
        ShowAppearancePreview(current);
        var lang = AppContext.AppLang;
        BreadcrumbBar.Visibility = Visibility.Visible;
        var trail = new List<string> { category };
        if (_browsingAdvanced)
        {
            trail.Add(lang.AdvancedSettings);
        }
        if (current is not null)
        {
            trail.Add(current.Caption);
        }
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
        var overviewPages = pages.Where(page => page.IsAdvanced == _browsingAdvanced).ToList();
        var cards = new List<object>();
        foreach (var page in overviewPages)
        {
            cards.Add(page.IsDirect
                ? CurrentCategoryRows().Single(option => option.Key == page.AnchorKey)
                : BrowseCard(page));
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

    private void BrowseBreadcrumb_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index == 0)
        {
            _selectedSection = null;
            _browsingAdvanced = false;
        }
        else if (args.Index == 1 && _browsingAdvanced)
        {
            _selectedSection = null;
        }
        else
        {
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
        SupportHost.Visibility = page is null ? Visibility.Collapsed : Visibility.Visible;
        if (page is null) return;
        var lang = AppContext.AppLang;
        SupportHost.Children.Add(new TextBlock { Text = lang.SettingsRelatedGroup, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        var related = CurrentCategoryKey switch
        {
            "desktop" => new[] { "playback", "osd", "tools" },
            "video" => new[] { "subtitles", "audio", "desktop" },
            "audio" => new[] { "desktop", "playback" },
            _ => new[] { "desktop", "tools" },
        };
        var represented = BrowseCategories().Select(category => category.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var key in related.Where(key => represented.Contains(key) && key != CurrentCategoryKey))
        {
            var button = new HyperlinkButton { Content = ScopeCategoryCaption(key), Padding = new Thickness(0, 4, 0, 4) };
            button.Click += (_, _) =>
            {
                _selectedSection = null;
                _browsingAdvanced = false;
                CategoryNav.SelectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(item => Equals(item.Tag, key));
                UpdateOptions();
            };
            SupportHost.Children.Add(button);
        }
        SupportHost.Children.Add(new TextBlock { Text = lang.SettingsSupportGroup, Margin = new Thickness(0, 16, 0, 0), Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        var names = page is null ? Enumerable.Empty<Option>()
            : CurrentCategoryRows().Where(option => page.Keys.Contains(option.Key));
        var targets = names.Select(option => (option.Label, Name: MpvSettings.ToMpvOptionName(option.Key)))
            .Where(item => item.Name is not null).DistinctBy(item => item.Name).Take(3).ToList();
        if (targets.Count == 0)
        {
            var anchor = CurrentCategoryKey switch
            {
                "desktop" => "window", "playback" => "playback-control", "video" => "video",
                "audio" => "audio", "subtitles" => "subtitles", "osd" => "osd",
                "network" => "cache", "input" => "keyboard-control", _ => "configuration-files",
            };
            SupportHost.Children.Add(new HyperlinkButton
            {
                Content = lang.HelpMpvDocs,
                NavigateUri = new Uri("https://mpv.io/manual/master/#" + anchor),
                Padding = new Thickness(0, 4, 0, 4),
            });
        }
        foreach (var (label, name) in targets)
        {
            SupportHost.Children.Add(new HyperlinkButton
            {
                Content = label + " · mpv",
                NavigateUri = new Uri("https://mpv.io/manual/master/#options-" + name),
                Padding = new Thickness(0, 4, 0, 4),
            });
        }
    }

}
