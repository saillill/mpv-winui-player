namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI18 short captions for the screen-display detail pages. English is the
    /// declared default and zh-CN carries the authored copy; the other seven
    /// language files omit these 14 keys. ApplyJson restores just this family
    /// before overlay, so switching away from zh-CN cannot retain Chinese.
    /// Presentation-only: no option key, getter, setter or config scope depends
    /// on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellUi18GroupOsdSeekHints { get; set; } = "Seeking & hints";

        public string ShellUi18GroupOsdProgressScale { get; set; } = "Progress bar & scaling";

        public string ShellUi18GroupOsdStartupMessage { get; set; } = "Startup message";

        public string ShellUi18GroupOsdTextInfo { get; set; } = "Text & information";

        public string ShellUi18GroupOsdTextColors { get; set; } = "Text colors";

        public string ShellUi18GroupOsdOutlineSelection { get; set; } = "Outline & selection";

        public string ShellUi18GroupOsdBasicMetadata { get; set; } = "Basic display";

        public string ShellUi18GroupOsdMediaTypes { get; set; } = "Media types";

        public string ShellUi18GroupOsdAutohideDetails { get; set; } = "Auto-hide details";

        public string ShellUi18GroupOsdTextLayout { get; set; } = "Text layout";

        public string ShellUi18GroupOsdFontShaping { get; set; } = "Fonts & shaping";

        public string ShellUi18GroupOsdProgressBar { get; set; } = "Progress bar";

        public string ShellUi18GroupOsdTextStatus { get; set; } = "Text & status";

        public string ShellUi18GroupOsdCacheCleanup { get; set; } = "Cache & cleanup";

        /// <summary>Restores only the UI18 caption family before a language file is overlaid.</summary>
        internal void RestoreUi18GroupFallback()
        {
            var defaults = new AppLang();
            ShellUi18GroupOsdSeekHints = defaults.ShellUi18GroupOsdSeekHints;
            ShellUi18GroupOsdProgressScale = defaults.ShellUi18GroupOsdProgressScale;
            ShellUi18GroupOsdStartupMessage = defaults.ShellUi18GroupOsdStartupMessage;
            ShellUi18GroupOsdTextInfo = defaults.ShellUi18GroupOsdTextInfo;
            ShellUi18GroupOsdTextColors = defaults.ShellUi18GroupOsdTextColors;
            ShellUi18GroupOsdOutlineSelection = defaults.ShellUi18GroupOsdOutlineSelection;
            ShellUi18GroupOsdBasicMetadata = defaults.ShellUi18GroupOsdBasicMetadata;
            ShellUi18GroupOsdMediaTypes = defaults.ShellUi18GroupOsdMediaTypes;
            ShellUi18GroupOsdAutohideDetails = defaults.ShellUi18GroupOsdAutohideDetails;
            ShellUi18GroupOsdTextLayout = defaults.ShellUi18GroupOsdTextLayout;
            ShellUi18GroupOsdFontShaping = defaults.ShellUi18GroupOsdFontShaping;
            ShellUi18GroupOsdProgressBar = defaults.ShellUi18GroupOsdProgressBar;
            ShellUi18GroupOsdTextStatus = defaults.ShellUi18GroupOsdTextStatus;
            ShellUi18GroupOsdCacheCleanup = defaults.ShellUi18GroupOsdCacheCleanup;
        }
    }
}
