using Microsoft.UI.Xaml;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.SettingsModel;
using mpv_winui.Lexicon.Language;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>A page the video home offers, with the data that page already publishes.</summary>
internal sealed record ShellNavTarget(string Address, string Caption, string Description, string Glyph);

/// <summary>
/// The designed pages (the last surface is the add-shader dialog).
///
/// <para>Each one is a list of keys and the order they should appear in. The keys
/// are the option tree's own keys, resolved to the very <see cref="Option"/>
/// instances the classic list renders, so a switch here and a switch there are
/// the same switch: one stored value, one setter, one dependency gate.</para>
///
/// <para>Nothing is dropped silently. A key the design names but the tree does
/// not contain (hidden by the user, removed by a build) is skipped, and any row
/// of the page the design does not mention is appended under its own section
/// caption. That is what keeps "this is a redesign of the page" from meaning
/// "this is a subset of the page".</para>
///
/// <para>Navigation rows carry the <em>address</em> of the page they open (its
/// browse group id), never its caption and never a row key. The previous round
/// used a row key here and the click resolved to nothing, which is how a click
/// on the DLSS 5 row fell back to the video overview.</para>
/// </summary>
internal static class SettingsShellDesigns
{
    /// <summary>The one homepage design. Every settings category uses it, so a
    /// category root cannot regress to a wall of editors or one-row links.</summary>
    internal const string NavigationHome = "settings-navigation-home";
    internal const string NvidiaPage = SettingsBrowsePages.VideoNvidiaGroup;
    internal const string Dlss5Page = SettingsBrowsePages.VideoDlss5Group;
    internal const string FiltersPage = SettingsBrowsePages.VideoFiltersShadersGroup;
    internal const string ShaderSettingsPage = SettingsBrowsePages.VideoShaderSettingsGroup;

    /// <summary>UI17 network detail addresses (the same ids GroupOverride publishes).</summary>
    internal const string NetworkCachePage = "cache";
    internal const string NetworkDemuxerPage = "demuxer";

    /// <summary>UI22 network detail addresses (the same ids GroupOverride publishes).</summary>
    internal const string NetworkHttpPage = "http";
    internal const string NetworkConnectionPage = "connection";
    internal const string NetworkStreamPage = "stream";

    /// <summary>The design that renders one browse page, or null for the classic list.</summary>
    internal static string? DesignFor(string? groupKey) => groupKey switch
    {
        NvidiaPage => NvidiaPage,
        Dlss5Page => Dlss5Page,
        FiltersPage => FiltersPage,
        ShaderSettingsPage => ShaderSettingsPage,
        SettingsBrowsePages.VideoDecodePage => SettingsBrowsePages.VideoDecodePage,
        SettingsBrowsePages.VideoOutputPage => SettingsBrowsePages.VideoOutputPage,
        SettingsBrowsePages.VideoImagePage => SettingsBrowsePages.VideoImagePage,
        SettingsBrowsePages.VideoScalePage => SettingsBrowsePages.VideoScalePage,
        SettingsBrowsePages.VideoHdrPage => SettingsBrowsePages.VideoHdrPage,
        SettingsBrowsePages.VideoInterpolationGroup => SettingsBrowsePages.VideoInterpolationGroup,
        SettingsBrowsePages.VideoSyncPage => SettingsBrowsePages.VideoSyncPage,
        SettingsBrowsePages.VideoScreenshotPage => SettingsBrowsePages.VideoScreenshotPage,
        SettingsBrowsePages.DesktopAppearancePage => SettingsBrowsePages.DesktopAppearancePage,
        SettingsBrowsePages.DesktopWindowPage => SettingsBrowsePages.DesktopWindowPage,
        SettingsBrowsePages.DesktopPipPage => SettingsBrowsePages.DesktopPipPage,
        SettingsBrowsePages.DesktopInputPage => SettingsBrowsePages.DesktopInputPage,
        SettingsBrowsePages.DesktopSystemPage => SettingsBrowsePages.DesktopSystemPage,
        SettingsBrowsePages.DesktopApplicationPage => SettingsBrowsePages.DesktopApplicationPage,
        SettingsTopNavigation.GeneralApplicationPage => SettingsTopNavigation.GeneralApplicationPage,
        SettingsTopNavigation.AboutUpdatePage => SettingsTopNavigation.AboutUpdatePage,
        SettingsTopNavigation.MusicLibraryPage => SettingsTopNavigation.MusicLibraryPage,
        SettingsBrowsePages.DesktopPlaybackPage => SettingsBrowsePages.DesktopPlaybackPage,
        SettingsBrowsePages.DesktopMediaPage => SettingsBrowsePages.DesktopMediaPage,
        SettingsBrowsePages.DesktopEncodingPage => SettingsBrowsePages.DesktopEncodingPage,
        SettingsBrowsePages.DesktopColourGpuPage => SettingsBrowsePages.DesktopColourGpuPage,
        SettingsBrowsePages.DesktopConfigPage => SettingsBrowsePages.DesktopConfigPage,
        SettingsBrowsePages.AudioOutputPage => SettingsBrowsePages.AudioOutputPage,
        SettingsBrowsePages.SubtitlesPositionPage => SettingsBrowsePages.SubtitlesPositionPage,
        SettingsBrowsePages.SubtitlesAssPage => SettingsBrowsePages.SubtitlesAssPage,
        SettingsBrowsePages.SubtitlesFilterPage => SettingsBrowsePages.SubtitlesFilterPage,
        NetworkCachePage => NetworkCachePage,
        NetworkDemuxerPage => NetworkDemuxerPage,
        NetworkHttpPage => NetworkHttpPage,
        NetworkConnectionPage => NetworkConnectionPage,
        NetworkStreamPage => NetworkStreamPage,
        SettingsBrowsePages.OsdBehaviorPage => SettingsBrowsePages.OsdBehaviorPage,
        SettingsBrowsePages.OsdAppearancePage => SettingsBrowsePages.OsdAppearancePage,
        SettingsBrowsePages.OsdTextPage => SettingsBrowsePages.OsdTextPage,
        SettingsBrowsePages.OsdPositionPage => SettingsBrowsePages.OsdPositionPage,
        SettingsBrowsePages.OsdMetadataPage => SettingsBrowsePages.OsdMetadataPage,
        SettingsBrowsePages.OsdOptionsPage => SettingsBrowsePages.OsdOptionsPage,
        SettingsBrowsePages.ShortcutInputPage => SettingsBrowsePages.ShortcutInputPage,
        SettingsBrowsePages.ShortcutPlaybackPage => SettingsBrowsePages.ShortcutPlaybackPage,
        SettingsBrowsePages.ShortcutMediaPage => SettingsBrowsePages.ShortcutMediaPage,
        SettingsBrowsePages.ShortcutToolsPage => SettingsBrowsePages.ShortcutToolsPage,
        SettingsBrowsePages.ToolsConfigPage => SettingsBrowsePages.ToolsConfigPage,
        SettingsBrowsePages.ToolsDiagnosticsPage => SettingsBrowsePages.ToolsDiagnosticsPage,
        SettingsTopNavigation.AssociationsPage or SettingsTopNavigation.ControlBarPage
            or SettingsTopNavigation.ChannelsPage or SettingsTopNavigation.AudioSyncPage
            or SettingsTopNavigation.RecognitionPage or SettingsTopNavigation.MousePage
            or SettingsTopNavigation.TouchPage or SettingsTopNavigation.HomeNavigationPage => groupKey,
        _ when SettingsBrowsePages.IsSemanticPage(groupKey) => groupKey,
        _ => null,
    };

    // Project existing groups onto the actual page. A builder can only claim its own
    // rows. This also prevents an option moved to a custom folder leaking back into
    // its old page or appearing in the wrong reset scope.
    internal static SettingsShellPage? BuildProjected(
        string design, IReadOnlyDictionary<string, Option> tree, IReadOnlyList<Option> leafRows,
        IReadOnlyList<ShellNavTarget> navigation, Func<Option, bool>? canReset,
        FiltersShellListControl? shaderList, Func<Option, string?> sourcePage, string? title)
    {
        if (design is NavigationHome or SettingsTopNavigation.HomeNavigationPage)
            return Build(design, tree, leafRows, navigation, canReset, shaderList, title);

        var groups = new List<SettingsShellGroup>();
        bool continuous = false;
        foreach (var source in leafRows.GroupBy(row => sourcePage(row) ?? design)
                     .OrderBy(group => group.Key == design ? 0 : 1))
        {
            var rows = source.ToList();
            var local = rows.ToDictionary(row => row.Key, StringComparer.Ordinal);
            // This is a navigation link, not a second editor for the detail setting.
            if (design == NvidiaPage && tree.TryGetValue("ActionDlss5Preview", out var preview))
                local.TryAdd(preview.Key, preview);

            var model = Build(source.Key, local, rows, [], canReset, shaderList);
            if (model is null) return null;
            continuous |= model.ContinuousGroups;
            foreach (var group in model.Groups.Where(g => g.Items.Count > 0))
            {
                // Legacy layouts used disclosure for any long parameter list.
                // Only the dependent OSD timeouts need a secondary disclosure.
                groups.Add(new SettingsShellGroup
                {
                    Caption = group.Caption.Length == 0 && source.Key != design ? model.Title : group.Caption,
                    Items = group.Items,
                    Note = group.Note,
                    IsExpander = group.IsExpander && local.ContainsKey("MetadataOsdEnabled")
                        && group.Items.Any(item => item.Key == "MetadataOsdAutohideStatusTimeout"),
                    DefaultExpanded = group.DefaultExpanded,
                });
            }
        }

        // The device and audio splits are short subjects. A single disclosure
        // labelled for a former neighbour (wheel, pitch, etc.) is misleading.
        if (design is SettingsTopNavigation.MousePage or SettingsTopNavigation.TouchPage
            or SettingsTopNavigation.AudioSyncPage or SettingsTopNavigation.ChannelsPage
            or SettingsTopNavigation.RecognitionPage or SettingsTopNavigation.ControlBarPage
            or SettingsTopNavigation.AssociationsPage)
        {
            groups = [Group(string.Empty, groups.SelectMany(group => group.Items).ToList())];
        }
        return new SettingsShellPage
        {
            Title = title ?? string.Empty,
            Groups = groups,
            ContinuousGroups = continuous,
        };
    }

    internal static SettingsShellPage? Build(
        string design,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        IReadOnlyList<ShellNavTarget> navigation,
        Func<Option, bool>? canReset,
        FiltersShellListControl? shaderList,
        string? navigationTitle = null)
    {
        var lang = AppContext.AppLang;
        return design switch
        {
            NavigationHome => BuildNavigationHome(navigation, navigationTitle ?? string.Empty),
            NvidiaPage => BuildNvidia(lang, tree, leafRows, canReset),
            Dlss5Page => BuildDlss5(lang, tree, leafRows, canReset),
            FiltersPage => BuildFilters(lang, tree, leafRows, canReset, shaderList),
            ShaderSettingsPage => BuildShaderSettings(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopAppearancePage => BuildDesktopAppearance(lang, tree, leafRows, canReset),
            SettingsTopNavigation.HomeNavigationPage => BuildHomeNavigation(lang, tree),
            SettingsBrowsePages.DesktopWindowPage => BuildDesktopWindow(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopPipPage => BuildDesktopPip(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopInputPage => BuildDesktopInput(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopSystemPage => BuildDesktopSystem(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopApplicationPage => BuildDesktopApplication(lang, tree, leafRows, canReset),
            SettingsTopNavigation.GeneralApplicationPage => BuildGeneralApplication(lang, tree, leafRows, canReset),
            SettingsTopNavigation.AboutUpdatePage => BuildAboutUpdate(lang, tree, leafRows, canReset),
            SettingsTopNavigation.MusicLibraryPage => BuildMusicLibrary(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopPlaybackPage => BuildDesktopPlayback(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopMediaPage => BuildDesktopMedia(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopEncodingPage => BuildDesktopEncoding(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopColourGpuPage => BuildDesktopColourGpu(lang, tree, leafRows, canReset),
            SettingsBrowsePages.DesktopConfigPage => BuildDesktopConfig(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoDecodePage => BuildVideoDecode(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoOutputPage => BuildVideoOutput(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoImagePage => BuildVideoImage(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoScalePage => BuildVideoScale(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoHdrPage => BuildVideoHdr(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoInterpolationGroup => BuildInterpolation(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoSyncPage => BuildVideoSync(lang, tree, leafRows, canReset),
            SettingsBrowsePages.VideoScreenshotPage => BuildVideoScreenshot(lang, tree, leafRows, canReset),
        SettingsBrowsePages.AudioVolumePage => BuildAudioVolume(lang, tree, leafRows, canReset),
        SettingsBrowsePages.AudioOutputPage => BuildAudioOutput(lang, tree, leafRows, canReset),
        SettingsBrowsePages.AudioQualityPage => BuildAudioQuality(lang, tree, leafRows, canReset),
        SettingsBrowsePages.SubtitlesBehaviorPage => BuildSubtitlesBehavior(lang, tree, leafRows, canReset),
        SettingsBrowsePages.SubtitlesStylePage => BuildSubtitlesStyle(lang, tree, leafRows, canReset),
        SettingsBrowsePages.SubtitlesPositionPage => BuildSubtitlesPosition(lang, tree, leafRows, canReset),
        SettingsBrowsePages.SubtitlesAssPage => BuildSubtitlesAss(lang, tree, leafRows, canReset),
        SettingsBrowsePages.SubtitlesFilterPage => BuildSubtitlesFilter(lang, tree, leafRows, canReset),
        NetworkCachePage => BuildNetworkCache(lang, tree, leafRows, canReset),
        NetworkDemuxerPage => BuildNetworkDemuxer(lang, tree, leafRows, canReset),
            NetworkHttpPage => BuildNetworkHttp(lang, tree, leafRows, canReset),
            NetworkConnectionPage => BuildNetworkConnection(lang, tree, leafRows, canReset),
            NetworkStreamPage => BuildNetworkStream(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdBehaviorPage => BuildOsdBehavior(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdAppearancePage => BuildOsdAppearance(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdTextPage => BuildOsdText(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdPositionPage => BuildOsdPosition(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdMetadataPage => BuildOsdMetadata(lang, tree, leafRows, canReset),
            SettingsBrowsePages.OsdOptionsPage => BuildOsdOptions(lang, tree, leafRows, canReset),
            SettingsBrowsePages.ShortcutInputPage => BuildShortcutInput(lang, tree, leafRows, canReset),
            SettingsBrowsePages.ShortcutPlaybackPage => BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.ShortcutSectionPlayback),
            SettingsBrowsePages.ShortcutMediaPage => BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.SettingsShortcutMediaGroup),
            SettingsBrowsePages.ShortcutToolsPage => BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.ShortcutSectionTools),
            SettingsBrowsePages.ToolsConfigPage => BuildToolsConfig(lang, tree, leafRows, canReset),
            SettingsBrowsePages.ToolsDiagnosticsPage => BuildToolsDiagnostics(lang, tree, leafRows, canReset),
            _ when SettingsBrowsePages.IsSemanticPage(design) =>
                BuildSemanticDetail(design, tree, leafRows, canReset),
            _ => null,
        };
    }

    /// <summary>One row for one option, with the design's own glyph when it names one.</summary>
    private static SettingsShellItem? Row(
        IReadOnlyDictionary<string, Option> tree,
        string key,
        string? navigation = null,
        string? glyph = null,
        string? caption = null,
        string? description = null,
        Func<Option, bool>? canReset = null,
        bool wide = false)
    {
        if (!tree.TryGetValue(key, out var option) || option.IsHiddenByUser)
        {
            return null;
        }

        return new SettingsShellItem
        {
            Key = key,
            Setting = option,
            NavigationTag = navigation,
            Glyph = glyph,
            Caption = caption,
            Description = description,
            CanReset = canReset?.Invoke(option) is true,
            Wide = wide,
        };
    }

    private static List<SettingsShellItem> Rows(
        IReadOnlyDictionary<string, Option> tree,
        Func<Option, bool>? canReset,
        params string[] keys) =>
        keys.Select(key => Row(tree, key, canReset: canReset)).OfType<SettingsShellItem>().ToList();

    /// <summary>The rows that resolved, in argument order: a design names its rows by hand here.</summary>
    private static List<SettingsShellItem> One(params SettingsShellItem?[] items) =>
        items.OfType<SettingsShellItem>().ToList();

    /// <summary>One captioned block of live option rows. An expander is a
    /// purpose-specific second tier, never a catch-all advanced bucket.</summary>
    private static SettingsShellGroup Group(
        string caption,
        List<SettingsShellItem> items,
        bool expander = false) => new()
    {
        Caption = caption,
        Items = items,
        IsExpander = expander,
    };

    /// <summary>
    /// Appends the rows of the page that no group claimed, under their own
    /// section caption. Empty in a healthy build; it exists so that a page which
    /// loses a row fails visibly (an extra group with a section caption) instead
    /// of quietly shrinking.
    /// </summary>
    private static List<SettingsShellGroup> AppendLeftovers(
        List<SettingsShellGroup> groups, IReadOnlyList<Option> leafRows, Func<Option, bool>? canReset)
    {
        var rendered = groups
            .SelectMany(group => group.Items)
            .Select(item => item.Key)
            .ToHashSet(StringComparer.Ordinal);

        var leftovers = leafRows
            .Where(option => !rendered.Contains(option.Key) && !option.IsHiddenByUser)
            .ToList();
        if (leftovers.Count == 0)
        {
            return groups;
        }

        var caption = string.Join(" · ", leftovers
            .Select(option => option.Section)
            .Where(section => !string.IsNullOrWhiteSpace(section))
            .Distinct(StringComparer.Ordinal));

        groups.Add(new SettingsShellGroup
        {
            Caption = caption,
            Items = leftovers.Select(option => new SettingsShellItem
            {
                Key = option.Key,
                Setting = option,
                CanReset = canReset?.Invoke(option) is true,
            }).ToList(),
        });
        return groups;
    }

    /// <summary>
    /// The shared category overview: every target is a whole-card navigation
    /// item built from the current browse projection. It never calls <see cref="Row"/>
    /// or <see cref="AppendLeftovers"/>: settings stay on their detail page even
    /// when a group happens to contain one applicable row.
    /// </summary>
    private static SettingsShellPage BuildNavigationHome(
        IReadOnlyList<ShellNavTarget> navigation,
        string title) => new()
    {
        Title = title,
        Groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = string.Empty,
                Items = navigation.Select(target => new SettingsShellItem
                {
                    Key = target.Address,
                    Caption = target.Caption,
                    Description = target.Description,
                    Glyph = target.Glyph,
                    NavigationTag = target.Address,
                }).ToList(),
            },
        },
    };

    /// <summary>Keep every desktop detail on the shared shell renderer and leftovers guard.</summary>
    private static SettingsShellPage DesktopPage(
        string title,
        List<SettingsShellGroup> groups,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset) => new()
    {
        Title = title,
        Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
    };

    private static SettingsShellPage BuildDesktopAppearance(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupAppearanceTheme, Rows(tree, canReset,
                "ThemeType", "AccentColorMode", "AccentColor")),
            Group(lang.ShellUi21GroupAppearanceBackdropFont, Rows(tree, canReset,
                "BackdropType", "UiFont")),
            Group(lang.ShellUi21GroupAppearanceControlBar, Rows(tree, canReset,
                "PlayerStyle", "ControlBarLayout")),
            Group(lang.ShellUi21GroupAppearanceMpvOverlay, Rows(tree, canReset,
                "Mpv_backdrop_type", "Mpv_osc", "Mpv_force_rgba_osd_rendering"), expander: true),
        };
        return DesktopPage(lang.SettingsAppearanceGroup, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildHomeNavigation(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree)
    {
        var editor = new HomeNavigationControl();
        static SettingsShellItem Custom(string key, Func<UIElement> content) => new()
        {
            Key = key,
            Caption = string.Empty,
            Description = string.Empty,
            CustomContent = content,
            CanReset = false,
        };

        var groups = new List<SettingsShellGroup>
        {
            Group(lang.HomeSettingsSectionsTitle, new List<SettingsShellItem>
            {
                Custom(nameof(AppSettings.HomeNavigationPreferences), () => editor.SectionsView),
            }),
            new()
            {
                Caption = lang.HomeSettingsQuickActionsTitle,
                Note = lang.HomeSettingsQuickActionsNote,
                Items = new List<SettingsShellItem>
                {
                    Custom("HomeNavigationQuickActions", () => editor.QuickActionsView),
                },
            },
            new()
            {
                Caption = lang.HomeSettingsNavigationTitle,
                Note = lang.HomeSettingsNavigationNote,
                Items = new List<SettingsShellItem>
                {
                    Custom("HomeNavigationDestinations", () => editor.NavigationView),
                },
            },
            new()
            {
                Caption = string.Empty,
                Items = new List<SettingsShellItem>
                {
                    Custom("HomeNavigationReset", () => editor.FooterView),
                },
            },
        };

        return new SettingsShellPage
        {
            Title = lang.BrowseHomeNavigation,
            Groups = groups,
        };
    }
    private static SettingsShellPage BuildDesktopWindow(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellGroupWindowStartup, Rows(tree, canReset,
                "StartFullscreen", "WindowStartMaximized", "WindowRememberSize",
                "Mpv_fs_screen", "Mpv_fs_screen_name")),
            Group(lang.ShellGroupWindowSize, Rows(tree, canReset,
                "AutoWindowResize", "WindowAspectRatioLock", "Mpv_geometry",
                "Mpv_window_scale", "Mpv_force_window_position")),
            Group(lang.ShellGroupWindowLook, Rows(tree, canReset,
                "AlwaysOnTop", "WindowBorder", "TitleBar", "Mpv_window_corners",
                "Mpv_border_background")),
            Group(lang.ShellGroupWindowTitle, Rows(tree, canReset,
                "WindowTitle", "Mpv_title")),
            Group(lang.ShellGroupPointerDrag, Rows(tree, canReset,
                "CursorAutohide", "CursorAutohideFsOnly", "Mpv_window_dragging")),
            Group(lang.ShellGroupTaskbarCapture, Rows(tree, canReset,
                "Mpv_show_in_taskbar", "Mpv_window_affinity")),
            Group(lang.ShellGroupWindowLimits, Rows(tree, canReset,
                "Mpv_hidpi_window_scale", "Mpv_autofit", "Mpv_autofit_larger",
                "Mpv_autofit_smaller"), expander: true),
            Group(lang.ShellGroupWindowState, Rows(tree, canReset,
                "Mpv_force_window", "Mpv_window_maximized", "Mpv_window_minimized"),
                expander: true),
        };
        return DesktopPage(lang.ShellDesktopWindowCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopPip(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = string.Empty,
                Items = Rows(tree, canReset,
                    "WindowPiP", "WindowPiPSize", "WindowPiPAspectRatioLock", "WindowPiPAnchor",
                    "WindowPiPShowTopButtons", "WindowPiPShowControls", "WindowPiPOpacity"),
            },
        };
        return DesktopPage(lang.SectionWindowPiP, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopInput(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupInputKeyboard, Rows(tree, canReset,
                "InputIme", "Mpv_input_ar_delay", "Mpv_input_ar_rate", "Mpv_input_right_alt_gr")),
            Group(lang.ShellUi21GroupInputPointer, Rows(tree, canReset,
                "Mpv_input_cursor", "Mpv_input_doubleclick_time", "Mpv_input_dragging_deadzone",
                "Mpv_input_builtin_drag_and_drop", "Mpv_input_builtin_dragging")),
            Group(lang.ShellUi21GroupInputMpvCapture, Rows(tree, canReset,
                "Mpv_input_vo_keyboard", "Mpv_input_media_keys", "Mpv_input_cursor_passthrough"),
                expander: true),
            Group(lang.ShellUi21GroupInputTouchWheel, Rows(tree, canReset,
                "Mpv_input_preprocess_wheel", "Mpv_input_tablet_emulate_mouse",
                "Mpv_input_touch_emulate_mouse", "Mpv_native_touch"), expander: true),
            Group(lang.ShellUi21GroupInputKeyBuffer, Rows(tree, canReset,
                "Mpv_input_key_fifo_size", "Mpv_native_keyrepeat"), expander: true),
        };
        return DesktopPage(lang.SectionGenWindowInput, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopSystem(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = string.Empty,
                Items = Rows(tree, canReset,
                    "Mpv_drag_and_drop", "Mpv_media_controls", "Mpv_snap_window",
                    "Mpv_stop_screensaver", "Mpv_taskbar_progress",
                    "Mpv_clipboard_backends", "Mpv_clipboard_monitor"),
            },
        };
        return DesktopPage(lang.ShellDesktopSystemCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopApplication(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = lang.SettingsApplicationSection,
                Items = Rows(tree, canReset, "CurrentLanguage", "CheckForUpdates"),
            },
            new()
            {
                Caption = lang.SectionLibraryFolders,
                Items = Rows(tree, canReset, "VideoLibraryFolders", "MusicLibraryFolders"),
            },
            new()
            {
                Caption = lang.SectionProgramAssociations,
                Items = Rows(tree, canReset,
                    "FileAssociationCheckList", "ActionUnassociateFiles"),
            },
            new()
            {
                Caption = lang.SectionProgramTesting,
                Items = Rows(tree, canReset, "TestSignal"),
            },
        };
        return DesktopPage(lang.ShellDesktopApplicationCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildGeneralApplication(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        // Both library keys share a separate page and reset scope.
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.SettingsApplicationSection, Rows(tree, canReset, "CurrentLanguage")),
            Group(lang.SectionProgramAssociations, Rows(tree, canReset,
                "FileAssociationCheckList", "ActionUnassociateFiles")),
            Group(lang.SectionProgramTesting, Rows(tree, canReset, "TestSignal")),
        };
        return new SettingsShellPage
        {
            Title = lang.ShellDesktopApplicationCaption,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildAboutUpdate(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset, "CheckForUpdates")),
        };
        return new SettingsShellPage
        {
            Title = lang.SettingsCheckForUpdates,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildMusicLibrary(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset, "VideoLibraryFolders", "MusicLibraryFolders")
                .Where(row => leafRows.Any(option => option.Key == row.Key)).ToList()),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionLibraryFolders,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildDesktopPlayback(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupPlaybackPause, Rows(tree, canReset,
                "Mpv_pause", "Mpv_keep_open_pause", "Mpv_stop_playback_on_init_failure")),
            Group(lang.ShellUi21GroupPlaybackSchedule, Rows(tree, canReset,
                "Mpv_play_direction", "Mpv_shuffle", "Mpv_priority")),
            Group(lang.ShellUi21GroupPlaybackResume, Rows(tree, canReset,
                "Mpv_resume_playback_check_mtime", "Mpv_save_watch_history", "Mpv_watch_history_path")),
            Group(lang.ShellUi21GroupPlaybackRenderSeek, Rows(tree, canReset,
                "Mpv_force_render", "Mpv_frames", "Mpv_hr_seek_demuxer_offset", "Mpv_sstep"),
                expander: true),
            Group(lang.ShellUi21GroupPlaybackHistoryDetails, Rows(tree, canReset,
                "Mpv_ignore_path_in_watch_later_config", "Mpv_rebase_start_time",
                "Mpv_write_filename_in_watch_later_config"), expander: true),
        };
        return DesktopPage(lang.ShellDesktopPlaybackCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopMedia(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.SectionGenGeneralChapters, Rows(tree, canReset,
                "Mpv_chapters_file", "Mpv_ordered_chapters", "Mpv_ordered_chapters_files",
                "Mpv_edition", "Mpv_flatten_editions", "Mpv_chapter_merge_threshold",
                "Mpv_chapter_seek_threshold", "Mpv_index", "Mpv_merge_files",
                "Mpv_force_seekable")),
            Group(lang.ShellGroupDiscs, Rows(tree, canReset,
                "Mpv_bluray_device", "Mpv_bluray_angle", "Mpv_dvd_device",
                "Mpv_dvd_angle", "Mpv_dvd_speed")),
            Group(lang.ShellGroupPlaybackTime, Rows(tree, canReset,
                "Mpv_start", "Mpv_end", "Mpv_length", "Mpv_untimed")),
            Group(lang.Playlist, Rows(tree, canReset,
                "Mpv_playlist_exts", "Mpv_playlist_inherit_options", "Mpv_playlist_start")),
            Group(lang.ShellGroupExtraFiles, Rows(tree, canReset,
                "Mpv_autoload_files", "Mpv_external_files")),
            Group(lang.ShellGroupArchives, Rows(tree, canReset,
                "Mpv_archive_exts", "Mpv_rar_list_all_volumes")),
            Group(lang.ShellGroupTitleCover, Rows(tree, canReset,
                "Mpv_cover_art_auto", "Mpv_cover_art_files", "Mpv_cover_art_whitelist",
                "Mpv_force_media_title")),
        };
        return DesktopPage(lang.ShellDesktopMediaCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopEncoding(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupEncodingVideo, Rows(tree, canReset,
                "Mpv_ovc", "Mpv_ovcopts")),
            Group(lang.ShellUi21GroupEncodingAudio, Rows(tree, canReset,
                "Mpv_oac", "Mpv_oacopts")),
            Group(lang.ShellUi21GroupEncodingContainer, Rows(tree, canReset,
                "Mpv_of", "Mpv_ofopts")),
            Group(lang.ShellUi21GroupEncodingMetadata, Rows(tree, canReset,
                "Mpv_ocopy_metadata", "Mpv_oremove_metadata", "Mpv_oset_metadata", "Mpv_orawts"),
                expander: true),
        };
        return DesktopPage(lang.SectionGenGeneralEncoding, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopColourGpu(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupColorManagement, Rows(tree, canReset,
                "Mpv_use_embedded_icc_profile", "Mpv_sdr_adjust_gamma",
                "Mpv_treat_srgb_as_power22", "Mpv_error_diffusion")),
            Group(lang.ShellUi21GroupColorGpuOutput, Rows(tree, canReset,
                "Mpv_corner_rounding", "Mpv_d3d11va_zero_copy", "Mpv_scaler_resizes_only")),
            Group(lang.ShellUi21GroupColorDetails, Rows(tree, canReset,
                "Mpv_temporal_dither", "Mpv_temporal_dither_period",
                "Mpv_allow_delayed_peak_detect"), expander: true),
            Group(lang.ShellUi21GroupColorGpuBackendDetails, Rows(tree, canReset,
                "Mpv_fbo_format", "Mpv_libplacebo_opts", "Mpv_spirv_compiler"), expander: true),
        };
        return DesktopPage(lang.ShellDesktopColourGpuCaption, groups, leafRows, canReset);
    }

    private static SettingsShellPage BuildDesktopConfig(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi21GroupConfigFiles, Rows(tree, canReset,
                "Mpv_config", "Mpv_include", "Mpv_use_filedir_conf")),
            Group(lang.ShellUi21GroupConfigProfiles, Rows(tree, canReset,
                "Mpv_profile", "Mpv_load_auto_profiles", "Mpv_reset_on_next_file")),
            Group(lang.ShellUi21GroupConfigScripts, Rows(tree, canReset,
                "Mpv_scripts", "Mpv_script_opts", "Mpv_msg_level")),
            Group(lang.ShellUi21GroupConfigBuiltinLoaders, Rows(tree, canReset,
                "Mpv_load_commands", "Mpv_load_console", "Mpv_load_context_menu",
                "Mpv_load_positioning", "Mpv_load_scripts", "Mpv_load_select",
                "Mpv_load_stats_overlay", "Mpv_load_unsafe_playlists"), expander: true),
            Group(lang.ShellUi21GroupConfigRunMode, Rows(tree, canReset,
                "Mpv_player_operation_mode", "Mpv_idle"), expander: true),
        };
        return DesktopPage(lang.ShellDesktopConfigCaption, groups, leafRows, canReset);
    }

    /// <summary>
    /// Video → 画面: a purpose-grouped view over the page's existing rows.
    /// The common picture controls, aspect/rotation, zoom/alignment and
    /// background stay at the top; the dense compatibility geometry is folded
    /// under three purpose-specific expanders. Every row is still the option
    /// tree's own Option (same editor, getter, setter and visibility gate).
    /// </summary>
    private static SettingsShellPage BuildVideoImage(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellGroupColorLevels, Rows(tree, canReset,
                "PictureBrightness", "PictureContrast", "PictureSaturation", "PictureGamma",
                "PictureHue", "VideoOutputLevels")),
            Group(lang.ShellGroupAspectRotation, Rows(tree, canReset,
                "AspectRatio", "VideoRotate", "Panscan", "VideoUnscaled")),
            Group(lang.ShellGroupZoomAlign, Rows(tree, canReset,
                "VideoZoom", "VideoPanX", "VideoPanY", "VideoAlignX", "VideoAlignY",
                "Mpv_video_recenter")),
            Group(lang.ShellGroupBackgroundOverlay, Rows(tree, canReset,
                "BackgroundTileColor0", "BackgroundTileColor1", "BackgroundTileSize",
                "Mpv_video_osd")),
            Group(lang.ShellGroupAspectDetails, Rows(tree, canReset,
                "Mpv_keepaspect", "Mpv_keepaspect_window", "Mpv_video_aspect_method",
                "Mpv_monitoraspect", "Mpv_monitorpixelaspect"), expander: true),
            Group(lang.ShellGroupCropMargins, Rows(tree, canReset,
                "Mpv_video_crop", "Mpv_video_margin_ratio_top",
                "Mpv_video_margin_ratio_right", "Mpv_video_margin_ratio_bottom",
                "Mpv_video_margin_ratio_left"), expander: true),
            Group(lang.ShellGroupFrameLatency, Rows(tree, canReset,
                "Mpv_deinterlace_field_parity", "Mpv_interpolation_preserve",
                "Mpv_interpolation_threshold", "Mpv_video_latency_hacks"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoImagePage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// Video → 色彩与 HDR 选项: HDR output, ICC calibration and the basic tone
    /// mapping controls are visible first. ICC extras, target colorspace,
    /// peak detection and output tuning are functional expanders, not a shared
    /// "advanced" bucket.
    /// </summary>
    private static SettingsShellPage BuildVideoHdr(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellGroupHdrOutput, Rows(tree, canReset,
                "HdrOverrideMode", "TargetColorspaceHint", "DisplayPeak", "TargetPeak")),
            Group(lang.ShellGroupIccCalibration, Rows(tree, canReset,
                "IccProfileAuto", "IccProfile")),
            Group(lang.SectionToneMapping, Rows(tree, canReset,
                "ToneMapping", "ToneMappingMaxBoost", "HdrContrastRecovery",
                "HdrContrastSmoothness", "InverseToneMapping", "ToneMappingVisualize")),
            Group(lang.ShellGroupIccDetails, Rows(tree, canReset,
                "IccForceContrast", "Icc3dlutSize", "IccCache", "IccCacheDir",
                "Mpv_icc_intent", "Mpv_icc_use_luma"), expander: true),
            Group(lang.SectionTargetColorspace, Rows(tree, canReset,
                "TargetColorspaceHintMode", "TargetColorspaceHintStrict", "TargetPrim",
                "TargetTrc", "TargetGamut", "GamutMappingMode"), expander: true),
            Group(lang.ShellGroupPeakDetection, Rows(tree, canReset,
                "HdrComputePeak", "HdrPeakDecayRate", "HdrSceneThresholdLow",
                "HdrSceneThresholdHigh", "Mpv_hdr_peak_percentile",
                "Mpv_hdr_reference_white"), expander: true),
            Group(lang.ShellGroupOutputTuning, Rows(tree, canReset,
                "D3d11OutputCsp", "Mpv_target_contrast", "Mpv_target_lut",
                "Mpv_gamma_factor", "Mpv_tone_mapping_param"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoHdrPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI20 视频 → 硬件解码: the common decode mode, codec allow-list and
    /// software fallback stay visible with the everyday thread/frame controls;
    /// VRAM layout, decoder behavior, frame skipping and the decode queue are
    /// folded by the concrete aspect they tune. Every row remains the page's
    /// own Option, including the original combo boxes, text fields and resets.
    /// </summary>
    private static SettingsShellPage BuildVideoDecode(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi20GroupDecodeMode, Rows(tree, canReset,
                "VideoDecodeDirect", "Hwdec", "HwdecCodecs", "Mpv_hwdec_software_fallback")),
            Group(lang.ShellUi20GroupDecodeThreads, Rows(tree, canReset,
                "Mpv_hwdec_threads", "Mpv_hwdec_extra_frames", "Mpv_vd_lavc_threads")),
            Group(lang.ShellUi20GroupDecodeMemory, Rows(tree, canReset,
                "Mpv_gpu_hwdec_interop", "Mpv_gpu_tex_pad_x", "Mpv_gpu_tex_pad_y",
                "Mpv_hwdec_image_format"), expander: true),
            Group(lang.ShellUi20GroupDecoderBehavior, Rows(tree, canReset,
                "Mpv_vd_apply_cropping", "Mpv_vd_lavc_check_hw_profile", "Mpv_vd_lavc_film_grain",
                "Mpv_vd_lavc_show_all", "Mpv_vd_lavc_assume_old_x264", "Mpv_vd_lavc_bitexact",
                "Mpv_vd_lavc_fast"), expander: true),
            Group(lang.ShellUi20GroupFrameDrop, Rows(tree, canReset,
                "Mpv_vd_lavc_framedrop", "Mpv_vd_lavc_skipframe", "Mpv_vd_lavc_skipidct",
                "Mpv_vd_lavc_skiploopfilter"), expander: true),
            Group(lang.ShellUi20GroupDecodeQueue, Rows(tree, canReset,
                "Mpv_vd_queue_enable", "Mpv_vd_queue_max_bytes", "Mpv_vd_queue_max_samples",
                "Mpv_vd_queue_max_secs"), expander: true)
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoDecodePage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI20 视频 → 输出与合成: API/context, presentation/sync and background/
    /// composition stay visible; D3D11 internals, LUT files, legacy Direct3D
    /// and scheduling/display metadata are folded under purpose-named headers.
    /// </summary>
    private static SettingsShellPage BuildVideoOutput(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi20GroupGraphicsApi, Rows(tree, canReset,
                "GpuApi", "GpuContext", "D3d11Adapter", "D3d11OutputFormat")),
            Group(lang.ShellUi20GroupPresentation, Rows(tree, canReset,
                "D3d11Flip", "D3d11SyncInterval", "D3d11ExclusiveFs")),
            Group(lang.ShellUi20GroupBackgroundComposition, Rows(tree, canReset,
                "Mpv_background", "Mpv_background_blur_radius", "Mpv_background_color",
                "Mpv_d3d11_output_mode")),
            Group(lang.ShellUi20GroupD3d11Details, Rows(tree, canReset,
                "Mpv_d3d11_composition_size", "Mpv_d3d11_feature_level", "D3d11Warp"), expander: true),
            Group(lang.ShellUi20GroupColorLut, Rows(tree, canReset,
                "Mpv_image_lut", "Mpv_image_lut_type", "Mpv_lut", "Mpv_lut_type"), expander: true),
            Group(lang.ShellUi20GroupLegacyDirect3d, Rows(tree, canReset,
                "Mpv_vo_direct3d_disable_texture_align", "Mpv_vo_direct3d_exact_backbuffer",
                "Mpv_vo_direct3d_force_power_of_2", "Mpv_vo_direct3d_swap_discard",
                "Mpv_vo_direct3d_texture_memory"), expander: true),
            Group(lang.ShellUi20GroupScheduleTags, Rows(tree, canReset,
                "Mpv_vo_mmcss_profile", "Mpv_display_tags"), expander: true)
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoOutputPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI20 视频 → 缩放与采样: every scaling algorithm plus the colour/
    /// dithering and anti-ringing knobs stays visible; only timestamp/image-
    /// sequence diagnostics and the display-size multipliers are folded.
    /// </summary>
    private static SettingsShellPage BuildVideoScale(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi20GroupScaleAlgorithms, Rows(tree, canReset,
                "Scale", "DScale", "Cscale", "Tscale")),
            Group(lang.ShellUi20GroupColorDither, Rows(tree, canReset,
                "LinearUpscaling", "SigmoidUpscaling", "LinearDownscaling", "Dither", "DitherDepth")),
            Group(lang.ShellUi20GroupAntiRingPrecision, Rows(tree, canReset,
                "ScaleAntiring", "CscaleAntiring", "CorrectDownscaling")),
            Group(lang.ShellUi20GroupTimingImage, Rows(tree, canReset,
                "Mpv_correct_pts", "Mpv_mf_fps", "Mpv_mf_type"), expander: true),
            Group(lang.ShellUi20GroupDisplayScale, Rows(tree, canReset,
                "Mpv_video_scale_x", "Mpv_video_scale_y"), expander: true)
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoScalePage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI20 视频 → 同步: sync/interpolation and frame-drop/latency controls
    /// are direct; frame-rate overrides and the numerical sync limits are
    /// folded together by their concrete job. The old interpolation warning
    /// and all enable/reset gates stay on their original Option instances.
    /// </summary>
    private static SettingsShellPage BuildVideoSync(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi20GroupSyncInterpolation, Rows(tree, canReset,
                "VideoSync", "Interpolation", "VideoSyncMaxVideoChange")),
            Group(lang.ShellUi20GroupFrameLatency, Rows(tree, canReset,
                "Mpv_framedrop", "Mpv_swapchain_depth", "Mpv_video_timing_offset")),
            Group(lang.ShellUi20GroupFpsOverride, Rows(tree, canReset,
                "OverrideDisplayFps", "Mpv_container_fps_override", "Mpv_display_fps_override"), expander: true),
            Group(lang.ShellUi20GroupSyncTuning, Rows(tree, canReset,
                "Mpv_video_sync_max_audio_change", "Mpv_video_sync_max_factor"), expander: true)
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoSyncPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI20 视频 → 截图与缩略图: save/naming, the format selector with its
    /// format-specific fields, and the three output behaviours stay visible.
    /// The format-only rows keep their original ComputeVisible conditions; the
    /// groups carry ScreenshotFormat/ScreenshotSw anchors so a caption never
    /// appears empty when a format hides its siblings. Nineteen generated
    /// legacy/vo-image rows remain reachable in four purpose-named expanders.
    /// ScreenshotDirectory keeps PickFolder/OpenFolder and all combo editors
    /// remain the original OptionEditorFactory controls.
    /// </summary>
    private static SettingsShellPage BuildVideoScreenshot(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi20GroupShotSave, Rows(tree, canReset,
                "ScreenshotDirectory", "ScreenshotTemplate")),
            Group(lang.ShellUi20GroupShotFormat, Rows(tree, canReset,
                "ScreenshotFormat", "ScreenshotJpegQuality", "ScreenshotJpegSourceChroma",
                "ScreenshotPngCompression", "ScreenshotPngFilter", "ScreenshotWebpQuality",
                "ScreenshotWebpLossless", "ScreenshotWebpCompression", "ScreenshotJxlDistance",
                "ScreenshotJxlEffort", "ScreenshotAvifEncoder")),
            Group(lang.ShellUi20GroupShotBehavior, Rows(tree, canReset,
                "ScreenshotHighBitDepth", "ScreenshotTagColorspace", "ScreenshotSw")),
            Group(lang.ShellUi20GroupLegacyShotPaths, Rows(tree, canReset,
                "Mpv_vo_image_outdir", "Mpv_vo_image_format",
                "Mpv_vo_image_high_bit_depth", "Mpv_vo_image_tag_colorspace"), expander: true),
            Group(lang.ShellUi20GroupLegacyJpegPng, Rows(tree, canReset,
                "Mpv_vo_image_jpeg_quality", "Mpv_vo_image_jpeg_source_chroma",
                "Mpv_vo_image_png_compression", "Mpv_vo_image_png_filter"), expander: true),
            Group(lang.ShellUi20GroupLegacyWebpJxl, Rows(tree, canReset,
                "Mpv_vo_image_webp_compression", "Mpv_vo_image_webp_lossless",
                "Mpv_vo_image_webp_quality", "Mpv_vo_image_jxl_distance", "Mpv_vo_image_jxl_effort"), expander: true),
            Group(lang.ShellUi20GroupLegacyAvif, Rows(tree, canReset,
                "Mpv_screenshot_avif_opts", "Mpv_screenshot_avif_pixfmt",
                "Mpv_vo_image_avif_encoder", "Mpv_vo_image_avif_opts", "Mpv_vo_image_avif_pixfmt"), expander: true)
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoScreenshotPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 audio → 音量与增益: everyday level controls first; gain ceilings,
    /// ReplayGain edge cases and the manual pitch/autosync tuning sit behind
    /// purpose-named expanders. Every row is still the page's own Option.
    /// </summary>
    private static SettingsShellPage BuildAudioVolume(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupVolumeMute, Rows(tree, canReset,
                "Mpv_volume", "Mpv_mute", "VolumeMax", "Mpv_volume_gain")),
            Group(lang.ShellDetailGroupLoudnessLeveling, Rows(tree, canReset,
                "Replaygain", "Mpv_replaygain_preamp")),
            Group(lang.ShellDetailGroupSpeedSync, Rows(tree, canReset,
                "AudioPitchCorrection", "AudioDelay", "Mpv_initial_audio_sync")),
            Group(lang.ShellDetailGroupGainLimits, Rows(tree, canReset,
                "Mpv_volume_max", "Mpv_volume_gain_max", "Mpv_volume_gain_min"),
                expander: true),
            Group(lang.ShellDetailGroupLoudnessDetails, Rows(tree, canReset,
                "Mpv_replaygain_clip", "Mpv_replaygain_fallback"), expander: true),
            Group(lang.ShellDetailGroupPitchSyncTuning, Rows(tree, canReset,
                "Mpv_pitch", "Mpv_autosync"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioVolumePage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 audio → 音质: buffer/gapless, downmix/dynamics and startup fallback
    /// are direct; resampling, the decoder queue and thread/demuxer controls are
    /// folded by the concrete subsystem they tune.
    /// </summary>
    private static SettingsShellPage BuildAudioQuality(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupBufferGapless, Rows(tree, canReset,
                "AudioBuffer", "AudioGapless")),
            Group(lang.ShellDetailGroupDownmixDynamics, Rows(tree, canReset,
                "AudioNormalizeDownmix", "AdLavcDownmix", "Mpv_ad_lavc_ac3drc")),
            Group(lang.ShellDetailGroupStartupFallback, Rows(tree, canReset,
                "AudioWaitOpen", "Mpv_audio_fallback_to_null")),
            Group(lang.ShellDetailGroupResampling, Rows(tree, canReset,
                "Mpv_audio_resample_cutoff", "Mpv_audio_resample_filter_size",
                "Mpv_audio_resample_linear", "Mpv_audio_resample_max_output_size",
                "Mpv_audio_resample_phase_shift"), expander: true),
            Group(lang.ShellDetailGroupDecodeQueue, Rows(tree, canReset,
                "Mpv_ad_queue_enable", "Mpv_ad_queue_max_bytes",
                "Mpv_ad_queue_max_samples", "Mpv_ad_queue_max_secs"), expander: true),
            Group(lang.ShellDetailGroupThreadsDemuxer, Rows(tree, canReset,
                "Mpv_ad_lavc_threads", "Mpv_audio_demuxer"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioQualityPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 subtitles → 行为与加载: language/fallback, file loading and display
    /// with the secondary track are direct. Encoding/matching, SDH filtering
    /// and special sources are concrete low-frequency expanders.
    /// </summary>
    private static SettingsShellPage BuildSubtitlesBehavior(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupSubtitleLanguage, Rows(tree, canReset,
                "SubtitleLanguage", "SubFallback", "SubsMatchOsLanguage",
                "SubsWithMatchingAudio", "SubsFallbackForced")),
            Group(lang.ShellDetailGroupSubtitleLoading, Rows(tree, canReset,
                "SubAuto", "SubFilePaths", "Mpv_sub_files")),
            Group(lang.ShellDetailGroupSubtitleDisplay, Rows(tree, canReset,
                "SubVisibility", "SecondarySubVisibility", "Mpv_secondary_sid",
                "SubClearOnSeek", "SubForcedEventsOnly")),
            Group(lang.ShellDetailGroupSubtitleEncoding, Rows(tree, canReset,
                "SubCodePage", "Mpv_sub_auto_exts"), expander: true),
            Group(lang.ShellDetailGroupSdhFilter, Rows(tree, canReset,
                "SubFilterSdh", "SubFilterSdhEnclosures", "SubFilterSdhHarder"),
                expander: true),
            Group(lang.ShellDetailGroupSubtitleSources, Rows(tree, canReset,
                "Mpv_teletext_page", "Mpv_sub_create_cc_track", "Mpv_sub_demuxer"),
                expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesBehaviorPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 subtitles → 样式: the three everyday typography groups lead; the
    /// window-scaling pair (both keys preserved and placed together), font
    /// internals, border/blur and bitmap/glyph-cache controls are expanders.
    /// </summary>
    private static SettingsShellPage BuildSubtitlesStyle(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupSubtitleFont, Rows(tree, canReset,
                "SubFont", "SubFontSize", "SubScale")),
            Group(lang.ShellDetailGroupSubtitleEmphasis, Rows(tree, canReset,
                "SubBold", "SubItalic", "SubLineSpacing", "SubSpacing")),
            Group(lang.ShellDetailGroupSubtitleColorOutline, Rows(tree, canReset,
                "SubColor", "SubBackColor", "SubOutlineColor", "SubOutlineSize",
                "SubShadowOffset")),
            Group(lang.ShellDetailGroupSubtitleScalingDetails, Rows(tree, canReset,
                "SubScaleByWindow", "Mpv_sub_scale_with_window", "SubScaleSigns"),
                expander: true),
            Group(lang.ShellDetailGroupSubtitleFontDetails, Rows(tree, canReset,
                "SubFontFile", "SubFontProvider", "SubHinting", "SubShaper"),
                expander: true),
            Group(lang.ShellDetailGroupSubtitleBorderBlur, Rows(tree, canReset,
                "SubBorderColor", "Mpv_sub_border_style", "SubBlur", "SubGauss"),
                expander: true),
            Group(lang.ShellDetailGroupSubtitleBitmapCache, Rows(tree, canReset,
                "Mpv_sub_glyph_limit", "Mpv_sub_gray"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesStylePage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 network → 缓存与预读: the cache switch/disk/seconds, buffering waits
    /// and read-ahead/limits are direct. Thresholds, disk lifecycle, cache-aware
    /// playback and buffer/thread internals are purpose-named expanders.
    /// </summary>
    private static SettingsShellPage BuildNetworkCache(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupNetworkCache, Rows(tree, canReset,
                "CacheEnabled", "CacheSecs", "CacheOnDisk")),
            Group(lang.ShellDetailGroupBufferWait, Rows(tree, canReset,
                "CachePause", "CachePauseInitial", "CachePauseWait")),
            Group(lang.ShellDetailGroupReadaheadPrefetch, Rows(tree, canReset,
                "DemuxerReadahead", "DemuxerMaxBytes", "DemuxerMaxBackBytes",
                "PrefetchPlaylist")),
            Group(lang.ShellDetailGroupResumeThresholds, Rows(tree, canReset,
                "DemuxerHysteresisSecs", "Mpv_demuxer_hysteresis_bytes"), expander: true),
            Group(lang.ShellDetailGroupCacheFilesShutdown, Rows(tree, canReset,
                "DemuxerCacheDir", "Mpv_demuxer_cache_unlink_files",
                "Mpv_demuxer_termination_timeout"), expander: true),
            Group(lang.ShellDetailGroupCachePlayback, Rows(tree, canReset,
                "Mpv_demuxer_cache_wait", "Mpv_demuxer_seekable_cache",
                "Mpv_demuxer_backward_playback_step"), expander: true),
            Group(lang.ShellDetailGroupBuffersThreads, Rows(tree, canReset,
                "Mpv_stream_buffer_size", "Mpv_demuxer_donate_buffer",
                "Mpv_demuxer_thread"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionGenStreamCache,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI17 network → 解复用细节: only demuxer selection and the common
    /// troubleshooting switches stay open; probing, libavformat I/O, Matroska
    /// compatibility/preroll and raw A/V layouts are folded by concrete job.
    /// </summary>
    private static SettingsShellPage BuildNetworkDemuxer(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellDetailGroupDemuxerBasics, Rows(tree, canReset,
                "Mpv_demuxer", "Mpv_demuxer_lavf_format",
                "Mpv_demuxer_lavf_allow_mimetype", "Mpv_demuxer_lavf_hacks")),
            Group(lang.ShellDetailGroupFormatProbing, Rows(tree, canReset,
                "Mpv_demuxer_lavf_analyzeduration", "Mpv_demuxer_lavf_probe_info",
                "Mpv_demuxer_lavf_probescore", "Mpv_demuxer_lavf_probesize",
                "Mpv_demuxer_lavf_linearize_timestamps"), expander: true),
            Group(lang.ShellDetailGroupLavfReadForwarding, Rows(tree, canReset,
                "Mpv_demuxer_lavf_buffersize", "Mpv_demuxer_lavf_propagate_opts"),
                expander: true),
            Group(lang.ShellDetailGroupMatroskaCompat, Rows(tree, canReset,
                "Mpv_demuxer_mkv_crop_compat", "Mpv_demuxer_mkv_probe_start_time",
                "Mpv_demuxer_mkv_probe_video_duration"), expander: true),
            Group(lang.ShellDetailGroupSubtitlePreroll, Rows(tree, canReset,
                "Mpv_demuxer_mkv_subtitle_preroll", "Mpv_demuxer_mkv_subtitle_preroll_secs",
                "Mpv_demuxer_mkv_subtitle_preroll_secs_index"), expander: true),
            Group(lang.ShellDetailGroupRawAudio, Rows(tree, canReset,
                "Mpv_demuxer_rawaudio_channels", "Mpv_demuxer_rawaudio_format",
                "Mpv_demuxer_rawaudio_rate"), expander: true),
            Group(lang.ShellDetailGroupRawVideo, Rows(tree, canReset,
                "Mpv_demuxer_rawvideo_codec", "Mpv_demuxer_rawvideo_format",
                "Mpv_demuxer_rawvideo_fps", "Mpv_demuxer_rawvideo_h",
                "Mpv_demuxer_rawvideo_mp_format", "Mpv_demuxer_rawvideo_size",
                "Mpv_demuxer_rawvideo_w"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionGenStreamDemuxer,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 audio → 输出: everyday device/exclusive and channels/passthrough
    /// choices lead; sample format/rate and WASAPI buffer/reporting details are
    /// folded by purpose. Original AudioOption editors remain untouched.
    /// </summary>
    private static SettingsShellPage BuildAudioOutput(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupAudioDeviceExclusive, Rows(tree, canReset,
                "AudioDevice", "AudioExclusive", "AudioStreamSilence")),
            Group(lang.ShellUi22GroupAudioChannelsPassthrough, Rows(tree, canReset,
                "AudioChannels", "AudioSpdif")),
            Group(lang.ShellUi22GroupAudioSampleFormat, Rows(tree, canReset,
                "AudioFormat", "AudioSampleRate"), expander: true),
            Group(lang.ShellUi22GroupAudioWasapiReporting, Rows(tree, canReset,
                "Mpv_wasapi_exclusive_buffer", "Mpv_audio_client_name",
                "Mpv_audio_set_media_role"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioOutputPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// Keep position, timing and secondary layout editable without opening a disclosure.
    /// </summary>
    private static SettingsShellPage BuildSubtitlesPosition(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupSubtitlePlacement, Rows(tree, canReset,
                "SubPos", "SubJustify", "SubAlignX", "SubAlignY")),
            Group(lang.ShellUi22GroupSubtitleDelay, Rows(tree, canReset,
                "SubDelay", "SecondarySubDelay")),
            Group(lang.ShellUi22GroupSubtitleMargins, Rows(tree, canReset,
                "SubMarginX", "SubMarginY", "SubMarginYOffset", "SubUseMargins")),
            Group(lang.ShellUi22GroupSubtitleTimingRepair, Rows(tree, canReset,
                "SubFixTiming", "SubFixTimingThreshold")),
            Group(lang.ShellUi22GroupSubtitleSecondaryLayout, Rows(tree, canReset,
                "SecondarySubPos", "SecondarySubScale")),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesPositionPage),
            ContinuousGroups = true,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 subtitles → ASS: render/blend and everyday font/layout controls are
    /// direct. Style overrides and libass internals are folded by subsystem;
    /// BlendSubtitles still drives the existing ForceMargins disable rule.
    /// </summary>
    private static SettingsShellPage BuildSubtitlesAss(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupAssRenderingBlending, Rows(tree, canReset,
                "Mpv_sub_ass", "SubAssOverride", "BlendSubtitles")),
            Group(lang.ShellUi22GroupAssFontsScalingAlignment, Rows(tree, canReset,
                "SubEmbeddedFonts", "SubAssScaleWithWindow", "SubAssForceMargins",
                "SubAssJustify")),
            Group(lang.ShellUi22GroupAssStyleCustomization, Rows(tree, canReset,
                "SubAssStyleOverrides", "Mpv_sub_ass_styles", "SecondarySubAssOverride"),
                expander: true),
            Group(lang.ShellUi22GroupAssLibassDetails, Rows(tree, canReset,
                "SubAssUseVideoData", "SubAssVideoAspectOverride",
                "SubAssVsfilterColorCompat", "SubAssPruneDelay"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesAssPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 subtitles → filtering &amp; timing: regex filtering and timeline
    /// rate controls lead; text-pipeline compatibility and duration/end details
    /// are folded. All 11 original keys remain once on the page.
    /// </summary>
    private static SettingsShellPage BuildSubtitlesFilter(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupSubtitleRegexFilter, Rows(tree, canReset,
                "Mpv_sub_filter_regex_enable", "Mpv_sub_filter_regex")),
            Group(lang.ShellUi22GroupSubtitleTimingRate, Rows(tree, canReset,
                "Mpv_sub_speed", "Mpv_sub_fps")),
            Group(lang.ShellUi22GroupSubtitleTextDetails, Rows(tree, canReset,
                "Mpv_sub_filter_jsre", "Mpv_sub_filter_regex_plain",
                "Mpv_sub_filter_regex_warn", "Mpv_sub_vsfilter_bidi_compat"),
                expander: true),
            Group(lang.ShellUi22GroupSubtitleDurationEnd, Rows(tree, canReset,
                "Mpv_sub_stretch_durations", "Mpv_sub_fix_timing_keep",
                "Mpv_sub_past_video_end"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesFilterPage),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 network → HTTP: request headers and cookies stay visible; TLS
    /// verification and certificate files are folded together. CookiesFile
    /// keeps its PickFile/OpenFolder editor, which the shared Shell lays out wide.
    /// </summary>
    private static SettingsShellPage BuildNetworkHttp(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupHttpRequestHeaders, Rows(tree, canReset,
                "UserAgent", "Referrer", "HttpHeaderFields")),
            Group(lang.ShellUi22GroupHttpCookiesSignin, Rows(tree, canReset,
                "Mpv_cookies", "CookiesFile")),
            Group(lang.ShellUi22GroupHttpTlsCertificates, Rows(tree, canReset,
                "TlsVerify", "Mpv_tls_ca_file", "Mpv_tls_cert_file",
                "Mpv_tls_key_file"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionNetworkHttp,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 network → libcurl backend: backend/protocol and proxy/timeouts are
    /// direct; retry/redirect policy and buffer/range-request tuning are folded
    /// by purpose. No network option, backend or connection runtime is changed.
    /// </summary>
    private static SettingsShellPage BuildNetworkConnection(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi22GroupCurlBackendProtocol, Rows(tree, canReset,
                "Mpv_curl_enabled", "Mpv_curl_http_version")),
            Group(lang.ShellUi22GroupCurlProxyTimeouts, Rows(tree, canReset,
                "HttpProxy", "NetworkTimeout", "CurlConnectTimeout")),
            Group(lang.ShellUi22GroupCurlRedirectsRetries, Rows(tree, canReset,
                "CurlMaxRedirects", "CurlMaxRetries"), expander: true),
            Group(lang.ShellUi22GroupCurlBuffersRanges, Rows(tree, canReset,
                "CurlBufferSize", "CurlMaxRequestSize"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionNetworkCurl,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>
    /// UI22 network streaming: the seven-row short page stays one uncaptioned
    /// subject in the shared Shell. Its existing title and original editors
    /// are reused; no new group caption, option or dependency rule is added.
    /// </summary>
    private static SettingsShellPage BuildNetworkStream(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset,
                "Mpv_hls_bitrate", "Mpv_rtsp_transport", "Mpv_stream_dump",
                "Mpv_stream_record", "Mpv_ytdl", "Mpv_ytdl_format",
                "Mpv_ytdl_raw_options")),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionGenStreamNetwork,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → behavior: seeking, progress and startup feedback.</summary>
    private static SettingsShellPage BuildOsdBehavior(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi18GroupOsdSeekHints, Rows(tree, canReset,
                "OsdOnSeek", "OsdDuration", "TestOsdMessage")),
            Group(lang.ShellUi18GroupOsdProgressScale, Rows(tree, canReset,
                "OsdBarWidth", "OsdBarHeight", "OsdScaleByWindow")),
            Group(lang.ShellUi18GroupOsdStartupMessage, Rows(tree, canReset,
                "ShowOsdPlayingMsg", "OsdPlayingMsg", "OsdPlayingMsgDuration")),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionOsdBehavior,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → appearance: common text/colour first, outline details folded.</summary>
    private static SettingsShellPage BuildOsdAppearance(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi18GroupOsdTextInfo, Rows(tree, canReset,
                "OsdFontSize", "OsdFont", "OsdLevel", "OsdFractions")),
            Group(lang.ShellUi18GroupOsdTextColors, Rows(tree, canReset,
                "OsdColor", "OsdOutlineColor", "OsdBackColor")),
            Group(lang.ShellUi18GroupOsdOutlineSelection, Rows(tree, canReset,
                "OsdOutlineSize", "OsdBlur", "OsdSelectedColor", "OsdSelectedOutlineColor"),
                expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionOsdAppearance,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → OSD text: layout controls direct, font engine folded.</summary>
    private static SettingsShellPage BuildOsdText(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi18GroupOsdTextLayout, Rows(tree, canReset,
                "OsdScale", "OsdSpacing", "OsdBold", "OsdItalic",
                "OsdJustify", "OsdShadowOffset")),
            Group(lang.ShellUi18GroupOsdFontShaping, Rows(tree, canReset,
                "OsdFontsDir", "OsdFontProvider", "OsdShaper"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionOsdText,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → positioning is already one clear five-row subject.</summary>
    private static SettingsShellPage BuildOsdPosition(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset,
                "OsdAlignX", "OsdAlignY", "OsdMarginX", "OsdMarginY", "OsdMarginYOffset")),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionOsdPosition,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → metadata overlay: basic/media rows direct, auto-hide details folded.</summary>
    private static SettingsShellPage BuildOsdMetadata(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi18GroupOsdBasicMetadata, Rows(tree, canReset,
                "MetadataOsdEnabled", "MetadataOsdAutohideTimeout", "MetadataOsdShowChapter",
                "MetadataOsdShowAlbumTrack", "MetadataOsdMessageMaxLength")),
            Group(lang.ShellUi18GroupOsdMediaTypes, Rows(tree, canReset,
                "MetadataOsdEnableForVideo", "MetadataOsdEnableForAudio",
                "MetadataOsdEnableForAudioWithAlbumArt", "MetadataOsdEnableForImage")),
            Group(lang.ShellUi18GroupOsdAutohideDetails, Rows(tree, canReset,
                "MetadataOsdAutohideForAudio", "MetadataOsdAutohideForAudioWithAlbumArt",
                "MetadataOsdAutohideStatusTimeout"), expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionOsdMetadata,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 screen display → generated OSD options: bar and text first, caches folded.</summary>
    private static SettingsShellPage BuildOsdOptions(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(lang.ShellUi18GroupOsdProgressBar, Rows(tree, canReset,
                "Mpv_osd_bar", "Mpv_osd_bar_align_x", "Mpv_osd_bar_align_y",
                "Mpv_osd_bar_marker_min_size", "Mpv_osd_bar_marker_scale",
                "Mpv_osd_bar_marker_style", "Mpv_osd_bar_outline_size")),
            Group(lang.ShellUi18GroupOsdTextStatus, Rows(tree, canReset,
                "Mpv_osd_border_style", "Mpv_osd_msg1", "Mpv_osd_msg2", "Mpv_osd_msg3",
                "Mpv_osd_playlist_entry", "Mpv_osd_status_msg")),
            Group(lang.ShellUi18GroupOsdCacheCleanup, Rows(tree, canReset,
                "Mpv_osd_bitmap_max_size", "Mpv_osd_glyph_limit", "Mpv_osd_prune_delay"),
                expander: true),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionGenOsd,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>UI18 shortcuts → input & interaction: four clear configuration rows, unsplit.</summary>
    private static SettingsShellPage BuildShortcutInput(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset,
                "Mpv_input_builtin_bindings", "Mpv_input_commands",
                "Mpv_input_conf", "Mpv_input_default_bindings")),
            // A11: the editors' advanced entry. The custom body owns the opt-in
            // tail preference and the five independent editor launchers.
            Group(lang.SceneMenuManagementGroup, new List<SettingsShellItem>
            {
                new()
                {
                    Key = "MenuManagement",
                    CustomContent = () => MenuManagementControl.Build(),
                },
            }),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionGenWindowInput,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>
    /// UI18 dynamic shortcut page. Groups and rows come only from the live
    /// parsed input.conf rows for this page: there is no hard-coded key list or
    /// row count. Grouping is stable by first occurrence, and every group keeps
    /// the rows' original relative order.
    /// </summary>
    private static SettingsShellPage BuildShortcutDynamic(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset,
        string title)
    {
        var groups = new List<SettingsShellGroup>();
        // The shared settings tree sorts rows by localized section captions,
        // which can reorder shortcut purpose groups. Shortcut:{index} is
        // assigned at parse time, so recover that original order before GroupBy.
        var liveRows = leafRows
            .Where(option => option.Key.StartsWith("Shortcut:", StringComparison.Ordinal)
                && !option.IsHiddenByUser)
            .OrderBy(option => ShortcutBindingCatalog.OriginalIndex(option.Key));
        foreach (var group in liveRows.GroupBy(option => option.ShortcutGroupKey ?? "other", StringComparer.Ordinal))
        {
            var items = group.Select(option => Row(tree, option.Key, canReset: canReset))
                .OfType<SettingsShellItem>()
                .ToList();
            if (items.Count > 0)
            {
                groups.Add(Group(ShortcutBindingCatalog.SectionCaption(lang, group.Key), items));
            }
        }
        return new SettingsShellPage
        {
            Title = title,
            Groups = AppendLeftovers(groups, leafRows, canReset),
        };
    }

    /// <summary>
    /// UI19 configuration page: a short four-row subject, so one uncaptioned
    /// group of shared single-layer cards and no artificial split. Every
    /// original row stays: export, import (with its overwrite confirmation),
    /// mpv.conf (edit in app + open file location) and the mpv IPC server.
    /// Only two descriptions are shortened; no key, handler or value changes.
    /// </summary>
    private static SettingsShellPage BuildToolsConfig(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, One(
                Row(tree, "ActionExportConfig", canReset: canReset),
                Row(tree, "ActionImportConfig", description: lang.ShellUi19ConfigImportHelp, canReset: canReset),
                Row(tree, "ActionOpenMpvConf", description: lang.ShellUi19ConfigMpvConfHelp, canReset: canReset),
                Row(tree, "InputIpcServer", canReset: canReset))),
        };
        return new SettingsShellPage
        {
            Title = lang.SectionProgramConfig,
            Groups = AppendLeftovers(groups, leafRows, canReset),
        };
    }

    /// <summary>
    /// UI19 diagnostics page: two switches, one plain list of cards. The short
    /// page is not split into a false "common / advanced" hierarchy.
    /// </summary>
    private static SettingsShellPage BuildToolsDiagnostics(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset, "EnableDebugLog", "TestMpvCommandLog")),
        };
        return new SettingsShellPage
        {
            Title = lang.SettingsDiagnosticsSection,
            Groups = AppendLeftovers(groups, leafRows, canReset),
        };
    }

    /// <summary>
    /// One playback, audio or subtitle detail page, built from its semantic
    /// table. Key order belongs to the table, so the same projection drives the
    /// overview card, this page, the coverage checks and the inventory tests.
    /// <see cref="AppendLeftovers"/> still exposes any row the table missed.
    /// </summary>
    private static SettingsShellPage BuildSemanticDetail(
        string design,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var page = SettingsBrowsePages.SemanticPageFor(design)
            ?? throw new InvalidOperationException($"missing semantic settings page: {design}");
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = string.Empty,
                Items = Rows(tree, canReset, page.Keys),
            },
        };
        return new SettingsShellPage
        {
            Title = SettingsSemanticText.Caption(design),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>
    /// UI23 视频 → 补帧（RIFE）: seven existing status/action rows form one
    /// short single-purpose page, so they stay one uncaptioned group of shared
    /// cards with no expander or invented captions. Rows are still the original
    /// interpolation Action options, preserving their live status, handlers,
    /// enablement and reset behavior.
    /// </summary>
    private static SettingsShellPage BuildInterpolation(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            Group(string.Empty, Rows(tree, canReset,
                "InterpStatus", "ActionInterpEnable", "ActionInterpRuntime", "ActionInterpCore",
                "ActionInterpUseCore", "InterpModel", "ActionInterpReprobe")),
        };
        return new SettingsShellPage
        {
            Title = VideoPageText.Caption(SettingsBrowsePages.VideoInterpolationGroup),
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(),
                leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildNvidia(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = lang.ShellNvidiaScalingGroup,
                Items = One(
                    Row(tree, "VsrAutoEnabled", glyph: "\uE71E", canReset: canReset),
                    Row(tree, "HdrAutoMode", glyph: "\uE706", canReset: canReset)),
            },
            new()
            {
                // One row, one subject: a caption above it would repeat the row.
                Caption = string.Empty,
                Items = One(Row(tree, "ActionDlss5Preview",
                    navigation: Dlss5Page,
                    glyph: "\uE7FC",
                    caption: lang.ShellDlss5Name,
                    description: lang.ShellDlss5RowDescription,
                    canReset: canReset)),
            },
            new()
            {
                // The live reading is the answer to "is it actually on?", so it
                // is a normal group of cards, visible without opening anything.
                // The log is a separate switch below the reading, not a sentence
                // about it; both use the same card width as the switches above.
                Caption = lang.ShellDiagnostics,
                Items = Rows(tree, canReset, "NvidiaEnhanceStatus", "HdrAutoLog"),
            },
        };

        return new SettingsShellPage
        {
            Title = lang.ShellNvidiaTitle,
            ContinuousGroups = true,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildDlss5(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = lang.ShellDlss5Name,
                Items = One(Row(tree, "ActionDlss5Preview",
                    caption: lang.ShellDlss5Enable,
                    description: lang.ShellDlss5EnableDescription,
                    canReset: canReset),
                    Row(tree, "ActionDlss5Compare", canReset: canReset)),
            },
            new()
            {
                Caption = lang.SettingsDlss5RenoDxGroup,
                Items = Rows(tree, canReset, "ActionDlss5CharacterMask", "ActionDlss5Skin"),
            },
            new()
            {
                Caption = lang.ShellDlss5QualityGroup,
                Items = Rows(tree, canReset, "ActionDlss5Strength", "ActionDlss5Rate",
                    "ActionDlss5RenoDxReset"),
                Note = lang.SettingsDlss5RenoDxNote,
            },
            new()
            {
                Caption = lang.SettingsDlss5AdvancedGroup,
                IsExpander = true,
                Items = Rows(tree, canReset,
                    "ActionDlss5RenoDxTone", "ActionDlss5RenoDxStructure",
                    "ActionDlss5RenoDxDetail", "ActionDlss5RenoDxColour",
                    "ActionDlss5RenoDxStability", "ActionDlss5RenoDxPasses",
                    "ActionDlss5RenoDxResolution"),
            },
            new()
            {
                // The old manual picker, reprobe and technical status are not
                // stacked here any more. One reusable Windows-Settings-style
                // card opens the component centre, which owns those abilities
                // for this local payload.
                Caption = string.Empty,
                Items = One(
                    new SettingsShellItem
                    {
                        Key = SettingsComponentCenter.PageKey,
                        Caption = lang.SettingsComponentCenterTitle,
                        Description = lang.ComponentsDlss5Manage,
                        Glyph = "\uE8F1",
                        NavigationTag = SettingsComponentCenter.NavigationTag,
                    }),
            },
        };

        // The moved rows keep their option keys (search, user layout), but this
        // page must not render them: the component centre's DLSS 5 entry is the
        // one place their controls live now.
        var visible = leafRows
            .Where(option => !SettingsComponentCenter.IsDlss5Moved(option.Key))
            .ToList();
        return new SettingsShellPage
        {
            Title = lang.ShellDlss5Name,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), visible, canReset),
        };
    }

    private static SettingsShellPage BuildFilters(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset,
        FiltersShellListControl? shaderList)
    {
        // Search path resolution asks for the page model without a live
        // control. The page still passes its one owned, reused shader list in
        // production; a null list is a model-only projection and must not
        // construct or bind a throwaway control.
        var chain = shaderList;
        if (chain is not null && tree.TryGetValue("GlslShaders", out var shaderOption))
        {
            chain.Bind(shaderOption);
        }

        SettingsShellItem shaderRow;
        if (chain is not null)
        {
            shaderRow = new SettingsShellItem
            {
                Key = "GlslShaders",
                Setting = tree.GetValueOrDefault("GlslShaders"),
                // Empty (not null) on purpose: the list draws its own title
                // beside its two actions, and the option's own long
                // description belongs on the 着色器设置 page, not here.
                Caption = string.Empty,
                Description = string.Empty,
                CustomContent = () => chain,
                // No row-level reset: putting the chain back to "empty"
                // is what 清空列表 does, and that one asks first.
                CanReset = false,
            };
        }
        else
        {
            shaderRow = new SettingsShellItem
            {
                Key = "GlslShaders",
                Setting = tree.GetValueOrDefault("GlslShaders"),
                Caption = string.Empty,
                Description = string.Empty,
                CanReset = false,
            };
        }

        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                // Real filter settings, not the shader chain: deband, the
                // sharpen amount, deinterlace and the lavfi graph are the
                // video-filter controls this app actually owns.
                Caption = lang.ShellVideoFiltersGroup,
                Items = One(
                    Row(tree, "Deband", canReset: canReset),
                    Row(tree, "PictureSharpen", canReset: canReset),
                    Row(tree, "Deinterlace", canReset: canReset),
                    // A lavfi graph is longer than any inline box, so it gets the
                    // row's full width under its label.
                    Row(tree, "Mpv_lavfi_complex", canReset: canReset, wide: true)),
            },
            new()
            {
                Caption = lang.ShellShadersGroup,
                Items = new List<SettingsShellItem>
                {
                    shaderRow,
                    new()
                    {
                        Key = VideoShaderSettingsAddress,
                        Caption = lang.ShellShaderSettingsTitle,
                        Description = lang.ShellShaderSettingsDescription,
                        Glyph = "\uE9D2",
                        NavigationTag = SettingsBrowsePages.VideoShaderSettingsGroup,
                    },
                },
            },
        };

        return new SettingsShellPage
        {
            Title = lang.SettingsFiltersShadersSection,
            ContinuousGroups = true,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    private static SettingsShellPage BuildShaderSettings(
        AppLang lang,
        IReadOnlyDictionary<string, Option> tree,
        IReadOnlyList<Option> leafRows,
        Func<Option, bool>? canReset)
    {
        var groups = new List<SettingsShellGroup>
        {
            new()
            {
                Caption = string.Empty,
                Items = Rows(tree, canReset, "GlslShaderOpts", "GlslShadersAppend"),
            },
            new()
            {
                Caption = lang.ShellShaderCacheGroup,
                Items = Rows(tree, canReset, "GpuShaderCache", "GpuShaderCacheDir"),
            },
        };

        return new SettingsShellPage
        {
            Title = lang.ShellShaderSettingsTitle,
            Groups = AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset),
        };
    }

    /// <summary>The row key of the shader-settings navigation row (a page address, not an option).</summary>
    private const string VideoShaderSettingsAddress = SettingsBrowsePages.VideoShaderSettingsGroup;
}
