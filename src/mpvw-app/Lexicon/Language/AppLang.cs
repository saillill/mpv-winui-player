using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Text.Json;
using NLog;

namespace mpv_winui.Lexicon.Language
{
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
    public partial class AppLang
    {
        public string AppName { get; } = "MPV";
        public string AppVersion { get; } = "1.0";
        public string About { get; set; } = "About";
        public string Add { get; set; } = "Add";
        public string Remove { get; set; } = "Remove";
        public string Cancel { get; set; } = "Cancel";
        public string Close { get; set; } = "Close";
        public string Help { get; set; } = "Help";
        public string Off { get; set; } = "Off";
        public string Ok { get; set; } = "OK";
        public string Paste { get; set; } = "Paste";
        public string Refresh { get; set; } = "Refresh";
        public string Confirm { get; set; } = "Confirm";
        public string AppSetting { get; set; } = "Settings";
    public string SettingsAccentColorMode { get; set; } = "Accent color";
    public string SettingsAccentColor { get; set; } = "Color palette";
    public string SettingsAccentSystem { get; set; } = "Follow Windows";
    public string SettingsAccentManual { get; set; } = "Manual";
    public string SettingsHelpAccentColor { get; set; } = "Choose a preset or a custom color.";
        public string AppSettingTheme { get; set; } = "Theme";
        public string SettingsAlwaysOnTop { get; set; } = "Always on top";
        public string SettingsCursorAutohide { get; set; } = "Hide the pointer";
        public string ThemeDarkName { get; set; } = "Dark";
        public string ThemeLightName { get; set; } = "Light";
        public string SettingsUiFont { get; set; } = "UI font";
        public string ThemeColorRecentColors { get; set; } = "Recent colors";
        public string ThemeColorWindowsColors { get; set; } = "Windows colors";
        public string ThemeColorCustomColors { get; set; } = "Custom colors";
        public string ThemeColorDone { get; set; } = "Done";
        public string Save { get; set; } = "Save";
        public string Discard { get; set; } = "Discard";
        public string Expand { get; set; } = "Expand";
        public string Collapse { get; set; } = "Collapse";
        public string Apply { get; set; } = "Apply";
        public string Search { get; set; } = "Search";
        public string SearchPlaceholder { get; set; } = "Find a setting";
        public string AdvancedSettings { get; set; } = "Advanced settings";
        public string MoreSettings { get; set; } = "More settings";
        public string SettingsGroupProgramConfigFiles { get; set; } = "Program config & files";
        public string SettingsGroupProgramDiagnostics { get; set; } = "Diagnostics & testing";
        public string SettingsGroupPlaybackNavigation { get; set; } = "Navigation & reverse playback";
        public string SettingsGroupFilesPlaylists { get; set; } = "Files & playlists";
        public string SettingsGroupNetworkCache { get; set; } = "Network & cache";
        public string SettingsGroupVideoDecodeSync { get; set; } = "Decode & sync";
        public string SettingsGroupVideoImageFilters { get; set; } = "Picture & filters";
        public string SettingsGroupGpuRendering { get; set; } = "GPU rendering";
        public string SettingsGroupColorHdr { get; set; } = "Color & HDR";
        public string SettingsGroupAudioOutput { get; set; } = "Audio output";
        public string SettingsGroupAudioVolume { get; set; } = "Volume & gain";
        public string SettingsGroupAudioExternalCover { get; set; } = "External audio & cover art";
        public string SettingsGroupSubtitleText { get; set; } = "Text subtitle style";
        public string SettingsGroupSubtitleAss { get; set; } = "ASS subtitle engine";
        public string SettingsGroupSubtitleImage { get; set; } = "Image subtitles";
        public string SettingsGroupWindowBehavior { get; set; } = "Window behavior";
        public string SettingsGroupWindowPip { get; set; } = "Picture-in-picture";
        public string SettingsGroupNetworkHttpCurl { get; set; } = "HTTP / curl";
        public string SettingsGroupCache { get; set; } = "Cache";
        public string SettingsGroupOsdAppearance { get; set; } = "OSD appearance";
        public string SettingsGroupOsdMetadata { get; set; } = "OSD metadata";
        public string SettingsGroupScreenshotLocation { get; set; } = "Screenshot location";
        public string SettingsGroupScreenshotQuality { get; set; } = "Screenshot quality";
        public string SettingsResetConfirm { get; set; } = "Restore the default values for these settings?";
        public string ResetCurrentCategory { get; set; } = "Reset current category";
        public string ResetAllSettings { get; set; } = "Reset all settings";
        public string SettingsResetAllConfirm { get; set; } = "Reset all settings to their defaults? This cannot be undone.";
        public string SettingsResetDone { get; set; } = "Defaults restored";
        public string SettingsResetAllDone { get; set; } = "All settings reset";
        public string Test { get; set; } = "Test";
        public string Open { get; set; } = "Open";
        public string Reset { get; set; } = "Reset";
        public string CommonBack { get; set; } = "Back";
        public string Privacy { get; set; } = "Privacy";
        public string Download { get; set; } = "Download";
        public string Import { get; set; } = "Import";
        public string Export { get; set; } = "Export";
        public string Upload { get; set; } = "Upload";
        public string Play { get; set; } = "Play";
        /// <summary>
        /// The action, not the state: the taskbar thumbnail's middle button says
        /// what pressing it does. <see cref="OsdPaused"/> ("Paused") is the state
        /// and is wrong on a button.
        /// </summary>
        public string Pause { get; set; } = "Pause";
        public string PiPBackToPlayer { get; set; } = "Back to player";
        public string PiPExit { get; set; } = "Exit picture-in-picture";
        public string PiPWindowOpacity { get; set; } = "Window opacity";
        public string PiPMute { get; set; } = "Mute";
        public string Stop { get; set; } = "Stop";
        public string Version { get; set; } = "Version";
        public string ThemeAuto { get; set; } = "Follow system";
        public string SettingLanguages { get; set; } = "App language";
        public string Subtitles { get; set; } = "Subtitles";

        // Window / mini player
        public string SettingsPiP { get; set; } = "Picture-in-picture (mini player)";
        public string SettingsHelpPiP { get; set; } = "Switch the window to a compact always-on-top mini player.";
        public string SettingsPiPSize { get; set; } = "Mini player size";
        public string SettingsPiPAspectRatioLock { get; set; } = "Lock mini player aspect ratio";
        public string SettingsHelpPiPAspectRatioLock { get; set; } = "Keep the video aspect ratio while resizing the mini player. Turn off to stretch it freely.";
        public string SettingsPiPAnchor { get; set; } = "Mini player default position";
        public string SettingsHelpPiPAnchor { get; set; } = "Screen corner the mini player claims when it opens.";
        public string OptionValuePiPAnchorTopLeft { get; set; } = "Top left";
        public string OptionValuePiPAnchorTopRight { get; set; } = "Top right";
        public string OptionValuePiPAnchorBottomLeft { get; set; } = "Bottom left";
        public string OptionValuePiPAnchorBottomRight { get; set; } = "Bottom right";
        public string SectionWindowPiP { get; set; } = "Picture-in-picture";
        public string SectionDescWindowPiP { get; set; } = "Picture-in-picture window";
        public string SectionWindowBehavior { get; set; } = "Window behavior";
        public string SectionDescWindowBehavior { get; set; } = "Cursor, frame, taskbar and screen";
        public string OptionValuePiPSmall { get; set; } = "Small (320x180)";
        public string OptionValuePiPMedium { get; set; } = "Medium (480x270)";
        public string OptionValuePiPLarge { get; set; } = "Large (640x360)";
        public string OptionValuePiPXLarge { get; set; } = "Extra large (960x540)";
        public string SettingsStartMaximized { get; set; } = "Start maximized";
        public string SettingsHelpStartMaximized { get; set; } = "Open the window maximized on launch.";
        public string SettingsRememberWindowSize { get; set; } = "Remember window size and position";
        public string SettingsHelpRememberWindowSize { get; set; } = "Save the window size and position on exit and restore them on the next launch.";

        // Control bar
        public string QuickEffects { get; set; } = "Enhancements";
        public string QuickScope { get; set; } = "RTX and RIFE apply to this file. DLSS 5 changes are saved globally.";
        public string QuickGlobal { get; set; } = "DLSS 5 settings are saved globally.";
        public string QuickReadError { get; set; } = "Cannot read the playback script state.";
        public string QuickWriteError { get; set; } = "Change failed. Check the component and file permissions.";
        public string QuickMainSub { get; set; } = "Primary subtitles";
        public string QuickSecondSub { get; set; } = "Secondary subtitles";
        public string QuickResetPosition { get; set; } = "Drag to move. Double-click to dock.";
        public string QuickNoRuntime { get; set; } = "RIFE runtime missing or incomplete";
        public string QuickNoCore { get; set; } = "Core lacks VapourSynth";
        public string QuickDevice { get; set; } = "Changing the output device may interrupt sound.";
        public string QuickNoIni { get; set; } = "ReShade.ini was not found. Check the DLSS 5 folder in Settings.";
        public string QuickRetry { get; set; } = "Could not confirm the change.";
        public string QuickRife { get; set; } = "Frame interpolation";
        public string QuickEditDefaults { get; set; } = "Edit defaults";
        public string QuickFile { get; set; } = "Only this file";
        public string QuickBack { get; set; } = "Back to enhancements";
        public string QuickReset { get; set; } = "Reset RTX and RIFE";
        public string QuickFilterScope { get; set; } = "Filters and shaders apply to this file only. Edit saved defaults in Settings.";
        public string QuickFilterFailed { get; set; } = "The filter change failed. The previous value was restored.";
        public string QuickShaderFailed { get; set; } = "The shader change failed. The previous chain was restored.";
        public string QuickShaderEmpty { get; set; } = "No shaders added yet.";
        public string QuickShaderUnknown { get; set; } = "Cannot read the shader chain.";
        public string QuickShaderManage { get; set; } = "Manage shaders in Settings";
        public string QuickCompareHold { get; set; } = "Hold to compare original";
        public string QuickCompareHoldHint { get; set; } = "Press and hold to temporarily bypass active filters and enhancements; release restores them.";
        public string QuickCompareHolding { get; set; } = "Showing original. Release to restore.";
        public string QuickPresetsTitle { get; set; } = "Quality presets";
        public string QuickPresetNone { get; set; } = "No saved presets";
        public string QuickPresetNamePlaceholder { get; set; } = "Preset name";
        public string QuickPresetSave { get; set; } = "Save";
        public string QuickPresetCopy { get; set; } = "Copy";
        public string QuickPresetRename { get; set; } = "Rename";
        public string QuickPresetDelete { get; set; } = "Delete";
        public string QuickPresetExport { get; set; } = "Export…";
        public string QuickPresetSaved { get; set; } = "Preset saved.";
        public string QuickPresetDeleted { get; set; } = "Preset deleted.";
        public string QuickPresetErrorName { get; set; } = "Enter a unique preset name of 1 to 40 characters.";
        public string QuickPresetErrorLimit { get; set; } = "The limit of 32 presets has been reached.";
        public string QuickPresetErrorRead { get; set; } = "Cannot read the current filter state.";
        public string QuickPresetErrorStorage { get; set; } = "The preset file could not be saved.";
        public string QuickPresetErrorSelect { get; set; } = "Select a preset first.";
        public string QuickPresetApplied { get; set; } = "Preset applied to this file.";
        public string QuickPresetAppliedWithMissing { get; set; } = "Applied to this file except missing shader components: {0}. The shader chain was left unchanged.";
        public string QuickPresetErrorApply { get; set; } = "The preset could not be applied completely.";
        public string QuickPresetConfirmDeleteFormat { get; set; } = "Press Delete again to remove “{0}”.";
        public string QuickPresetExported { get; set; } = "Preset exported.";
        public string QuickPresetExportFailed { get; set; } = "The preset could not be exported.";
        public string BarVideo { get; set; } = "Video";
        public string BarMusic { get; set; } = "Music";
        public string BarFollowVideo { get; set; } = "Use the video layout and display options";
        public string BarLayout { get; set; } = "Buttons";
        public string BarDisplay { get; set; } = "Display";
        public string BarLeft { get; set; } = "Left";
        public string BarRight { get; set; } = "Right";
        public string BarHidden { get; set; } = "Hidden";
        public string BarUp { get; set; } = "Move up";
        public string BarDown { get; set; } = "Move down";
        public string BarDrag { get; set; } = "Drag to reorder";
        public string BarDefault { get; set; } = "Restore defaults";
        public string BarAutoHide { get; set; } = "Auto-hide the overlay bar";
        public string BarDelay { get; set; } = "Hide after (seconds)";
        public string BarRemaining { get; set; } = "Show remaining time";
        public string BarPreview { get; set; } = "Preview video on hover or drag";
        public string BarPreviewOff { get; set; } = "Enable seek previews in Playback first.";
        public string BarChapters { get; set; } = "Chapter marks";
        public string BarBuffer { get; set; } = "Buffering indicator";
        public string BarAB { get; set; } = "A-B loop markers";
        public string BarBackground { get; set; } = "Bar background";
        public string BarAutomatic { get; set; } = "Automatic";
        public string BarSolid { get; set; } = "Solid";
        public string BarGradient { get; set; } = "Gradient";
        public string BarOpacity { get; set; } = "Background opacity";
        public string BarWidth { get; set; } = "Preview width";
        public string BarNormal { get; set; } = "Regular window";
        public string BarNarrow { get; set; } = "Narrow window";
        public string BarError { get; set; } = "Could not apply bar settings. Reopen the editor and try again.";
        public string BarStyle { get; set; } = "Layout style";
        public string BarFollow { get; set; } = "Same as video";
        public string SettingsControlBarLayout { get; set; } = "Customize playback controls";
        public string SettingsHelpControlBarLayout { get; set; } = "Customize video, music and fullscreen controls separately. Changes take effect when you apply them.";
        public string OptionValueControlBarClassic { get; set; } = "Classic";
        public string OptionValueControlBarModernX { get; set; } = "Centered";
        public string ControlBarIconPlayback { get; set; } = "Playback controls";
        public string ControlBarIconVolume { get; set; } = "Volume";
        public string ControlBarIconTracks { get; set; } = "Tracks";
        public string ControlBarIconPanel { get; set; } = "Control panel";
        public string ControlBarIconPlaybackMode { get; set; } = "Playback mode";
        public string ControlBarIconSpeed { get; set; } = "Speed";
        public string ControlBarIconAspect { get; set; } = "Aspect ratio";
        public string ControlBarIconAbLoop { get; set; } = "A-B loop";
        public string ControlBarAbLoopSetStart { get; set; } = "A-B loop: Set start";
        public string ControlBarAbLoopSetEnd { get; set; } = "A-B loop: Set end";
        public string ControlBarAbLoopClear { get; set; } = "A-B loop: Clear";
        public string ControlBarIconFullWindow { get; set; } = "Full window";
        public string ControlBarIconFullScreen { get; set; } = "Full screen";
        public string ControlBarIconMore { get; set; } = "More controls";
        public string ControlBarIconPiP { get; set; } = "Picture-in-picture";

        // File associations / config profiles
        public string SectionProgramAssociations { get; set; } = "File associations";
        public string SectionDescProgramAssociations { get; set; } = "File type associations";
        public string SettingsAssociateFiles { get; set; } = "Associate media files";
        public string SettingsHelpFileAssociations { get; set; } = "Choose which formats should open with this player. Changes apply immediately.";
        public string FileAssociationGroupVideo { get; set; } = "Video formats";
        public string FileAssociationGroupImage { get; set; } = "Image formats";
        public string FileAssociationGroupAudio { get; set; } = "Audio formats";
        public string SettingsUnassociateFiles { get; set; } = "Remove file associations";
        public string SettingsHelpUnassociateFiles { get; set; } = "Remove the media file associations registered by this player.";
        public string SettingsAssociateDone { get; set; } = "File associations created.";
        public string SettingsUnassociateDone { get; set; } = "File associations removed.";
        public string SettingsAssociatePackaged { get; set; } = "This build is installed as an app package, so Windows takes the file list from the package manifest. Rebuild and reinstall the package to change it.";
        public string SettingsAssociateFailed { get; set; } = "Windows did not accept the file association. Check the log for details.";
        public string SectionProgramConfig { get; set; } = "Configuration";
        public string SectionDescProgramConfig { get; set; } = "Update check, configuration files";
        public string SettingsExportConfig { get; set; } = "Export settings";
        public string SettingsHelpExportConfig { get; set; } = "Save all settings to a settings file.";
        public string SettingsImportConfig { get; set; } = "Import settings";
        public string SettingsBasic { get; set; } = "Basic settings";
        public string SettingsToolsCategory { get; set; } = "Configuration & tools";
        public string SettingsDesktopCategory { get; set; } = "Desktop";
        public string SettingsPersonalizationGroup { get; set; } = "Personalization";
        public string SettingsWindowControlsGroup { get; set; } = "Window and controls";
        public string SettingsCommonGroup { get; set; } = "Common settings";
        public string SettingsMoreGroup { get; set; } = "More settings";
        public string SettingsRelatedGroup { get; set; } = "Related settings";
        public string SettingsSupportGroup { get; set; } = "Related support";
        public string SettingsFeedback { get; set; } = "Give feedback";
        public string SettingsRemoveFolder { get; set; } = "Remove folder from library";
        public string SettingsApplicationSection { get; set; } = "App";
        public string SettingsFiltersShadersSection { get; set; } = "Filters & shaders";
        public string SettingsFiltersShadersSectionDesc { get; set; } = "Shaders and video filters";
        public string SettingsResumeSection { get; set; } = "Resume playback";
        public string SettingsPlaybackOrderSection { get; set; } = "Playback order";
        public string SettingsSeekBarSection { get; set; } = "Seek bar";
        public string SettingsAudioSyncSection { get; set; } = "Sync & loudness";
        public string SettingsSubtitleSyncSection { get; set; } = "Synchronization";
        public string SettingsAppearanceGroup { get; set; } = "Theme and interface";
        public string SettingsPlaybackControlsSection { get; set; } = "Playback controls";
        public string SettingsDiagnosticsSection { get; set; } = "Diagnostics";
        public string SettingsWindowCategory { get; set; } = "Interface & window";
        public string SettingsBasicGeneral { get; set; } = "General";
        public string SettingsBasicAudio { get; set; } = "Audio";
        public string SettingsBasicVideo { get; set; } = "Video";
        public string SettingsBasicSubtitles { get; set; } = "Subtitles and OSD";
        public string SettingsAdvancedNetwork { get; set; } = "Network, cache and demuxing";
        public string SettingsConfigActions { get; set; } = "Import / export";
        public string SettingsDefaultsScopeHint { get; set; } = "Options here are saved as application defaults.";
        public string SettingsAdvancedScopeHint { get; set; } = "Search mpv option names and edit the raw configuration here.";
        public string SettingsNoMatchingOptions { get; set; } = "No settings match.";
        public string SettingsDefaultsLink { get; set; } = "Edit playback defaults";
        public string SettingsImportConfirm { get; set; } = "Values in this file will replace the corresponding saved settings.";
        public string SettingsCurrentPlaybackScopeHint { get; set; } = "Adjustments here apply to the current playback.";
        public string SettingsHelpImportConfig { get; set; } = "Restore settings from a settings file.";
        public string SettingsConfigExported { get; set; } = "Settings exported.";
        public string SettingsConfigImported { get; set; } = "Settings imported. Some options take effect on the next launch.";
        public string SettingsConfigExportFailed { get; set; } = "Could not export the settings. Check the log for details.";
        public string SettingsConfigImportFailed { get; set; } = "Could not import the settings. Check the log for details.";
        public string SettingsOpenMpvConf { get; set; } = "Edit mpv.conf";
        public string SettingsHelpOpenMpvConf { get; set; } = "Open mpv.conf in your text editor. Lines here override the settings window — anything you write wins.";
        public string SettingsOpenMpvConfMissing { get; set; } = "mpv.conf was not found. Launch the player once so it can create it.";
        // Shortcuts
        public string KeyCapturePlaceholder { get; set; } = "Press any key...";
        public string ResetShortcutsDone { get; set; } = "Shortcuts reset. Takes effect on the next launch.";
        public string ResetShortcutsMissing { get; set; } = "Bundled input.conf not found.";

        // Network
        public string SectionNetworkHttp { get; set; } = "HTTP";
        public string SectionDescNetworkHttp { get; set; } = "HTTP streaming options";
        public string SectionNetworkCurl { get; set; } = "libcurl backend";
        public string SectionDescNetworkCurl { get; set; } = "cURL network options";
        public string SettingsUserAgent { get; set; } = "User-Agent";
        public string SettingsHelpUserAgent { get; set; } = "User agent used for HTTP streaming. Leave empty for the default.";
        public string SettingsReferrer { get; set; } = "Referrer";
        public string SettingsHelpReferrer { get; set; } = "Referrer path or URL for HTTP requests. Leave empty to send none.";
        public string SettingsHttpHeaderFields { get; set; } = "Custom HTTP headers";
        public string SettingsHelpHttpHeaderFields { get; set; } = "Comma-separated HTTP header fields, e.g. 'Field1: value1','Field2: value2'.";
        public string SettingsHttpProxy { get; set; } = "HTTP proxy";
        public string SettingsHelpHttpProxy { get; set; } = "HTTP/HTTPS proxy URL. Must start with http://; not used for https URLs.";
        public string SettingsCookiesFile { get; set; } = "Cookies file";
        public string SettingsHelpCookiesFile { get; set; } = "Netscape-format cookies file for sites that require login.";
        public string SettingsTlsVerify { get; set; } = "Verify TLS certificates";
        public string SettingsHelpTlsVerify { get; set; } = "Verify HTTPS peer certificates. Only disable for known-good reasons such as corporate proxies.";
        public string SettingsNetworkTimeout { get; set; } = "Network timeout (seconds)";
        public string SettingsHelpNetworkTimeout { get; set; } = "Network request timeout in seconds; 0 uses FFmpeg defaults (default 60).";
        public string SettingsCurlMaxRedirects { get; set; } = "Max redirects";
        public string SettingsHelpCurlMaxRedirects { get; set; } = "Maximum HTTP redirects to follow before reporting an error (default 16).";
        public string SettingsCurlMaxRetries { get; set; } = "Max retries";
        public string SettingsHelpCurlMaxRetries { get; set; } = "Transparent retry count for seekable transfers after recoverable errors (default 5).";
        public string SettingsCurlConnectTimeout { get; set; } = "Connect timeout (seconds)";
        public string SettingsHelpCurlConnectTimeout { get; set; } = "TCP/TLS connect timeout; 0 uses libcurl defaults (default 30).";
        public string SettingsCurlBufferSize { get; set; } = "Network buffer (bytes)";
        public string SettingsHelpCurlBufferSize { get; set; } = "Producer-side ring buffer size that decouples the network thread (default 4 MiB).";
        public string SettingsCurlMaxRequestSize { get; set; } = "Max range request size (bytes)";
        public string SettingsHelpCurlMaxRequestSize { get; set; } = "Split seekable transfers into range requests of at most this size; 0 keeps one request.";
        public string AudioTracks { get; set; } = "Audio Tracks";
        public string VideoTracks { get; set; } = "Video Tracks";
        public string SecondSubtitle { get; set; } = "Secondary Subtitle";

        // Right-click / menu bar strings (localized via JSON)
        public string File { get; set; } = "File";
        public string OpenFile { get; set; } = "Open File";
        public string OpenFolder { get; set; } = "Open Folder";
        public string OpenUrl { get; set; } = "Open URL";
        public string OpenFromClipboard { get; set; } = "Open from Clipboard";
        public string OpenWatchHistory { get; set; } = "Open Watch History";
        public string OpenWatchLater { get; set; } = "Open Watch Later";
        public string WatchHistoryDialogTitle { get; set; } = "Watch History";
        public string WatchLaterDialogTitle { get; set; } = "Watch Later";
        public string WatchHistoryEmpty { get; set; } = "The watch history file is empty.";
        public string WatchHistoryDisabled { get; set; } = "Enable --save-watch-history to jump to recently played files.";
        public string WatchHistoryNoEntries { get; set; } = "No history entries.";
        public string WatchLaterEmpty { get; set; } = "No watch later files found.";
        public string WatchLaterDisabled { get; set; } = "Enable --write-filename-in-watch-later-config to select recent files.";
        public string Playlist { get; set; } = "Playlist";

    // The music page.
    public string MusicNoLyrics { get; set; } = "No lyrics found for this track.";
    public string MusicPage { get; set; } = "Now playing";
    // What the page offers a track that has no lyrics. Two verbs, and they are
    // only ever on screen together with the "no lyrics" caption: a track with a
    // sheet shows words and nothing else.
    //
    // Import comes first because it is the one that always works - it needs no
    // network and no service that has heard of this recording.
    public string MusicLyricImport { get; set; } = "Import lyrics";

    /// <summary>Shown when a picked file turns out not to be a lyric sheet.</summary>
    public string MusicLyricImportFailed { get; set; } = "No readable lyrics in this file.";

    public string MusicLyricSearch { get; set; } = "Search lyrics online";
    public string MusicLyricSearching { get; set; } = "Searching\u2026";
    public string MusicLyricSearchEmpty { get; set; } = "No lyrics found for this song.";
    public string MusicLyricSearchOffline { get; set; } = "Could not reach the lyric service.";
    public string MusicLyricSearchTimed { get; set; } = "synced";
    public string MusicLyricSearchUntimed { get; set; } = "no timings";
    public string MusicLyricSearchMatch { get; set; } = "matches this recording";
    public string MusicSongActions { get; set; } = "Song actions";
    public string MusicLyricDownload { get; set; } = "Download lyrics";
    public string MusicLyricEdit { get; set; } = "Edit lyrics";
    public string MusicLyricSync { get; set; } = "Sync lyrics";
    public string MusicLyricPreview { get; set; } = "Lyric preview";
    public string MusicLyricResults { get; set; } = "Matching lyrics";
    public string MusicLyricDuration { get; set; } = "Duration";
    public string MusicLyricDifferentRecording { get; set; } = "different duration";
    public string MusicLyricMatchUnknown { get; set; } = "duration match unknown";
    public string MusicLyricOverwrite { get; set; } = "Replace the existing lyric file?";
    public string MusicLyricSaved { get; set; } = "Lyrics saved";
    public string MusicLyricSaveFailed { get; set; } = "Could not save lyrics or sync settings.";
    public string MusicLyricOffset { get; set; } = "Lyric offset (s)";
    public string MusicLyricOffsetHelp { get; set; } = "Positive values show lyrics later in this song.";
    public string MusicLyricCurrent { get; set; } = "Current lyric line";
    public string MusicLyricNext { get; set; } = "Next lyric line";
    public string MusicLyricEmptyHint { get; set; } = "Open Song actions to add lyrics.";
    public string MusicLyricText { get; set; } = "Lyrics (LRC or plain text)";


    // The music library's three tabs.
    public string MusicTabSongs { get; set; } = "Songs";
    public string MusicTabAlbums { get; set; } = "Albums";
    public string MusicTabArtists { get; set; } = "Artists";

    // The screenshot menu and its result.
    public string ScreenshotMenuTitle { get; set; } = "Screenshot";
    public string ScreenshotWithSubtitles { get; set; } = "Include subtitles";
    public string ScreenshotWithoutSubtitles { get; set; } = "Without subtitles";
    public string ScreenshotWindow { get; set; } = "Window, as displayed";
    public string ScreenshotVideoFrame { get; set; } = "Video frame, no scaling";
    public string ScreenshotSucceededTitle { get; set; } = "Screenshot saved";
    public string ScreenshotSucceededDetail { get; set; } = "Saved to {0}";
    public string ScreenshotFailedTitle { get; set; } = "Screenshot failed";
    public string ScreenshotFailedDetail { get; set; } = "mpv could not write the file. Check the log for details.";

    // The shell's open menu: a title and a one-line explanation per leg.
    public string ShellOpenFileTitle { get; set; } = "Add file to play queue";
    public string ShellOpenFileDescription { get; set; } = "Browse for a file to add";
    public string ShellOpenFolderTitle { get; set; } = "Add folder to play queue";
    public string ShellOpenFolderDescription { get; set; } = "Pick a folder and add all its media";
    public string ShellOpenUrlTitle { get; set; } = "Add media from a URL";
    public string ShellOpenUrlDescription { get; set; } = "Enter a URL and add the media at that address";

    // Drag and drop onto the window.
    public string DropPlayTitle { get; set; } = "Drop to play";
    public string DropPlayDescription { get; set; } = "Release to start playing. Hold Shift to add it to the queue instead.";
    public string DropUnsupportedTitle { get; set; } = "Cannot play this file";
    public string DropUnsupportedDescription { get; set; } = "Drop a video, an audio file or a media link. Folders open as a playlist.";
    public string DropUnsupportedDetail { get; set; } = "Nothing in “{0}” is a format this player opens.";
    public string DropSkippedDetail { get; set; } = "{0} of {1} file(s) are not a format this player opens, and were skipped.";
        public string PlaylistImport { get; set; } = "Import Playlist…";
        public string PlaylistExport { get; set; } = "Export Playlist…";
        public string PlaylistFilterPlaceholder { get; set; } = "Filter playlist…";
        public string CustomRate { get; set; } = "Custom speed";
        public string DisplayInfo { get; set; } = "Display info";
        public string DisplayInfoTitle { get; set; } = "Display info";
        public string DisplayInfoDetectedKind { get; set; } = "Detected color kind";
        public string DisplayInfoAdvancedColor { get; set; } = "Advanced color";
        public string DisplayInfoSdrWhiteLevel { get; set; } = "SDR white level";
        public string DisplayInfoMaxLuminance { get; set; } = "Max luminance";
        public string DisplayInfoMinLuminance { get; set; } = "Min luminance";
        public string DisplayInfoRefreshRate { get; set; } = "Refresh rate";
        public string DisplayInfoProfilesNote { get; set; } = "kind drives profiles.conf [mpvw-sdr|mpvw-wcg|mpvw-hdr].";
        public string SettingsControlBarCanvasHint { get; set; } = "Drag a handle or use the arrow buttons to reorder. Transport buttons stay together.";
        public string SettingsControlBarCustomize { get; set; } = "Customize";
        public string SettingsCheckForUpdates { get; set; } = "Check for updates";
        public string SettingsCheckForUpdatesDescription { get; set; } = "Check the GitHub releases page for a newer version at startup.";
        public string UpdateAvailableTitle { get; set; } = "Update available";
        public string UpdateAvailableMessage { get; set; } = "A newer version is available:";
        public string UpdateAvailableOpen { get; set; } = "Open";
        public string UpdateAvailableLater { get; set; } = "Later";

        public string Window { get; set; } = "Window";
        public string TogglePlaylist { get; set; } = "Toggle Playlist";
        public string ToggleFullScreen { get; set; } = "Toggle Full Screen";
        public string ToggleFullWindow { get; set; } = "Toggle Full Window";
        public string Quit { get; set; } = "Quit";
        public string Backdrop { get; set; } = "Backdrop";
        public string DebugLog { get; set; } = "Debug Log";
        public string SettingsTitle { get; set; } = "Settings";
        public string SettingsLoopPlaylist { get; set; } = "Loop playlist";
        public string SettingsHelpLoopPlaylist { get; set; } = "Repeat the playlist after the last file (Off / infinite / force).";
        public string SettingsLoopFile { get; set; } = "Loop current file";
        public string SettingsHelpLoopFile { get; set; } = "Repeat the current file indefinitely.";
        public string OptionValueLoopInfinite { get; set; } = "Infinite";
        public string OptionValueLoopForce { get; set; } = "Force";
        public string FileLoadSubtitle { get; set; } = "Add Subtitle";
        public string FileOpen { get; set; } = "Open File";
        public string FileOpenBd { get; set; } = "Open Blu-ray";
        public string BluRayNotADisc { get; set; } = "This folder is not a Blu-ray disc. Pick the disc folder, its BDMV folder, or a disc image.";
        public string BluRayTitles { get; set; } = "Titles";
        public string BluRayTitleFallback { get; set; } = "Title {0}";
        public string BluRayChapters { get; set; } = "Chapters";
        public string BluRayChapterFallback { get; set; } = "Chapter {0}";
        public string FileOpenClipboard { get; set; } = "Open from Clipboard";
        public string FileOpenDvd { get; set; } = "Open DVD";
        public string FileOpenFolder { get; set; } = "Open Folder";
        public string FileOpenUrl { get; set; } = "Open URL";
        public string FileOpenWatchHistory { get; set; } = "Open Watch History";
        public string FileOpenWatchLater { get; set; } = "Open Watch Later";
        public string FileQuit { get; set; } = "Quit";
        public string FileRestart { get; set; } = "Restart";
        public string FileScreenshot { get; set; } = "Screenshot";
        public string FileScreenshotNoSub { get; set; } = "Screenshot (No Subtitles)";
        public string HelpAbout { get; set; } = "About";
        public string MenuFile { get; set; } = "File";
        public string MenuHelp { get; set; } = "Help";
        public string MenuView { get; set; } = "View";
        public string MenuPlayback { get; set; } = "Playback";
        public string MenuVideo { get; set; } = "Video";
        public string MenuAudio { get; set; } = "Audio";
        public string MenuSubtitles { get; set; } = "Subtitles";
        public string MenuTools { get; set; } = "Tools";
        // Menu entries that were authored inline in the old XAML menu bar and
        // never had a language key; added so the config-driven menu
        // (Menus/menus.json) can render them localized.
        public string FileOpenDvda { get; set; } = "Open DVDA";
        public string FileOpenCdda { get; set; } = "Open CD";
        public string FileOpenCdImage { get; set; } = "Open CD Img";
        public string FileOpenDvdImage { get; set; } = "Open DVD Img";
        public string FileOpenDvdaImage { get; set; } = "Open DVDA Img";
        public string FileOpenBdImage { get; set; } = "Open BD Img";
        public string ViewAlwaysOnTop { get; set; } = "Always On Top";
        public string ViewMpvConfEditor { get; set; } = "Mpv Conf Editor";
        public string ViewMpvMenuEditor { get; set; } = "Mpv Menu Editor";
        public string ViewMenuBarEditor { get; set; } = "Menu Bar Editor";
        public string ViewMpvConf { get; set; } = "mpv.conf";
        public string ViewMpvwConf { get; set; } = "mpvw.conf";
        public string ViewInputConf { get; set; } = "input.conf";
        public string ViewMenuConf { get; set; } = "menu.conf";
        public string ViewMpvLog { get; set; } = "mpv.log";
        public string ViewMpvwMenuConf { get; set; } = "mpvw-menu.conf";
        public string ViewMediaInfo { get; set; } = "Media Info";

        // ===== Media info window =====
        public string MediaInfoTitle { get; set; } = "Media info";
        public string MediaInfoNoFile { get; set; } = "Nothing is playing, so there is no media to inspect.";
        public string MediaInfoLoading { get; set; } = "Reading media info…";
        public string MediaInfoFailed { get; set; } = "Could not read the media info for this file.";
        public string MediaInfoGeneral { get; set; } = "General";
        public string MediaInfoVideo { get; set; } = "Video";
        public string MediaInfoAudio { get; set; } = "Audio";
        public string MediaInfoText { get; set; } = "Subtitles";
        public string MediaInfoMenuSection { get; set; } = "Menu";
        public string MediaInfoOther { get; set; } = "Other";
        public string MediaInfoCopyAll { get; set; } = "Copy all";
        public string MediaInfoCopied { get; set; } = "Copied to the clipboard.";
        public string MediaInfoEmptySection { get; set; } = "No details reported.";
        public string MediaInfoPoweredBy { get; set; } = "Media info provided by MediaInfoLib";
        public string MediaInfoTrackCount { get; set; } = "tracks";

        public string LinkMpvWiki { get; set; } = "Mpv Wiki";
        public string LinkMpvManual { get; set; } = "Mpv Manual";
        public string LinkMpvManualStable { get; set; } = "Mpv Manual (Stable)";
        public string LinkMpvwWiki { get; set; } = "Mpvw Wiki";
        public string PlaybackPlayPause { get; set; } = "Play / Pause";
        public string PlaybackPrevious { get; set; } = "Previous";
        public string PlaybackNext { get; set; } = "Next";
        public string PlaybackStop { get; set; } = "Stop";
        public string VideoCycleTrack { get; set; } = "Switch video track";
        public string AudioCycleTrack { get; set; } = "Switch audio track";
        public string AudioVolumeUp { get; set; } = "Volume +5";
        public string AudioVolumeDown { get; set; } = "Volume -5";
        public string AudioMute { get; set; } = "Mute";
        public string SubtitleCycleTrack { get; set; } = "Switch subtitle track";
        public string SubtitleVisibility { get; set; } = "Toggle subtitles";
        public string MoreFullScreen { get; set; } = "Full Screen";
        public string MoreFullWindow { get; set; } = "Full Window";
        public string MoreNextTrack { get; set; } = "Next Track";
        public string MorePlaybackRate { get; set; } = "Playback Rate";
        public string MorePreviousTrack { get; set; } = "Previous Track";
        public string MoreRepeat { get; set; } = "Repeat";
        public string A11yVideoPreview { get; set; } = "Video preview";
        public string A11yColorSwatch { get; set; } = "Color swatch";
        public string MoreShuffle { get; set; } = "Shuffle";
        public string SettingsThumbnailSize { get; set; } = "Thumbnail preview size";
        public string SettingsHelpThumbnailSize { get; set; } = "Width of the seek-bar preview thumbnail. Applies the next time the preview initializes, e.g. after reopening a file.";
        public string SettingsThumbnailInterval { get; set; } = "Thumbnail update interval";
        public string SettingsHelpThumbnailInterval { get; set; } = "How often the preview refreshes while hovering, in milliseconds. Larger values save CPU on big files.";
        public string SettingsPiPOpacity { get; set; } = "Mini player opacity";
        public string SettingsHelpPiPOpacity { get; set; } = "Opacity of the picture-in-picture window (0.2-1.0). Applies the next time it opens.";
        public string OptionValueThumbSmall { get; set; } = "Small";
        public string OptionValueThumbMedium { get; set; } = "Medium";
        public string OptionValueThumbLarge { get; set; } = "Large";
        public string ControlBarModeNoRepeat { get; set; } = "No repeat";
        public string ControlBarModeSequence { get; set; } = "In order";
        public string ControlBarModeRepeatOne { get; set; } = "Loop one";
        public string SectionSubtitleStyle { get; set; } = "Style";
        public string SectionDescSubtitleStyle { get; set; } = "Font, outline, shadow";
        public string SectionSubtitlePosition { get; set; } = "Position && alignment";
        public string SectionDescSubtitlePosition { get; set; } = "Position and alignment";
        public string SectionSubtitleBehavior { get; set; } = "Behavior && loading";
        public string SectionDescSubtitleBehavior { get; set; } = "Loading and track choice";
        public string SectionSubtitleFilter { get; set; } = "Filtering && timing";
        public string SectionDescSubtitleFilter { get; set; } = "Accessibility filters and timing repair";
        public string SectionToneMapping { get; set; } = "Tone mapping";
        public string SectionDescToneMapping { get; set; } = "HDR tone mapping";
        public string SectionTargetColorspace { get; set; } = "Target color space";
        public string SectionDescTargetColorspace { get; set; } = "Output colorspace";
        public string SectionColorManagement { get; set; } = "Color management";
        public string SectionDescColorManagement { get; set; } = "ICC profiles and color handling";
        public string SectionOsdAppearance { get; set; } = "Appearance";
        public string SectionDescOsdAppearance { get; set; } = "Font, size, style";
        public string SectionOsdText { get; set; } = "OSD text";
        public string SectionDescOsdText { get; set; } = "Size, font and typography";
        public string SectionOsdBehavior { get; set; } = "Behavior";
        public string SectionDescOsdBehavior { get; set; } = "Show duration, timing";
        public string SectionOsdPosition { get; set; } = "Positioning";
        public string SectionDescOsdPosition { get; set; } = "Position and margin";
        public string SettingsPictureBrightness { get; set; } = "Picture brightness";
        public string SettingsHelpPictureBrightness { get; set; } = "Picture brightness (-100..100). Default 0.";
        public string SettingsPictureContrast { get; set; } = "Picture contrast";
        public string SettingsHelpPictureContrast { get; set; } = "Picture contrast (-100..100). Default 0.";
        public string SettingsPictureSaturation { get; set; } = "Picture saturation";
        public string SettingsHelpPictureSaturation { get; set; } = "Picture saturation (-100..100). Default 0.";
        public string SettingsPictureGamma { get; set; } = "Picture gamma";
        public string SettingsHelpPictureGamma { get; set; } = "Picture gamma (-100..100). Default 0.";
        public string SettingsPictureHue { get; set; } = "Picture hue";
        public string SettingsHelpPictureHue { get; set; } = "Picture hue (-100..100). Default 0.";
        public string SettingsPictureSharpen { get; set; } = "Sharpening";
        public string SettingsHelpPictureSharpen { get; set; } = "Sharpening strength (0-5). gpu-next only.";
        public string SettingsAutoWindowResize { get; set; } = "Auto-fit window to video";
        public string SettingsHelpAutoWindowResize { get; set; } = "Resize the window when video resolution changes.";
        public string SettingsWindowAspectRatioLock { get; set; } = "Lock aspect ratio to the video";
        public string SettingsHelpWindowAspectRatioLock { get; set; } = "On: the window is fitted to the video's aspect ratio when a video opens. Off: the window keeps the size it had. Dragging always resizes only the side you drag.";
        public string SettingsAdLavcDownmix { get; set; } = "Decoder stereo downmix";
        public string SettingsHelpAdLavcDownmix { get; set; } = "Downmix multichannel audio to stereo at decoder level.";
        public string MoreSkipBackward { get; set; } = "Skip Backward";
        public string MoreSkipForward { get; set; } = "Skip Forward";
        public string MoreZoom { get; set; } = "Zoom";
        public string MoreZoomAuto { get; set; } = "Auto";
        public string PlaylistCopyPath { get; set; } = "Copy File Path";
        public string PlaylistCopyTitle { get; set; } = "Copy Title";
        public string PlaylistMoveBottom { get; set; } = "Move to Bottom";
        public string PlaylistMoveDown { get; set; } = "Move Down";
        public string PlaylistMoveTop { get; set; } = "Move to Top";
        public string PlaylistMoveUp { get; set; } = "Move Up";
        public string PlaylistOpenLocation { get; set; } = "Open File Location";
        public string PlaylistPlay { get; set; } = "Play";
        public string PlaylistRemove { get; set; } = "Remove";
        public string ViewConfFolder { get; set; } = "Open Conf Folder";
        public string ViewFullScreen { get; set; } = "Full Screen";
        public string ViewFullWindow { get; set; } = "Full Window";
        public string ViewMpvFolder { get; set; } = "Open mpv Folder";
        public string ViewOptions { get; set; } = "Options";
        public string SettingsCommandMenuItem { get; set; } = "Run mpv command";
        public string SettingsCommandPlaceholder { get; set; } = "Type an mpv command, e.g. set volume 60";
        public string ShortcutSearchTitle { get; set; } = "Search shortcuts";
        public string ShortcutSearchPlaceholder { get; set; } = "Search key bindings…";
        public string ShortcutSearchEmpty { get; set; } = "No matching key bindings.";
        public string ShortcutSectionPlayback { get; set; } = "Playback";
        public string ShortcutSectionNavigation { get; set; } = "Navigation";
        public string ShortcutSectionVideo { get; set; } = "Video";
        public string ShortcutSectionAudio { get; set; } = "Audio";
        public string ShortcutSectionSubtitle { get; set; } = "Subtitles";
        public string ShortcutSectionSpeed { get; set; } = "Playback speed";
        public string ShortcutSectionVolume { get; set; } = "Volume";
        public string ShortcutSectionFilters { get; set; } = "Filters";
        public string ShortcutSectionTools { get; set; } = "Tools";
        public string ShortcutSectionView { get; set; } = "View";
        public string ShortcutSectionScreenshot { get; set; } = "Screenshot";
        public string ShortcutSectionOther { get; set; } = "Other";
        public string ViewPlaylist { get; set; } = "Playlist";
        public string SettingsHwdec { get; set; } = "Hardware decoding";
        public string SettingsHwdecCodecs { get; set; } = "Hardware decoding codecs";
        public string SettingsInputIme { get; set; } = "Input method support";
        public string SettingsVolumeMax { get; set; } = "Max volume (%)";
        public string SettingsKeepOpen { get; set; } = "After playback ends";
        public string SettingsDeinterlace { get; set; } = "Deinterlace";
        public string SettingsAspect { get; set; } = "Aspect ratio";
        public string SettingsSubFontSize { get; set; } = "Subtitle font size";
        public string SettingsSubDelay { get; set; } = "Subtitle delay (s)";
        public string SettingsVideoPreview { get; set; } = "Video preview thumbnails";
        // Settings categories, organised by what a person came to change rather
        // than by mpv's own subsystem tree.
        //
        // The nine categories this replaces (Desktop / Playback / Video / Audio
        // / Subtitles / Window / Network / Shortcuts / OSD) followed the layout
        // of the mpv manual, which is a reference document's structure: it puts
        // the network cache under its own heading because the manual has a
        // chapter for it, not because someone looking for "make streaming stop
        // stuttering" would think to go there. Six domains, the PotPlayer
        // arrangement:
        //
        //   Playback   playback behaviour, seeking, cache, playlists, streams
        //   Video      output, decoding, scaling, colour/HDR, screenshots
        //   Audio      output device, volume, channels, cover art
        //   Subtitles  style, position, ASS, filtering
        //   Interface  window, OSD, menus, theme
        //   Program    language, config, integration, shortcuts, libraries
        //
        // The properties keep their old names on purpose. They are read at ~320
        // call sites as `var video = AppContext.AppLang.SettingsCategoryVideo`
        // and then assigned to Option.Category; renaming them would rewrite
        // every one of those for no gain, since what matters is the value they
        // resolve to. What the old name means now is "the domain this subject
        // belongs to", and the comment on each says which.
        public string SettingsCategoryProgram { get; set; } = "Program";
        public string SettingsCategoryPlayback { get; set; } = "Playback";
        public string SettingsCategoryVideo { get; set; } = "Video";
        public string SettingsCategoryAudio { get; set; } = "Audio";
        public string SettingsCategorySubtitles { get; set; } = "Subtitles";
        /// <summary>Player interface and window behavior.</summary>
        public string SettingsCategoryWindow { get; set; } = "Interface";
        /// <summary>Network transport and streaming cache.
        ///
        /// Its own pane, so its own caption. It used to resolve to "Playback",
        /// which made two categories share one key everywhere the page groups
        /// by caption -- and the pane's order table keyed by that caption threw
        /// on the second insert. A category needs its own caption to be a
        /// category.
        /// </summary>
        public string SettingsCategoryNetwork { get; set; } = "Network";
        /// <summary>Shortcuts: the rebind list plus which binding sets load.
        ///
        /// Its own pane. It shared the value "Interface" with the window and OSD
        /// captions, and the page keys categories by that string -- so all three
        /// collapsed into one pane and the shortcut list appeared as a section
        /// buried under the window options. A category needs its own caption to
        /// be a category.
        /// </summary>
        public string SettingsCategoryShortcuts { get; set; } = "Shortcuts";
        /// <summary>Pointer and keyboard behaviour, as opposed to bindings.</summary>
        public string SettingsCategoryInput { get; set; } = "Input";
        /// <summary>Text and status overlaid on the video.
        ///
        /// Its own pane, so its own caption; it also shared "Interface" with
        /// the window caption and split the pane. Translating this key is not
        /// optional the way a synonym would be: see the duplicate-caption note
        /// on SettingsCategoryNetwork.
        /// </summary>
        public string SettingsCategoryOsd { get; set; } = "On-screen display";
        // There is no SettingsCategoryAdvanced: the category was removed and its
        // options filed by subject. The language files still carry the string, and
        // that is deliberate - a stale caption costs nothing, while deleting it
        // would make every existing translation report as an orphan key.

        // Section captions split each category into topic groups.

        /// <summary>
        /// The control bar's appearance.
        ///
        /// A section of its own rather than a row inside Interface: it has nothing
        /// to do with the window chrome, and folding it in would put a
        /// player-only control between the theme and the backdrop.
        /// </summary>
        public string SectionPlayerAppearance { get; set; } = "Player appearance";

        /// <summary>See <see cref="SectionPlayerAppearance"/>.</summary>
        public string SectionDescPlayerAppearance { get; set; } =
            "Theme, backdrop, interface font, control bar skin and layout";

        /// <summary>The control-bar skin choice.</summary>
        public string SettingsPlayerStyle { get; set; } = "Control bar skin";

        /// <summary>See <see cref="SettingsPlayerStyle"/>.</summary>
        public string SettingsHelpPlayerStyle { get; set; }
            = "The transport bar's layout while a file is playing. Standard is the bar the rest of this window uses; Centre puts the controls in the middle of the picture; Compact narrows the bar and drops the volume slider.";

        /// <summary>Skin name: the default bar.</summary>
        public string PlayerStyleDefault { get; set; } = "Standard";

        /// <summary>Skin name: controls centred over the picture.</summary>
        public string PlayerStyleCenter { get; set; } = "Centre";

        /// <summary>Skin name: narrow bar.</summary>
        public string PlayerStyleCompact { get; set; } = "Compact";
        public string SectionProgramLanguageLog { get; set; } = "Language & logging";
        public string SectionDescProgramLanguageLog { get; set; } = "Interface language, debug logging";
        public string SectionProgramTesting { get; set; } = "Testing";
        public string SectionDescProgramTesting { get; set; } = "Experimental and diagnostic options";

        public string SectionPlayback { get; set; } = "Playback";
        public string SectionDescPlayback { get; set; } = "Speed, loop, shuffle";
        public string SectionReversePlayback { get; set; } = "Reverse playback";
        public string SectionDescReversePlayback { get; set; } = "Backward playback buffers";
        public string SectionPlaybackSeeking { get; set; } = "Seeking";
        public string SectionDescPlaybackSeeking { get; set; } = "Accurate seeks, seek hold";
        public string SectionPlaybackSeekPreview { get; set; } = "Thumbnails";
        public string SectionDescPlaybackSeekPreview { get; set; } = "Thumbnail preview on the seek bar";
        public string SectionWatchLaterStorage { get; set; } = "Storage";
        public string SectionDescWatchLaterStorage { get; set; } = "Watch-later folder and files";
        // The two libraries' bound folders. Beside Decoding because that is where the
        // catalog puts it, and because a section's id is this property's name - the
        // layout persists "SectionLibraryFolders", so it has to live in the file the
        // layout code and check-sections.py both read.
        public string SectionLibraryFolders { get; set; } = "Library folders";

        public string SectionDescLibraryFolders { get; set; } =
            "Manage the music and video library locations.";

        public string SectionVideoDecode { get; set; } = "Decoding";
        public string SectionDescVideoDecode { get; set; } = "Hardware decoding, codec selection";
        public string SectionVideoImage { get; set; } = "Image";
        public string SectionDescVideoImage { get; set; } = "Deinterlace, rotation, aspect ratio";
        public string SectionVideoFilters { get; set; } = "NVIDIA filters";
        public string SectionDescVideoFilters { get; set; } = "Video filters and post-processing";
        public string SectionAudioOutput { get; set; } = "Output";
        public string SectionDescAudioOutput { get; set; } = "Output device, channels";
        public string SectionAudioVolume { get; set; } = "Volume";
        public string SectionDescAudioVolume { get; set; } = "Volume, limit, mute";
        public string SectionAudioExternal { get; set; } = "External audio";
        public string SectionDescAudioExternal { get; set; } = "External audio tracks";
        public string SectionAudioCoverArt { get; set; } = "Music cover art";
        public string SectionDescAudioCoverArt { get; set; } = "Cover art display";
        public string SectionSubtitleAss { get; set; } = "ASS subtitles";
        public string SectionDescSubtitleAss { get; set; } = "ASS effect rendering";
        public string SectionWindow { get; set; } = "Window";
        public string SectionDescWindow { get; set; } = "Always on top, resizing, aspect lock";
        public string SectionDemuxerPlaylist { get; set; } = "Playlist & directories";
        public string SectionDescDemuxerPlaylist { get; set; } = "Playlist loading";
        public string SectionDemuxerBuffering { get; set; } = "Buffering";
        public string SectionDescDemuxerBuffering { get; set; } = "Demuxer cache and buffering";
        public string SectionCache { get; set; } = "Cache";
        public string SectionDescCache { get; set; } = "Cache size and location";
        public string SectionOsdMetadata { get; set; } = "Metadata overlay";
        public string SectionDescOsdMetadata { get; set; } = "Media info on screen";
        public string SectionScreenshotLocation { get; set; } = "Location & naming";
        public string SectionDescScreenshotLocation { get; set; } = "Folder and filename template";
        public string SectionScreenshotQuality { get; set; } = "Format & quality";
        public string SectionDescScreenshotQuality { get; set; } = "Format and quality";
        public string SectionGpuScaling { get; set; } = "Scaling & dithering";
        public string SectionDescGpuScaling { get; set; } = "Scaling algorithm and quality";
        public string SectionGpuBackground { get; set; } = "Background";
        public string SectionDescGpuBackground { get; set; } = "Background color";
        public string SectionGpuD3d11 { get; set; } = "Direct3D 11";
        public string SectionDescGpuD3d11 { get; set; } = "Exclusive fullscreen, flip and adapter";
        public string SectionGpuShaders { get; set; } = "Shaders & cache";
        public string SectionDescGpuShaders { get; set; } = "Custom shader passes";
        public string SettingsGpuApi { get; set; } = "Graphics API";
        public string SettingsHelpGpuApi { get; set; } = "Which graphics interface renders the picture. Auto lets mpv pick the best fit and is recommended. d3d11 is the usual choice on Windows; vulkan has more features but also more driver trouble; opengl is the oldest fallback. A wrong value usually shows up as a black window or a failed start.";
        public string SettingsGpuContext { get; set; } = "Graphics context";
        public string SettingsHelpGpuContext { get; set; } = "Which window backend the API above runs on; normally chosen in pairs with it, such as d3d11 with win or vulkan with winvk. Auto lets mpv decide. A mismatch with the API gives a black window - set it back to auto to recover.";
        public string SettingsScaleAntiring { get; set; } = "Upscale anti-ringing";
        public string SettingsHelpScaleAntiring { get; set; } = "Anti-ringing strength when enlarging (0-1). It softens the halo around edges at the cost of a slightly softer picture. 0 is off; around 0.75 is a common compromise.";
        public string SettingsCscaleAntiring { get; set; } = "Chroma anti-ringing";
        public string SettingsHelpCscaleAntiring { get; set; } = "Anti-ringing strength during chroma upscaling (0-1). Narrower in scope than the option above - it only affects colour edges.";
        public string SectionVideoSync { get; set; } = "Video sync";
        public string SectionDescVideoSync { get; set; } = "Video sync mode and timing";
        public string SectionVideoGeometry { get; set; } = "Geometry";
        public string SectionDescVideoGeometry { get; set; } = "Zoom, pan and alignment";
        public string SettingsSpeed { get; set; } = "Default speed";
        public string SettingsAbLoopA { get; set; } = "A-B repeat start (s)";
        public string SettingsAbLoopB { get; set; } = "A-B repeat end (s)";
        public string SettingsAbLoopCount { get; set; } = "A-B repeat count";
        public string SettingsSubPos { get; set; } = "Subtitle position (%)";
        public string SettingsAudioLanguage { get; set; } = "Preferred audio language";
        public string SettingsSubtitleLanguage { get; set; } = "Preferred subtitle language";
        public string SettingsSubFilePaths { get; set; } = "External subtitle folders";
        public string SettingsSubHdrPeak { get; set; } = "Text subtitle HDR peak (nits)";
        public string SettingsImageSubsHdrPeak { get; set; } = "Image subtitle HDR peak (nits)";
        public string SettingsImageSubsVideoResolution { get; set; } = "Image subtitles at video resolution";
        public string SettingsSubAssStyleOverrides { get; set; } = "ASS style overrides";
        public string SettingsSubColor { get; set; } = "Text subtitle color";
        public string SettingsSubBackColor { get; set; } = "Subtitle background color";
        public string SettingsSubBorderColor { get; set; } = "Subtitle border color";
        public string SettingsSubScaleSigns { get; set; } = "Scale subtitle symbols";
        public string SettingsSubAssUseVideoData { get; set; } = "ASS video data";
        public string SettingsSubAssVideoAspectOverride { get; set; } = "ASS video aspect override";
        public string SettingsSubAssVsfilterColorCompat { get; set; } = "ASS VSFilter color compatibility";
        public string SettingsAudioDevice { get; set; } = "Audio output device";
        public string SettingsScreenshotDirectory { get; set; } = "Screenshot folder";
        public string SettingsScreenshotTemplate { get; set; } = "Screenshot filename template";
        public string SettingsWatchLaterOptions { get; set; } = "Watch-later saved properties";
        public string SettingsWatchLaterDir { get; set; } = "Watch-later folder";
        public string SettingsIccCacheDir { get; set; } = "ICC cache folder";
        public string SettingsGpuShaderCacheDir { get; set; } = "Shader cache folder";
        public string HelpMpvDocs { get; set; } = "mpv Official Manual";
        public string SettingsSavePositionOnQuit { get; set; } = "Save playback position";
        public string SettingsResumePlayback { get; set; } = "Resume playback position";
        public string SettingsScreenshotFormat { get; set; } = "Screenshot format";
        public string SettingsScreenshotJpegQuality { get; set; } = "Screenshot JPEG quality";
        public string SettingsVideoSync { get; set; } = "Video sync mode";
        public string SettingsVideoSyncMaxVideoChange { get; set; } = "Max video rate change (%)";
        public string SettingsInterpolation { get; set; } = "Frame interpolation";
        public string SettingsCorrectDownscaling { get; set; } = "Correct downscaling";
        public string SettingsAudioChannels { get; set; } = "Audio channels";
        public string SettingsAudioDelay { get; set; } = "Audio delay (s)";
        public string SettingsSubAssOverride { get; set; } = "ASS override mode";
        public string SettingsSubBlur { get; set; } = "Subtitle blur";
        public string SettingsCacheSecs { get; set; } = "Network cache (s)";
        public string SettingsCacheEnabled { get; set; } = "Network cache";
        public string SettingsDemuxerReadahead { get; set; } = "Demuxer read-ahead (s)";
        public string SettingsAutoCreatePlaylist { get; set; } = "Auto-add files to playlist";
        public string SettingsDirectoryMode { get; set; } = "Folder open mode";
        public string SettingsDirectoryFilterTypes { get; set; } = "Playlist file types";
        public string SettingsVideoExts { get; set; } = "Video extensions";
        public string SettingsImageExts { get; set; } = "Image extensions";
        public string SettingsAudioExts { get; set; } = "Audio extensions";
        public string SettingsInputIpcServer { get; set; } = "mpv IPC server";
        public string SettingsCacheOnDisk { get; set; } = "Cache stream to disk";
        public string SettingsVideoOutputLevels { get; set; } = "Video output levels";
        public string SettingsVideoDecodeDirect { get; set; } = "Decode directly to GPU";
        public string SettingsDemuxerMaxBytes { get; set; } = "Demuxer cache (MiB)";
        public string SettingsIccProfileAuto { get; set; } = "Auto color profile (ICC)";
        public string SettingsIccProfile { get; set; } = "ICC profile file";
        public string SettingsIccForceContrast { get; set; } = "ICC forced contrast";
        public string SettingsIcc3dlutSize { get; set; } = "ICC 3D LUT size";
        public string SettingsAudioDisplay { get; set; } = "Audio file display";
        public string SettingsSubFallback { get; set; } = "Subtitle fallback";
        public string SettingsBlendSubtitles { get; set; } = "Blend subtitles into video";
        public string SettingsSubAssScaleWithWindow { get; set; } = "Scale ASS subtitles with window";
        public string SettingsOsdFontSize { get; set; } = "OSD font size";
        public string SettingsOsdFont { get; set; } = "OSD font";
        public string SettingsOsdPlayingMsg { get; set; } = "Message at playback start";
        public string SettingsOsdPlayingMsgDuration { get; set; } = "Playback message duration (ms)";
        public string SettingsOsdBarWidth { get; set; } = "OSD progress bar width (%)";
        public string SettingsOsdBarHeight { get; set; } = "OSD progress bar height";
        public string SettingsOsdBlur { get; set; } = "OSD blur";
        public string SettingsOsdOutlineSize { get; set; } = "OSD outline size";
        public string SettingsOsdFractions { get; set; } = "OSD fractional timestamps";
        public string SettingsOsdColor { get; set; } = "OSD text color";
        public string SettingsOsdOutlineColor { get; set; } = "OSD outline color";
        public string SettingsOsdOnSeek { get; set; } = "OSD on seek";
        public string SettingsOsdDuration { get; set; } = "OSD duration (ms)";
        public string SettingsTargetColorspaceHint { get; set; } = "Auto target colorspace";
        public string SettingsTargetColorspaceHintMode { get; set; } = "Target colorspace hint mode";
        public string SettingsTargetColorspaceHintStrict { get; set; } = "Strict target colorspace hint";
        public string SettingsTargetPrim { get; set; } = "Target primaries";
        public string SettingsTargetTrc { get; set; } = "Target transfer curve";
        public string SettingsTargetPeak { get; set; } = "Target peak brightness (nits)";
        public string SettingsDisplayPeak { get; set; } = "Display peak brightness (nits)";
        public string SettingsGamutMappingMode { get; set; } = "Gamut mapping mode";
        public string SettingsD3d11OutputCsp { get; set; } = "D3D11 output colorspace";
        public string SettingsD3d11ExclusiveFs { get; set; } = "D3D11 exclusive fullscreen";
        public string SettingsD3d11Flip { get; set; } = "D3D11 flip presentation";
        public string SettingsD3d11Adapter { get; set; } = "D3D11 adapter";
        public string SettingsD3d11OutputFormat { get; set; } = "D3D11 output format";
        public string SettingsHelpD3d11OutputFormat { get; set; } = "Pixel format of the D3D11 swap chain (Auto = recommended).";
        public string SettingsD3d11SyncInterval { get; set; } = "D3D11 sync interval";
        public string SettingsHelpD3d11SyncInterval { get; set; } = "VBlank intervals between presented frames; 1 = vsync, 0 = off.";
        public string SettingsInverseToneMapping { get; set; } = "Inverse tone mapping";
        public string SettingsHelpInverseToneMapping { get; set; } = "Expand dynamic range (SDR to HDR); not supported by all tone mapping curves. Use with caution.";
        public string SettingsToneMappingVisualize { get; set; } = "Tone mapping visualize";
        public string SettingsHelpToneMappingVisualize { get; set; } = "Display the active tone-mapping LUT graph for debugging.";
        public string SettingsD3d11Warp { get; set; } = "D3D11 software rendering (WARP)";
        public string SettingsHelpD3d11Warp { get; set; } = "Render with the software WARP adapter instead of the GPU.";
        public string SettingsVideoReversalBuffer { get; set; } = "Video reversal buffer (bytes)";
        public string SettingsHelpVideoReversalBuffer { get; set; } = "Approximate max bytes buffered for backward decoding; raise if reversal queue overflows.";
        public string SettingsAudioReversalBuffer { get; set; } = "Audio reversal buffer (bytes)";
        public string SettingsHelpAudioReversalBuffer { get; set; } = "Approximate max bytes buffered for backward decoding of audio.";
        public string SettingsTargetGamut { get; set; } = "Target gamut";
        public string SettingsHelpTargetGamut { get; set; } = "Limit the output gamut to a named colorspace (e.g. bt.709, bt.2020). Empty keeps the source metadata.";
        public string SettingsToneMappingMaxBoost { get; set; } = "Tone mapping max boost";
        public string SettingsHelpToneMappingMaxBoost { get; set; } = "Upper limit for brightness boosting during tone mapping (higher reveals dark details, may look unnatural).";
        public string SettingsHdrComputePeak { get; set; } = "Compute HDR peak";
        public string SettingsHelpHdrComputePeak { get; set; } = "Compute HDR peak brightness per frame instead of using tagged metadata (auto / on / off).";
        public string SettingsHdrPeakDecayRate { get; set; } = "HDR peak decay rate";
        public string SettingsHelpHdrPeakDecayRate { get; set; } = "Decay rate of the HDR peak detector (only when computing the peak).";
        public string SettingsHdrSceneThresholdLow { get; set; } = "HDR scene threshold (low)";
        public string SettingsHelpHdrSceneThresholdLow { get; set; } = "Lower scene-change threshold in dB for the HDR peak detector.";
        public string SettingsHdrSceneThresholdHigh { get; set; } = "HDR scene threshold (high)";
        public string SettingsHelpHdrSceneThresholdHigh { get; set; } = "Upper scene-change threshold in dB for the HDR peak detector.";
        public string SettingsHdrContrastRecovery { get; set; } = "HDR contrast recovery";
        public string SettingsHelpHdrContrastRecovery { get; set; } = "Restore contrast of HDR video after tone mapping (0 = off, 1 = 100%).";
        public string SettingsHdrContrastSmoothness { get; set; } = "HDR contrast smoothness";
        public string SettingsHelpHdrContrastSmoothness { get; set; } = "Low-pass amount for HDR contrast recovery; lower on small/low-DPI displays.";
        public string SettingsCachePauseInitial { get; set; } = "Buffer before playback";
        public string SettingsHelpCachePauseInitial { get; set; } = "Enter buffering before starting playback to prefetch network data.";
        public string SettingsCachePauseWait { get; set; } = "Buffering wait (seconds)";
        public string SettingsHelpCachePauseWait { get; set; } = "Seconds of buffered data required before playback resumes after a stall.";
        public string SettingsAudioFormat { get; set; } = "Audio output format";
        public string SettingsHelpAudioFormat { get; set; } = "Sample format used for audio output (Auto = leave mpv's default).";
        public string SettingsAudioSampleRate { get; set; } = "Audio output sample rate";
        public string SettingsHelpAudioSampleRate { get; set; } = "Sample rate in Hz for audio output; 0 keeps mpv's default.";
        public string SettingsAudioStreamSilence { get; set; } = "Output silence when no audio";
        public string SettingsHelpAudioStreamSilence { get; set; } = "Fill silent frames when there is no audio data (helps exclusive-mode output).";
        public string SettingsStartFullscreen { get; set; } = "Start in fullscreen";
        public string SettingsHelpStartFullscreen { get; set; } = "Enter fullscreen immediately when the player starts.";
        public string SettingsWindowTitle { get; set; } = "Custom window title";
        public string SettingsHelpWindowTitle { get; set; } = "Override the window title. Empty uses the media title.";
        public string SettingsIccCache { get; set; } = "Cache ICC conversions";
        public string SettingsGpuShaderCache { get; set; } = "Cache compiled shaders";
        public string SettingsGlslShadersAppend { get; set; } = "Extra GLSL shaders";
        public string SettingsDemuxerMaxBackBytes { get; set; } = "Backward demuxer cache (MiB)";
        public string SettingsHdrAutoLog { get; set; } = "RTX HDR diagnostic log";
        public string SettingsMetadataOsdEnabled { get; set; } = "Metadata OSD on start";
        public string SettingsMetadataOsdAutohideTimeout { get; set; } = "Metadata OSD auto-hide (s)";
        public string SettingsMetadataOsdShowChapter { get; set; } = "Metadata OSD chapter number";
        public string SettingsMetadataOsdEnableForVideo { get; set; } = "Metadata OSD for video";
        public string SettingsMetadataOsdEnableForImage { get; set; } = "Metadata OSD for images";
        public string SettingsMetadataOsdAutohideStatusTimeout { get; set; } = "Metadata status OSD auto-hide (s)";
        public string SettingsMetadataOsdShowAlbumTrack { get; set; } = "Metadata OSD album track number";
        public string SettingsMetadataOsdMessageMaxLength { get; set; } = "Metadata OSD message length";
        public string SettingsCoverArtPreferEmbedded { get; set; } = "Prefer embedded cover art";
        public string SettingsCoverArtAlwaysScan { get; set; } = "Scan cover art for any file";
        public string SettingsCoverArtLoadFromFilesystem { get; set; } = "Search cover art on disk";
        public string SettingsCoverArtPreload { get; set; } = "Preload cover art";
        public string SettingsCoverArtNames { get; set; } = "Cover art filenames";
        public string SettingsCoverArtImageExts { get; set; } = "Cover art image extensions";
        public string SettingsVsrAuto { get; set; } = "RTX Video Super Resolution";
        public string SettingsHdrAutoMode { get; set; } = "RTX HDR";
        public string SettingsSeekHold { get; set; } = "Keep window size while seeking";

        // ===== NVIDIA enhancement card =====
        // The card's status line. Every state is a separate string rather than
        // a fragment glued together, because "mounted" and "display is not HDR"
        // read as different kinds of answer and a translator needs to see each
        // one whole.
        public string SettingsNvidiaStatus { get; set; } = "NVIDIA status";
        public string SettingsHelpNvidiaStatus { get; set; } = "What mpv reports for the video playing now. It says whether the filter is in the chain, not whether the driver processed a frame.";
        public string SettingsNvidiaStatusFormat { get; set; } = "{0}: {1}\n{2}: {3}";
        public string SettingsNvidiaStatusUnavailable { get; set; } = "The player is not running; start playback to see its state.";
        public string SettingsNvidiaStatusNoVideo { get; set; } = "no video";
        public string SettingsNvidiaStatusOff { get; set; } = "off";
        public string SettingsNvidiaStatusMounted { get; set; } = "filter mounted";
        public string SettingsNvidiaStatusMountedScaled { get; set; } = "filter mounted ({0}x)";
        public string SettingsNvidiaStatusMountedDisabled { get; set; } = "filter present but switched off";
        public string SettingsNvidiaStatusYielded { get; set; } = "stood aside: another video filter is active";
        public string SettingsNvidiaStatusAbove4K { get; set; } = "not applied: the source is already 4K";
        public string SettingsNvidiaStatusSourceIsHdr { get; set; } = "not applied: the source is already HDR";
        public string SettingsNvidiaStatusDisplayNotHdr { get; set; } = "waiting: the display output is not HDR";
        public string SettingsNvidiaStatusPending { get; set; } = "state not confirmed yet";
        public string SettingsNvidiaStatusConfigOwned { get; set; } = "a hand-written vf line in the config owns the filter chain";
        // What mpv can be observed to be outputting right now, appended to the
        // status line while something is playing. "Unknown" is a real answer:
        // no property reports the driver, and this line never guesses.
        public string SettingsNvidiaStatusOutput { get; set; } = "Current output";
        public string SettingsNvidiaStatusOutputFormat { get; set; } = "{0}: {1}";
        public string SettingsNvidiaStatusOutputUnknown { get; set; } = "unknown";

        // The DLSS 5 row. It reports; it does not offer a switch. Each reason is
        // its own string for the same purpose as the states above: a translator
        // has to see "the SDK is not public" and "no engine motion vectors" as
        // whole sentences, because they are different kinds of answer.
        public string SettingsDlss5Status { get; set; } = "DLSS 5 status";
        public string SettingsHelpDlss5Status { get; set; } = "NVIDIA's neural rendering for games, called through NGX feature 18. The real feature-18 backend is compiled into this player and uses a runtime you supply yourself: nothing is downloaded, copied or redistributed. The driver's NGX core is used where Windows installed it.";
        public string SettingsDlss5Reading { get; set; } = "reading the display adapter…";
        public string SettingsDlss5BlockSdk { get; set; } = "NVIDIA has not published the DLSS 5 SDK; access is by developer partnership";
        public string SettingsDlss5BlockRtx50 { get; set; } = "official support is the RTX 50 series";
        public string SettingsDlss5BlockDriver { get; set; } = "Neural Rendering needs driver {0} or newer";
        public string SettingsDlss5BlockDriverUnknown { get; set; } = "the driver version could not be read";
        public string SettingsDlss5BlockNoAdapter { get; set; } = "no NVIDIA display adapter was found";
        public string SettingsDlss5BlockAdapterUnknown { get; set; } = "the display adapters could not be read";
        public string SettingsDlss5BlockVideoInput { get; set; } = "the official contract needs engine motion vectors and depth; a decoder has neither, and community bridges synthesise both";
        public string SettingsDlss5MachineFormat { get; set; } = "This machine: {0}";
        public string SettingsDlss5DriverFormat { get; set; } = "driver {0}";

        // Round 4: the feature-18 backend is compiled in, and these are the
        // states its probe can report. Round 6 split "loaded" from "verified":
        // the probe can only see files, so these sentences describe files, and
        // the verification sentences below describe what a real frame did.
        public string SettingsDlss5NgxLoaded { get; set; } = "runtime loaded: the feature-18 entry points are there (no real frame verified yet)";
        public string SettingsDlss5NgxRuntimeMissing { get; set; } = "the real NGX feature 18 backend is compiled in; it needs your own nvngx_dlssnr.dll (not bundled)";
        public string SettingsDlss5NgxRuntimeShim { get; set; } = "this file is a forwarder with no NGX entry points, not the runtime";
        public string SettingsDlss5NgxRuntimeUnloadable { get; set; } = "the runtime exists but Windows could not load it";
        public string SettingsDlss5NgxCoreMissing { get; set; } = "the driver's NGX core (_nvngx.dll) was not found";
        public string SettingsDlss5NgxCoreIncomplete { get; set; } = "the driver's NGX core is missing entry points this backend calls";
        public string SettingsDlss5NgxContractStub { get; set; } = "this payload is the test fixture, not a runtime";
        public string SettingsDlss5PreviewNotRealtime { get; set; } = "Preview only: below the playback rate, drawn over the video. It is not a replacement video path.";
        public string SettingsDlss5UseBlocked { get; set; } = "not available until a runtime is loaded and feature 18 can be attempted";

        // Round 6: the session's one real-frame attempt. "Ready" is not among
        // these words for a reason -- only Verified claims a frame came out.
        public string SettingsDlss5Verifying { get; set; } = "verifying";
        public string SettingsDlss5VerificationPending { get; set; } = "Preparing picture enhancement…";
        public string SettingsDlss5VerificationVerified { get; set; } = "Picture enhancement is on";
        public string SettingsDlss5VerificationFailed { get; set; } = "Picture enhancement could not start: {0}. The original picture is back.";
        public string SettingsDlss5VerificationFailedShort { get; set; } = "picture enhancement did not start";
        public string SettingsDlss5FailureFeatureCreate { get; set; } = "the graphics driver refused the enhancement";
        public string SettingsDlss5FailurePlatform { get; set; } = "the graphics driver rejected the request";
        public string SettingsDlss5FailureArchitecture { get; set; } = "this graphics architecture is not supported";
        public string SettingsDlss5FailureMemory { get; set; } = "not enough video memory";
        public string SettingsDlss5FailureBridgeMissing { get; set; } = "the enhancement component is not installed";
        public string SettingsDlss5FailureSession { get; set; } = "the enhancement component could not start";
        public string SettingsDlss5FailureCapture { get; set; } = "the video picture could not be read";
        public string SettingsDlss5FailureDecode { get; set; } = "the video picture could not be processed";
        public string SettingsDlss5FailureOutput { get; set; } = "the enhancement component returned no usable picture";
        public string SettingsDlss5FailureTimeout { get; set; } = "the enhancement component stopped responding";
        public string SettingsDlss5FailureUnknown { get; set; } = "unknown reason ({0})";

        // The bridge card. One string per state the probe can report, so the
        // card can say which of them holds instead of a sentence written once.
        public string SettingsDlss5ChooseRuntime { get; set; } = "Choose runtime folder…";
        public string SettingsDlss5ChooseRuntimeDesc { get; set; } = "Points at a DLSS 5 runtime you obtained yourself. Nothing is downloaded, copied or redistributed by this app.";
        public string SettingsDlss5Reprobe { get; set; } = "Probe again";
        public string SettingsDlss5ReprobeDesc { get; set; } = "Re-reads the runtime and reports its exports, signature and the adapter the bridge opens.";
        public string SettingsDlss5Strength { get; set; } = "Picture strength";
        public string SettingsDlss5StrengthDesc { get; set; } = "0 leaves the picture unchanged, 100 is the backend's full effect.";
        public string SettingsDlss5Rate { get; set; } = "Processing frame rate";
        public string SettingsDlss5RateDesc { get; set; } = "Frames processed per second.";
        public string SettingsDlss5Use { get; set; } = "Enable DLSS 5";
        public string SettingsDlss5UseDesc { get; set; } = "The first switch-on verifies one frame; a failure turns it back off.";
        public string SettingsDlss5On { get; set; } = "On";
        public string SettingsDlss5Off { get; set; } = "Off";
        public string SettingsDlss5RuntimeNone { get; set; } = "no runtime imported";
        public string SettingsDlss5RuntimeMissing { get; set; } = "the folder holds none of the expected runtime files";
        public string SettingsDlss5RuntimeUnloadable { get; set; } = "the file is there but Windows could not load it";
        public string SettingsDlss5RuntimeShim { get; set; } = "this is a forwarder, not the Neural Rendering runtime";
        public string SettingsDlss5RuntimeCommunity { get; set; } = "community runtime, unsigned";
        public string SettingsDlss5RuntimeNgx { get; set; } = "NGX feature 18 runtime loaded";
        public string SettingsDlss5NgxAbsent { get; set; } = "this bridge binary was built without the NGX backend";
        public string SettingsDlss5NoAdapter { get; set; } = "the bridge found no NVIDIA adapter";
        public string SettingsDlss5GpuUnavailable { get; set; } = "the bridge could not create a D3D12 device";
        public string SettingsDlss5Fixture { get; set; } = "self-check backend: a real D3D12 pass, not DLSS";
        public string SettingsDlss5PreviewBadge { get; set; } = "DLSS 5 preview · {0} · {1} fps";

        // ===== Frame interpolation (RIFE) =====
        // One switch, one verified rate. Every state string exists separately
        // because "the core cannot mount this filter" and "the runtime was not
        // imported" are different answers, not one generic failure.
        public string SectionInterpolation { get; set; } = "Frame interpolation (RIFE)";
        public string SectionDescInterpolation { get; set; } = "Doubles 24/30 fps SDR video to 2x with a local runtime; off by default and independent of DLSS.";
        public string SettingsInterpStatus { get; set; } = "Interpolation status";
        public string SettingsInterpStatusUnavailable { get; set; } = "The player is not running; start playback to see its state.";
        public string SettingsInterpStatusOff { get; set; } = "off (default)";
        public string SettingsInterpStatusWaiting { get; set; } = "enabled; waiting for video frames (mounting needs playback before the end of the file)";
        public string SettingsInterpStatusMountedFormat { get; set; } = "active: {0} output frames/s, {1} dropped";
        public string SettingsInterpStatusFailed { get; set; } = "enabled, but the filter did not take effect; see the log for the Python or plugin error";
        public string SettingsInterpEnable { get; set; } = "Enable interpolation (2x)";
        public string SettingsInterpEnableDesc { get; set; } = "Uses RIFE v4.10 to double 24/30 fps 8-bit SDR sources. Only the verified 2x is offered; playback continues if the filter fails.";
        public string SettingsInterpToggle { get; set; } = "Toggle";
        public string SettingsInterpRuntime { get; set; } = "Interpolation runtime";
        public string SettingsInterpRuntimeDesc { get; set; } = "Points at a local VapourSynth/TensorRT runtime folder containing mpvw-interp.json. Nothing is downloaded, copied or redistributed by this app.";
        public string SettingsInterpRuntimeReady { get; set; } = "runtime ready";
        public string SettingsInterpRuntimeNone { get; set; } = "no runtime selected";
        public string SettingsInterpRuntimeIssueFormat { get; set; } = "runtime unavailable: {0}";
        public string SettingsInterpCore { get; set; } = "Dedicated 0.42.0 core";
        public string SettingsInterpCoreDesc { get; set; } = "When the current core has no VapourSynth filter, use the verified 0.42.0 core kept in its own directory. The original mpv-2.dll is preserved; switching requires a normal restart.";
        public string SettingsInterpCoreChoice { get; set; } = "Core selection";
        public string SettingsInterpCoreChoiceDesc { get; set; } = "Chooses between the original core and the imported 0.42.0 core. The choice is applied at startup.";
        public string SettingsInterpPickCore { get; set; } = "Choose core…";
        public string SettingsInterpUseAlternate { get; set; } = "using dedicated core";
        public string SettingsInterpUseProduction { get; set; } = "using original core";
        public string SettingsInterpModel { get; set; } = "Model and rate";
        public string SettingsInterpModelValue { get; set; } = "RIFE v4.10 · 2x (fixed, verified)";
        public string SettingsInterpReprobe { get; set; } = "Check again";
        public string SettingsInterpReprobeDesc { get; set; } = "Re-reads the runtime and the current core's capabilities. It does not restart or interrupt playback.";
        public string SettingsInterpCoreActualFormat { get; set; } = "Current core: {0}";
        public string SettingsInterpCoreSupported { get; set; } = "the core provides a VapourSynth filter";
        public string SettingsInterpCoreUnsupported { get; set; } = "the current core has no VapourSynth filter; RIFE cannot take effect";
        public string SettingsInterpCoreRestart { get; set; } = "restart the application normally to apply";
        public string SettingsInterpCoreNone { get; set; } = "no dedicated core imported";
        public string SettingsInterpCoreSelectedFormat { get; set; } = "imported: {0} · {1}";

        // ===== Generic UI strings for settings controls =====
        public string Yes { get; set; } = "Yes";
        public string No { get; set; } = "No";
        public string Browse { get; set; } = "Select";
        public string NotSet { get; set; } = "Not set";
        public string UnknownValue { get; set; } = "Unknown";
        public string KeySpace { get; set; } = "Space";
        public string KeyEnter { get; set; } = "Enter";
        public string KeyEsc { get; set; } = "Esc";
        public string KeyLeft { get; set; } = "Left";
        public string KeyRight { get; set; } = "Right";
        public string KeyUp { get; set; } = "Up";
        public string KeyDown { get; set; } = "Down";
        public string KeyMeta { get; set; } = "Win";
        public string KeyMouseLeft { get; set; } = "Mouse left button";
        public string KeyMouseRight { get; set; } = "Mouse right button";
        public string KeyMouseMiddle { get; set; } = "Mouse middle button";
        public string KeyMouseBackward { get; set; } = "Mouse back button";
        public string KeyMouseForward { get; set; } = "Mouse forward button";
        public string KeyMouseLeftDouble { get; set; } = "Left button double-click";
        public string KeyWheelUp { get; set; } = "Wheel up";
        public string KeyWheelDown { get; set; } = "Wheel down";
        public string KeyWheelLeft { get; set; } = "Wheel left";
        public string KeyWheelRight { get; set; } = "Wheel right";
        public string KeyPageUp { get; set; } = "Page up key";
        public string KeyPageDown { get; set; } = "Page down key";
        public string KeyKeypad { get; set; } = "Keypad";
        public string KeyBackspace { get; set; } = "Backspace key";
        public string PanelEqualizer { get; set; } = "Equalizer";
    /// <summary>Page title: audio quality (device, ReplayGain, rate, gapless).</summary>
    public string PanelQuality { get; set; } = "Audio quality";
    /// <summary>Page title: the lyrics page of the quick-control panel.</summary>
    public string PanelLyrics { get; set; } = "Lyrics";
    public string PanelMpvConfSource { get; set; } = "Default from mpv.conf. Changes apply to the current playback only.";
    /// <summary>Window and button: the independent audio mini player.</summary>
    public string AudioMiniPlayer { get; set; } = "Audio mini player";
    public string AudioMiniReturn { get; set; } = "Return to main window";
    public string AudioMiniMeter { get; set; } = "Audio level animation";
    public string AudioMiniOutputLevel { get; set; } = "Audio output level";
    /// <summary>One slider for audio delay and lyric offset, in milliseconds.</summary>
    public string PanelAvSync { get; set; } = "Audio / lyric sync";
    /// <summary>ReplayGain preamp, the gain added before normalisation.</summary>
    public string PanelRgPreamp { get; set; } = "ReplayGain preamp";
    /// <summary>ReplayGain anti-clipping toggle.</summary>
    public string PanelRgClip { get; set; } = "Prevent clipping";
    /// <summary>Equalizer preamp: a fixed gain in front of the ten bands.</summary>
    public string PanelEqPreamp { get; set; } = "Equalizer preamp";
        public string PanelDelay { get; set; } = "Audio / subtitle delay";
        public string PanelMasterVolume { get; set; } = "Master volume";
        public string PanelBrightness { get; set; } = "Brightness";
        public string PanelContrast { get; set; } = "Contrast";
        public string PanelSaturation { get; set; } = "Saturation";
        public string PanelHue { get; set; } = "Hue";
        public string PanelSharpen { get; set; } = "Sharpen";
        public string PanelBlur { get; set; } = "Blur";
        public string PanelMoveUp { get; set; } = "Move up";
        public string PanelMoveDown { get; set; } = "Move down";
        public string PanelMoveLeft { get; set; } = "Move left";
        public string PanelMoveRight { get; set; } = "Move right";
        public string PanelSync { get; set; } = "Sync subtitles";
        public string PanelSlower { get; set; } = "Slower";
        public string PanelNormal { get; set; } = "Normal";
        public string PanelFaster { get; set; } = "Faster";
        public string PanelPreset { get; set; } = "Preset";
        public string PanelPresetFont { get; set; } = "Equalizer preset";
        public string OptionValueEqPresetFlat { get; set; } = "Flat";
        public string OptionValueEqPresetRock { get; set; } = "Rock";
        public string OptionValueEqPresetPop { get; set; } = "Pop";
        public string OptionValueEqPresetJazz { get; set; } = "Jazz";
        public string OptionValueEqPresetClassical { get; set; } = "Classical";
        public string OptionValueEqPresetElectronic { get; set; } = "Electronic";
        public string OptionValueEqPresetHipHop { get; set; } = "Hip-Hop";
        public string OptionValueEqPresetAcoustic { get; set; } = "Acoustic";
        public string OptionValueEqPresetVocal { get; set; } = "Vocal";
        public string OptionValueEqPresetBass { get; set; } = "Bass Boost";
        public string OptionValueEqPresetTreble { get; set; } = "Treble";
        public string OptionValueEqPresetMetal { get; set; } = "Metal";
        public string PanelMove { get; set; } = "Move";
        public string PanelPost { get; set; } = "Post";
        public string PanelCapture { get; set; } = "Capture";
        public string PanelSpeed { get; set; } = "Speed";
        public string PanelRotate { get; set; } = "Rotate";
        public string PanelZoomIn { get; set; } = "Zoom in";
        public string PanelZoomOut { get; set; } = "Zoom out";
        public string PanelZoomReset { get; set; } = "Reset zoom";
        public string ResetFieldFormat { get; set; } = "Reset {0}";
        public string SettingsShortcutMediaGroup { get; set; } = "Audio, video and subtitles";
        public string SettingsBasicOsdGroup { get; set; } = "OSD";
        public string PanelOn { get; set; } = "On";
        public string PanelSeek { get; set; } = "Seek";
        public string PanelAbHint { get; set; } = "Set A then B to loop that range.";

        // ===== Yellow "may be ineffective" warnings =====
        public string WarningInterpolationVideoSync { get; set; } = "Only effective with the \"Resample to display refresh\" video sync mode.";
        public string WarningTscaleInterpolation { get; set; } = "Only effective while frame interpolation is enabled.";
        public string WarningHrSeekFramedrop { get; set; } = "Not recommended while frame interpolation is enabled; disable it to keep interpolation accurate.";
        public string WarningDebandHwdec { get; set; } = "May be ineffective with hardware decoding; switch hardware decoding to Off for guaranteed effect.";
        public string WarningLinearUpscalingSigmoid { get; set; } = "Linear light upscaling is enabled; the two options are mutually exclusive.";
        public string WarningSaveWithoutResume { get; set; } = "Playback resume is disabled, so saved positions will not be restored.";
        public string WarningBlendSubtitlesMargins { get; set; } = "Ignored while subtitles are blended into the video frame.";
        public string WarningSubFallbackNoLanguage { get; set; } = "No preferred subtitle language is set, so fallback has no effect.";
        public string SettingsShowOsdPlayingMsg { get; set; } = "Show playback-start OSD message";
        public string SettingsHelpShowOsdPlayingMsg { get; set; } = "Show a message on the OSD when a file starts playing. Off hides it.";
        public string SettingsTestMpvCommandLog { get; set; } = "Log mpv commands";
        public string SettingsHelpTestMpvCommandLog { get; set; } = "Write every command sent to mpv to the app log for troubleshooting.";
        public string SettingsTestOsdMessage { get; set; } = "Send test OSD message";
        public string SettingsHelpTestOsdMessage { get; set; } = "Turn on to display a test OSD message; it resets immediately.";
        public string SettingsTestSignal { get; set; } = "Test signal";
        public string OptionValueTestSignalOff { get; set; } = "Off";
        public string OptionValueTestSignalVideo { get; set; } = "Test video (test pattern)";
        public string OptionValueTestSignalAudio { get; set; } = "Test audio (1 kHz)";
        public string WarningSeekHoldInactive { get; set; } = "Both auto VSR and RTX Video HDR are off; this option has no effect.";
        public string WarningOverriddenByMpvConf { get; set; } = "mpv.conf sets this option, so it overrides this value. Edit it in the mpv.conf [user overrides] block.";

        // ===== Localized option values (raw mpv values stay machine-readable) =====
        public string OptionValueAuto { get; set; } = "Auto";
        public string OptionValueAutoSafe { get; set; } = "Auto (safe)";
        public string OptionValueYes { get; set; } = "Yes";
        public string OptionValueMatchingAudioForced { get; set; } = "Forced only";
        public string OptionValueForcedAlways { get; set; } = "Any subtitle";
        public string OptionValueNo { get; set; } = "No";
        public string OptionValueCustom { get; set; } = "Custom";
        public string OptionValueOn { get; set; } = "On";
        public string OptionValueOff { get; set; } = "Off";
        public string OptionValueStereo { get; set; } = "Stereo";
        public string OptionValueMono { get; set; } = "Mono";
        public string OptionValueSurround51 { get; set; } = "5.1";
        public string OptionValueSurround71 { get; set; } = "7.1";
        public string OptionValueVideoSyncAudio { get; set; } = "Audio (default)";
        public string OptionValueVideoSyncDisplayResample { get; set; } = "Resample to display refresh";
        public string OptionValueVideoSyncDisplayResampleVdrop { get; set; } = "Resample + drop frames";
        public string OptionValueVideoSyncDisplayAdrop { get; set; } = "Drop audio frames";
        public string OptionValueAutoPlaylistFilter { get; set; } = "Filter by type";
        public string OptionValueAutoPlaylistSame { get; set; } = "Same type";
        public string OptionValueDirModeIgnore { get; set; } = "Ignore";
        public string OptionValueDirModeLazy { get; set; } = "Lazy";
        public string OptionValueDirModeRecursive { get; set; } = "Recursive";
        public string OptionValueTscaleOversample { get; set; } = "Oversample";
        public string OptionValueTscaleLinear { get; set; } = "Linear";
        public string OptionValueTscaleCubic { get; set; } = "Bicubic";
        public string OptionValueTscaleMitchell { get; set; } = "Mitchell";
        public string OptionValueTscaleLanczos { get; set; } = "Lanczos";
        public string OptionValueDitherFruit { get; set; } = "Fruit";
        public string OptionValueDitherOrdered { get; set; } = "Ordered";
        public string OptionValueDitherErrorDiffusion { get; set; } = "Error diffusion";
        public string OptionValueCspSrgb { get; set; } = "sRGB";
        public string OptionValueCspBt2020 { get; set; } = "BT.2020";
        public string OptionValueCspPq { get; set; } = "PQ (HDR)";
        public string OptionValueCspLinear { get; set; } = "Linear";
        public string OptionValueHintModeTarget { get; set; } = "Target";
        public string OptionValueHintModeSource { get; set; } = "Source";
        public string OptionValueHintModeSourceDynamic { get; set; } = "Source dynamic";
        public string OptionValueGamutClip { get; set; } = "Clip";
        public string OptionValueGamutWarn { get; set; } = "Warn";
        public string OptionValueGamutDesaturate { get; set; } = "Desaturate";
        public string OptionValueGamutDarken { get; set; } = "Darken";
        public string OptionValueVideoUnscaledYes { get; set; } = "Yes (pixel-perfect)";
        public string OptionValueVideoUnscaledNo { get; set; } = "No";
        public string OptionValueVideoUnscaledDownscaleBig { get; set; } = "Only downscale big videos";
        public string OptionValueAssUseVideoDataNone { get; set; } = "None";
        public string OptionValueAssUseVideoDataAspectRatio { get; set; } = "Aspect ratio";
        public string OptionValueAssUseVideoDataAll { get; set; } = "All";
        public string OptionValueVsfilterBasic { get; set; } = "Basic";
        public string OptionValueVsfilterFull { get; set; } = "Full";
        public string OptionValueVsfilterForce601 { get; set; } = "Force BT.601";
        public string OptionValueAudioGaplessNo { get; set; } = "No";
        public string OptionValueAudioGaplessYes { get; set; } = "Yes";
        public string OptionValueAudioGaplessWeak { get; set; } = "Weak (audio files only)";
        public string OptionValueAssOverrideNo { get; set; } = "No (keep original styles)";
        public string OptionValueAssOverrideYes { get; set; } = "Yes (override styles)";
        public string OptionValueAssOverrideForce { get; set; } = "Force (full override)";
        public string OptionValueAssOverrideScale { get; set; } = "Scale (recommended)";
        public string OptionValueAssOverrideStrip { get; set; } = "Strip (remove styles)";
        public string OptionValueSubAutoNo { get; set; } = "No";
        public string OptionValueSubAutoExact { get; set; } = "Exact match";
        public string OptionValueSubAutoFuzzy { get; set; } = "Fuzzy match (recommended)";
        public string OptionValueSubAutoAll { get; set; } = "All";
        public string OptionValueAudioFileAutoNo { get; set; } = "No";
        public string OptionValueAudioFileAutoExact { get; set; } = "Exact match";
        public string OptionValueAudioFileAutoFuzzy { get; set; } = "Fuzzy match (recommended)";
        public string OptionValueAudioFileAutoAll { get; set; } = "All";
        public string OptionValueKeepOpenYes { get; set; } = "Keep window open (yes)";
        public string OptionValueKeepOpenNo { get; set; } = "Close when finished (no)";
        public string OptionValueKeepOpenAlways { get; set; } = "Always keep open";
        public string OptionValueDeinterlaceAuto { get; set; } = "Auto";
        public string OptionValueDeinterlaceYes { get; set; } = "Yes";
        public string OptionValueDeinterlaceNo { get; set; } = "No";
        public string OptionValueAspectAuto { get; set; } = "Auto";
        public string OptionValueChannelsAuto { get; set; } = "Auto";
        public string OptionValueBackdropAcrylic { get; set; } = "Acrylic";
        public string OptionValueBackdropMica { get; set; } = "Mica";
        public string OptionValueBackdropNone { get; set; } = "None";
        public string OptionValueToneMapBt2390 { get; set; } = "BT.2390";
        public string OptionValueToneMapBt2446a { get; set; } = "BT.2446a";
        public string OptionValueToneMapMobius { get; set; } = "Möbius";
        public string OptionValueToneMapClip { get; set; } = "Clip";
        public string OptionValueToneMapReinhard { get; set; } = "Reinhard";
        public string OptionValueRotateNo { get; set; } = "No rotation";
        public string OptionValueRotate90 { get; set; } = "90° clockwise";
        public string OptionValueRotate180 { get; set; } = "180°";
        public string OptionValueRotate270 { get; set; } = "90° counterclockwise";
        public string OptionValueDitherAuto { get; set; } = "Auto";
        public string OptionValueDitherNo { get; set; } = "Off";
        public string OptionValueOsdOnSeekNo { get; set; } = "No";
        public string OptionValueOsdOnSeekBar { get; set; } = "Bar";
        public string OptionValueOsdMarkerNone { get; set; } = "None";
        public string OptionValueOsdMarkerTriangle { get; set; } = "Triangle";
        public string OptionValueOsdMarkerLine { get; set; } = "Line";
        public string OptionValueOsdOnSeekMsg { get; set; } = "Message";
        public string OptionValueOsdOnSeekMsgBar { get; set; } = "Message + bar";
        public string OptionValueFontProviderAuto { get; set; } = "Auto";
        public string OptionValueFontProviderNone { get; set; } = "None";
        public string OptionValueFontProviderFontconfig { get; set; } = "Fontconfig";
        public string OptionValueFontDefault { get; set; } = "System default";
        public string OptionValueVideoLevelsLimited { get; set; } = "Limited (TV)";
        public string OptionValueVideoLevelsFull { get; set; } = "Full (PC)";
        public string OptionValueAudioDisplayEmbeddedFirst { get; set; } = "Embedded cover art first";
        public string OptionValueAudioDisplayExternalFirst { get; set; } = "External cover art first";
        public string OptionValueAudioDisplayNo { get; set; } = "None";
        public string OptionValueSubsFallbackDefault { get; set; } = "Default (default-marked track)";
        public string OptionValueSubsFallbackYes { get; set; } = "Yes (any track)";
        public string OptionValueSubsFallbackNo { get; set; } = "No (disable subtitles)";
        public string OptionValueBlendSubtitlesNo { get; set; } = "No (overlay)";
        public string OptionValueBlendSubtitlesYes { get; set; } = "Yes (draw into video)";
        public string OptionValueBlendSubtitlesVideo { get; set; } = "Video (limit to picture)";
        public string OptionValueHdrModeAuto { get; set; } = "Auto (display)";
        public string OptionValueHdrModeOn { get; set; } = "Force on";
        public string OptionValueHdrModeOff { get; set; } = "Off";
        public string OptionValueCodePageGb18030 { get; set; } = "GB18030 (Chinese)";
        public string OptionValueCodePageUtf8 { get; set; } = "UTF-8";
        public string OptionValueCodePageUtf16 { get; set; } = "UTF-16";
        public string OptionValueCodePageCp1252 { get; set; } = "CP1252 (Western)";
        public string OptionValueCodePageShiftJis { get; set; } = "Shift-JIS (Japanese)";
        public string OptionValueCodePageEucKr { get; set; } = "EUC-KR (Korean)";
        public string OptionValueCodePageCp1251 { get; set; } = "CP1251 (Cyrillic)";
        public string OptionValueCodePageAuto { get; set; } = "Auto-detect (recommended)";

        // ===== Additional option labels =====
        public string SettingsScale { get; set; } = "Upscaling algorithm";
        public string SettingsCscale { get; set; } = "Chroma upscaling";
        public string SettingsTscale { get; set; } = "Frame interpolation algorithm";
        public string SettingsLinearUpscaling { get; set; } = "Linear light upscaling";
        public string SettingsDither { get; set; } = "Dithering algorithm";
        public string SettingsPanscan { get; set; } = "Panscan";
        public string SettingsVideoUnscaled { get; set; } = "Video unscaled";
        public string SettingsBackgroundTileColor0 { get; set; } = "Background tile color 1";
        public string SettingsBackgroundTileColor1 { get; set; } = "Background tile color 2";
        public string SettingsBackgroundTileSize { get; set; } = "Background tile size";
        public string SettingsDScale { get; set; } = "Downscaling algorithm";
        public string SettingsVideoRotate { get; set; } = "Video rotation";
        public string SettingsVideoZoom { get; set; } = "Zoom";
        public string SettingsVideoPanX { get; set; } = "Pan horizontally";
        public string SettingsVideoPanY { get; set; } = "Pan vertically";
        public string SettingsVideoAlignX { get; set; } = "Horizontal alignment";
        public string SettingsVideoAlignY { get; set; } = "Vertical alignment";
        public string SettingsDeband { get; set; } = "Deband";
        public string SettingsLinearDownscaling { get; set; } = "Linear downscaling";
        public string SettingsSigmoidUpscaling { get; set; } = "Sigmoid upscaling";
        public string SettingsToneMapping { get; set; } = "HDR tone mapping";
        public string SettingsDitherDepth { get; set; } = "Dither depth";
        public string SettingsHrSeek { get; set; } = "HR seek";
        public string SettingsHrSeekFramedrop { get; set; } = "Drop frames while seeking";
        public string SettingsAudioExclusive { get; set; } = "Exclusive audio mode";
        public string SettingsAudioPitchCorrection { get; set; } = "Audio pitch correction";
        public string SettingsAudioNormalizeDownmix { get; set; } = "Normalize downmix";
        public string SettingsAudioFileAuto { get; set; } = "Auto-load audio files";
        public string SettingsAudioFilePaths { get; set; } = "External audio folders";
        public string SettingsAudioGapless { get; set; } = "Gapless audio";
        public string SettingsAudioWaitOpen { get; set; } = "Wait for audio open";
        public string SettingsHelpAudioWaitOpen { get; set; } = "How long mpv waits for audio output to open, in seconds. 0 uses mpv's default; usually only useful together with audio-stream-silence=yes.";
        public string SettingsAudioBuffer { get; set; } = "Audio buffer (seconds)";
        public string SettingsSubAuto { get; set; } = "Auto-load subtitles";
        public string SettingsSubFont { get; set; } = "Subtitle font";
        public string SettingsSubFontProvider { get; set; } = "Subtitle font provider";
        public string SettingsSubFontFile { get; set; } = "Subtitle fonts folder";
        public string SettingsSubCodePage { get; set; } = "Subtitle codepage";
        public string SettingsSubOutlineSize { get; set; } = "Subtitle outline";
        public string SettingsSubShadowOffset { get; set; } = "Subtitle shadow";
        public string SettingsSubEmbeddedFonts { get; set; } = "Embedded fonts";
        public string SettingsSubUseMargins { get; set; } = "Subtitles in margins";
        public string SettingsSubAssForceMargins { get; set; } = "Force ASS subtitles to margins";
        public string SettingsStretchImageSubsToScreen { get; set; } = "Stretch image subtitles to screen";
        public string SettingsScreenshotPngCompression { get; set; } = "PNG compression level";
        public string SettingsScreenshotPngFilter { get; set; } = "PNG filter";
        public string SettingsScreenshotWebpQuality { get; set; } = "WebP quality";
        public string SettingsScreenshotWebpLossless { get; set; } = "WebP lossless";
        public string SettingsScreenshotWebpCompression { get; set; } = "WebP compression";
        public string SettingsScreenshotJxlDistance { get; set; } = "JXL distance";
        public string SettingsScreenshotJxlEffort { get; set; } = "JXL effort";
        public string SettingsScreenshotAvifEncoder { get; set; } = "AVIF encoder";
        public string SettingsScreenshotJpegSourceChroma { get; set; } = "JPEG source chroma";
        public string SettingsScreenshotHighBitDepth { get; set; } = "High bit depth screenshots";
        public string SettingsScreenshotTagColorspace { get; set; } = "Tag screenshot colorspace";
        public string SettingsScreenshotSw { get; set; } = "Software screenshots";
        public string SettingsScreenshotTemplateDefault { get; set; } = "Default (MPV-%P-N%n)";
        public string SettingsScreenshotTemplateMpv { get; set; } = "Time + counter";
        public string SettingsScreenshotTemplateFileTime { get; set; } = "Filename + time";
        public string SettingsScreenshotTemplateFileTimeCounter { get; set; } = "Filename + time + counter";
        public string SettingsScreenshotTemplateTimeCounter { get; set; } = "Time + counter (no prefix)";

        // ===== Help texts (shown behind the info button) =====
        public string SettingsHelpTheme { get; set; } = "Choose the color theme. Auto follows the Windows app mode.";
        public string SettingsHelpBackdrop { get; set; } = "Background material of the main window. Mica is lighter on GPU usage.";
        public string SettingsHelpDebugLog { get; set; } = "Write debug logs to %LOCALAPPDATA%\\mpv-winui\\logs. Useful when reporting issues.";
        public string SettingsHelpLanguage { get; set; } = "Language of the settings UI, menu bar and right-click menus. Applies immediately.";
        public string SettingsHelpHwdec { get; set; } = "Hardware decoding API. Auto is recommended; Off uses software decoding (some video filters only work reliably in software).";
        public string SettingsHelpVolumeMax { get; set; } = "Upper limit of the volume control (%). Values above 100 allow amplifier-style boost.";
        public string SettingsHelpInterpolation { get; set; } = "Interpolate frames to reduce judder.";
        public string SettingsHelpVideoPreview { get; set; } = "Show video preview thumbnails when hovering the progress bar.";
        public string SettingsHelpCacheSecs { get; set; } = "Maximum seconds of network data kept in memory. 0 disables the limit.";
        public string SettingsHelpVideoSync { get; set; } = "How playback is synchronized to the display refresh rate.";
        public string SettingsHelpScale { get; set; } = "Upscaling algorithm used when the video is larger than the window. Lanczos or EWA Lanczos is recommended for quality/speed balance.";
        public string SettingsHelpCscale { get; set; } = "Chroma upscaling algorithm used for subsampled color channels.";
        public string SettingsHelpDScale { get; set; } = "Downscaling algorithm used when the video is smaller than the window. Bicubic is the default; Lanczos is sharper for strong downscaling.";
        public string SettingsHelpLinearDownscaling { get; set; } = "Use linear light for downscaling to improve color accuracy.";
        public string SettingsHelpSigmoidUpscaling { get; set; } = "Apply a sigmoid curve before upscaling to reduce ringing.";
        public string SettingsHelpDeband { get; set; } = "Remove color banding.";
        public string SettingsHelpToneMapping { get; set; } = "Algorithm used to map HDR content to SDR. BT.2390 is recommended; Clip preserves details but cuts highlights.";
        public string SettingsHelpHrSeek { get; set; } = "High-resolution seeking. On can be slower but more accurate.";
        public string SettingsHelpAudioDevice { get; set; } = "Audio output device name returned by mpv (e.g. auto or wasapi/...).";
        public string SettingsHelpAudioDelay { get; set; } = "Audio delay in seconds. Negative values make audio earlier.";
        public string SettingsHelpAudioExclusive { get; set; } = "WASAPI exclusive mode. Can reduce latency but blocks other apps from the device.";
        public string SettingsHelpSubAssOverride { get; set; } = "How strongly ASS/SSA subtitle styles are overridden. Scale (recommended) keeps layout; Strip removes styles and Force may break styled effects.";
        public string SettingsHelpSubEmbeddedFonts { get; set; } = "Use fonts embedded in the media container (e.g. MKV).";
        public string SettingsHelpSubUseMargins { get; set; } = "Render text subtitles in the black margins when available.";
        public string SettingsHelpScreenshotTemplate { get; set; } = "Filename template. %F filename, %P time, %n counter, %w/%h size, %f format.";
        public string SettingsHelpScreenshotJpegQuality { get; set; } = "JPEG quality (0-100).";
        public string SettingsHelpScreenshotPngCompression { get; set; } = "PNG compression level (0-9). Higher saves space but costs time.";
        public string SettingsHelpScreenshotWebpQuality { get; set; } = "WebP quality (0-100).";
        public string SettingsHelpScreenshotHighBitDepth { get; set; } = "Preserve high bit depth in screenshots. Can produce very large files.";
        public string SettingsHelpHrSeekFramedrop { get; set; } = "Allow dropping video frames while seeking for faster response.";
        public string SettingsHelpResumePlayback { get; set; } = "Restore the last playback position on startup.";
        public string SettingsHelpSubFontProvider { get; set; } = "Font provider used for subtitle fonts. Auto is recommended; Fontconfig enables system font fallback.";
        public string SettingsHelpSubFontFile { get; set; } = "Pick a folder; mpv scans it for extra subtitle fonts (sub-fonts-dir), then choose the family in Subtitle font.";
        public string SettingsHelpSubAssForceMargins { get; set; } = "Force ASS subtitles into the black margins when available.";
        public string SettingsHelpStretchImageSubsToScreen { get; set; } = "Stretch image subtitles (e.g. PGS) to the screen resolution so they can render in the black margins.";
        public string SettingsHelpOsdFont { get; set; } = "Font used for on-screen messages. Defaults to the system font.";
        public string SettingsHelpOsdOnSeek { get; set; } = "What to show while seeking: progress bar, message, both, or nothing. Message is recommended.";
        public string SettingsHelpScreenshotSw { get; set; } = "Capture screenshots through the software path. More compatible with some GPUs, but slower.";
        public string SettingsHelpWatchLaterDir { get; set; } = "Folder where mpv stores resume files. Leave empty for the built-in default.";
        public string SettingsHelpIccCacheDir { get; set; } = "Folder for cached ICC profile to 3D LUT conversions. Leave empty for the built-in default.";
        public string SettingsHelpGpuShaderCacheDir { get; set; } = "Folder for compiled GLSL shader caches. Leave empty for the built-in default.";
        public string SettingsHelpCacheOnDisk { get; set; } = "Buffer network streams to disk while playing, so seeking back does not re-download.";
        public string SettingsHelpVideoOutputLevels { get; set; } = "Signal range sent to the display. Limited is TV range, Full is PC range.";
        public string SettingsHelpVideoDecodeDirect { get; set; } = "Decode video frames directly into GPU memory to reduce copies. Auto is recommended; set to Off if you see glitches with some drivers.";
        public string SettingsHelpDemuxerMaxBytes { get; set; } = "How much data the demuxer keeps buffered for each stream. Larger values improve seeking back on network files but use more memory (default 150 MiB, recommended 1024 MiB).";
        public string SettingsHelpIccProfileAuto { get; set; } = "Load the display's ICC profile automatically for color calibration.";
        public string SettingsHelpIcc3dlutSize { get; set; } = "Size of the 3D LUT generated from the ICC profile. Larger is more accurate but slower.";
        public string SettingsHelpAudioDisplay { get; set; } = "What to show while playing audio: embedded cover art, external cover art, or nothing.";
        public string SettingsHelpSubFallback { get; set; } = "What mpv does when no subtitle track matches the preferred language.";
        public string SettingsHelpBlendSubtitles { get; set; } = "Draw subtitles into the video frame instead of overlaying them. Video limits subtitles to the visible picture.";
        public string SettingsHelpSubAssScaleWithWindow { get; set; } = "Scale ASS subtitles with the window size instead of the video size.";
        public string SettingsHelpOsdDuration { get; set; } = "How long on-screen messages stay visible (milliseconds).";
        public string SettingsHelpVsrAuto { get; set; } = "Sharpens low-resolution video.";
        public string SettingsHelpHdrAutoMode { get; set; } = "Converts SDR content to HDR in real time; Auto enables it only on an HDR display.";
        public string SettingsHelpSeekHold { get; set; } = "Keep the window size fixed while seeking so filter reattachment does not resize the window.";
        public string SettingsHelpDemuxerReadahead { get; set; } = "Seconds of data the demuxer reads ahead. Larger values help network streams but use more memory.";
        public string SettingsHelpAutoCreatePlaylist { get; set; } = "Automatically add files from the same folder to the playlist when opening a file.";
        public string SettingsHelpTscale { get; set; } = "Temporal interpolation algorithm used when frame interpolation is enabled.";
        public string SettingsHelpLinearUpscaling { get; set; } = "Upscale in linear light for better color accuracy. Not compatible with sigmoid upscaling.";
        public string SettingsHelpPanscan { get; set; } = "Crop/zoom amount used to fill the screen and remove black bars (0-1).";
        public string SettingsHelpSubFilePaths { get; set; } = "Extra folders searched for matching external subtitle files, separated by semicolons.";
        public string SettingsHelpSubHdrPeak { get; set; } = "Peak white brightness of text subtitles when the output is HDR. SDR equals about 203 nits.";
        public string SettingsHelpImageSubsHdrPeak { get; set; } = "Peak white brightness of image subtitles (PGS etc.) when the output is HDR.";
        public string SettingsHelpSubAssStyleOverrides { get; set; } = "Override ASS style values, e.g. Fontname=Microsoft YaHei. Leave empty to keep file styles.";
        public string SettingsHelpOsdPlayingMsg { get; set; } = "Message shown on the OSD when a file starts playing. Supports ${filename} etc.";
        public string SettingsHelpOsdPlayingMsgDuration { get; set; } = "How long the playback-start message stays visible (milliseconds). 0 uses the global OSD duration.";
        public string SettingsHelpTargetColorspaceHint { get; set; } = "Automatically switch the output colorspace to match the source. Recommended for HDR pass-through.";
        public string SettingsHelpTargetPrim { get; set; } = "Primaries of the output colorspace when not using an ICC profile. Auto keeps the display profile.";
        public string SettingsHelpTargetTrc { get; set; } = "Transfer curve of the output when not using an ICC profile. Auto keeps the display profile.";
        public string SettingsHelpTargetPeak { get; set; } = "Peak brightness of the display in nits. 0 keeps the automatic value (HDR profile uses 1000).";
        public string SettingsHelpDisplayPeak { get; set; } = "Peak luminance of your display in nits. 0 auto-detects from the monitor (fallback 1000); the [mpvw-hdr] profile and target-peak use this value.";
        public string SettingsHelpIccCache { get; set; } = "Cache ICC profile to 3D LUT conversions on disk.";
        public string SettingsHelpGpuShaderCache { get; set; } = "Cache compiled GLSL shaders on disk to speed up startup.";
        public string SettingsHelpDemuxerMaxBackBytes { get; set; } = "How much data the demuxer keeps buffered behind the current position. 0 disables the limit.";
        public string SettingsHelpHdrAutoLog { get; set; } = "Records HDR decisions to help troubleshoot.";
        public string SettingsHelpMetadataOsdEnabled { get; set; } = "Show the metadata OSD (artist, album, title) when playback starts. Takes effect on the next start.";
        public string SettingsHelpMetadataOsdAutohideTimeout { get; set; } = "Seconds before the metadata OSD hides automatically.";
        public string SettingsHelpCoverArtPreferEmbedded { get; set; } = "Prefer the embedded cover-art track over an external cover image file.";
        public string SettingsHelpHwdecCodecs { get; set; } = "Codecs that may use hardware decoding. All tries every codec; set a comma list such as h264,hevc to limit it.";
        public string SettingsHelpD3d11OutputCsp { get; set; } = "Colorspace sent to the display in D3D11 mode. Auto keeps the SDR/WCG/HDR profiles.";
        public string SettingsHelpTargetColorspaceHintMode { get; set; } = "Metadata used for the automatic colorspace hint: target, source, or source-dynamic.";
        public string SettingsHelpGamutMappingMode { get; set; } = "How out-of-gamut colors are handled when tone mapping. Clip keeps details but cuts highlights.";
        public string SettingsHelpSubColor { get; set; } = "Text subtitle color as #RRGGBB or #AARRGGBB. Leave empty for the file default.";
        public string SettingsHelpAudioFilePaths { get; set; } = "Extra folders searched for matching external audio files, separated by semicolons.";
        public string SettingsHelpVideoSyncMaxVideoChange { get; set; } = "Maximum video rate change allowed when resampling; larger values smooth more but can distort audio.";
        public string SettingsHelpScreenshotWebpLossless { get; set; } = "Encode WebP screenshots losslessly.";
        public string SettingsHelpScreenshotJxlDistance { get; set; } = "JXL visual distance: 0 is lossless, higher values compress more.";
        public string SettingsHelpWatchLaterOptions { get; set; } = "Comma-separated properties saved with the playback position, e.g. start,vid,aid,sid.";
        public string SettingsHelpMetadataOsdShowChapter { get; set; } = "Show the current chapter number in the metadata OSD. Takes effect on the next start.";
        public string SettingsHelpCoverArtAlwaysScan { get; set; } = "Scan for cover art for any file type, not only audio files. Takes effect on the next start.";
        public string SettingsHelpIccProfile { get; set; } = "Load a specific ICC profile file. Leave empty to keep auto color management.";
        public string SettingsHelpIccForceContrast { get; set; } = "Force the ICC static contrast (nits). 0 disables it; OLED users often use 1000000.";
        public string SettingsHelpVideoUnscaled { get; set; } = "Render the video at its original pixel size instead of scaling it to the window.";
        public string SettingsHelpSubAssUseVideoData { get; set; } = "Video stream information passed to libass. All matches VSFilter behavior.";
        public string SettingsHelpSubAssVsfilterColorCompat { get; set; } = "How ASS subtitle colors are converted for compatibility with VSFilter.";
        public string SettingsHelpAudioGapless { get; set; } = "Keep the audio output open between files for gapless playback; Weak only keeps it between audio files.";
        public string SettingsHelpInputIpcServer { get; set; } = "Named pipe for external programs to control mpv. Leave empty to disable.";
        public string SettingsHelpDirectoryFilterTypes { get; set; } = "File types collected for the playlist when a folder is opened: video,audio,image,archive,playlist.";
        public string SettingsHelpVideoExts { get; set; } = "Video extensions recognized when collecting playlist files, comma-separated.";
        public string SettingsHelpD3d11Adapter { get; set; } = "GPU adapter used in D3D11 mode, e.g. NVIDIA GeForce RTX 4070 Ti Super. Empty keeps the system default.";
        public string SettingsHelpGlslShadersAppend { get; set; } = "Additional GLSL shader files loaded at startup, separated by semicolons.";
        public string SettingsGlslShaders { get; set; } = "Shader list (overwrite)";
        public string SettingsHelpGlslShaders { get; set; } = "GLSL shader list applied to the player; disabled entries are kept but not applied. Use the arrows to reorder.";
        public string SettingsGlslShaderOpts { get; set; } = "Shader options";
        public string SettingsHelpGlslShaderOpts { get; set; } = "Parameters for tunable shader values as key=value pairs, comma-separated (e.g. shader/param=value).";
        public string SettingsHelpMetadataOsdEnableForVideo { get; set; } = "Show the metadata OSD for video files too. Takes effect on the next start.";
        public string SettingsHelpMetadataOsdEnableForImage { get; set; } = "Show the metadata OSD for image files too. Takes effect on the next start.";
        public string SettingsHelpMetadataOsdAutohideStatusTimeout { get; set; } = "Seconds before the status OSD hides automatically. Takes effect on the next start.";
        public string SettingsHelpMetadataOsdShowAlbumTrack { get; set; } = "Show the album track number in the metadata OSD. Takes effect on the next start.";
        public string SettingsHelpCoverArtLoadFromFilesystem { get; set; } = "Search the filesystem for cover art files. Takes effect on the next start.";
        public string SettingsHelpCoverArtPreload { get; set; } = "Load cover art before playback starts. Takes effect on the next start.";
        public string SettingsHelpMetadataOsdMessageMaxLength { get; set; } = "Maximum length of metadata OSD messages in characters. Takes effect on the next start.";
        public string SettingsHelpCoverArtNames { get; set; } = "Cover art filenames to look for, separated by semicolons. Takes effect on the next start.";
        public string SettingsHelpAudioBuffer { get; set; } = "Audio output buffer in seconds (0-10). 0 lets mpv choose (0.2 by default); larger reduces glitches but adds latency.";

        /// <summary>Native (autonym) name of an app UI language, e.g. zh-CN → 中文.</summary>
        public static string NativeLanguageName(string code)
        {
            return code switch
            {
                "en-US" => "English",
                "zh-CN" => "简体中文",
                "zh-TW" => "繁體中文",
                "ja-JP" => "日本語",
                "ko-KR" => "한국어",
                "de-DE" => "Deutsch",
                "fr-FR" => "Français",
                "es-ES" => "Español",
                "ru-RU" => "Русский",
                _ => code,
            };
        }

        /// <summary>Display name for an ISO 639 audio/subtitle language code (autonym).</summary>
        public static string LanguageCodeName(string code)
        {
            return code switch
            {
                "auto" => "Auto",
                "eng" => "English",
                "chi" or "zho" => "中文",
                "jpn" => "日本語",
                "kor" => "한국어",
                "deu" or "ger" => "Deutsch",
                "fra" or "fre" => "Français",
                "spa" => "Español",
                "rus" => "Русский",
                "ita" => "Italiano",
                "por" => "Português",
                "ara" => "العربية",
                "hin" => "हिन्दी",
                "tha" => "ไทย",
                "vie" => "Tiếng Việt",
                "ind" => "Bahasa Indonesia",
                "tur" => "Türkçe",
                "nld" or "dut" => "Nederlands",
                "pol" => "Polski",
                "swe" => "Svenska",
                "dan" => "Dansk",
                "nor" => "Norsk",
                "fin" => "Suomi",
                "ces" or "cze" => "Čeština",
                "hun" => "Magyar",
                "ukr" => "Українська",
                "ell" or "gre" => "Ελληνικά",
                "ron" or "rum" => "Română",
                "bul" => "Български",
                _ => code,
            };
        }

        public string ValidationMinValue { get; set; } = "Minimum value is {0}";
        public string ValidationMaxValue { get; set; } = "Maximum value is {0}";
        public string ValidationValueNotEmpty { get; set; } = "Value cannot be empty";

        public string WatchHistoryClearTitle { get; set; } = "Clear history";
        public string WatchHistoryClearConfirm { get; set; } = "Are you sure you want to clear the history?";
        public string Clear { get; set; } = "Clear";

        public string SettingsAudioSpdif { get; set; } = "Bitstream audio (SPDIF passthrough)";
        public string SettingsHelpAudioSpdif { get; set; } = "Pass compressed audio (AC3/EAC3/DTS/TrueHD) through to the receiver without decoding. Leave Off for normal PCM output.";
        public string SettingsReplaygain { get; set; } = "ReplayGain";
        public string SettingsHelpReplaygain { get; set; } = "Apply ReplayGain loudness normalization. Track uses per-track, Album uses per-album gain tags.";
        public string OptionValueReplaygainTrack { get; set; } = "Track";
        public string OptionValueReplaygainAlbum { get; set; } = "Album";
        public string SettingsOsdLevel { get; set; } = "OSD verbosity";
        public string SettingsHelpOsdLevel { get; set; } = "Amount of OSD information mpv shows: 0 hides everything, 3 shows the most.";
        public string SettingsImageDisplayDuration { get; set; } = "Image display duration (seconds)";
        public string SettingsHelpImageDisplayDuration { get; set; } = "How long each image stays on screen in slideshow/directory mode, in seconds.";
        public string SettingsOverrideDisplayFps { get; set; } = "Override display refresh rate (fps)";
        public string SettingsHelpOverrideDisplayFps { get; set; } = "Assume the display runs at this frame rate instead of querying it. 0 disables the override. Useful with display-resample sync modes.";
        public string SettingsCachePause { get; set; } = "Pause while caching";
        public string SettingsHelpCachePause { get; set; } = "Pause playback while the network cache is filling. Disable to keep playing while buffering.";
        public string SettingsPrefetchPlaylist { get; set; } = "Prefetch next playlist entries";
        public string SettingsHelpPrefetchPlaylist { get; set; } = "Start loading the next playlist entry while the current one still plays.";
        public string SettingsSubBold { get; set; } = "Bold subtitles";
        public string SettingsHelpSubBold { get; set; } = "Force subtitles to render bold.";
        public string SettingsSubItalic { get; set; } = "Italic subtitles";
        public string SettingsHelpSubItalic { get; set; } = "Force subtitles to render italic.";
        public string SettingsSubAlignX { get; set; } = "Subtitle horizontal alignment";
        public string SettingsHelpSubAlignX { get; set; } = "Horizontal position of subtitles: left, center or right.";
        public string SettingsSubAlignY { get; set; } = "Subtitle vertical alignment";
        public string SettingsHelpSubAlignY { get; set; } = "Vertical position of subtitles: top, center or bottom.";
        public string SettingsSubScaleByWindow { get; set; } = "Scale subtitles with window";
        public string SettingsHelpSubScaleByWindow { get; set; } = "Scale subtitle text together with the video window.";
        public string SettingsSubLineSpacing { get; set; } = "Subtitle line spacing";
        public string SettingsHelpSubLineSpacing { get; set; } = "Extra spacing between subtitle lines (can be negative).";
        public string SettingsSubJustify { get; set; } = "Subtitle justification";
        public string SettingsHelpSubJustify { get; set; } = "Horizontal alignment of subtitle text: auto, left, center or right.";
        public string SettingsSubClearOnSeek { get; set; } = "Clear subtitles on seek";
        public string SettingsHelpSubClearOnSeek { get; set; } = "Hide text subtitles while seeking (older subtitle libraries may misbehave).";
        public string SettingsSubHinting { get; set; } = "Subtitle font hinting";
        public string SettingsHelpSubHinting { get; set; } = "Font hinting for subtitle text: none, light, normal or native (may misposition text).";
        public string OptionValueHintingNone { get; set; } = "None";
        public string OptionValueHintingLight { get; set; } = "Light";
        public string OptionValueHintingNormal { get; set; } = "Normal";
        public string OptionValueHintingNative { get; set; } = "Native";
        public string SettingsSubMarginX { get; set; } = "Subtitle horizontal margin";
        public string SettingsHelpSubMarginX { get; set; } = "Horizontal distance of subtitles from the screen edge, in pixels.";
        public string SettingsSubMarginY { get; set; } = "Subtitle vertical margin";
        public string SettingsHelpSubMarginY { get; set; } = "Vertical distance of subtitles from the screen edge, in pixels.";
        public string SettingsOsdAlignX { get; set; } = "OSD horizontal alignment";
        public string SettingsHelpOsdAlignX { get; set; } = "Horizontal position of OSD text: left, center or right.";
        public string SettingsOsdAlignY { get; set; } = "OSD vertical alignment";
        public string SettingsHelpOsdAlignY { get; set; } = "Vertical position of OSD text: top, center or bottom.";
        public string SettingsOsdMarginX { get; set; } = "OSD horizontal margin";
        public string SettingsHelpOsdMarginX { get; set; } = "Horizontal distance of OSD text from the screen edge, in pixels.";
        public string SettingsOsdMarginY { get; set; } = "OSD vertical margin";
        public string SettingsHelpOsdMarginY { get; set; } = "Vertical distance of OSD text from the screen edge, in pixels.";
        public string SettingsDemuxerHysteresisSecs { get; set; } = "Demuxer hysteresis (seconds)";
        public string SettingsHelpDemuxerHysteresisSecs { get; set; } = "Seconds the demuxer must exceed a cache range before switching back. 0 uses mpv's default.";
        public string SettingsDemuxerCacheDir { get; set; } = "Demuxer cache directory";
        public string SettingsHelpDemuxerCacheDir { get; set; } = "Folder for the on-disk demuxer cache. Leave empty to let mpv decide.";
        public string OptionValueAlignLeft { get; set; } = "Left";
        public string OptionValueAlignCenter { get; set; } = "Center";
        public string OptionValueAlignRight { get; set; } = "Right";
        public string OptionValueAlignTop { get; set; } = "Top";
        public string OptionValueAlignBottom { get; set; } = "Bottom";
        public string SettingsHelpBackgroundTileColor0 { get; set; } = "First checkerboard color shown behind letterboxed/transparent video areas.";
        public string SettingsHelpBackgroundTileColor1 { get; set; } = "Second checkerboard color shown behind letterboxed/transparent video areas.";
        public string SettingsHelpBackgroundTileSize { get; set; } = "Pixel size of each checkerboard square shown behind the video.";
        public string SettingsHelpSubFont { get; set; } = "Font family name used for subtitles. Leave empty for the default font.";
        public string SettingsMetadataOsdEnableForAudio { get; set; } = "Show metadata OSD for audio";
        public string SettingsHelpMetadataOsdEnableForAudio { get; set; } = "Show the metadata overlay for audio files.";
        public string SettingsMetadataOsdEnableForAudioWithAlbumArt { get; set; } = "Show metadata OSD for album art audio";
        public string SettingsHelpMetadataOsdEnableForAudioWithAlbumArt { get; set; } = "Show the metadata overlay for audio files displayed with album art.";
        public string SettingsMetadataOsdAutohideForAudio { get; set; } = "Auto-hide metadata OSD for audio";
        public string SettingsHelpMetadataOsdAutohideForAudio { get; set; } = "Automatically hide the metadata overlay after the timeout for audio files.";
        public string SettingsMetadataOsdAutohideForAudioWithAlbumArt { get; set; } = "Auto-hide metadata OSD for album art audio";
        public string SettingsHelpMetadataOsdAutohideForAudioWithAlbumArt { get; set; } = "Automatically hide the metadata overlay after the timeout for audio files displayed with album art.";
        public string SettingsHdrOverrideMode { get; set; } = "Display HDR override";
        public string SettingsHelpHdrOverrideMode { get; set; } = "Manually override the app's display HDR detection: leave Auto to follow the app, or force HDR/SDR output. Takes effect on the next start.";

        public string SettingsHelpD3d11ExclusiveFs { get; set; } = "Use exclusive fullscreen with the D3D11 renderer (lower input latency; may black-screen on some setups).";
        public string SettingsHelpD3d11Flip { get; set; } = "Use flip-model presentation for D3D11 (best choice; disable only for fullscreen stutter/freezes).";
        public string SettingsHelpTargetColorspaceHintStrict { get; set; } = "Strictly obey the target color space instead of adapting the source gamut.";
        public string SettingsHelpOsdFontSize { get; set; } = "Font size of on-screen messages, relative to the screen height.";
        public string SettingsHelpOsdBarWidth { get; set; } = "Width of the seek/volume progress bar, as a percentage of the screen.";
        public string SettingsHelpOsdBarHeight { get; set; } = "Height of the seek/volume progress bar, as a percentage of the screen.";
        public string SettingsHelpOsdBlur { get; set; } = "Gaussian blur applied to OSD text (0 disables).";
        public string SettingsHelpOsdOutlineSize { get; set; } = "Outline thickness of OSD text.";
        public string SettingsHelpOsdFractions { get; set; } = "Show time values with millisecond precision.";
        public string SettingsOsdMarginYOffset { get; set; } = "OSD vertical offset";
        public string SettingsHelpOsdMarginYOffset { get; set; } = "Moves the OSD up or down from where it normally sits (positive is upward). Use it to dodge one part of the picture without changing the margins.";
        public string SettingsOsdScaleByWindow { get; set; } = "Scale OSD with the window";
        public string SettingsHelpOsdScaleByWindow { get; set; } = "Lets the OSD grow and shrink with the window (on by default). Keeps it from looking oversized in a small window, and enlarges it again in fullscreen.";
        public string SettingsOsdSelectedOutlineColor { get; set; } = "Selection outline colour";
        public string SettingsHelpOsdSelectedOutlineColor { get; set; } = "Outline colour of that highlighted item's text, black by default. It is what keeps the letters legible on a bright highlight.";
        public string SettingsOsdSelectedColor { get; set; } = "OSD selection colour";
        public string SettingsHelpOsdSelectedColor { get; set; } = "Colour of the highlighted item in mpv's own OSD lists, amber by default. Only visible when an mpv OSD menu is in use, such as chapters or the playlist.";
        public string SettingsOsdBackColor { get; set; } = "OSD background";
        public string SettingsHelpOsdBackColor { get; set; } = "The fill behind OSD text, semi-transparent black by default. It is what keeps the OSD readable over busy pictures; making it fully transparent leaves only the outline and shadow.";
        public string SettingsOsdShaper { get; set; } = "OSD glyph shaping";
        public string SettingsHelpOsdShaper { get; set; } = "How the OSD font turns characters into glyphs. Complex (the default) renders joined scripts such as Arabic and Devanagari correctly; simple costs less. For Latin and CJK it makes no difference.";
        public string SettingsOsdFontProvider { get; set; } = "Font provider";
        public string SettingsHelpOsdFontProvider { get; set; } = "Where OSD fonts come from. Auto picks the sensible option for the platform; Fontconfig suits a system with its own fontconfig setup; None falls back to built-in fonts only. A wrong choice usually shows up as boxes instead of letters.";
        public string SettingsOsdFontsDir { get; set; } = "Extra font folder";
        public string SettingsHelpOsdFontsDir { get; set; } = "Where the OSD looks for extra fonts. Only needed to render the OSD in a font the system does not have. Note that ASS subtitles search the same place.";
        public string SettingsOsdShadowOffset { get; set; } = "OSD shadow offset";
        public string SettingsHelpOsdShadowOffset { get; set; } = "Distance of the drop shadow behind OSD text (default 0, off). It is a different readability aid from the outline: the outline rings the glyph, the shadow darkens one side, which reads more like print.";
        public string SettingsOsdJustify { get; set; } = "OSD alignment";
        public string SettingsHelpOsdJustify { get; set; } = "How multi-line OSD text is aligned. Auto decides from the content; pinning left or right stops long filenames from jumping around as they wrap.";
        public string SettingsOsdItalic { get; set; } = "Italic OSD";
        public string SettingsHelpOsdItalic { get; set; } = "Draws OSD text italic. A font without a true italic gets skewed instead, which can look slightly muddy.";
        public string SettingsOsdBold { get; set; } = "Bold OSD";
        public string SettingsHelpOsdBold { get; set; } = "Draws OSD text bold, which reads better over a bright picture. Matters most at small sizes or on a high-DPI screen.";
        public string SettingsOsdSpacing { get; set; } = "OSD letter spacing";
        public string SettingsHelpOsdSpacing { get; set; } = "Extra space between OSD characters, positive or negative (default 0). A small positive value helps when the font sets them too tightly.";
        public string SettingsOsdScale { get; set; } = "OSD scale";
        public string SettingsHelpOsdScale { get; set; } = "Scales the whole OSD on top of the font size (default 1). After moving to a bigger screen the OSD looks small; this grows everything at once instead of each size field.";
        public string SettingsHelpOsdColor { get; set; } = "Text color of OSD messages (#AARRGGBB).";
        public string SettingsHelpOsdOutlineColor { get; set; } = "Outline color of OSD text (#AARRGGBB).";
        public string SettingsHelpAudioChannels { get; set; } = "Speaker layout sent to the audio device; Auto (safe) falls back to a supported layout.";
        public string SettingsHelpAudioPitchCorrection { get; set; } = "Keep the pitch when playback speed changes (otherwise speed-up raises the pitch).";
        public string SettingsHelpAudioNormalizeDownmix { get; set; } = "Normalize the downmixed audio when playing multichannel audio on stereo.";
        public string SettingsHelpAudioFileAuto { get; set; } = "Automatically load a matching external audio file next to the video.";
        public string SettingsHelpCoverArtImageExts { get; set; } = "Image extensions treated as cover art, separated by semicolons.";
        public string SettingsHelpKeepOpen { get; set; } = "Keep the window open after the playlist ends instead of quitting.";
        public string SettingsHelpWindowPiPSize { get; set; } = "Size of the floating mini-player window as a percentage of the screen.";
        public string SettingsPiPTopButtons { get; set; } = "Top overlay buttons";
        public string SettingsHelpPiPTopButtons { get; set; } = "Show the back and exit buttons when the pointer moves to the top of the mini-player.";
        public string SettingsPiPControls { get; set; } = "Mini-player control bar";
        public string SettingsHelpPiPControls { get; set; } = "Show the control bar (volume, play, seek) when the pointer moves to the bottom of the mini-player.";
        public string TimeShowRemaining { get; set; } = "Show remaining time";
        public string TimeShowTotal { get; set; } = "Show total duration";
        public string SettingsHelpSavePositionOnQuit { get; set; } = "Remember the playback position when quitting so the file can resume later.";
        public string SettingsHelpSpeed { get; set; } = "Playback speed saved for the next launch (1.0 is normal).";
        public string SettingsHelpAbLoopA { get; set; } = "Start of the A-B repeat range. 0 means this end is not set.";
        public string SettingsHelpAbLoopB { get; set; } = "End of the A-B repeat range. The loop starts once both ends are set.";
        public string SettingsHelpAbLoopCount { get; set; } = "How many times the A-B range repeats before playback continues. -1 repeats forever.";
        public string SettingsHelpCacheEnabled { get; set; } = "Network cache: Off disables, Auto caches only when needed, Yes always caches.";
        public string SettingsHelpDirectoryMode { get; set; } = "How subfolders are handled when opening a directory: lazy adds on demand, recursive adds everything.";
        public string SettingsHelpImageExts { get; set; } = "Extensions treated as images for playlists, separated by commas.";
        public string SettingsHelpAudioExts { get; set; } = "Extensions treated as audio files for playlists, separated by commas.";
        public string SettingsHelpUiFont { get; set; } = "Font used for the app's menus and interface.";
        public string SettingsHelpTestSignal { get; set; } = "Play a test signal for debugging audio output.";
        public string SettingsHelpAlwaysOnTop { get; set; } = "Keep the player window above other windows.";
        public string SettingsHelpCursorAutohide { get; set; } = "How long the pointer must stay still before it hides. Always hides it as soon as the picture appears; moving the mouse brings it back.";
        public string OptionValueCursorAutohideNever { get; set; } = "Never";
        public string OptionValueCursorAutohide1s { get; set; } = "After 1 s";
        public string OptionValueCursorAutohide2s { get; set; } = "After 2 s";
        public string OptionValueCursorAutohide3s { get; set; } = "After 3 s";
        public string OptionValueCursorAutohideAlways { get; set; } = "Always";
        public string SettingsCursorAutohideFsOnly { get; set; } = "Only in fullscreen";
        public string SettingsHelpCursorAutohideFsOnly { get; set; } = "Hide the pointer only in fullscreen. In windowed mode it stays visible, which makes dragging and resizing easier.";
        public string SettingsWindowBorder { get; set; } = "Window border";
        public string SettingsHelpWindowBorder { get; set; } = "Turning this off removes the border and shadow, which suits a small window parked in a corner.";
        public string SettingsTitleBar { get; set; } = "Title bar";
        public string SettingsHelpTitleBar { get; set; } = "Hides the native title bar. The window's close button goes with it, so use a shortcut or the menu instead.";
        public string SettingsHelpInputIme { get; set; } = "Enable the Windows input method editor for text fields.";
        public string SettingsHelpScreenshotDirectory { get; set; } = "Folder where screenshots are saved.";
        public string SettingsHelpScreenshotFormat { get; set; } = "Image format used for screenshots.";
        public string SettingsHelpScreenshotJpegSourceChroma { get; set; } = "Use the source video's chroma subsampling in JPEG screenshots.";
        public string SettingsHelpScreenshotPngFilter { get; set; } = "PNG compression filter preset (0 none, 5 best compression).";
        public string SettingsHelpScreenshotWebpCompression { get; set; } = "WebP compression level (0-6); higher compresses better but is slower.";
        public string SettingsHelpScreenshotJxlEffort { get; set; } = "JPEG XL encode effort (1-9); higher is slower but smaller.";
        public string SettingsHelpScreenshotAvifEncoder { get; set; } = "AV1 encoder used for AVIF screenshots.";
        public string SettingsHelpScreenshotTagColorspace { get; set; } = "Tag the screenshot with the correct color space when the format supports it.";
        public string SettingsHelpSubFontSize { get; set; } = "Subtitle font size.";
        public string SettingsHelpSubDelay { get; set; } = "Shift subtitles earlier or later, in seconds.";
        public string SettingsHelpSubFilterSdhHarder { get; set; } = "Deletes bracketed text even when it reads like dialogue. Some releases wrap entire lines that way, which needs this on; if brackets appear legitimately in the dialogue, it will take them too.";
        public string SettingsHelpSubFilterSdhEnclosures { get; set; } = "The characters treated as enclosing a sound description. The default, (),[],（）， is a round pair, a square pair and a full-width pair. Narrowing this avoids deleting brackets that are part of the dialogue.";
        public string SettingsHelpSubFilterSdh { get; set; } = "Removes the hearing-impaired cues from SDH subtitles, such as [knocking] or [music]. They are recognised by their brackets, and anyone who can hear finds them noise.";
        public string SettingsHelpSecondarySubAssOverride { get; set; } = "Whether the second track applies ASS styling. Match it to the main subtitle's setting so the two are handled the same way; otherwise they can look inconsistent.";
        public string SettingsHelpSubBitmapMaxSize { get; set; } = "Largest decoded size allowed for bitmap subtitles such as PGS and VobSub; 0 means no limit (the default). Lowering it stops huge graphics subtitles eating VRAM, at the cost of those subtitles not showing at all.";
        public string SettingsHelpSubAssPruneDelay { get; set; } = "How long off-screen ASS events are kept before being discarded, in seconds (-1 keeps them forever, the default). Keeping them makes scrolling smoother; complex effects then hold memory.";
        public string SettingsHelpSubAssJustify { get; set; } = "Justifies multi-line ASS subtitles instead of centring each line. Dialogue that was laid out with spaces looks better; effects subtitles that position with spaces can shift.";
        public string SettingsHelpSubMarginYOffset { get; set; } = "Moves subtitles up or down from where they normally sit (positive is upward). Use it to nudge them without changing the margins.";
        public string SettingsHelpSubGauss { get; set; } = "Blurs subtitle edges with a Gaussian (0-3; 0 is off). Softens the letterforms. Higher values get visibly fuzzy and harder to read.";
        public string SettingsHelpSubOutlineColor { get; set; } = "Colour of the outline around subtitle text, black by default. It is what separates the letters from a bright background. ASS subtitles carry their own styling and ignore this.";
        public string SettingsHelpSubSpacing { get; set; } = "Extra space between letters, positive or negative (default 0). A small positive value helps when a font sets them too tightly.";
        public string SettingsHelpSubScale { get; set; } = "Scales subtitles on top of whatever size the font already asks for (default 1). Use it when a release ships small text, or after moving to a bigger screen.";
        public string SettingsHelpSubShaper { get; set; } = "How the subtitle font turns characters into glyphs. Complex (the default) handles joined scripts such as Arabic and Devanagari; simple is faster but renders those wrongly. For Latin and CJK it makes no difference.";
        public string SettingsHelpSubForcedEventsOnly { get; set; } = "Within one track, show only the events marked forced - the ones translating foreign dialogue. Useful for watching a foreign film with the original audio.";
        public string SettingsHelpSubsFallbackForced { get; set; } = "What to do when the two rules above find nothing: no subtitles, forced ones only, or any subtitle at all.";
        public string SettingsHelpSubsWithMatchingAudio { get; set; } = "Only auto-select a subtitle whose language matches the audio. Forced only restricts this to forced tracks. Stops an English dub picking up English subtitles.";
        public string SettingsHelpSubsMatchOsLanguage { get; set; } = "When picking a subtitle track automatically, prefer the one matching the interface language. Saves picking by hand on releases with several tracks.";
        public string SettingsHelpSubFixTimingThreshold { get; set; } = "Two subtitles are only merged when they are closer than this many milliseconds (default 210). Lower it to be more conservative and only touch clear overlaps.";
        public string SettingsHelpSubFixTiming { get; set; } = "Repairs badly authored subtitles: entries that overlap or flash by too fast are adjusted until they are readable. Helpful for sloppy releases, harmless for clean ones.";
        public string SettingsHelpSubVisibility { get; set; } = "Master switch for subtitles. Turning it off still loads subtitle files, it just stops drawing them.";
        public string SettingsSubFilterSdhHarder { get; set; } = "Filter more aggressively";
        public string SettingsSubFilterSdhEnclosures { get; set; } = "Bracket characters";
        public string SettingsSubFilterSdh { get; set; } = "Filter SDH descriptions";
        public string SettingsSecondarySubAssOverride { get; set; } = "Second track ASS styling";
        public string SettingsSubBitmapMaxSize { get; set; } = "Bitmap subtitle size limit";
        public string SettingsSubAssPruneDelay { get; set; } = "ASS event retention";
        public string SettingsSubAssJustify { get; set; } = "Justify ASS subtitles";
        public string SettingsSubMarginYOffset { get; set; } = "Vertical offset";
        public string SettingsSubGauss { get; set; } = "Subtitle edge blur";
        public string SettingsSubOutlineColor { get; set; } = "Subtitle outline colour";
        public string SettingsSubSpacing { get; set; } = "Subtitle letter spacing";
        public string SettingsSubScale { get; set; } = "Subtitle scale";
        public string SettingsSubShaper { get; set; } = "Glyph shaping";
        public string SettingsSubForcedEventsOnly { get; set; } = "Forced events only";
        public string SettingsSubsFallbackForced { get; set; } = "Fall back to forced";
        public string SettingsSubsWithMatchingAudio { get; set; } = "Match the audio language";
        public string SettingsSubsMatchOsLanguage { get; set; } = "Prefer the interface language";
        public string SettingsSubFixTimingThreshold { get; set; } = "Merge threshold (ms)";
        public string SettingsSubFixTiming { get; set; } = "Fix subtitle timing";
        public string SettingsSubVisibility { get; set; } = "Show subtitles";
        public string SettingsSecondarySubVisibility { get; set; } = "Show the second track";
        public string SettingsHelpSecondarySubVisibility { get; set; } = "Master switch for the second subtitle track. The file has to carry one for the selected subtitle - common with bilingual releases.";
        public string SettingsSecondarySubDelay { get; set; } = "Second track delay (s)";
        public string SettingsHelpSecondarySubDelay { get; set; } = "Shifts only the second track's timing; positive delays it. Use it to line the two tracks up when they disagree.";
        public string SettingsSecondarySubPos { get; set; } = "Second track position (%)";
        public string SettingsHelpSecondarySubPos { get; set; } = "Vertical position of the second track, where 100 sits at the bottom. A value above the main subtitle keeps the two from overlapping.";
        public string SettingsSecondarySubScale { get; set; } = "Second track size";
        public string SettingsHelpSecondarySubScale { get; set; } = "Scale of the second track relative to the main one. 1 means the same size.";
        public string SettingsHelpSubPos { get; set; } = "Vertical subtitle position: 100 is the bottom edge, 0 the top edge.";
        public string SettingsHelpAudioLanguage { get; set; } = "Preferred language for audio tracks; Auto matches the system language.";
        public string SettingsHelpSubtitleLanguage { get; set; } = "Preferred language for subtitle tracks; Auto matches the system language.";
        public string SettingsHelpImageSubsVideoResolution { get; set; } = "Use the video resolution for image subtitles instead of the stored resolution.";
        public string SettingsHelpSubBackColor { get; set; } = "Subtitle background color (#AARRGGBB).";
        public string SettingsHelpSubBorderColor { get; set; } = "Subtitle outline/border color (#AARRGGBB).";
        public string SettingsHelpSubScaleSigns { get; set; } = "Scale symbols and signs in subtitles with the font.";
        public string SettingsHelpSubAssVideoAspectOverride { get; set; } = "Override the video aspect ratio reported to libass for ASS rendering.";
        public string SettingsHelpSubAuto { get; set; } = "Automatically load a matching external subtitle file next to the video.";
        public string SettingsHelpSubCodePage { get; set; } = "Character encoding of text subtitle files; Auto detects it.";
        public string SettingsHelpSubOutlineSize { get; set; } = "Thickness of the subtitle outline.";
        public string SettingsHelpSubShadowOffset { get; set; } = "Offset of the subtitle shadow, in pixels.";
        public string SettingsHelpSubBlur { get; set; } = "Blur applied to subtitles (0 disables).";
        public string SettingsHelpDeinterlace { get; set; } = "Deinterlace interlaced video: Auto detects, Yes always, No never.";
        public string SettingsHelpAspectRatio { get; set; } = "Force a display aspect ratio; Auto keeps the video's own ratio.";
        public string SettingsHelpCorrectDownscaling { get; set; } = "Use higher-quality color conversion when shrinking video.";
        public string SettingsHelpDither { get; set; } = "Dithering algorithm for color depth conversion.";
        public string SettingsHelpVideoRotate { get; set; } = "Rotate the video by 90-degree steps.";
        public string SettingsHelpVideoZoom { get; set; } = "Scales the whole picture. 0 is the original size; combine it with panning below to look at one part of the frame.";
        public string SettingsHelpVideoPanX { get; set; } = "Moves the picture sideways, as a fraction of its width. Only visible once zoomed in.";
        public string SettingsHelpVideoPanY { get; set; } = "Moves the picture up or down, as a fraction of its height. Only visible once zoomed in.";
        public string SettingsHelpVideoAlignX { get; set; } = "Which side the picture sits on when the window is wider than it. -1 left, 0 centred, 1 right.";
        public string SettingsHelpVideoAlignY { get; set; } = "Which side the picture sits on when the window is taller than it. -1 top, 0 centred, 1 bottom.";
        public string SettingsHelpDitherDepth { get; set; } = "Target bit depth for dithered output; Auto matches the video.";

        // ===== Settings: inline customize mode =====
        public string SettingsCustomize { get; set; } = "Customize";
        public string SettingsCustomizeHint { get; set; } = "Reorder by dragging, rename, edit the raw mpv value, hide or restore each settings entry.";
        public string CustomizeFieldName { get; set; } = "Name";
        public string CustomizeFieldDescription { get; set; } = "Description";
        public string CustomizeFieldDescriptionHint { get; set; } = "(leave empty to hide the description)";
        public string CustomizeFieldRaw { get; set; } = "Raw mpv value";
        public string CustomizeFieldRawHint { get; set; } = "raw mpv option value, e.g. d3d11va";
        public string CustomizeFieldRawKey { get; set; } = "Raw mpv key";
        public string CustomizeFieldRawKeyHint { get; set; } = "raw mpv option name, e.g. hwdec";
        /// <summary>
        /// Accessible name of the card's overflow (⋯) button. It must describe
        /// the menu that actually opens -- rename and hide/restore -- and not
        /// the delete glyph the button used to carry, or a screen reader
        /// announces a destructive action that the button does not perform.
        /// </summary>
        public string CustomizeMore { get; set; } = "More actions";

        /// <summary>Tooltip of the card's overflow (⋯) button.</summary>
        public string CustomizeMoreTip { get; set; } = "Rename, hide or restore this row";
        public string CustomizeHide { get; set; } = "Hide from the page (keeps the value)";
        public string CustomizeReset { get; set; } = "Restore default (clears customization and resets this entry)";

        // ===== Settings: add a custom option =====
        public string CustomizeAdd { get; set; } = "Add option";
        public string CustomizeAddHint { get; set; } = "Add a settings row backed by any mpv option.";
        public string CustomizeAddKind { get; set; } = "Control type";
        public string CustomizeKindText { get; set; } = "Text box";
        public string CustomizeKindChoice { get; set; } = "Dropdown";
        public string CustomizeKindBoolean { get; set; } = "Switch (yes/no)";
        public string CustomizeAddCategory { get; set; } = "Category";
        public string CustomizeAddLabelHint { get; set; } = "shown in the list; defaults to the mpv key";
        public string CustomizeAddChoices { get; set; } = "Dropdown values";
        public string CustomizeAddChoicesHint { get; set; } = "comma separated, e.g. yes,no,auto";

        // ===== Settings: sidebar customization =====
        public string CustomizeMoveUp { get; set; } = "Move up";
        public string CustomizeMoveDown { get; set; } = "Move down";
        public string CustomizeHideCategory { get; set; } = "Hide this category";
        public string CustomizeHideSection { get; set; } = "Hide this section";

        /// <summary>
        /// The folder's hide entry once the folder is hidden. One menu slot
        /// covers both directions, so a hidden folder always offers a way back.
        /// </summary>
        public string CustomizeUnhideSection { get; set; } = "Show this folder again";

        /// <summary>Tooltip of the folder header's overflow (⋯) button.</summary>
        public string CustomizeSectionMoreTip { get; set; } = "Rename, move or hide this section";
        public string CustomizeRestoreCategories { get; set; } = "Restore hidden categories";

        /// <summary>
        /// The customize toolbar's first structural gesture: a grouping bar that
        /// lives only in the card pane and never grows a sidebar node.
        /// </summary>
        public string CustomizeNewColumn { get; set; } = "New column";

        /// <summary>Body of the create-column dialog, and the button's tooltip.</summary>
        public string CustomizeNewColumnHint { get; set; } = "Groups cards here only; the sidebar does not grow a node for it.";

        /// <summary>
        /// The customize toolbar's second structural gesture: a real 2nd-level
        /// folder, which appears both in the card pane and in the sidebar.
        /// </summary>
        public string CustomizeNewSubmenu { get; set; } = "New submenu";

        /// <summary>Body of the create-folder dialog, and the button's tooltip.</summary>
        public string CustomizeNewSubmenuHint { get; set; } = "Creates a folder shown here and in the sidebar; cards can then be dragged into it.";

        /// <summary>
        /// Entry that brings a hidden row back. One menu slot covers both
        /// directions, so this is the caption that slot takes once the row is
        /// hidden.
        /// </summary>
        public string CustomizeUnhide { get; set; } = "Show this row again";

        /// <summary>The customize toolbar's switch that lists the rows the user hid.</summary>
        public string CustomizeShowHidden { get; set; } = "Show hidden";

        /// <summary>Tooltip of the "show hidden" switch.</summary>
        public string CustomizeShowHiddenHint { get; set; } = "Lists the rows you hid, faded, so they can be brought back.";

        /// <summary>Shown under a folder that holds no row yet.</summary>
        public string CustomizeEmptySection { get; set; } = "Empty folder — drag a card here";

        /// <summary>Removes a folder the user created.</summary>
        public string CustomizeDeleteSection { get; set; } = "Delete this folder";

        /// <summary>Tooltip of the per-row "move into folder" button.</summary>
        public string CustomizeMoveToSection { get; set; } = "Move into a folder";

        // ===== Settings: rename (built-in and user-created entries) =====

        /// <summary>Title of the rename dialog.</summary>
        public string CustomizeRename { get; set; } = "Rename";

        /// <summary>Placeholder of the rename box.</summary>
        public string CustomizeRenamePlaceholder { get; set; } = "leave empty to restore the built-in name";

        /// <summary>Placeholder of the description box in the rename dialog.</summary>
        public string CustomizeRenameDescriptionPlaceholder { get; set; } = "optional single-line note";

        /// <summary>Explains the scope choice for a built-in (localized) entry.</summary>
        public string CustomizeRenameHint { get; set; } = "Built-in names come from the language files, so this is stored as your own override. Leaving the name empty restores the built-in one.";

        /// <summary>Hint shown when renaming a folder the user created.</summary>
        public string CustomizeRenameFolderHint { get; set; } = "This folder is yours, so the name is stored as content and applies in every language.";

        /// <summary>Header of the scope switch.</summary>
        public string CustomizeScope { get; set; } = "Applies to";

        /// <summary>Scope: only the language in use right now.</summary>
        public string CustomizeScopeCurrent { get; set; } = "This language";

        /// <summary>Scope: every language.</summary>
        public string CustomizeScopeAll { get; set; } = "All languages";

        /// <summary>Field: raw mpv option name.</summary>
        public string CustomizeFieldMpvKey { get; set; } = "mpv option";

        /// <summary>Placeholder for the mpv option name.</summary>
        public string CustomizeFieldMpvKeyPlaceholder { get; set; } = "e.g. hwdec";

        /// <summary>Field: default value.</summary>
        public string CustomizeFieldDefault { get; set; } = "Default value";

        /// <summary>Field: dropdown choices.</summary>
        public string CustomizeFieldChoices { get; set; } = "Dropdown values";

        /// <summary>Validation: the mpv option name is required.</summary>
        public string CustomizeErrorKeyRequired { get; set; } = "Enter the mpv option name.";

        /// <summary>Validation: the mpv option name has illegal characters.</summary>
        public string CustomizeErrorKeyInvalid { get; set; } = "An mpv option name may only contain letters, digits, '-', '_' and '.'.";

        /// <summary>Validation: that mpv option is already bound by another row.</summary>
        public string CustomizeErrorKeyDuplicate { get; set; } = "Another row already edits this mpv option.";

        /// <summary>Validation: the label is too long.</summary>
        public string CustomizeErrorLabelTooLong { get; set; } = "The name is too long (max {0} characters).";

        /// <summary>Validation: the description is too long.</summary>
        public string CustomizeErrorDescriptionTooLong { get; set; } = "The description is too long (max {0} characters).";

        /// <summary>Validation: another entry (row, folder or category) shows that name.</summary>
        public string CustomizeErrorNameTaken { get; set; } = "Another entry is already called “{0}”.";

        /// <summary>Validation: a dropdown needs at least two values.</summary>
        public string CustomizeErrorChoicesTooFew { get; set; } = "A dropdown needs at least two values, separated by commas.";

        /// <summary>Validation: the default value is not one of the dropdown values.</summary>
        public string CustomizeErrorDefaultNotInChoices { get; set; } = "The default must be one of the dropdown values.";

        /// <summary>Validation: a boolean default must be yes or no.</summary>
        public string CustomizeErrorBooleanDefault { get; set; } = "A switch default must be yes or no.";

        /// <summary>Validation: a numeric default is malformed.</summary>
        public string CustomizeErrorNumberDefault { get; set; } = "The default must be a number.";

        /// <summary>
        /// Settable property lookup, built once for the one AppLang instance.
        ///
        /// The language file has ~1400 keys and this class has ~2500 string
        /// properties, so a per-key <see cref="Type.GetProperty(string)"/> is
        /// ~1400 metadata scans over a 2500-member table — and it ran on every
        /// switch and every startup. One pass over the property list turns each
        /// key into a dictionary hit.
        /// </summary>
        /// <remarks>
        /// Lazily built and instance-held rather than cached per type: only one
        /// AppLang exists per process, and keeping the annotation on a direct
        /// <c>GetType().GetProperties()</c> call here is what lets the trimmer
        /// see that these very properties are read by reflection.
        /// </remarks>
        private Dictionary<string, PropertyInfo>? _writableProperties;

        private Dictionary<string, PropertyInfo> WritablePropertyMap() =>
            _writableProperties ??= BuildPropertyMap(GetType());

        private static Dictionary<string, PropertyInfo> BuildPropertyMap(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type)
        {
            var map = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                map.TryAdd(p.Name, p);
            }
            return map;
        }

        /// <summary>
        /// Applies a flat { PropertyName: "value" } object to the settable
        /// properties. Anything the object does not mention keeps its current
        /// value, except the UI16 bilingual group captions restored below.
        /// </summary>
        /// <remarks>
        /// Callers pass an element they already parsed so the language file is
        /// read and parsed once even though two consumers want it. Pass
        /// <see cref="JsonValueKind.Undefined"/> when the file could not be
        /// read; this then does nothing and defaults stand.
        ///
        /// Before overlay, only the ShellGroup and ShellDetailGroup captions
        /// return to their English defaults. The seven language files that
        /// omit those bilingual keys therefore show English even after a switch
        /// from zh-CN, and no other property is reset or exempted from applying.
        /// </remarks>
        internal void ApplyJson(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            RestoreSettingsGroupFallback();
            RestoreSettingsDetailGroupFallback();
            RestoreUi18GroupFallback();
        RestoreUi19Fallback();
            RestoreUi20GroupFallback();
            RestoreUi21GroupFallback();
            RestoreUi22GroupFallback();
            RestoreUi25Fallback();
            RestoreUi26Fallback();
            RestoreUi28Fallback();
            var sampleDefaults = new AppLang();
            PageHelpLanguage = sampleDefaults.PageHelpLanguage;
            PageHelpAssociations = sampleDefaults.PageHelpAssociations;
            PageHelpShell = sampleDefaults.PageHelpShell;
            PageHelpConfig = sampleDefaults.PageHelpConfig;
            PageHelpTroubleshooting = sampleDefaults.PageHelpTroubleshooting;
            PageHelpPreview = sampleDefaults.PageHelpPreview;
            PageHelpControls = sampleDefaults.PageHelpControls;
            PageHelpWindow = sampleDefaults.PageHelpWindow;
            PageHelpOsd = sampleDefaults.PageHelpOsd;
            PageHelpRepeat = sampleDefaults.PageHelpRepeat;
            PageHelpSeeking = sampleDefaults.PageHelpSeeking;
            PageHelpQueue = sampleDefaults.PageHelpQueue;
            PageHelpHistory = sampleDefaults.PageHelpHistory;
            PageHelpTracks = sampleDefaults.PageHelpTracks;
            PageHelpDecode = sampleDefaults.PageHelpDecode;
            PageHelpOutput = sampleDefaults.PageHelpOutput;
            PageHelpPicture = sampleDefaults.PageHelpPicture;
            PageHelpHDR = sampleDefaults.PageHelpHDR;
            PageHelpNvidia = sampleDefaults.PageHelpNvidia;
            PageHelpMotion = sampleDefaults.PageHelpMotion;
            PageHelpScreenshot = sampleDefaults.PageHelpScreenshot;
            PageHelpEncode = sampleDefaults.PageHelpEncode;
            PageHelpSound = sampleDefaults.PageHelpSound;
            PageHelpGain = sampleDefaults.PageHelpGain;
            PageHelpExternal = sampleDefaults.PageHelpExternal;
            PageHelpSync = sampleDefaults.PageHelpSync;
            PageHelpSubStyle = sampleDefaults.PageHelpSubStyle;
            PageHelpSubTiming = sampleDefaults.PageHelpSubTiming;
            PageHelpBitmap = sampleDefaults.PageHelpBitmap;
            PageHelpMusic = sampleDefaults.PageHelpMusic;
            PageHelpCover = sampleDefaults.PageHelpCover;
            PageHelpConnection = sampleDefaults.PageHelpConnection;
            PageHelpBuffer = sampleDefaults.PageHelpBuffer;
            PageHelpNetwork = sampleDefaults.PageHelpNetwork;
            PageHelpKeys = sampleDefaults.PageHelpKeys;
            PageHelpPointer = sampleDefaults.PageHelpPointer;
            PageHelpUpdates = sampleDefaults.PageHelpUpdates;
            BrowseApp = sampleDefaults.BrowseApp;
            BrowseAppHint = sampleDefaults.BrowseAppHint;
            BrowseAssociations = sampleDefaults.BrowseAssociations;
            BrowseAssociationsHint = sampleDefaults.BrowseAssociationsHint;
            BrowseSystem = sampleDefaults.BrowseSystem;
            BrowseSystemHint = sampleDefaults.BrowseSystemHint;
            BrowseConfig = sampleDefaults.BrowseConfig;
            BrowseConfigHint = sampleDefaults.BrowseConfigHint;
            BrowseDiagnostics = sampleDefaults.BrowseDiagnostics;
            BrowseDiagnosticsHint = sampleDefaults.BrowseDiagnosticsHint;
            BrowseTheme = sampleDefaults.BrowseTheme;
            BrowseThemeHint = sampleDefaults.BrowseThemeHint;
            BrowseControls = sampleDefaults.BrowseControls;
            BrowseControlsHint = sampleDefaults.BrowseControlsHint;
            BrowseWindow = sampleDefaults.BrowseWindow;
            BrowseWindowHint = sampleDefaults.BrowseWindowHint;
            BrowseFullscreen = sampleDefaults.BrowseFullscreen;
            BrowseFullscreenHint = sampleDefaults.BrowseFullscreenHint;
            BrowseOsd = sampleDefaults.BrowseOsd;
            BrowseOsdHint = sampleDefaults.BrowseOsdHint;
            BrowseBehavior = sampleDefaults.BrowseBehavior;
            BrowseBehaviorHint = sampleDefaults.BrowseBehaviorHint;
            BrowseQueue = sampleDefaults.BrowseQueue;
            BrowseQueueHint = sampleDefaults.BrowseQueueHint;
            BrowseHistory = sampleDefaults.BrowseHistory;
            BrowseHistoryHint = sampleDefaults.BrowseHistoryHint;
            BrowseChapters = sampleDefaults.BrowseChapters;
            BrowseChaptersHint = sampleDefaults.BrowseChaptersHint;
            BrowseOutput = sampleDefaults.BrowseOutput;
            BrowseOutputHint = sampleDefaults.BrowseOutputHint;
            BrowseScreenshot = sampleDefaults.BrowseScreenshot;
            BrowseScreenshotHint = sampleDefaults.BrowseScreenshotHint;
            BrowseChannels = sampleDefaults.BrowseChannels;
            BrowseChannelsHint = sampleDefaults.BrowseChannelsHint;
            BrowseAudioSync = sampleDefaults.BrowseAudioSync;
            BrowseAudioSyncHint = sampleDefaults.BrowseAudioSyncHint;
            BrowsePosition = sampleDefaults.BrowsePosition;
            BrowsePositionHint = sampleDefaults.BrowsePositionHint;
            BrowseTiming = sampleDefaults.BrowseTiming;
            BrowseTimingHint = sampleDefaults.BrowseTimingHint;
            BrowseInfo = sampleDefaults.BrowseInfo;
            BrowseInfoHint = sampleDefaults.BrowseInfoHint;
            BrowseRecognition = sampleDefaults.BrowseRecognition;
            BrowseRecognitionHint = sampleDefaults.BrowseRecognitionHint;
            BrowseCover = sampleDefaults.BrowseCover;
            BrowseCoverHint = sampleDefaults.BrowseCoverHint;
            BrowseKeyboard = sampleDefaults.BrowseKeyboard;
            BrowseKeyboardHint = sampleDefaults.BrowseKeyboardHint;
            BrowseMouse = sampleDefaults.BrowseMouse;
            BrowseMouseHint = sampleDefaults.BrowseMouseHint;
            BrowseTouch = sampleDefaults.BrowseTouch;
            BrowseTouchHint = sampleDefaults.BrowseTouchHint;
            BrowseBindings = sampleDefaults.BrowseBindings;
            BrowseBindingsHint = sampleDefaults.BrowseBindingsHint;
            BrowseUpdates = sampleDefaults.BrowseUpdates;
            BrowseUpdatesHint = sampleDefaults.BrowseUpdatesHint;
            QuickPin = sampleDefaults.QuickPin;
            QuickUnpin = sampleDefaults.QuickUnpin;
            QuickEffects = sampleDefaults.QuickEffects;
            QuickScope = sampleDefaults.QuickScope;
            QuickGlobal = sampleDefaults.QuickGlobal;
            QuickReadError = sampleDefaults.QuickReadError;
            QuickWriteError = sampleDefaults.QuickWriteError;
            QuickMainSub = sampleDefaults.QuickMainSub;
            QuickSecondSub = sampleDefaults.QuickSecondSub;
            QuickResetPosition = sampleDefaults.QuickResetPosition;
            QuickNoRuntime = sampleDefaults.QuickNoRuntime;
            QuickNoCore = sampleDefaults.QuickNoCore;
            QuickDevice = sampleDefaults.QuickDevice;
            QuickNoIni = sampleDefaults.QuickNoIni;
            QuickRetry = sampleDefaults.QuickRetry;
            QuickRife = sampleDefaults.QuickRife;
            QuickEditDefaults = sampleDefaults.QuickEditDefaults;
            QuickFile = sampleDefaults.QuickFile;
            QuickBack = sampleDefaults.QuickBack;
            QuickReset = sampleDefaults.QuickReset;
            QuickFilterScope = sampleDefaults.QuickFilterScope;
            QuickFilterFailed = sampleDefaults.QuickFilterFailed;
            QuickShaderFailed = sampleDefaults.QuickShaderFailed;
            QuickShaderEmpty = sampleDefaults.QuickShaderEmpty;
            QuickShaderUnknown = sampleDefaults.QuickShaderUnknown;
            QuickShaderManage = sampleDefaults.QuickShaderManage;
            QuickCompareHold = sampleDefaults.QuickCompareHold;
            QuickCompareHoldHint = sampleDefaults.QuickCompareHoldHint;
            QuickCompareHolding = sampleDefaults.QuickCompareHolding;
            QuickPresetsTitle = sampleDefaults.QuickPresetsTitle;
            QuickPresetNone = sampleDefaults.QuickPresetNone;
            QuickPresetNamePlaceholder = sampleDefaults.QuickPresetNamePlaceholder;
            QuickPresetSave = sampleDefaults.QuickPresetSave;
            QuickPresetCopy = sampleDefaults.QuickPresetCopy;
            QuickPresetRename = sampleDefaults.QuickPresetRename;
            QuickPresetDelete = sampleDefaults.QuickPresetDelete;
            QuickPresetExport = sampleDefaults.QuickPresetExport;
            QuickPresetSaved = sampleDefaults.QuickPresetSaved;
            QuickPresetDeleted = sampleDefaults.QuickPresetDeleted;
            QuickPresetErrorName = sampleDefaults.QuickPresetErrorName;
            QuickPresetErrorLimit = sampleDefaults.QuickPresetErrorLimit;
            QuickPresetErrorRead = sampleDefaults.QuickPresetErrorRead;
            QuickPresetErrorStorage = sampleDefaults.QuickPresetErrorStorage;
            QuickPresetErrorSelect = sampleDefaults.QuickPresetErrorSelect;
            QuickPresetApplied = sampleDefaults.QuickPresetApplied;
            QuickPresetAppliedWithMissing = sampleDefaults.QuickPresetAppliedWithMissing;
            QuickPresetErrorApply = sampleDefaults.QuickPresetErrorApply;
            QuickPresetConfirmDeleteFormat = sampleDefaults.QuickPresetConfirmDeleteFormat;
            QuickPresetExported = sampleDefaults.QuickPresetExported;
            QuickPresetExportFailed = sampleDefaults.QuickPresetExportFailed;
            SceneMenuManagementGroup = sampleDefaults.SceneMenuManagementGroup;
            SceneMenuEditEntryLabel = sampleDefaults.SceneMenuEditEntryLabel;
            SceneMenuEditEntryHelp = sampleDefaults.SceneMenuEditEntryHelp;
            SceneMenuEditorsHelp = sampleDefaults.SceneMenuEditorsHelp;
            SceneMenuEditMenuBar = sampleDefaults.SceneMenuEditMenuBar;
            SceneMenuChapters = sampleDefaults.SceneMenuChapters;
            SceneMenuSeek = sampleDefaults.SceneMenuSeek;
            SceneMenuBack5 = sampleDefaults.SceneMenuBack5;
            SceneMenuForward5 = sampleDefaults.SceneMenuForward5;
            SceneMenuBack30 = sampleDefaults.SceneMenuBack30;
            SceneMenuForward30 = sampleDefaults.SceneMenuForward30;
            SceneMenuRotate = sampleDefaults.SceneMenuRotate;
            SceneMenuDelayDown = sampleDefaults.SceneMenuDelayDown;
            SceneMenuDelayUp = sampleDefaults.SceneMenuDelayUp;
            SceneMenuDelayReset = sampleDefaults.SceneMenuDelayReset;
            SceneMenuStatistics = sampleDefaults.SceneMenuStatistics;
            SceneMenuConsole = sampleDefaults.SceneMenuConsole;
            SceneMenuMoreTools = sampleDefaults.SceneMenuMoreTools;
            SceneMenuPlayNext = sampleDefaults.SceneMenuPlayNext;
            SceneMenuAddToPlaylist = sampleDefaults.SceneMenuAddToPlaylist;
            SceneMenuAlbumCover = sampleDefaults.SceneMenuAlbumCover;
            SceneMenuMusicSettings = sampleDefaults.SceneMenuMusicSettings;
            SceneMenuOpenAlbum = sampleDefaults.SceneMenuOpenAlbum;
            SceneMenuOpenArtist = sampleDefaults.SceneMenuOpenArtist;
            SceneMenuRefreshFolder = sampleDefaults.SceneMenuRefreshFolder;
            SceneMenuRefreshSource = sampleDefaults.SceneMenuRefreshSource;
            SceneMenuSubtitleTracks = sampleDefaults.SceneMenuSubtitleTracks;
            SceneMenuTrackFallback = sampleDefaults.SceneMenuTrackFallback;
            SceneMenuLocalFileOnly = sampleDefaults.SceneMenuLocalFileOnly;
            SceneMenuMissingFile = sampleDefaults.SceneMenuMissingFile;
            SceneMenuNoActiveMedia = sampleDefaults.SceneMenuNoActiveMedia;
            SceneMenuCurrentItem = sampleDefaults.SceneMenuCurrentItem;
            SceneMenuMove = sampleDefaults.SceneMenuMove;
            SceneMenuUnavailable = sampleDefaults.SceneMenuUnavailable;
            BarVideo = sampleDefaults.BarVideo;
            BarMusic = sampleDefaults.BarMusic;
            BarFollowVideo = sampleDefaults.BarFollowVideo;
            BarLayout = sampleDefaults.BarLayout;
            BarDisplay = sampleDefaults.BarDisplay;
            BarLeft = sampleDefaults.BarLeft;
            BarRight = sampleDefaults.BarRight;
            BarHidden = sampleDefaults.BarHidden;
            BarUp = sampleDefaults.BarUp;
            BarDown = sampleDefaults.BarDown;
            BarDrag = sampleDefaults.BarDrag;
            BarDefault = sampleDefaults.BarDefault;
            BarAutoHide = sampleDefaults.BarAutoHide;
            BarDelay = sampleDefaults.BarDelay;
            BarRemaining = sampleDefaults.BarRemaining;
            BarPreview = sampleDefaults.BarPreview;
            BarPreviewOff = sampleDefaults.BarPreviewOff;
            BarChapters = sampleDefaults.BarChapters;
            BarBuffer = sampleDefaults.BarBuffer;
            BarAB = sampleDefaults.BarAB;
            BarBackground = sampleDefaults.BarBackground;
            BarAutomatic = sampleDefaults.BarAutomatic;
            BarSolid = sampleDefaults.BarSolid;
            BarGradient = sampleDefaults.BarGradient;
            BarOpacity = sampleDefaults.BarOpacity;
            BarWidth = sampleDefaults.BarWidth;
            BarNormal = sampleDefaults.BarNormal;
            BarNarrow = sampleDefaults.BarNarrow;
            BarError = sampleDefaults.BarError;
            BarStyle = sampleDefaults.BarStyle;
            BarFollow = sampleDefaults.BarFollow;
            QueueWiden = sampleDefaults.QueueWiden;
            QueueFloat = sampleDefaults.QueueFloat;
            QueueNoRoom = sampleDefaults.QueueNoRoom;
            ListNewName = sampleDefaults.ListNewName;
            ListCreateAction = sampleDefaults.ListCreateAction;
            ListNameMissing = sampleDefaults.ListNameMissing;
            ListNameIllegal = sampleDefaults.ListNameIllegal;
            ListWriteFailed = sampleDefaults.ListWriteFailed;
            LibraryHomeRecentWatched = sampleDefaults.LibraryHomeRecentWatched;
            LibraryHomeRecentListened = sampleDefaults.LibraryHomeRecentListened;
            BrowseHomeNavigation = sampleDefaults.BrowseHomeNavigation;
            BrowseHomeNavigationHint = sampleDefaults.BrowseHomeNavigationHint;
            PageHelpHomeNavigation = sampleDefaults.PageHelpHomeNavigation;
            HomeSettingsSectionsTitle = sampleDefaults.HomeSettingsSectionsTitle;
            HomeSettingsVisible = sampleDefaults.HomeSettingsVisible;
            HomeSettingsRows = sampleDefaults.HomeSettingsRows;
            HomeSettingsRowsAll = sampleDefaults.HomeSettingsRowsAll;
            HomeSettingsRowFormat = sampleDefaults.HomeSettingsRowFormat;
            HomeSettingsRowsFormat = sampleDefaults.HomeSettingsRowsFormat;
            HomeSettingsSource = sampleDefaults.HomeSettingsSource;
            HomeSettingsSourceLocal = sampleDefaults.HomeSettingsSourceLocal;
            HomeSettingsSourceAll = sampleDefaults.HomeSettingsSourceAll;
            HomeSettingsSourceMissing = sampleDefaults.HomeSettingsSourceMissing;
            HomeSettingsMoveUp = sampleDefaults.HomeSettingsMoveUp;
            HomeSettingsMoveDown = sampleDefaults.HomeSettingsMoveDown;
            HomeSettingsQuickActionsTitle = sampleDefaults.HomeSettingsQuickActionsTitle;
            HomeSettingsQuickActionsNote = sampleDefaults.HomeSettingsQuickActionsNote;
            HomeSettingsNavigationTitle = sampleDefaults.HomeSettingsNavigationTitle;
            HomeSettingsNavigationNote = sampleDefaults.HomeSettingsNavigationNote;
            HomeSettingsHomeRequired = sampleDefaults.HomeSettingsHomeRequired;
            HomeSettingsRestoreDefaults = sampleDefaults.HomeSettingsRestoreDefaults;
            SectionDescLibraryFolders = sampleDefaults.SectionDescLibraryFolders;
            SettingsLibraryFoldersNone = sampleDefaults.SettingsLibraryFoldersNone;
            SettingsHelpVideoLibraryFolders = sampleDefaults.SettingsHelpVideoLibraryFolders;
            SettingsHelpMusicLibraryFolders = sampleDefaults.SettingsHelpMusicLibraryFolders;
            LibraryFolderAddFailed = sampleDefaults.LibraryFolderAddFailed;
            ComponentSourceInvalid = sampleDefaults.ComponentSourceInvalid;
            ComponentRemovePrompt = sampleDefaults.ComponentRemovePrompt;
            ComponentsFind = sampleDefaults.ComponentsFind;
            ComponentsAvailableGroup = sampleDefaults.ComponentsAvailableGroup;
            ComponentsNoMatch = sampleDefaults.ComponentsNoMatch;
            LibraryFoldersHelp = sampleDefaults.LibraryFoldersHelp;
            RestoreUi32Fallback();
            var map = WritablePropertyMap();
            foreach (var prop in root.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String) continue;
                if (!map.TryGetValue(prop.Name, out var p)) continue;

                // Per-key guard, not one guard around the loop. A single
                // property that refuses its value (a read-only override, a
                // setter that validates) used to abort the whole pass: every
                // later key kept its English default, and because the outer
                // catch was silent the symptom was simply "the app is in
                // English now" with nothing in the log to explain it.
                try
                {
                    p.SetValue(this, prop.Value.GetString());
                }
                catch (Exception ex)
                {
                    LogManager.GetLogger("AppLang").Warn(
                        ex, "language key not applied: {0}", prop.Name);
                }
            }
        }

        /// <summary>Loads string values from a JSON file ({ PropertyName: "value" }). Missing keys keep defaults.</summary>
        public void LoadFromJson(string path) => ApplyJson(LanguageFile.ReadRoot(path));

        // ===== Customize mode shell =====
        // The customize mode owns its own vocabulary: a draft boundary,
        // a folder tree, and prompts for the things it can add.
        public string ApplyAndExit
        {
            get => CustomizeStrings.Get(nameof(ApplyAndExit)) ?? _fallback_ApplyAndExit;
            set => _fallback_ApplyAndExit = value;
        }

        private string _fallback_ApplyAndExit = "Apply & exit";

        public string CustomizeUndoTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeUndoTip)) ?? _fallback_CustomizeUndoTip;
            set => _fallback_CustomizeUndoTip = value;
        }

        private string _fallback_CustomizeUndoTip = "Undo the last change";

        public string CustomizeRedoTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeRedoTip)) ?? _fallback_CustomizeRedoTip;
            set => _fallback_CustomizeRedoTip = value;
        }

        private string _fallback_CustomizeRedoTip = "Redo the change you just undid";

        public string CustomizeDirtyNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeDirtyNotice)) ?? _fallback_CustomizeDirtyNotice;
            set => _fallback_CustomizeDirtyNotice = value;
        }

        private string _fallback_CustomizeDirtyNotice = "You have unsaved changes. Apply them before leaving, or discard them.";

        public string CustomizeSavedNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeSavedNotice)) ?? _fallback_CustomizeSavedNotice;
            set => _fallback_CustomizeSavedNotice = value;
        }

        private string _fallback_CustomizeSavedNotice = "Changes applied.";

        public string CustomizeDiscardedNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeDiscardedNotice)) ?? _fallback_CustomizeDiscardedNotice;
            set => _fallback_CustomizeDiscardedNotice = value;
        }

        private string _fallback_CustomizeDiscardedNotice = "Changes discarded.";

        public string CustomizeExitTitle
        {
            get => CustomizeStrings.Get(nameof(CustomizeExitTitle)) ?? _fallback_CustomizeExitTitle;
            set => _fallback_CustomizeExitTitle = value;
        }

        private string _fallback_CustomizeExitTitle = "Leave customize mode?";

        public string CustomizeExitBody
        {
            get => CustomizeStrings.Get(nameof(CustomizeExitBody)) ?? _fallback_CustomizeExitBody;
            set => _fallback_CustomizeExitBody = value;
        }

        private string _fallback_CustomizeExitBody = "You have changes that have not been applied. Leaving now keeps them unapplied until you save.";

        public string CustomizeExitApply
        {
            get => CustomizeStrings.Get(nameof(CustomizeExitApply)) ?? _fallback_CustomizeExitApply;
            set => _fallback_CustomizeExitApply = value;
        }

        private string _fallback_CustomizeExitApply = "Apply and exit";

        public string CustomizeExitDiscard
        {
            get => CustomizeStrings.Get(nameof(CustomizeExitDiscard)) ?? _fallback_CustomizeExitDiscard;
            set => _fallback_CustomizeExitDiscard = value;
        }

        private string _fallback_CustomizeExitDiscard = "Discard and exit";

        public string CustomizeReadOnlyNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeReadOnlyNotice)) ?? _fallback_CustomizeReadOnlyNotice;
            set => _fallback_CustomizeReadOnlyNotice = value;
        }

        private string _fallback_CustomizeReadOnlyNotice = "This view only changes how the settings page looks on this device. It never changes an option's value.";

        public string CustomizeScopeBannerTitle
        {
            get => CustomizeStrings.Get(nameof(CustomizeScopeBannerTitle)) ?? _fallback_CustomizeScopeBannerTitle;
            set => _fallback_CustomizeScopeBannerTitle = value;
        }

        private string _fallback_CustomizeScopeBannerTitle = "Local layout only";

        public string CustomizeScopeLanguageNote
        {
            get => CustomizeStrings.Get(nameof(CustomizeScopeLanguageNote)) ?? _fallback_CustomizeScopeLanguageNote;
            set => _fallback_CustomizeScopeLanguageNote = value;
        }

        private string _fallback_CustomizeScopeLanguageNote = "Renames are saved for the current language unless you choose “all languages”.";

        public string CustomizeAddTopLevel
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddTopLevel)) ?? _fallback_CustomizeAddTopLevel;
            set => _fallback_CustomizeAddTopLevel = value;
        }

        private string _fallback_CustomizeAddTopLevel = "Add category";

        public string CustomizeAddTopLevelHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddTopLevelHint)) ?? _fallback_CustomizeAddTopLevelHint;
            set => _fallback_CustomizeAddTopLevelHint = value;
        }

        private string _fallback_CustomizeAddTopLevelHint = "Add a group to the sidebar, or define a new option.";

        public string CustomizeAddIconOption
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddIconOption)) ?? _fallback_CustomizeAddIconOption;
            set => _fallback_CustomizeAddIconOption = value;
        }

        private string _fallback_CustomizeAddIconOption = "Add a new option…";

        public string CustomizeAddIconOptionHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddIconOptionHint)) ?? _fallback_CustomizeAddIconOptionHint;
            set => _fallback_CustomizeAddIconOptionHint = value;
        }

        private string _fallback_CustomizeAddIconOptionHint = "Define a setting row backed by any mpv option.";

        public string CustomizeAddFolderOption
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddFolderOption)) ?? _fallback_CustomizeAddFolderOption;
            set => _fallback_CustomizeAddFolderOption = value;
        }

        private string _fallback_CustomizeAddFolderOption = "Add a folder";

        public string CustomizeAddFolderOptionHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddFolderOptionHint)) ?? _fallback_CustomizeAddFolderOptionHint;
            set => _fallback_CustomizeAddFolderOptionHint = value;
        }

        private string _fallback_CustomizeAddFolderOptionHint = "Create a folder inside the selected category.";

        public string CustomizeAddCategoryOption
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddCategoryOption)) ?? _fallback_CustomizeAddCategoryOption;
            set => _fallback_CustomizeAddCategoryOption = value;
        }

        private string _fallback_CustomizeAddCategoryOption = "Add a sidebar category…";

        public string CustomizeAddCategoryOptionHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeAddCategoryOptionHint)) ?? _fallback_CustomizeAddCategoryOptionHint;
            set => _fallback_CustomizeAddCategoryOptionHint = value;
        }

        private string _fallback_CustomizeAddCategoryOptionHint = "Create a new top-level category for the sidebar.";

        public string CustomizeNewCategory
        {
            get => CustomizeStrings.Get(nameof(CustomizeNewCategory)) ?? _fallback_CustomizeNewCategory;
            set => _fallback_CustomizeNewCategory = value;
        }

        private string _fallback_CustomizeNewCategory = "New category";

        public string CustomizeNewCategoryHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeNewCategoryHint)) ?? _fallback_CustomizeNewCategoryHint;
            set => _fallback_CustomizeNewCategoryHint = value;
        }

        private string _fallback_CustomizeNewCategoryHint = "The category appears in the sidebar and can hold cards and folders.";

        public string CustomizeNewCategoryIcon
        {
            get => CustomizeStrings.Get(nameof(CustomizeNewCategoryIcon)) ?? _fallback_CustomizeNewCategoryIcon;
            set => _fallback_CustomizeNewCategoryIcon = value;
        }

        private string _fallback_CustomizeNewCategoryIcon = "Icon";

        public string CustomizeDragHandleTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeDragHandleTip)) ?? _fallback_CustomizeDragHandleTip;
            set => _fallback_CustomizeDragHandleTip = value;
        }

        private string _fallback_CustomizeDragHandleTip = "Drag to reorder";

        public string CustomizeUnfiledHeader
        {
            get => CustomizeStrings.Get(nameof(CustomizeUnfiledHeader)) ?? _fallback_CustomizeUnfiledHeader;
            set => _fallback_CustomizeUnfiledHeader = value;
        }

        private string _fallback_CustomizeUnfiledHeader = "Not in any folder";

        public string CustomizeUnfiledHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeUnfiledHint)) ?? _fallback_CustomizeUnfiledHint;
            set => _fallback_CustomizeUnfiledHint = value;
        }

        private string _fallback_CustomizeUnfiledHint = "These cards are outside every folder. Drag one up into a folder to file it.";

        public string CustomizeSectionHeader
        {
            get => CustomizeStrings.Get(nameof(CustomizeSectionHeader)) ?? _fallback_CustomizeSectionHeader;
            set => _fallback_CustomizeSectionHeader = value;
        }

        private string _fallback_CustomizeSectionHeader = "In this folder";

        public string CustomizeSectionHeaderHint
        {
            get => CustomizeStrings.Get(nameof(CustomizeSectionHeaderHint)) ?? _fallback_CustomizeSectionHeaderHint;
            set => _fallback_CustomizeSectionHeaderHint = value;
        }

        private string _fallback_CustomizeSectionHeaderHint = "Cards filed in this folder.";

        public string CustomizeCollapseSidebarTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeCollapseSidebarTip)) ?? _fallback_CustomizeCollapseSidebarTip;
            set => _fallback_CustomizeCollapseSidebarTip = value;
        }

        private string _fallback_CustomizeCollapseSidebarTip = "Collapse the sidebar";

        public string CustomizeExpandSidebarTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeExpandSidebarTip)) ?? _fallback_CustomizeExpandSidebarTip;
            set => _fallback_CustomizeExpandSidebarTip = value;
        }

        private string _fallback_CustomizeExpandSidebarTip = "Expand the sidebar";

        public string CustomizeEditItem
        {
            get => CustomizeStrings.Get(nameof(CustomizeEditItem)) ?? _fallback_CustomizeEditItem;
            set => _fallback_CustomizeEditItem = value;
        }

        private string _fallback_CustomizeEditItem = "Edit";

        public string CustomizeDeleteConfirmTitle
        {
            get => CustomizeStrings.Get(nameof(CustomizeDeleteConfirmTitle)) ?? _fallback_CustomizeDeleteConfirmTitle;
            set => _fallback_CustomizeDeleteConfirmTitle = value;
        }

        private string _fallback_CustomizeDeleteConfirmTitle = "Remove this card?";

        public string CustomizeDeleteConfirmBody
        {
            get => CustomizeStrings.Get(nameof(CustomizeDeleteConfirmBody)) ?? _fallback_CustomizeDeleteConfirmBody;
            set => _fallback_CustomizeDeleteConfirmBody = value;
        }

        private string _fallback_CustomizeDeleteConfirmBody = "The card is hidden from the settings page. Its value is kept and you can restore it later.";

        public string CustomizeHideNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeHideNotice)) ?? _fallback_CustomizeHideNotice;
            set => _fallback_CustomizeHideNotice = value;
        }

        private string _fallback_CustomizeHideNotice = "Card hidden. Use “Restore hidden” in the sidebar to bring it back.";

        public string CustomizeRestoredNotice
        {
            get => CustomizeStrings.Get(nameof(CustomizeRestoredNotice)) ?? _fallback_CustomizeRestoredNotice;
            set => _fallback_CustomizeRestoredNotice = value;
        }

        private string _fallback_CustomizeRestoredNotice = "Hidden cards restored.";

        public string CustomizeInvalidValueTitle
        {
            get => CustomizeStrings.Get(nameof(CustomizeInvalidValueTitle)) ?? _fallback_CustomizeInvalidValueTitle;
            set => _fallback_CustomizeInvalidValueTitle = value;
        }

        private string _fallback_CustomizeInvalidValueTitle = "That value will not work";

        public string CustomizeNoSelectionTitle
        {
            get => CustomizeStrings.Get(nameof(CustomizeNoSelectionTitle)) ?? _fallback_CustomizeNoSelectionTitle;
            set => _fallback_CustomizeNoSelectionTitle = value;
        }

        private string _fallback_CustomizeNoSelectionTitle = "Select a folder first";

        public string CustomizeNoSelectionBody
        {
            get => CustomizeStrings.Get(nameof(CustomizeNoSelectionBody)) ?? _fallback_CustomizeNoSelectionBody;
            set => _fallback_CustomizeNoSelectionBody = value;
        }

        private string _fallback_CustomizeNoSelectionBody = "Pick a category or folder on the left, then add.";

        public string CustomizeExit
        {
            get => CustomizeStrings.Get(nameof(CustomizeExit)) ?? _fallback_CustomizeExit;
            set => _fallback_CustomizeExit = value;
        }

        private string _fallback_CustomizeExit = "Exit";

        public string CustomizeApplyTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeApplyTip)) ?? _fallback_CustomizeApplyTip;
            set => _fallback_CustomizeApplyTip = value;
        }

        private string _fallback_CustomizeApplyTip = "Save this session's layout changes and leave customize mode";

        public string CustomizeExitTip
        {
            get => CustomizeStrings.Get(nameof(CustomizeExitTip)) ?? _fallback_CustomizeExitTip;
            set => _fallback_CustomizeExitTip = value;
        }

        private string _fallback_CustomizeExitTip = "Leave customize mode; unsaved changes are confirmed first";

        // Player right-click menu. These were hardcoded English strings in
        // MpvPlayerPage_MpvMenu.cs, so a translated interface had an English
        // menu. check-localization cannot catch a caption that never became a
        // property, which is why they survived every earlier sweep.
        // Grouped as the menu now is: Open, Track, View.
        public string MenuSectionOpen { get; set; } = "Open";
        public string MenuOpenFile { get; set; } = "Open file";
        public string MenuOpenFolder { get; set; } = "Open folder";
        public string MenuOpenUrl { get; set; } = "Open URL";
        public string MenuOpenClipboard { get; set; } = "Open from clipboard";
        public string MenuOpenDisc { get; set; } = "Open disc";
        public string MenuOpenDvd { get; set; } = "DVD";
        public string MenuOpenBluRay { get; set; } = "Blu-ray";
        public string MenuRecent { get; set; } = "Recent";
        public string MenuOpenWatchHistory { get; set; } = "Watch history";
        public string MenuOpenWatchLater { get; set; } = "Watch later";
        public string MenuSectionTrack { get; set; } = "Track";
        public string MenuLoadSubtitle { get; set; } = "Load subtitle";
        public string MenuSectionView { get; set; } = "View";
        public string MenuTogglePlaylist { get; set; } = "Playlist";
        public string MenuToggleFullScreen { get; set; } = "Full screen";
        public string MenuToggleFullWindow { get; set; } = "Full window";
        public string MenuAlwaysOnTop { get; set; } = "Always on top";
        public string MenuQuit { get; set; } = "Quit";

        // ---- the transient message capsule (OsdCapsule) ----
        //
        // These replace mpv's own OSD text. mpv's strings are written for an
        // unbounded text box ("Volume: 74%"); a capsule is one line at 14pt, so
        // each one is restated in the shortest form that still says the thing.
        // {0} is the number, already formatted - the caller owns the unit, so a
        // percentage cannot arrive as "74% %".
        public string SettingsStylePreviewText { get; set; } = "This is a subtitle preview.";
        public string OsdVolumeFormat { get; set; } = "Volume {0}";
        public string OsdSpeedFormat { get; set; } = "Speed {0}x";
        public string OsdMuted { get; set; } = "Muted";
        public string OsdPaused { get; set; } = "Paused";
        public string OsdPlaying { get; set; } = "Playing";
        public string OsdLoopFile { get; set; } = "Repeat one";
        public string OsdLoopPlaylist { get; set; } = "Repeat all";
        public string OsdLoopOff { get; set; } = "Repeat off";
        public string OsdShuffleOn { get; set; } = "Shuffle on";
        public string OsdShuffleOff { get; set; } = "Shuffle off";

        // ---- Settings shell: the designed pages (MPVW-UI-01, revised by UI-02) ----
        // Page names only. There is deliberately no subtitle here: the breadcrumb
        // above the page is the title, and a subtitle that restated it was the
        // repetition UI-02 removed from every designed surface.
        public string ShellNvidiaTitle { get; set; } = "NVIDIA enhancements";
        public string ShellNvidiaDescription { get; set; } = "RTX Video Super Resolution, RTX HDR and DLSS 5";
        public string ShellNvidiaScalingGroup { get; set; } = "Picture enhancement";
        public string ShellInterpolationDescription { get; set; } = "Smoother motion";
        public string ShellDiagnostics { get; set; } = "Diagnostics";
        public string ShellDlss5Name { get; set; } = "DLSS 5";
        public string ShellDlss5RowDescription { get; set; } = "Enhances video with neural rendering.";
        public string ShellDlss5PageDescription { get; set; } = "Enable, strength, frame rate and component";
        public string ShellDlss5Enable { get; set; } = "Enable DLSS 5";
        public string ShellDlss5EnableDescription { get; set; } = "The first switch-on verifies one frame; a failure turns it back off.";
        public string ShellDlss5QualityGroup { get; set; } = "Picture and performance";
        public string ShellDlss5RuntimeGroup { get; set; } = "Component";
        public string ShellDlss5FpsFormat { get; set; } = "{0} fps";
        public string ShellVideoFiltersGroup { get; set; } = "Video filters";
        public string ShellShadersGroup { get; set; } = "Shaders";
        public string ShellShaderChainTitle { get; set; } = "Added shaders";
        public string ShellShaderAdd { get; set; } = "Add shader";
        public string ShellShaderAddFile { get; set; } = "Add from file…";
        public string ShellShaderClear { get; set; } = "Clear the list";
        public string ShellShaderClearConfirm { get; set; } = "Every shader in the list is removed from the chain.";
        public string ShellShaderMore { get; set; } = "Shader list menu";
        public string ShellShaderEmpty { get; set; } = "No shaders added yet.";
        public string ShellShaderEntryLocal { get; set; } = "Local file";
        public string ShellShaderPath { get; set; } = "Shader path";
        public string ShellShaderPathInvalid { get; set; } = "The path cannot be empty and cannot contain a semicolon or a line break.";
        public string ShellShaderSaveFailed { get; set; } = "The shader list was not saved. Try again.";
        public string ShellShaderAddFileFailed { get; set; } = "The selected file could not be read.";
        public string ShellShaderSettingsTitle { get; set; } = "Shader settings";
        public string ShellShaderSettingsDescription { get; set; } = "Parameters, extra list and cache";
        public string ShellShaderCacheGroup { get; set; } = "Cache";
        public string ShellShaderSearch { get; set; } = "Search shaders";
        public string ShellShaderDialogHint { get; set; } = "Only presets from installed components are listed.";
        public string ShellShaderLibrary { get; set; } = "Shader library";
        public string ShellShaderDialogFailed { get; set; } = "The add-shader dialog could not be opened.";
        public string ShellSwitchOn { get; set; } = "On";
        public string ShellSwitchOff { get; set; } = "Off";
        public string ShellResetItem { get; set; } = "Reset this setting";
        public string ShellResetMenu { get; set; } = "Reset";
        public string ShellCustomizeLayout { get; set; } = "Customize layout";
        public string ShellMoreActions { get; set; } = "More actions";
        public string ShellOpenDetails { get; set; } = "Open details";
        public string SettingsResetFailed { get; set; } = "The reset did not finish. Try again.";
        public string FiltersDone { get; set; } = "Done";
        public string FiltersNoMatch { get; set; } = "No matching shaders.";
        public string FiltersAlreadyAdded { get; set; } = "Added";
        public string FiltersOpenComponentCenter { get; set; } = "Open component centre";
        public string FiltersAddNeedsComponent { get; set; } = "Install the component in the component centre first.";
        public string FiltersResetOrder { get; set; } = "Restore preset order";
        public string FiltersEntryParameters { get; set; } = "Shader details";
    }
}
