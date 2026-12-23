using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// A realistic pre-UI28 option world for the layout host: rows from every old
/// source category that UI28 redistributes (program/desktop, window, video,
/// audio, subtitles, osd, shortcuts, tools, screenshot, playback, network).
/// Section ids and keys mirror the shipped option tree so the real
/// SettingsTopNavigation tables classify them.
/// </summary>
internal static class Ui29LegacyWorld
{
    internal const string DeskBoard = "sec:DeskBoard";
    internal const string ToolsBoard = "sec:ToolsBoard";
    internal const string OsdBoard = "sec:OsdBoard";
    internal const string VideoOne = "sec:VideoOne";
    internal const string OldEmpty = "sec:OldEmpty";
    internal const string MyFolder = "sec:MyFolder";

    internal static List<Option> Build()
    {
        var rows = new List<Option>();
        void Add(string key, string label, string category, string? section, string? sectionId, bool visible = true)
        {
            rows.Add(new Option
            {
                Key = key,
                Label = label,
                Category = category,
                Section = section,
                SectionId = sectionId,
                IsVisible = visible,
            });
        }

        // Old program / desktop family, now split across general, about, music,
        // video, playback, appearance, components and shortcuts-actions.
        Add("CurrentLanguage", "Display language", "Program", "App language", "SectionProgramLanguageLog");
        Add("CheckForUpdates", "Check for updates", "Program", "App language", "SectionProgramLanguageLog");
        Add("MusicLibraryFolders", "Music library folders", "Program", "Library folders", "SectionLibraryFolders");
        Add("FileAssociationCheckList", "File associations", "Program", "Associations", "SectionProgramAssociations");
        Add("ThemeType", "Theme", "Window", "Player appearance", "SectionPlayerAppearance");
        Add("TitleBar", "Title bar", "Window", "Window behavior", "SectionWindowBehavior");
        Add("Mpv_pause", "Pause", "Window", "Playback behavior", "SectionGenPlaybackBehavior");
        Add("Mpv_oac", "Audio encoding", "Window", "Encoding", "SectionGenGeneralEncoding");
        Add("ShotX", "Screenshot location", "Screenshot", "Screenshot", "SectionScreenshotLocation");
        Add("ComponentCenter", "Component centre", "Tools", "Components", "SectionComponents");
        Add("EnableDebugLog", "Debug log", "Tools", "Developer", "SectionProgramLanguageLog");
        Add("ActionExportConfig", "Export configuration", "Tools", "Configuration", "SectionProgramConfig");

        // Old OSD family.
        Add("OsdLevel", "OSD level", "OSD", "OSD behavior", "SectionOsdBehavior");
        Add("OsdTest", "Test OSD", "OSD", "OSD behavior", "SectionOsdBehavior");
        Add("OsdAppearanceX", "OSD appearance", "OSD", "OSD appearance", "SectionOsdAppearance");
        Add("OsdTextX", "OSD text", "OSD", "OSD text", "SectionOsdText");
        Add("OsdOptX", "OSD options", "OSD", "OSD options", "SectionGenOsd");

        // Old shortcuts family.
        Add("ConfigureInput", "Configure input", "Shortcuts", "Shortcuts", "SectionGenWindowInput");
        Add("Shortcut:playback:next", "Playlist next", "Shortcuts", "Shortcuts", "SectionGenWindowInput");

        // Music, network and the stable classes that keep their names.
        Add("MusicAutoLookup", "Auto lookup", "Audio", "Music online", "SectionMusicOnline");
        Add("CacheEnabled", "Cache enabled", "Network", "Stream cache", "SectionGenStreamCache");
        Add("Hwdec", "Hardware decode", "Video", "Video decode", "SectionVideoDecode");
        Add("V2", "Interpolate", "Video", "Video decode", "SectionVideoDecode");
        Add("A1", "Volume", "Audio", "Audio output", "SectionAudioOutput");
        Add("A2", "Audio device", "Audio", "Audio output", "SectionAudioOutput");
        Add("S1", "Subtitle font", "Subtitles", "Subtitle style", "SectionSubtitleStyle");
        Add("S2", "Subtitle colour", "Subtitles", "Subtitle style", "SectionSubtitleStyle");
        Add("ResumePlayback", "Resume playback", "Playback", "Playback", "SectionPlaybackControls");
        return rows;
    }

    /// <summary>The same old world expressed as a pre-UI28 settings-layout.json.</summary>
    internal static SettingsLayout OldLayout()
    {
        var layout = new SettingsLayout
        {
            CategoryOrder = ["osd", "video", "tools", "desktop", "cat:mine", "appearance"],
            HiddenCategories = ["audio"],
            SectionOrder = [],

            CustomSections =
            [
                new CustomSection { Id = DeskBoard, CategoryKey = "desktop", Name = "DeskBoard" },
                new CustomSection { Id = ToolsBoard, CategoryKey = "tools", Name = "ToolsBoard" },
                new CustomSection { Id = OsdBoard, CategoryKey = "osd", Name = "OsdBoard" },
                new CustomSection { Id = VideoOne, CategoryKey = "video", Name = "VideoOne" },
                new CustomSection { Id = OldEmpty, CategoryKey = "desktop", Name = "OldEmpty" },
                new CustomSection { Id = MyFolder, CategoryKey = "cat:mine", Name = "MyFolder" },
            ],
            CustomCategories =
            [
                new CustomCategory { Id = "cat:mine", Name = "My category", Glyph = "\uE8B7" },
            ],
        };

        // Existing personalization: rows moved into old folders, one hidden row,
        // a renamed built-in folder, a row renamed in the old scope format.
        layout.Entries["ThemeType"] = new SettingsLayoutEntry { SectionId = DeskBoard };
        layout.Entries["TitleBar"] = new SettingsLayoutEntry { SectionId = DeskBoard };
        layout.Entries["CurrentLanguage"] = new SettingsLayoutEntry { SectionId = DeskBoard };
        layout.Entries["EnableDebugLog"] = new SettingsLayoutEntry { SectionId = ToolsBoard };
        layout.Entries["ActionExportConfig"] = new SettingsLayoutEntry { SectionId = ToolsBoard };
        layout.Entries["OsdLevel"] = new SettingsLayoutEntry { SectionId = OsdBoard };
        layout.Entries["OsdTest"] = new SettingsLayoutEntry { SectionId = OsdBoard };
        layout.Entries["V2"] = new SettingsLayoutEntry { SectionId = VideoOne };
        layout.Entries["Hwdec"] = new SettingsLayoutEntry { Hidden = true };
        layout.Entries["OsdTest"].Label = "Osd test renamed";
        layout.Entries["OsdTest"].Scope = RenameScopes.All;
        layout.Entries["V1"] = new SettingsLayoutEntry { Label = "Old key not in UI28 world" };

        // Old built-in folder rename and old category renames.
        layout.Entries["section-label:SectionAudioOutput"] = new SettingsLayoutEntry { Label = "Sound out", Scope = RenameScopes.All };
        layout.Entries["category-label:desktop"] = new SettingsLayoutEntry { Label = "My general", Scope = RenameScopes.All };
        layout.Entries["category-label:tools"] = new SettingsLayoutEntry { Label = "My about", Scope = RenameScopes.All };
        layout.Entries["category-label:osd"] = new SettingsLayoutEntry { Label = "My shortcuts", Scope = RenameScopes.All };

        layout.Order = ["ThemeType", "CurrentLanguage", "CheckForUpdates"];
        return layout;
    }
}
