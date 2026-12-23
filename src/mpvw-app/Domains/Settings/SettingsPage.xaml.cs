using mpv_winui.Domains.MpvConf;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Platform.AppModel;
using mpv_winui.Platform.FileSystem;
using mpv_winui.Lexicon.Language;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Windows.Storage;
using Microsoft.Windows.Storage.Pickers;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage : Page
{

    public List<Option> Settings { get; } = [];
    public List<string> Categories { get; } = [];

    /// <summary>Stable keys parallel to <see cref="Categories"/>: same length,
    /// same order. Pairing by index into <see cref="CategoryKeys"/> instead
    /// would shift whenever an empty category is filtered out.</summary>
    private List<string> ActiveCategoryKeys { get; } = [];

    public List<string> CategoryOrder { get; } = [];

    /// <summary>
    /// Result line for each action row, keyed by the row's <see cref="Option.Key"/>.
    ///
    /// <para><b>Why keyed rather than one field.</b> This used to be a single
    /// shared <c>_actionStatus</c> string that every action row read back through
    /// <c>ActionStatus = () =&gt; _actionStatus</c>. Because all rows invoked the
    /// same closure, any one action's result appeared under <em>every</em> action
    /// row on the page: clicking "关联媒体文件" made the export, import and
    /// mpv.conf rows each claim "文件关联已创建。". Keying the value by the row that
    /// produced it keeps one action's result out of its neighbours' text.</para>
    /// </summary>
    private readonly Dictionary<string, string> _actionStatus = new(StringComparer.Ordinal);

    private int _resetStatusGeneration;

    /// <summary>
    /// Records the result of an action row. Passing an empty string clears that
    /// row's line without disturbing any other row's.
    /// </summary>
    private void SetActionStatus(string key, string status)
    {
        _actionStatus[key] = status;

        // Tell only the row that produced the result to re-read it. Rebuilding
        // the whole list to publish one line was both wasteful and the
        // mechanism by which a line could land on the wrong card: the list is
        // non-virtualized and its containers are recycled, so a container
        // re-used for a different row could still be showing the previous
        // row's text. A targeted notification leaves every other card alone.
        Settings.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal))
            ?.NotifyActionStatusChanged();
    }

    /// <summary>The result line for one action row, empty when it has none.</summary>
    private string GetActionStatus(string key) =>
        _actionStatus.TryGetValue(key, out var text) ? text : string.Empty;

    /// <summary>
    /// Clears every action row's result line. Used when the language changes,
    /// because the stored strings are in the language that produced them.
    /// </summary>
    private void ClearActionStatuses() => _actionStatus.Clear();

    /// <summary>Stable option key identifying the current browse leaf.</summary>
    private string? _selectedSection;
    private bool _browsingAdvanced;
    private string? _browseCategoryKey;

    /// <summary>
    /// The view the content transition last ran for, so a rebuild of the same
    /// view does not animate. See <c>AnimateViewChange</c>.
    /// </summary>
    private string _lastMotionView = string.Empty;

    /// <summary>UI28's eleven stable built-in sidebar keys, in default order.</summary>
    private static readonly string[] CategoryKeys = SettingsTopNavigation.CategoryOrder;

    /// <summary>Fluent glyphs in the same order as <see cref="CategoryKeys"/>.</summary>
    // Segoe Fluent Icons codepoints (system icon font). The sidebar must not
    // mix these with the bundled FluentSystemIcons-Regular.ttf: the same
    // codepoints map to different glyphs there (e.g. E946 is "Code", which
    // made the OSD icon render as a pile of code characters).
    private static readonly string[] CategoryGlyphs =
    [
        "\uE713", "\uE768", "\uE714", "\uE767", "\uED1F",
        "\uE8A4", "\uE774", "\uE765", "\uE946", "\uE722",
        // Keyboard and mouse. `input` is a new pane: it used to share the
        // "Interface" caption with window and OSD, so it never had a rail entry
        // of its own to need a glyph.
        "\uE90F", "\uE943",
    ];

    /// <summary>
    /// Creates the Segoe Fluent Icons font on the calling (UI) thread. It
    /// must not live in the static initializer: WarmDeviceChoices can trigger
    /// the SettingsPage cctor on a background thread, and WinUI FontFamily is
    /// thread-affine (settings crashed with 0x8001010E on open).
    /// </summary>
    private static FontFamily CreateCategoryIconFont() => new("Segoe Fluent Icons");

    private readonly bool _isUnpackaged;

    public SettingsPage()
    {
        _isUnpackaged = !PackageHelper.IsPackaged;
        InitializeComponent();
        InitCustomizeMode();
        OptionsControl.SectionCardClicked += OnSectionCardClicked;
        OptionsControl.SearchPathRequested += SearchPathRequested;
        _searchDebounceTimer.Tick += SearchDebounceTimer_Tick;

        // One-shot, for the pane's shape change to settle the content. Cheap
        // when idle: the handler returns on a flag it clears itself.
        LayoutUpdated += SettingsPage_LayoutUpdated;
        WarmDeviceChoices();
        LoadSearchHistory();
        RebuildLocalizedContent();
        // The footer lays its status line and its action buttons out
        // independently of each other, so the line's wrap width has to be
        // re-derived whenever either side changes size. See
        // UpdateFooterStatusWidth for why they are not in one column.
        FooterBorder.SizeChanged += (_, _) => UpdateFooterStatusWidth();
        BrowseActions.SizeChanged += (_, _) => UpdateFooterStatusWidth();
        CustomizeActions.SizeChanged += (_, _) => UpdateFooterStatusWidth();
        // The status timer belongs to the page, so it stops with it: closing the
        // settings window unloads the page, and a timer left running would keep
        // reading mpv properties for a window nothing draws. The shader list is
        // owned by the page too, so its language handler is dropped here rather
        // than left to a control that will never be unloaded again.
        Unloaded += (_, _) =>
        {
            StopNvidiaStatusTimer();
            _shaderList?.Detach();
        };
    }

    /// <summary>Open an ordinary leaf, the advanced overview or an advanced leaf.</summary>
    private void OnSectionCardClicked(string sectionId)
    {
        if (sectionId == ComponentCenterSearch.ResultAddress)
        {
            // Search results are destinations only. Opening the ordinary
            // component centre must not run its re-check, catalog refresh,
            // download or any other control; DLSS 5 direct-entry focus stays
            // exclusive to the detail page's navigation tag.
            ShowComponentCenter(focusDlss5: false);
            return;
        }
        if (sectionId == AdvancedBrowseTarget)
        {
            _browsingAdvanced = true;
            _selectedSection = null;
        }
        else if (SettingsBrowsePages.Find(BrowsePages(), sectionId) is { } page)
        {
            _selectedSection = sectionId;
            _browsingAdvanced = page.IsAdvanced;
        }
        UpdateOptions();
    }

    /// <summary>Debounces keystroke-level search filtering (audit A4).</summary>
    private readonly DispatcherTimer _searchDebounceTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250),
    };
    private string _pendingSearchQuery = string.Empty;

    /// <summary>Prebuilt search index (audit A4): category aliases and the
    /// flattened searchable text of every option are computed once per
    /// settings rebuild instead of per keystroke burst.</summary>
    private readonly Dictionary<string, string[]> _categoryAliasCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OptionSearchEntry> _optionSearchIndex = new(StringComparer.Ordinal);

    // Component-centre search names are bilingual even when the UI is not:
    // read the authored zh-CN copy once from the normal language resolution
    // path. English defaults live in AppLang, so no new localized key or file
    // write is needed.
    private static readonly Lazy<AppLang> ChineseSearchVocabulary = new(() =>
    {
        var zh = new AppLang();
        zh.ApplyJson(LanguageFile.ReadRoot(LanguageManager.ResolveFilePath("zh-CN")));
        return zh;
    });

    // Authored English vocabulary is read once through the same normal
    // language-file path. It is search-only and never writes a language JSON.
    private static readonly Lazy<AppLang> EnglishSearchVocabulary = new(() =>
    {
        var en = new AppLang();
        en.ApplyJson(LanguageFile.ReadRoot(LanguageManager.ResolveFilePath("en-US")));
        return en;
    });

    private BilingualSearchVocabulary? _searchVocabulary;

    private void SearchDebounceTimer_Tick(object? sender, object e)
    {
        _searchDebounceTimer.Stop();
        ApplySearchQuery(_pendingSearchQuery);
    }

    /// <summary>
    /// Rebuilds the option tree, category pane and localized labels in place.
    /// Used at construction, after language switches and after resets, so the
    /// page instance (search text, selection, scroll) survives.
    /// </summary>
    private void RebuildLocalizedContent()
    {
        // Page membership is restored by a stable option key after localization.
        var drilledIntoKey = _selectedSection;
        var advancedBranch = _browsingAdvanced;

        // Section captions are localized, and the caption -> stable-id map is
        // cached: a language switch changes every caption, so the cache has to
        // go before the tree is rebuilt.
        SettingsSections.Invalidate();
        // The stored action results are sentences in the language that produced
        // them. A rebuild happens on a language switch, so keeping them would
        // leave e.g. "File associations created." on an otherwise Chinese page.
        ClearActionStatuses();
        var selectedKey = CurrentCategoryKey;
        var offset = OptionsControl.GetScrollOffset();
        // Put the reader back in that section after the rebuild rather than
        // dropping them on the category overview, which is a surprising place
        // to land after changing the interface language.
        _selectedSection = null;
        _rebuildingContent = true;
        try
        {
            CategoryOrder.Clear();
            var options = BuildSettings();
            Settings.Clear();
            foreach (var option in options)
            {
                option.Descriptor = SettingDescriptor.Describe(option.Key, MpvSettings.ToMpvOptionName(option.Key));
            }
            Settings.AddRange(options.Where(option => option.Descriptor?.IsGraphical == true));
            Categories.Clear();
            ActiveCategoryKeys.Clear();
            _displayedCategoryKeys.Clear();

            // UI28: one presentation projection feeds the sidebar, the customize
            // tree and search. It classifies existing rows and detail pages only;
            // no option value, row key, section id or stored layout is rewritten.
            BuildPresentationCategoryMap(Settings);
            var pairs = new List<(string Key, string Label)>(
                SettingsTopNavigation.CategoryOrder.Length + _layout.CustomCategories.Count);
            foreach (var key in SettingsTopNavigation.CategoryOrder)
            {
                pairs.Add((key, CategoryCaptionForKey(key) ?? key));
            }
            foreach (var category in _layout.CustomCategories)
            {
                pairs.Add((category.Id,
                    CategoryCaptionForKey(category.Id) ?? category.DisplayFor(ActiveLanguageKey)));
            }
            ApplyCategoryLayout(pairs);
            foreach (var pair in pairs)
            {
                Categories.Add(pair.Label);
                ActiveCategoryKeys.Add(pair.Key);
                _displayedCategoryKeys.Add(pair.Key);
            }

            // Option.Category is the shared in-memory caption used by the
            // customize tree, the bookmark pane and search. Re-label the built
            // objects after the layout pass; storage keeps its original keys.
            foreach (var option in Settings)
            {
                if (ScopeCategoryKey(option) is { } categoryKey
                    && CategoryCaptionForKey(categoryKey) is { Length: > 0 } categoryCaption)
                {
                    option.Category = categoryCaption;
                }
            }
            RebuildSearchIndex();
            RebuildNavigationItems(selectedKey);
            ApplyScopeLabels();
            ResetAllButton.Content = AppContext.AppLang.ResetAllSettings;
            UpdateCustomizeToggleText();
            if (_customizeMode)
            {
                ApplyCustomizeChrome();
                UpdateCustomizeFooter();
                RefreshCustomizeStatus();
            }
            if (SearchBox is not null)
            {
                SearchBox.PlaceholderText = AppContext.AppLang.SearchPlaceholder;
                AutomationProperties.SetName(SearchBox, AppContext.AppLang.Search);
            }
            RefreshWarningsAndEnabled();

            // Resolve the same option key in the rebuilt navigation partition.
            _selectedSection = drilledIntoKey;
            _browsingAdvanced = advancedBranch;

            UpdateOptions();
        }
        finally
        {
            _rebuildingContent = false;
        }
        if (offset > 0)
        {
            var target = offset;
            DispatcherQueue.TryEnqueue(() => OptionsControl.SetScrollOffset(target));
        }
    }

    private void RebuildSearchIndex()
    {
        _categoryAliasCache.Clear();
        _optionSearchIndex.Clear();
        RebuildSearchPaths();
        _searchVocabulary = new BilingualSearchVocabulary(
            AppContext.AppLang, EnglishSearchVocabulary.Value, ChineseSearchVocabulary.Value);

        foreach (var category in BrowseCategoryCaptions())
        {
            _categoryAliasCache[category] = CategorySearchAliases(category)
                .Where(alias => !string.IsNullOrEmpty(alias))
                .ToArray();
        }

        foreach (var option in ScopedSettings())
        {
            _optionSearchIndex[option.Key] = BuildSearchEntry(option);
        }
    }

    /// <summary>
    /// Builds an option's search entry.
    ///
    /// The mpv option name is the term people actually arrive with: anyone
    /// carrying settings over from an mpv.conf, or reading the manual, knows
    /// <c>sub-font-size</c> rather than whatever this UI labels it in their
    /// language. Leaving it out made search useless precisely for the users
    /// who knew what they wanted.
    ///
    /// Only authored text enters the index: the option's label/description,
    /// real category/page/group path, existing aliases, raw key, effective mpv
    /// name and declared static choice labels/values. Getters and lazy choice
    /// providers are never invoked, so stored configuration values, runtime
    /// device lists and credentials never become searchable text. Static
    /// choices stay in a low-ranked tier, below names and locations.
    /// </summary>
    private OptionSearchEntry BuildSearchEntry(Option option)
    {
        var category = ScopeCategoryCaption(ScopeCategoryKey(option));
        var path = SearchPathFor(option);
        var aliases = new List<string>();
        aliases.AddRange(GetCategoryAliases(category));
        if (!string.IsNullOrWhiteSpace(option.Section))
        {
            aliases.Add(option.Section);
        }
        // Pre-UI24 authored section names stay secondary aliases; the displayed
        // path still comes from the live rendered page model.
        if (BrowseSectionCaption(option) is { Length: > 0 } sectionAlias)
        {
            aliases.Add(sectionAlias);
        }

        // Past addresses and their authored titles remain searchable on either UI language.
        if (SourcePage(option) is { } source)
        {
            aliases.Add(source);
            var former = SettingsDesktopText.Caption(source);
            if (former.Length == 0) former = SettingsSemanticText.Caption(source);
            if (former.Length == 0 && SettingsBrowsePages.IsVideoPage(source))
                former = VideoPageCaption(source);
            if (source is SettingsTopNavigation.GeneralApplicationPage
                or SettingsTopNavigation.MusicLibraryPage or SettingsTopNavigation.AboutUpdatePage)
            {
                aliases.Add(SettingsBrowsePages.DesktopApplicationPage);
                former = AppContext.AppLang.ShellDesktopApplicationCaption;
            }
            if (former.Length > 0) aliases.Add(former);
        }
        if (option.Key == SettingsComponentCenter.PageKey)
        {
            foreach (var moved in Settings.Where(row => SettingsComponentCenter.IsDlss5Moved(row.Key)))
            {
                aliases.Add(moved.Key);
                aliases.Add(moved.Label);
            }
        }

        // The component centre is one existing option, so it stays one search
        // result. Add only the real page-level labels from existing zh/en
        // resources to its search text; its result is rendered as a navigation
        // card instead of instantiating the page's controls in the result list.
        if (option.Key == SettingsComponentCenter.PageKey)
        {
            var componentVocabulary = ComponentCenterSearch.SearchText(
                AppContext.AppLang, ChineseSearchVocabulary.Value);
            aliases.AddRange(componentVocabulary.Split(
                '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        var values = new List<string>(32);
        foreach (var choice in option.Choices ?? [])
        {
            values.Add(choice.Value);
            values.Add(choice.Label);
        }

        foreach (var item in option.CheckItems ?? [])
        {
            values.Add(item.Value);
            values.Add(item.Label);
        }

        if (_searchVocabulary is { } vocabulary)
        {
            void AddAlternatives(string? localized)
            {
                foreach (var alternate in vocabulary.AlternativesFor(localized))
                {
                    aliases.Add(alternate);
                }
            }

            // Authored zh-CN/en-US vocabulary makes either real name findable
            // from either UI language. Only public AppLang string properties
            // participate; runtime labels, stored values and providers do not.
            foreach (var alias in aliases.ToArray()) AddAlternatives(alias);
            AddAlternatives(option.Label);
            AddAlternatives(option.Description);
            AddAlternatives(option.Section);
            AddAlternatives(path.CategoryCaption);
            AddAlternatives(path.PageCaption);
            AddAlternatives(path.GroupCaption);
            foreach (var choice in option.Choices ?? [])
            {
                AddAlternatives(choice.Label);
            }
            foreach (var item in option.CheckItems ?? [])
            {
                AddAlternatives(item.Label);
            }
        }

        var mpvName = option.Descriptor?.MpvName ?? string.Empty;
        return new OptionSearchEntry
        {
            Key = option.Key,
            Label = option.Label,
            Description = option.Description ?? string.Empty,
            MpvName = mpvName,
            Path = path,
            Aliases = aliases
                .Where(alias => !string.IsNullOrWhiteSpace(alias))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            Values = values
                .Where(value => !string.IsNullOrEmpty(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            Order = Settings.IndexOf(option),
        };
    }

    private IReadOnlyList<string> GetCategoryAliases(string category)
    {
        return _categoryAliasCache.TryGetValue(category, out var aliases)
            ? aliases
            : Array.Empty<string>();
    }

    private const int MaxSearchHistory = 8;

    private void LoadSearchHistory() => RestoreSearchHistorySuggestions();

    /// <summary>Refills the suggestion list with the saved search history
    /// (used at construction and whenever an active query is cleared).</summary>
    private void RestoreSearchHistorySuggestions()
    {
        // The constructor path runs before the window hands over the search box.
        if (SearchBox is null)
        {
            return;
        }
        var history = AppContext.AppSetting.SettingsSearchHistory
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(DecodeHistoryEntry)
            .Take(MaxSearchHistory)
            .ToList();
        SearchBox.ItemsSource = history.Count > 0 ? history : null;
    }

    private void RememberSearchQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return;
        }
        var history = AppContext.AppSetting.SettingsSearchHistory
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(DecodeHistoryEntry)
            .Where(x => !string.Equals(x, query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        history.Insert(0, query);
        AppContext.AppSetting.SettingsSearchHistory = string.Join(",", history.Take(MaxSearchHistory).Select(EncodeHistoryEntry));
    }

    /// <summary>Base64url-encodes one history entry (commas/percent safe, audit A8).</summary>
    private static string EncodeHistoryEntry(string value) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string DecodeHistoryEntry(string value)
    {
        try
        {
            var normalized = value.Replace('-', '+').Replace('_', '/');
            normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
            return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
        }
        catch (FormatException)
        {
            // Legacy histories are stored raw/escaped; keep parsing them.
            try
            {
                return Uri.UnescapeDataString(value);
            }
            catch (UriFormatException)
            {
                return value;
            }
        }
    }

    /// <summary>The currently selected category (localized label).</summary>
    public string? CurrentCategory
    {
        get
        {
            if (!_customizeMode)
            {
                return (CategoryNav.SelectedItem as NavigationViewItem)?.Content as string;
            }

            var key = CurrentCategoryKey;
            if (key is null)
            {
                return null;
            }
            var index = ActiveCategoryKeys.IndexOf(key);
            return index >= 0 ? Categories[index] : null;
        }
    }

    /// <summary>
    /// Stable key of the category a new row would go into. While customizing,
    /// the NavigationView pane is hidden and the folder tree is what the user
    /// is actually navigating, so the tree's selection wins. Falling back to
    /// the pane there is what made "new option" a no-op: the tree had moved on
    /// while the pane still pointed at whatever it held when it was hidden.
    /// </summary>
    private string? CurrentCategoryKey
    {
        get
        {
            if (_customizeMode && ResolveTreeCategoryKey() is { } fromTree)
            {
                return fromTree;
            }

            return CategoryNav.SelectedItem is NavigationViewItem item ? item.Tag as string : null;
        }
    }

    /// <summary>
    /// The category the tree selection belongs to. A selected folder resolves
    /// to its parent category, so adding while a folder is open files the new
    /// row where the user is looking rather than silently doing nothing.
    /// </summary>
    private string? ResolveTreeCategoryKey()
    {
        if (FolderTree.SelectedNode?.Content is not TreeViewNodeContent content)
        {
            return null;
        }

        if (!content.IsSection)
        {
            return content.CategoryKey;
        }

        // A folder node carries no category of its own; look up its parent.
        foreach (var root in FolderTree.RootNodes)
        {
            foreach (var child in root.Children)
            {
                if (ReferenceEquals(child, FolderTree.SelectedNode))
                {
                    return (root.Content as TreeViewNodeContent)?.CategoryKey;
                }
            }
        }

        return null;
    }

    /// <summary>The current vertical scroll offset of the options list.</summary>
    public double CurrentScrollOffset => OptionsControl.GetScrollOffset();

    /// <summary>Refreshes the page after a language switch without recreating it.</summary>
    public void OnLanguageChanged()
    {
        RebuildLocalizedContent();
    }


    /// <summary>Re-runs the passes that read mpv.conf after the file was edited
    /// by hand while the window was open.
    ///
    /// The values themselves need nothing here: they were written into the
    /// settings by MpvSettings.LoadFromConfig before this is called, and the
    /// rows are bound, so the displayed text is already current. What does not
    /// follow from a setting change is anything derived from which options the
    /// file owns - that moved because the file changed, not because a value did,
    /// so it has to be recomputed explicitly. On the UI thread by contract; the
    /// caller marshals.</summary>
    public void OnExternalConfigChanged()
    {
        RefreshWarningsAndEnabled();
    }

    private void RebuildNavigationItems(string? selectedKey)
    {
        CategoryNav.MenuItems.Clear();
        NavigationViewItem? selectedItem = null;
        foreach (var (key, caption) in BrowseCategories())
        {
            var item = new NavigationViewItem
            {
                Content = caption,
                Tag = key,
                Icon = new FontIcon
                {
                    Glyph = GlyphForCategoryKey(key),
                    FontFamily = CreateCategoryIconFont(),
                },
            };
            AutomationProperties.SetAutomationId(item, $"SettingsNav_{key}");
            if (string.Equals(key, selectedKey, StringComparison.Ordinal))
            {
                selectedItem = item;
            }

            // In customize mode the pane entries carry their own edit menu
            // (move up/down, hide), and can be dragged onto each other to
            // reorder, so the sidebar is customizable too.
            if (_customizeMode)
            {
                var index = ActiveCategoryKeys.IndexOf(key);
                ApplyCategoryEditMenu(item, key, index);
                AttachCategoryDrag(item, index);
            }

            CategoryNav.MenuItems.Add(item);
        }

        // A hidden category or section must be recoverable, otherwise hiding is
        // a one-way trip. The restore entry only exists while customizing.
        CategoryNav.FooterMenuItems.Clear();
        if (_customizeMode && HasHiddenLayoutEntries)
        {
            var restore = new NavigationViewItem
            {
                Content = AppContext.AppLang.CustomizeRestoreCategories,
                Icon = new FontIcon { Glyph = "\uE72C" },
            };
            restore.Tapped += (_, _) => EditLayout(RestoreHiddenLayout, RebuildLocalizedContent);
            CategoryNav.FooterMenuItems.Add(restore);
        }

        if (selectedItem is null && !_customizeMode)
        {
            var available = CategoryNav.MenuItems.OfType<NavigationViewItem>()
                .Select(item => item.Tag as string)
                .Where(tag => !string.IsNullOrEmpty(tag))
                .Cast<string>()
                .ToList();
            var remembered = selectedKey ?? SettingsLastCategoryStore.LoadFrom(SettingsLastCategoryPath);
            var effective = SettingsTopNavigation.ResolveInitialCategory(remembered, available);
            selectedItem = CategoryNav.MenuItems.OfType<NavigationViewItem>()
                .FirstOrDefault(item => Equals(item.Tag, effective));
        }
        CategoryNav.SelectedItem = selectedItem
            ?? (CategoryNav.MenuItems.Count > 0 ? CategoryNav.MenuItems[0] : null);
    }

    private void SelectCategory(string category)
    {
        if (CategoryNav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(item => Equals(item.Content, category)) is { } match)
        {
            CategoryNav.SelectedItem = match;
        }
    }

    private async void OnResetAllClick(object sender, RoutedEventArgs e)
    {
        var lang = AppContext.AppLang;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = lang.ResetAllSettings,
            Content = lang.SettingsResetAllConfirm,
            PrimaryButtonText = lang.Reset,
            CloseButtonText = lang.Cancel,
            DefaultButton = ContentDialogButton.Close,
        };
        await SettingsResetRunner.RunAsync(
            confirm: async () => await ShowResetDialogAsync(dialog) == ContentDialogResult.Primary,
            apply: () =>
            {
                AppContext.AppSetting.ResetAll();
                ResetShortcuts();
                UnassociateFiles();
            },
            afterApply: () => ApplyAfterReset(),
            persist: AppContext.WriteManagedMpvConfig,
            success: () =>
            {
                RebuildLocalizedContent();
                ShowResetStatus(lang.SettingsResetAllDone);
            },
            failure: ex =>
            {
                AppContext.AppLogger.Error(ex, "reset all settings failed");
                ShowResetStatus(lang.SettingsResetFailed, isError: true);
            });
    }

    private void ApplyAfterReset(IReadOnlySet<string>? keys = null)
    {
        if (keys is null || keys.Contains(nameof(AppContext.AppSetting.MusicAutoLookup))
            || keys.Contains(nameof(AppContext.AppSetting.MusicMetadataSources)))
        {
            AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.MusicAutoLookup),
                AppContext.AppSetting.MusicAutoLookup);
        }
        mpv_winui.Infrastructure.Common.View.AccentColorManager.Apply();
        foreach (var command in MpvSettings.BuildApplyAllCommands(keys))
        {
            AppContext.SendMpvCommand(command);
        }
        if (App.Window is MainWindow mainWindow)
        {
            mainWindow.UpdateTheme();
            AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.BackdropType), AppContext.AppSetting.BackdropType);
            AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.EnableDebugLog), AppContext.AppSetting.EnableDebugLog);
        }
    }

    private void ShowResetStatus(string text, bool isError = false)
    {
        // Fade in only when the line was blank. Replacing a message that is
        // already on screen should read as a change, not as the line being
        // announced all over again.
        var wasEmpty = string.IsNullOrEmpty(SaveStatusText.Text);

        SaveStatusText.Text = text;
        SaveStatusText.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[
            isError ? "SystemFillColorCriticalBrush" : "SystemFillColorSuccessBrush"];

        if (wasEmpty)
        {
            MotionBehaviors.FadeIn(SaveStatusText);
        }

        // The footer is only on screen while customizing, so the browsing
        // surfaces report through the InfoBar under the header. One message, two
        // hosts, chosen by whether the footer is there to carry it.
        if (!_customizeMode)
        {
            PageStatusBar.Severity = isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
            PageStatusBar.Message = text;
            PageStatusBar.IsOpen = true;
        }

        var generation = ++_resetStatusGeneration;
        _ = ClearResetStatusAsync(generation);
    }

    private async System.Threading.Tasks.Task ClearResetStatusAsync(int generation)
    {
        await System.Threading.Tasks.Task.Delay(3000);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (generation == _resetStatusGeneration)
            {
                SaveStatusText.Text = string.Empty;
                if (PageStatusBar.Severity != InfoBarSeverity.Error)
                {
                    PageStatusBar.IsOpen = false;
                }
            }
        });
    }

    /// <summary>The rebuild updates the options after navigation and search are ready.</summary>
    private bool _rebuildingContent;

    private void CategoryNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_programmaticCategory is not null)
        {
            _programmaticCategory = null;
            return;
        }

        // Rebuilding localized navigation replaces its item instances. A
        // notification for the same stable category is not a navigation.
        if (_restoringNavigation || _rebuildingContent || !SettingsBrowsePages.ChangesCategory(_browseCategoryKey, CurrentCategoryKey))
        {
            return;
        }

        _selectedSection = null;
        _browsingAdvanced = false;
        _searchDebounceTimer.Stop();
        _pendingSearchQuery = string.Empty;
        if (SearchBox is { } search) search.Text = string.Empty;
        UpdateOptions();
        RememberLastCategory(CurrentCategoryKey);
    }

    private void CategoryNav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is NavigationViewItem { Tag: string }
            && SearchBox is { Text.Length: > 0 } search)
        {
            _searchDebounceTimer.Stop();
            _pendingSearchQuery = string.Empty;
            search.Text = string.Empty;
            RestoreSearchHistorySuggestions();
            UpdateOptions();
        }
    }

    /// <summary>
    /// Puts the pane into the shape the width calls for.
    ///
    /// The mode is set here rather than left to PaneDisplayMode="Auto". Both
    /// thresholds were pinned to one value, which leaves the compact band between
    /// them with zero width, and the pane could settle in that degenerate band
    /// coming back from the minimal shape: it returned as an icon rail with no
    /// captions instead of the expanded list.
    /// </summary>
    private void SettingsPage_SizeChanged(object sender, SizeChangedEventArgs e)
        => SettingsWindow.Instance?.UpdateViewportWidth();

    internal void UpdateNarrowLayout(bool narrow)
    {
        if (narrow == IsNarrow)
        {
            return;
        }

        IsNarrow = narrow;
        ApplyPaneMode();
    }

    /// <summary>Gap kept between the footer's status line and its buttons, in DIPs.</summary>
    private const double FooterStatusGap = 12;

    /// <summary>
    /// Bounds the footer's status line so it cannot slide under the action
    /// buttons.
    ///
    /// The two share the footer row but not a column: the line is capped and
    /// centred on the reading column, the buttons are pinned to the window's
    /// right edge. While the window is wide enough for the cap they cannot meet,
    /// because the capped line ends a reading measure short of where the buttons
    /// begin. Narrower than that the line's box fills the footer, and a message
    /// long enough to reach them would be drawn underneath -- the
    /// unsaved-changes warning is shown for as long as the draft is dirty, so
    /// that is not a flicker. Its wrap width is therefore clamped to whatever
    /// room is left once the visible action group has taken its own.
    ///
    /// The reserve is read from the buttons rather than declared as a constant
    /// because their width is not ours to fix: it moves with the language, and it
    /// changes outright when the customize session swaps one group for the other.
    /// Taking the wider of the two costs nothing -- the hidden group measures
    /// zero -- and removes the need to know which one is showing.
    /// </summary>
    private void UpdateFooterStatusWidth()
    {
        var content = FooterBorder.ActualWidth - FooterBorder.Padding.Left - FooterBorder.Padding.Right;
        if (content <= 0)
        {
            return;
        }

        var actions = Math.Max(BrowseActions.ActualWidth, CustomizeActions.ActualWidth);
        var room = content - (actions > 0 ? actions + FooterStatusGap : 0);

        // The second limit is the reading column: past the cap the line is
        // confined by it, below the cap by the room the buttons leave.
        var cap = (double)Application.Current.Resources["MpvContentMaxWidth"];
        SaveStatusText.MaxWidth = Math.Max(0, Math.Min(cap, room));
    }

    /// <summary>
    /// Puts the pane into the shape the width and the user's last choice call for.
    ///
    /// The mode is set here rather than left to PaneDisplayMode="Auto": both
    /// thresholds were pinned to one value, which leaves the compact band between
    /// them with zero width, and the pane could settle in that degenerate band
    /// coming back from the minimal shape, returning as an icon rail with no
    /// captions. IsPaneOpen is forced for the same reason -- LeftMinimal leaves it
    /// true once the pane has been summoned as an overlay, and carrying that into
    /// Left is the other half of that symptom.
    /// </summary>
    private void ApplyPaneMode()
    {
        // Where the content sits now, so the change can be given a journey.
        // Measured rather than derived from a pane width: the two shapes differ
        // by the expanded length minus the icon rail, the rail's width is not a
        // public number, and hard-coding 48 would silently stop matching the
        // day it changes.
        BeginPaneDrawerSlide();

        if (IsNarrow)
        {
            CategoryNav.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
            CategoryNav.IsPaneOpen = false;
        }
        else
        {
            CategoryNav.PaneDisplayMode = _iconOnlyPane
                ? NavigationViewPaneDisplayMode.LeftCompact
                : NavigationViewPaneDisplayMode.Left;
            // Open while expanded, closed while compact: in compact, open means the
            // rail flies out over the content rather than standing beside it.
            CategoryNav.IsPaneOpen = !_iconOnlyPane;
        }

        // The window's top bar owns the button that reopens the pane, so the
        // NavigationView's own stays off in every shape.
        CategoryNav.IsPaneToggleButtonVisible = false;
        SettingsWindow.Instance?.UpdatePaneMode(IsNarrow || _iconOnlyPane);

        ApplyPaneModeButtonLabel();
    }

    private double? _paneSlideFromX;
    private bool _paneSlidePending;

    /// <summary>
    /// Remembers where the content is, so the pane's shape change can be
    /// followed by a slide that makes it look animated.
    ///
    /// Switching <c>PaneDisplayMode</c> between the expanded pane and the icon
    /// rail is instant and cannot be tweened - the pane's width is a layout
    /// property the NavigationView owns. The pane therefore still snaps; what
    /// this buys is that the content beside it does not, which is the half of
    /// the motion the user actually watches. The pane's own edge is the one
    /// part of the transition that remains a cut, and that is a limitation of
    /// the control rather than of the animation.
    /// </summary>
    private void BeginPaneDrawerSlide()
    {
        try
        {
            var toNav = SettingsContentRoot.TransformToVisual(CategoryNav);
            _paneSlideFromX = toNav.TransformPoint(new Windows.Foundation.Point(0, 0)).X;
            _paneSlidePending = true;
        }
        catch
        {
            // Before the first layout there is nothing to measure; skipping the
            // slide is correct and the pane change still happens.
            _paneSlideFromX = null;
            _paneSlidePending = false;
        }
    }

    private void SettingsPage_LayoutUpdated(object? sender, object e)
    {
        if (!_paneSlidePending)
        {
            return;
        }

        _paneSlidePending = false;
        var from = _paneSlideFromX;
        _paneSlideFromX = null;

        if (from is not { } previousX)
        {
            return;
        }

        double nowX;
        try
        {
            var toNav = SettingsContentRoot.TransformToVisual(CategoryNav);
            nowX = toNav.TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        }
        catch
        {
            return;
        }

        // Where the content used to be, relative to where it is now. Starting
        // the translation there and settling to zero replays the move the
        // layout just made, so the content appears to travel with the pane
        // instead of jumping.
        var travelled = previousX - nowX;
        if (Math.Abs(travelled) < 1.0)
        {
            return;
        }

        MotionBehaviors.SettleFrom(
            SettingsContentRoot,
            (float)travelled,
            TimeSpan.FromMilliseconds(GetPaneSlideMs()));
    }

    /// <summary>
    /// The pane slide borrows the section transition's duration so the two read
    /// as the same gesture; both are the settings surface rearranging itself.
    /// </summary>
    private static double GetPaneSlideMs() => MotionTokens.MediumMs;

    /// <summary>The user's immediate icon-only choice, while the window is wide.
    /// Deliberately not persisted: it is a way of looking at the list, not a
    /// setting, and the width still decides the mode when there is no room for
    /// two columns.</summary>
    private bool _iconOnlyPane;

    private void PaneModeButton_Click(object sender, RoutedEventArgs e)
    {
        _iconOnlyPane = !_iconOnlyPane;
        ApplyPaneMode();
    }

    /// <summary>
    /// Names the pane-mode button for the shape it will produce, not the one it is
    /// in. It is a glyph with no caption, so the tooltip and the accessible name
    /// are the only places its meaning can live; both come from the existing
    /// Expand/Collapse keys rather than adding a key to nine language files for a
    /// button only this window shows.
    /// </summary>
    private void ApplyPaneModeButtonLabel()
    {
        var collapsing = !IsNarrow && !_iconOnlyPane;
        var label = collapsing ? AppContext.AppLang.Collapse : AppContext.AppLang.Expand;
        PaneModeGlyph.Glyph = collapsing ? "\uE76C" : "\uE76B";
        ToolTipService.SetToolTip(PaneModeButton, label);
        AutomationProperties.SetName(PaneModeButton, label);
    }

    /// <summary>True while the pane is in its narrow shape. The window's top bar
    /// shows its own pane button in that state and calls <see cref="TogglePane"/>.</summary>
    public bool IsNarrow { get; private set; }

    /// <summary>Opens or closes the pane in the narrow shape, where it comes out
    /// over the content the way the Windows 11 settings pane does.</summary>
    public void TogglePane() => CategoryNav.IsPaneOpen = !CategoryNav.IsPaneOpen;

    /// <summary>The search box lives in the settings window's top bar;
    /// SettingsWindow hands it over before navigation so all search
    /// behaviour (history, debounce, suggestions) stays on this page.</summary>
    internal AutoSuggestBox? SearchBox { get; private set; }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        // The constructor rebuilds content before the box exists (the frame
        // instantiates the page by type); the top-bar box arrives here, and
        // the bits the constructor skipped get applied now.
        if (e.Parameter is AutoSuggestBox box && SearchBox is null)
        {
            SearchBox = box;
            SearchBox.PlaceholderText = AppContext.AppLang.SearchPlaceholder;
            AutomationProperties.SetName(SearchBox, AppContext.AppLang.Search);
            RestoreSearchHistorySuggestions();
        }

        // The pane-mode button's accessible name and tooltip, applied once per page.
        //
        // **Why here, and what it fixes.** `ApplyPaneModeButtonLabel()` is the only code
        // that calls `AutomationProperties.SetName(PaneModeButton, ...)` and sets its
        // tooltip, and it was reachable only from `ApplyPaneMode()`, which runs only from
        // `SettingsPage_SizeChanged`. That handler returns early when the width CLASS has
        // not changed, and at the settings window's default size the class is "not narrow"
        // while `IsNarrow` also starts false -- so on the common path the method never ran.
        //
        // Measured on the deployed build: `PaneModeButton` had `Name == ""` and
        // `HelpText == ""` while `IsEnabled`, `IsKeyboardFocusable` and its 405x49 box were
        // all normal. Every neighbouring control in the same window reported correctly
        // (`SearchBox` = 搜索, `CustomizeToggle` = 自定义, `PaneToggleButton` = 设置), which
        // is what made this a real defect rather than a UIA quirk: the one control that
        // opens the navigation pane was announced as nothing.
        //
        // Resizing did not repair it either: at 900 DIP the narrow layout swaps this button
        // out, and returning to a wide window rebuilds the pane button without ever
        // crossing the early-return guard.
        ApplyPaneModeButtonLabel();
    }

    internal void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        var query = SearchBox?.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(query))
        {
            _searchDebounceTimer.Stop();
            _pendingSearchQuery = string.Empty;
            RestoreSearchHistorySuggestions();
            UpdateOptions();
            return;
        }

        // Debounce: wait for the user to pause before scanning the tree.
        _pendingSearchQuery = query;
        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Start();
    }

    private void ApplySearchQuery(string query)
    {
        // The search box belongs to the window's top bar, so it can be absent
        // while this page is still coming up; without it there is no query to
        // show results for.
        if (SearchBox is null)
        {
            return;
        }

        // Searching leaves the section drill-down: the global result list
        // spans sections, so a stale _selectedSection would filter it away.
        _selectedSection = null;
        _browsingAdvanced = false;
        // Global results: every matching option across categories is shown in
        // one flat list for now; grouping/highlighting arrives with the
        // search-results view in the next stage.
        var categoryMatches = BrowseCategoryCaptions()
            .Where(c => FuzzyMatch(query, c))
            .ToList();
        // Ranked, then stable by page order: search now indexes choice values
        // and mpv option names, which multiplies the hits for a common query.
        // Ordering by tier keeps "auto" from burying the rows actually named
        // "Auto" under every switch that merely accepts auto.
        var optionMatches = RankedSearchMatches(query);
        UpdateOptions();
        SearchBox.ItemsSource = categoryMatches.Count > 0
            ? categoryMatches
            : optionMatches.Select(o => ScopeCategoryCaption(ScopeCategoryKey(o))).Distinct().ToList();
    }

    internal void SearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        // The search box belongs to the window's top bar and arrives as a
        // navigation parameter, so it can still be missing here.
        if (SearchBox is null)
        {
            return;
        }

        if (args.SelectedItem is string category && BrowseCategoryCaptions().Contains(category))
        {
            SearchBox.Text = string.Empty;
            SelectCategory(category);
        }
    }

    internal void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (SearchBox is null)
        {
            return;
        }

        _searchDebounceTimer.Stop();

        if (args.ChosenSuggestion is string suggested && BrowseCategoryCaptions().Contains(suggested))
        {
            SearchBox.Text = string.Empty;
            SelectCategory(suggested);
            RememberSearchQuery(suggested);
            return;
        }

        var query = sender.Text?.Trim() ?? string.Empty;
        var match = BrowseCategoryCaptions().FirstOrDefault(c => FuzzyMatch(query, c));
        if (match is not null)
        {
            SearchBox.Text = string.Empty;
            SelectCategory(match);
            RememberSearchQuery(query);
            return;
        }

        if (TopSearchMatch(query) is { } option)
        {
            RememberSearchQuery(query);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (SearchBox?.Text.Trim() == query)
                {
                    ApplySearchQuery(query);
                    OptionsControl.ScrollToOption(option.Key);
                }
            });
        }
    }

    private bool FuzzyMatch(string query, string category)
    {
        if (ContainsFuzzy(query, category))
        {
            return true;
        }

        foreach (var alias in GetCategoryAliases(category))
        {
            if (ContainsFuzzy(query, alias))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The current searchable entry for an option. The prebuilt index
    /// is normally present; a rebuild caught mid-flight gets a minimal live
    /// entry so a hit is never silently dropped.</summary>
    private OptionSearchEntry EntryFor(Option option) =>
        _optionSearchIndex.TryGetValue(option.Key, out var entry)
            ? entry
            : new OptionSearchEntry
            {
                Key = option.Key,
                Label = option.Label,
                Description = option.Description ?? string.Empty,
                MpvName = option.Descriptor?.MpvName ?? string.Empty,
                Path = SearchPathFor(option),
                Order = Settings.IndexOf(option),
            };

    /// <summary>Every option matching the query, best tier first then stable
    /// source order. Live typing, state restore and grouping all funnel through
    /// this so they cannot drift into different ranked lists.</summary>
    private List<OptionSearchEntry> RankedSearchEntries(string query) =>
        SettingsSearch.Search(
            ScopedSettings().Where(option => option.IsVisible).Select(EntryFor),
            query);

    private List<Option> RankedSearchMatches(string query)
    {
        var byKey = Settings
            .GroupBy(option => option.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        return RankedSearchEntries(query)
            .Select(entry => byKey.GetValueOrDefault(entry.Key))
            .OfType<Option>()
            .ToList();
    }

    /// <summary>The single best match, or null. Enter-to-scroll uses this so
    /// it lands on the row the user sees at the top of the list.</summary>
    private Option? TopSearchMatch(string query) => RankedSearchMatches(query).FirstOrDefault();

    private static bool ContainsFuzzy(string query, string target)
    {
        if (target.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var targetIndex = 0;
        foreach (var queryChar in query)
        {
            var matched = false;
            while (targetIndex < target.Length)
            {
                if (char.ToLowerInvariant(target[targetIndex]) == char.ToLowerInvariant(queryChar))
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

    /// <summary>
    /// Returns extra search spellings for a category: pinyin for Chinese,
    /// romaji for Japanese and romanization for Korean, plus English terms
    /// so the search box stays useful regardless of the UI language.
    /// </summary>
    private static IEnumerable<string> CategorySearchAliases(string category)
    {
        var language = string.IsNullOrWhiteSpace(AppContext.AppSetting.CurrentLanguage)
            ? "en-US"
            : AppContext.AppSetting.CurrentLanguage;

        if (language == "zh-CN")
        {
            yield return PinyinSpelling(category);
            yield return PinyinInitials(category);
        }

        if (RomajiAliases.TryGetValue(language, out var aliases)
            && aliases.TryGetValue(category, out var alias)
            && !string.IsNullOrEmpty(alias))
        {
            yield return alias;
        }
    }

    /// <summary>Full pinyin (no tone marks) for every Chinese character in the string.</summary>
    private static string PinyinSpelling(string text)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (PinyinTable.TryGetValue(ch, out var syllable))
            {
                builder.Append(syllable);
            }
            else if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }
        return builder.ToString();
    }

    /// <summary>First letter of each syllable, e.g. 快捷键 → kjj.</summary>
    private static string PinyinInitials(string text)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (PinyinTable.TryGetValue(ch, out var syllable))
            {
                builder.Append(syllable[0]);
            }
            else if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }
        return builder.ToString();
    }

    private static readonly Dictionary<char, string> PinyinTable = new()
    {
        ['桌'] = "zhuo", ['面'] = "mian", ['播'] = "bo", ['放'] = "fang",
        ['轨'] = "gui", ['道'] = "dao", ['选'] = "xuan", ['择'] = "ze",
        ['记'] = "ji", ['忆'] = "yi", ['视'] = "shi", ['频'] = "pin",
        ['音'] = "yin", ['字'] = "zi", ['幕'] = "mu", ['窗'] = "chuang",
        ['口'] = "kou", ['解'] = "jie", ['封'] = "feng", ['装'] = "zhuang",
        ['缓'] = "huan", ['存'] = "cun", ['网'] = "wang", ['络'] = "luo",
        ['输'] = "shu", ['入'] = "ru", ['快'] = "kuai", ['捷'] = "jie",
        ['键'] = "jian", ['截'] = "jie", ['屏'] = "ping", ['测'] = "ce",
        ['试'] = "shi", ['渲'] = "xuan", ['染'] = "ran", ['器'] = "qi",
        ['项'] = "xiang", ['同'] = "tong", ['步'] = "bu", ['程'] = "cheng",
        ['序'] = "xu", ['稍'] = "shao", ['后'] = "hou", ['观'] = "guan",
        ['看'] = "kan",
        ['常'] = "chang", ['规'] = "gui", ['外'] = "wai", ['乐'] = "le",
        ['组'] = "zu", ['件'] = "jian", ['与'] = "yu", ['关'] = "guan",
        ['于'] = "yu", ['操'] = "cao", ['作'] = "zuo",
    };

    /// <summary>Romaji/romanized spellings for categories in non-Latin UI languages.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> RomajiAliases = new(StringComparer.Ordinal)
    {
        ["ja-JP"] = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["デスクトップ"] = "desukutoppu desktop",
            ["再生"] = "saisei playback",
            ["トラック選択"] = "torakkusentaku track selection",
            ["後で見る"] = "atodemiru watch later",
            ["映像"] = "eizou video",
            ["音声"] = "onsei audio",
            ["字幕"] = "jimaku subtitle",
            ["ウィンドウ"] = "uindou window",
            ["デマルチプレクサ"] = "demaruchipurekusa demuxer",
            ["キャッシュ"] = "kyasshu cache",
            ["ネットワーク"] = "nettowaaku network",
            ["入力"] = "nyuuryoku input",
            ["ショートカット"] = "shaatokatto shortcut",
            ["スクリーンショット"] = "sukuriinshotto screenshot",
            ["テスト"] = "tesuto test",
            ["GPU レンダラーオプション"] = "gpu renderaa opushon gpu renderer",
            ["ビデオ同期"] = "bideo douki video sync",
        },
        ["ko-KR"] = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["데스크톱"] = "deseukeutop desktop",
            ["재생"] = "jaesaeng playback",
            ["트랙 선택"] = "teuraek seontaek track selection",
            ["나중에 보기"] = "najunge bogi watch later",
            ["비디오"] = "bidio video",
            ["오디오"] = "odio audio",
            ["자막"] = "jamak subtitle",
            ["창"] = "chang window",
            ["디먹서"] = "dimeokseo demuxer",
            ["캐시"] = "kaesi cache",
            ["네트워크"] = "neteuwokeu network",
            ["입력"] = "imnyeok input",
            ["단축키"] = "danchukki shortcut",
            ["스크린샷"] = "seukeurinsyat screenshot",
            ["테스트"] = "teseuteu test",
            ["GPU 렌더러 옵션"] = "gpu rendeo opyeon gpu renderer",
            ["비디오 동기화"] = "bidio donggihwa video sync",
        },
    };

    /// <summary>
    /// Plays the content transition when the settings tree moves to a different
    /// view: another section, the category overview, or the customize surface.
    ///
    /// Keyed on the view rather than run unconditionally at the end of
    /// <see cref="UpdateOptions"/> - that method also runs for a language
    /// switch, a settings reset, a customize edit and the initial build, and
    /// pulsing the whole list on each of those would read as a glitch rather
    /// than as a transition.
    ///
    /// The first render is skipped for the same reason: there is nothing to
    /// transition from, and animating the page in on open would make the window
    /// feel slower than it is.
    /// </summary>
    private void AnimateViewChange()
    {
        var view = _customizeMode
            ? "customize"
            : $"{CurrentCategoryKey}:{_browsingAdvanced}:{_selectedSection ?? "overview"}";

        if (string.Equals(view, _lastMotionView, StringComparison.Ordinal))
        {
            return;
        }

        var isFirstRender = string.IsNullOrEmpty(_lastMotionView);
        _lastMotionView = view;

        if (isFirstRender)
        {
            return;
        }

        if (!_customizeMode)
        {
            // Each navigation target starts at its first card or row. Rebuilds
            // of the same view (including language changes) keep their offset.
            BrowseHost.ChangeView(null, 0, null, true);
        }

        // The scroll viewer, not the list inside it: animating the list would
        // leave the scrollbar and the surrounding padding sitting still while
        // the cards slid underneath them.
        var target = _customizeMode ? (FrameworkElement)CustomizeRoot : BrowseHost;
        MotionBehaviors.SectionSwitch(target);
    }

    private void UpdateOptions()
    {
        _browseCategoryKey = CurrentCategoryKey;
        if (!SettingsComponentCenter.IsPageSelection(_selectedSection))
        {
            ClearComponentCenterFocusRequest();
        }
        // Capture the previous scroll offset before moving to the new page.
        TrackBrowseNavigation();
        AnimateViewChange();
        FeaturedHost.Visibility = Visibility.Collapsed;
        FeaturedHeading.Visibility = Visibility.Collapsed;
        SupportHost.Visibility = Visibility.Collapsed;
        OptionsControl.SectionCaptionSelector = BrowseSectionCaption;
        OptionsControl.ShowSectionDescriptions = false;

        var showTools = !_customizeMode && CurrentCategoryKey == "about";
        CustomizeToggle.Visibility = showTools ? Visibility.Visible : Visibility.Collapsed;
        var toolsVisibility = showTools ? Visibility.Visible : Visibility.Collapsed;
        ResetAllButton.Visibility = toolsVisibility;
        ToolsActionDivider.Visibility = toolsVisibility;

        // Browse pages carry their actions in the page menu beside the
        // breadcrumb; the footer is the customize session's toolbar only. That
        // strip used to be on screen on every page whatever it held.
        FooterBorder.Visibility = _customizeMode ? Visibility.Visible : Visibility.Collapsed;

        // Customize mode owns the layout: the bookmark-manager surface (folder
        // tree + the selected node's cards) replaces the browsing view. The
        // tree is rebuilt here so its labels follow the language and its node
        // set follows the current option tree.
        if (_customizeMode)
        {
            // UpdateOptions runs on every rebuild — the constructor, a language
            // switch, a reset, the customize toggle — and the browsing branch
            // below re-shows BreadcrumbBar unconditionally. Re-assert the mode's
            // own visibility here so a rebuild triggered while customizing
            // cannot leave the trail sitting on top of the tree.
            BrowseHost.Visibility = Visibility.Collapsed;
            CustomizeRoot.Visibility = Visibility.Visible;
            BreadcrumbBar.Visibility = Visibility.Collapsed;
            SectionsHost.Visibility = Visibility.Collapsed;
            ResetButton.IsEnabled = true;
            BuildCustomizeTree();
            UpdateCustomizePane();

            // Both hosts must lay out before the cards can be measured; the
            // pane is filled here and its containers are realised on the next
            // pass.
            CustomizeRoot.UpdateLayout();
            // Neither branch below reaches UpdateBrowseNavigation, so the NVIDIA
            // card's refresh is stopped here rather than left running for a page
            // that is no longer on screen.
            SyncNvidiaStatusTimer(null);
            return;
        }

        // Can run from the constructor (the navigation's initial
        // SelectionChanged) before the top-bar search box is handed over.
        var query = SearchBox?.Text?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(query))
        {
            HideDesignedPage();
            // Global search results span categories and sections, so the
            // drill-down state and "reset current category" have no visible
            // target until the query is cleared.
            ResetButton.IsEnabled = false;
            SectionsHost.Visibility = Visibility.Collapsed;
            BreadcrumbBar.Visibility = Visibility.Collapsed;
            OptionsControl.Visibility = Visibility.Visible;

            // Results span categories, so no caption is "the page itself" --
            // every section header is useful context here.
            OptionsControl.CategoryCaption = null;
            // Search results are individual rows. No cards are registered for
            // this list, so nothing can fold a result away.
            OptionsControl.SetSectionCards([]);
            OptionsControl.ShowAdvancedRows = true;
            OptionsControl.SearchGroups = BuildSearchGroups(query);
            ShowScopedOptions(RankedSearchMatches(query), searchResults: true);
            // A search result list is not the card, even when the query matches
            // one of its rows: the rows are shown flat, out of the page.
            SyncNvidiaStatusTimer(null);
            return;
        }

        UpdateBrowseNavigation();
    }
}
