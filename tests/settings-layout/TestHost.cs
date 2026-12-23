// UI27 test host: small stand-ins for the WinUI-only surface around the real
// settings-layout editing code. The production files compiled by the project
// execute unmodified against these doubles and write real layout JSON files
// under a per-test temp root.

namespace mpv_winui.Platform.FileSystem
{
    public class AppData
    {
        private static readonly Lazy<AppData> _lazy = new(() => new AppData());
        public static AppData Current => _lazy.Value;
        public static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "mpvw-ui27-appdata-not-set");
        public string MpvConfigDirectory => Path.Combine(Root, "mpv");
        public string ResolveLocalData(string name) => Path.Combine(Root, name);
    }
}

namespace mpv_winui
{
    public sealed class HostAppLang
    {
        public string CustomizeEmptySection { get; set; } = "This folder is empty. Drag cards into it.";
        public string ShellUi28CategoryGeneral { get; set; } = "General";
        public string ShellUi28CategoryAppearance { get; set; } = "Appearance";
        public string ShellUi28CategoryPlayback { get; set; } = "Playback";
        public string ShellUi28CategoryVideo { get; set; } = "Video";
        public string ShellUi28CategoryAudio { get; set; } = "Audio";
        public string ShellUi28CategorySubtitles { get; set; } = "Subtitles";
        public string ShellUi28CategoryMusic { get; set; } = "Music";
        public string ShellUi28CategoryNetwork { get; set; } = "Network";
        public string ShellUi28CategoryShortcutsActions { get; set; } = "Shortcuts & actions";
        public string ShellUi28CategoryComponents { get; set; } = "Components";
        public string ShellUi28CategoryAbout { get; set; } = "About";
        public string ShellUi28GeneralApplicationDescription { get; set; } = "Language, file associations, library folders, and the test signal.";
        public string BrowseApp { get; set; } = "Application";
        public string BrowseAppHint { get; set; } = "Language";
        public string BrowseAssociations { get; set; } = "File associations";
        public string BrowseAssociationsHint { get; set; } = "Choose or remove file types";
        public string BrowseSystem { get; set; } = "System integration";
        public string BrowseSystemHint { get; set; } = "Taskbar, clipboard and media controls";
        public string BrowseConfig { get; set; } = "Configuration and scripts";
        public string BrowseConfigHint { get; set; } = "Configuration files, scripts, import and export";
        public string BrowseDiagnostics { get; set; } = "Diagnostics and tools";
        public string BrowseDiagnosticsHint { get; set; } = "Logs, test signals and IPC";
        public string BrowseTheme { get; set; } = "Theme and interface";
        public string BrowseThemeHint { get; set; } = "Theme, accent color, backdrop and font";
        public string BrowseControls { get; set; } = "Playback controls";
        public string BrowseControlsHint { get; set; } = "Style and layout";
        public string BrowseWindow { get; set; } = "Playback window";
        public string BrowseWindowHint { get; set; } = "Size, position, title and pointer";
        public string BrowseFullscreen { get; set; } = "Full screen and picture-in-picture";
        public string BrowseFullscreenHint { get; set; } = "Display, startup and picture-in-picture window";
        public string BrowseOsd { get; set; } = "On-screen display";
        public string BrowseOsdHint { get; set; } = "OSD behavior, style, position and content";
        public string BrowseBehavior { get; set; } = "Playback behavior";
        public string BrowseBehaviorHint { get; set; } = "Speed, looping and reverse playback";
        public string BrowseQueue { get; set; } = "Play queue";
        public string BrowseQueueHint { get; set; } = "Queue order, shuffle and repeat";
        public string BrowseHistory { get; set; } = "Playback history";
        public string BrowseHistoryHint { get; set; } = "Resume playback, progress and history files";
        public string BrowseChapters { get; set; } = "Chapters and media";
        public string BrowseChaptersHint { get; set; } = "Chapters, discs and media options";
        public string BrowseOutput { get; set; } = "Output";
        public string BrowseOutputHint { get; set; } = "Video output, GPU backend and image files";
        public string BrowseScreenshot { get; set; } = "Screenshots";
        public string BrowseScreenshotHint { get; set; } = "Format, quality, file name and folder";
        public string BrowseChannels { get; set; } = "Channels";
        public string BrowseChannelsHint { get; set; } = "Channel layout and downmix";
        public string BrowseAudioSync { get; set; } = "Audio sync";
        public string BrowseAudioSyncHint { get; set; } = "Delay and automatic synchronization";
        public string BrowsePosition { get; set; } = "Position and alignment";
        public string BrowsePositionHint { get; set; } = "Alignment, margins and offsets";
        public string BrowseTiming { get; set; } = "Timing and filters";
        public string BrowseTimingHint { get; set; } = "Primary and secondary delays, timing and filters";
        public string BrowseInfo { get; set; } = "Song information";
        public string BrowseInfoHint { get; set; } = "Metadata sources, lookup and cache";
        public string BrowseRecognition { get; set; } = "Song recognition";
        public string BrowseRecognitionHint { get; set; } = "Audio fingerprint tool and service keys";
        public string BrowseCover { get; set; } = "Cover art";
        public string BrowseCoverHint { get; set; } = "Embedded covers, image files and search rules";
        public string BrowseKeyboard { get; set; } = "Keyboard";
        public string BrowseKeyboardHint { get; set; } = "Input method, key repeat and media keys";
        public string BrowseMouse { get; set; } = "Mouse";
        public string BrowseMouseHint { get; set; } = "Pointer, dragging, double-click and wheel";
        public string BrowseTouch { get; set; } = "Touch";
        public string BrowseTouchHint { get; set; } = "Touch input and mouse emulation";
        public string BrowseBindings { get; set; } = "Manage shortcuts";
        public string BrowseBindingsHint { get; set; } = "Key bindings and input configuration";
        public string BrowseUpdates { get; set; } = "Version and updates";
        public string BrowseUpdatesHint { get; set; } = "Check for updates";
        public string ShellDesktopApplicationCaption { get; set; } = "App & files";
        public string SettingsCheckForUpdates { get; set; } = "Check for updates";
        public string SettingsCheckForUpdatesDescription { get; set; } = "Check the GitHub releases page for a newer version at startup.";
        public string SettingsMusicLibraryFolders { get; set; } = "Music library folders";
        public string SettingsHelpMusicLibraryFolders { get; set; } = "Folders the music library scans.";
        public string SettingsApplicationSection { get; set; } = "App";
        public string SectionDescLibraryFolders { get; set; } = "Manage folders";
        public string SectionLibraryFolders { get; set; } = "Library folders";
        public string SectionProgramAssociations { get; set; } = "File associations";
        public string SectionProgramTesting { get; set; } = "Testing";
    }

    public sealed class HostAppSetting
    {
        public string CurrentLanguage { get; set; } = "en-US";
    }

    public sealed class HostLogger
    {
        public List<string> Warnings { get; } = [];
        public void Warn(string format, params object?[] args) => Warnings.Add(string.Format(format, args));
    }

    public static class AppContext
    {
        public static HostAppLang AppLang { get; } = new();
        public static HostAppSetting AppSetting { get; } = new();
        public static HostLogger AppLogger { get; } = new();
    }
}

namespace mpv_winui.Domains.SettingsModel
{
    // SettingsLayout.cs imports this namespace for the product's settings
    // model; the layout types exercised here do not call into it.
    internal static class HostSettingsModelMarker
    {
    }
}

namespace mpv_winui.Domains.Settings.Controls
{
    public enum OptionType
    {
        Text,
        Action,
        Boolean,
    }

    public sealed class OptionEditText
    {
        public bool HiddenByUser { get; private set; }
        public int RefreshCount { get; private set; }

        public void Refresh(bool hiddenByUser = false)
        {
            HiddenByUser = hiddenByUser;
            RefreshCount++;
        }
    }

    public sealed class Option
    {
        public string? ShortcutGroupKey { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string Category { get; set; } = string.Empty;
        public string? Section { get; set; }
        public string? SectionId { get; set; }
        public bool IsCustomSection { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsHiddenByUser { get; set; }
        public bool IsHiddenSection { get; set; }
        public bool ShowSectionHeader { get; set; }
        public OptionType Type { get; set; } = OptionType.Text;
        internal mpv_winui.Domains.Settings.Layout.SettingDescriptor? Descriptor { get; set; }
        public Func<object?>? Getter { get; set; }
        public Action<object?>? Setter { get; set; }
        public OptionEditText Edit { get; } = new();
    }
}

namespace mpv_winui.Domains.Settings.Layout
{
    // The fixture's category/section tables. Production resolves captions and
    // stable ids through SettingsSections; the host keeps only the entries the
    // layout fixture uses so the real resolution calls can execute.
    internal static class SettingsSections
    {
        private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
        {
            ["program"] = "Program",
            ["playback"] = "Playback",
            ["video"] = "Video",
            ["audio"] = "Audio",
            ["subtitles"] = "Subtitles",
            ["window"] = "Window",
            ["network"] = "Network",
            ["shortcuts"] = "Shortcuts",
            ["osd"] = "OSD",
            ["screenshot"] = "Screenshot",
            ["input"] = "Input",
            ["tools"] = "Tools",
        };

        private static readonly Dictionary<string, string> Sections = new(StringComparer.Ordinal)
        {
            ["SectionProgramBehavior"] = "Program behavior",
            ["SectionVideoDecode"] = "Video decode",
            ["SectionVideoImage"] = "Video image",
            ["SectionSubtitleStyle"] = "Subtitle style",
            ["SectionAudioOutput"] = "Audio output",
        };

        private static readonly Dictionary<string, string> SectionCategories = new(StringComparer.Ordinal)
        {
            ["SectionProgramBehavior"] = "program",
            ["SectionVideoDecode"] = "video",
            ["SectionVideoImage"] = "video",
            ["SectionSubtitleStyle"] = "subtitles",
            ["SectionAudioOutput"] = "audio",
        };

        internal static string? CaptionFor(string? id) =>
            id is not null && Sections.TryGetValue(id, out var caption) ? caption : null;

        internal static string? CategoryCaptionFor(string? key) =>
            key is not null && Categories.TryGetValue(key, out var caption) ? caption : null;

        internal static string? CategoryKeyFor(string? caption) =>
            caption is null ? null : Categories.FirstOrDefault(p => p.Value == caption).Key;

        internal static string? CategoryKeyOfSection(string sectionId) =>
            SectionCategories.TryGetValue(sectionId, out var key) ? key : null;
    }
}

namespace mpv_winui.Domains.Settings
{
    using mpv_winui.Domains.Settings.Controls;
    using mpv_winui.Domains.Settings.Layout;

    public sealed partial class SettingsPage
    {
        private bool _customizeSaveFailed;

        // Mirror the production SettingsPage.xaml.cs field. The layout host
        // does not compile the WinUI page, so this double must still follow
        // UI28's stable top-level keys rather than the retired 12-key table.
        private static readonly string[] CategoryKeys = SettingsTopNavigation.CategoryOrder;

        private static readonly string[] CategoryGlyphs =
        [
            "\uE713", "\uE768", "\uE714", "\uE767", "\uED1F",
            "\uE8A4", "\uE774", "\uE765", "\uE946", "\uE722",
            "\uE90F", "\uE943",
        ];

        public List<Option> Settings { get; } = [];

        public string? CurrentCategory { get; set; }

        public int SaveFailedShown { get; private set; }
        public int StatusRefreshed { get; private set; }

        internal SettingsLayout HostLayout => _layout;
        internal bool HostSaveFailed => _customizeSaveFailed;

        internal void HostReset(string root)
        {
            mpv_winui.Platform.FileSystem.AppData.Root = root;
            _layout = new SettingsLayout();
            _customizeMode = false;
            _customizeSaveFailed = false;
            Settings.Clear();
            CurrentCategory = null;
            SaveFailedShown = 0;
            StatusRefreshed = 0;
        }

        internal void HostSetLayout(SettingsLayout layout) => _layout = layout;

        internal void HostSetCustomizeMode(bool value) => _customizeMode = value;

        /// <summary>Runs the real layout projection (the tail of BuildSettings)
        /// over a fresh copy of the fixture and swaps it in as Settings.</summary>
        internal List<Option> HostRebuild()
        {
            var options = mp_layout_test.LayoutFixture.BuildFreshOptions();
            ApplySectionLayout(options);
            ApplyLayout(options);
            Settings.Clear();
            Settings.AddRange(options);
            return options;
        }

        internal void HostApplySectionLayout(List<Option> options) => ApplySectionLayout(options);
        internal void HostApplyLayout(List<Option> options) => ApplyLayout(options);
        internal void HostRenameCategoryRows(List<(string Key, string Label)> pairs) => RenameCategoryRows(pairs);
        internal void HostApplyCategoryLayout(List<(string Key, string Label)> pairs) => ApplyCategoryLayout(pairs);
        internal string HostSectionName(string sectionId) => SectionDisplayName(sectionId, SettingsSections.CaptionFor(sectionId) ?? string.Empty);
        internal string? HostCategoryCaption(string categoryKey) => CategoryCaptionForKey(categoryKey);
        internal List<(string Id, string Caption, bool IsCustom)> HostSectionsOf(string categoryKey) => SectionsOf(categoryKey);

        /// <summary>
        /// Runs the same tail the real RebuildLocalizedContent runs after
        /// BuildSettings: descriptor classification, section/row layout,
        /// UI28 presentation projection, sidebar projection and the shared
        /// in-memory Category relabel. Returns the live Settings list.
        /// </summary>
        internal List<Option> HostRebuildProjected(IEnumerable<Option> fresh)
        {
            var options = fresh.ToList();
            foreach (var option in options)
            {
                option.Descriptor ??= SettingDescriptor.Describe(option.Key, null);
            }

            ApplySectionLayout(options);
            ApplyLayout(options);
            Settings.Clear();
            Settings.AddRange(options);
            BuildPresentationCategoryMap(Settings);

            var pairs = new List<(string Key, string Label)>();
            foreach (var key in SettingsTopNavigation.CategoryOrder)
            {
                pairs.Add((key, CategoryCaptionForKey(key) ?? key));
            }

            foreach (var category in _layout.CustomCategories)
            {
                pairs.Add((category.Id, CategoryCaptionForKey(category.Id) ?? category.DisplayFor(ActiveLanguageKey)));
            }

            ApplyCategoryLayout(pairs);
            _displayedCategoryKeys.Clear();
            foreach (var pair in pairs)
            {
                _displayedCategoryKeys.Add(pair.Key);
            }

            foreach (var option in Settings)
            {
                if (ScopeCategoryKey(option) is { } categoryKey
                    && CategoryCaptionForKey(categoryKey) is { Length: > 0 } categoryCaption)
                {
                    option.Category = categoryCaption;
                }
            }

            return Settings;
        }

        internal string HostPresentationCategory(string optionKey) =>
            _presentationCategoryByKey.TryGetValue(optionKey, out var value) ? value : string.Empty;

        internal string? HostSectionPresentation(string sectionId) => SectionPresentationCategory(sectionId);

        // Mirrors the production SettingsPage.Scope.cs helper the WinUI partial
        // defines (Scope.cs itself is not part of the layout host).
        private string ScopeCategoryKey(Option option)
        {
            if (_presentationCategoryByKey.TryGetValue(option.Key, out var presentation))
            {
                return presentation;
            }

            var legacy = LegacyScopeCategoryKey(option);
            return SettingsTopNavigation.CategoryForLegacy(legacy) ?? legacy;
        }

        internal string HostScopeCategory(Option option) => ScopeCategoryKey(option);

        internal List<string> HostDisplayedCategories() => _displayedCategoryKeys.ToList();

        internal void HostRememberLastCategory(string? categoryKey) => RememberLastCategory(categoryKey);

        internal void HostEdit(LayoutDraft draft, Action edit)
        {
            draft.Push(_layout);
            try
            {
                edit();
            }
            finally
            {
                draft.Commit(_layout);
            }
        }

        private void RefreshCustomizeStatus() => StatusRefreshed++;
        private void ShowCustomizeSaveFailed() => SaveFailedShown++;
    }
}
