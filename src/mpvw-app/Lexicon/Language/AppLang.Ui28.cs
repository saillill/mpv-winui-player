namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI28 settings top-level reorganization. Only zh-CN and en-US author
    /// these twelve captions; the other seven language files omit them. ApplyJson
    /// restores this family before overlay, so switching away from zh-CN shows
    /// the English default instead of retaining Chinese. UI16-UI26 fallback
    /// families are not widened or otherwise changed.
    /// </summary>
    public partial class AppLang
    {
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
        public string ShellUi28GeneralApplicationDescription { get; set; } =
            "Language, file associations, and the test signal.";

        /// <summary>Restores only the UI28 top-level captions before a language file is overlaid.</summary>
        internal void RestoreUi28Fallback()
        {
            var defaults = new AppLang();
            ShellUi28CategoryGeneral = defaults.ShellUi28CategoryGeneral;
            ShellUi28CategoryAppearance = defaults.ShellUi28CategoryAppearance;
            ShellUi28CategoryPlayback = defaults.ShellUi28CategoryPlayback;
            ShellUi28CategoryVideo = defaults.ShellUi28CategoryVideo;
            ShellUi28CategoryAudio = defaults.ShellUi28CategoryAudio;
            ShellUi28CategorySubtitles = defaults.ShellUi28CategorySubtitles;
            ShellUi28CategoryMusic = defaults.ShellUi28CategoryMusic;
            ShellUi28CategoryNetwork = defaults.ShellUi28CategoryNetwork;
            ShellUi28CategoryShortcutsActions = defaults.ShellUi28CategoryShortcutsActions;
            ShellUi28CategoryComponents = defaults.ShellUi28CategoryComponents;
            ShellUi28CategoryAbout = defaults.ShellUi28CategoryAbout;
            ShellUi28GeneralApplicationDescription = defaults.ShellUi28GeneralApplicationDescription;
        }
    }
}
