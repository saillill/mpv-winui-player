namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI21 short captions for the six dense desktop detail pages: appearance,
    /// input, playback, encoding/container, colour/GPU and configuration/scripts.
    /// English is the declared default and zh-CN carries the authored copy; the
    /// other seven language files omit these 27 keys. ApplyJson restores just
    /// this family before overlay, so switching away from zh-CN cannot retain
    /// Chinese. Presentation-only: no option key, getter, setter, default or
    /// config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellUi21GroupAppearanceTheme { get; set; } = "Theme & accent";

        public string ShellUi21GroupAppearanceBackdropFont { get; set; } = "Backdrop & font";

        public string ShellUi21GroupAppearanceControlBar { get; set; } = "Control bar";

        public string ShellUi21GroupAppearanceMpvOverlay { get; set; } = "mpv backdrop & OSD";

        public string ShellUi21GroupInputKeyboard { get; set; } = "Keyboard & input method";

        public string ShellUi21GroupInputPointer { get; set; } = "Pointer & drag and drop";

        public string ShellUi21GroupInputMpvCapture { get; set; } = "mpv input capture";

        public string ShellUi21GroupInputTouchWheel { get; set; } = "Touch, tablet & wheel";

        public string ShellUi21GroupInputKeyBuffer { get; set; } = "Key buffer & system repeat";

        public string ShellUi21GroupPlaybackPause { get; set; } = "Pause & stop";

        public string ShellUi21GroupPlaybackSchedule { get; set; } = "Playback scheduling";

        public string ShellUi21GroupPlaybackResume { get; set; } = "Resume & history";

        public string ShellUi21GroupPlaybackRenderSeek { get; set; } = "Rendering & seeking";

        public string ShellUi21GroupPlaybackHistoryDetails { get; set; } = "Resume record details";

        public string ShellUi21GroupEncodingVideo { get; set; } = "Video encoding";

        public string ShellUi21GroupEncodingAudio { get; set; } = "Audio encoding";

        public string ShellUi21GroupEncodingContainer { get; set; } = "Container format";

        public string ShellUi21GroupEncodingMetadata { get; set; } = "Metadata & timestamps";

        public string ShellUi21GroupColorManagement { get; set; } = "Color management";

        public string ShellUi21GroupColorGpuOutput { get; set; } = "GPU output";

        public string ShellUi21GroupColorDetails { get; set; } = "Color details";

        public string ShellUi21GroupColorGpuBackendDetails { get; set; } = "GPU backend details";

        public string ShellUi21GroupConfigFiles { get; set; } = "Config files";

        public string ShellUi21GroupConfigProfiles { get; set; } = "Profiles";

        public string ShellUi21GroupConfigScripts { get; set; } = "Scripts & logging";

        public string ShellUi21GroupConfigBuiltinLoaders { get; set; } = "Built-in script loaders";

        public string ShellUi21GroupConfigRunMode { get; set; } = "Operation mode & idle";

        /// <summary>Restores only the UI21 caption family before a language file is overlaid.</summary>
        internal void RestoreUi21GroupFallback()
        {
            var defaults = new AppLang();
            ShellUi21GroupAppearanceTheme = defaults.ShellUi21GroupAppearanceTheme;
            ShellUi21GroupAppearanceBackdropFont = defaults.ShellUi21GroupAppearanceBackdropFont;
            ShellUi21GroupAppearanceControlBar = defaults.ShellUi21GroupAppearanceControlBar;
            ShellUi21GroupAppearanceMpvOverlay = defaults.ShellUi21GroupAppearanceMpvOverlay;
            ShellUi21GroupInputKeyboard = defaults.ShellUi21GroupInputKeyboard;
            ShellUi21GroupInputPointer = defaults.ShellUi21GroupInputPointer;
            ShellUi21GroupInputMpvCapture = defaults.ShellUi21GroupInputMpvCapture;
            ShellUi21GroupInputTouchWheel = defaults.ShellUi21GroupInputTouchWheel;
            ShellUi21GroupInputKeyBuffer = defaults.ShellUi21GroupInputKeyBuffer;
            ShellUi21GroupPlaybackPause = defaults.ShellUi21GroupPlaybackPause;
            ShellUi21GroupPlaybackSchedule = defaults.ShellUi21GroupPlaybackSchedule;
            ShellUi21GroupPlaybackResume = defaults.ShellUi21GroupPlaybackResume;
            ShellUi21GroupPlaybackRenderSeek = defaults.ShellUi21GroupPlaybackRenderSeek;
            ShellUi21GroupPlaybackHistoryDetails = defaults.ShellUi21GroupPlaybackHistoryDetails;
            ShellUi21GroupEncodingVideo = defaults.ShellUi21GroupEncodingVideo;
            ShellUi21GroupEncodingAudio = defaults.ShellUi21GroupEncodingAudio;
            ShellUi21GroupEncodingContainer = defaults.ShellUi21GroupEncodingContainer;
            ShellUi21GroupEncodingMetadata = defaults.ShellUi21GroupEncodingMetadata;
            ShellUi21GroupColorManagement = defaults.ShellUi21GroupColorManagement;
            ShellUi21GroupColorGpuOutput = defaults.ShellUi21GroupColorGpuOutput;
            ShellUi21GroupColorDetails = defaults.ShellUi21GroupColorDetails;
            ShellUi21GroupColorGpuBackendDetails = defaults.ShellUi21GroupColorGpuBackendDetails;
            ShellUi21GroupConfigFiles = defaults.ShellUi21GroupConfigFiles;
            ShellUi21GroupConfigProfiles = defaults.ShellUi21GroupConfigProfiles;
            ShellUi21GroupConfigScripts = defaults.ShellUi21GroupConfigScripts;
            ShellUi21GroupConfigBuiltinLoaders = defaults.ShellUi21GroupConfigBuiltinLoaders;
            ShellUi21GroupConfigRunMode = defaults.ShellUi21GroupConfigRunMode;
        }
    }
}
