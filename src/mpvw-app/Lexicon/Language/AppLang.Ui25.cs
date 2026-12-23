namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI25 customize-exit feedback. English is the declared default and
    /// zh-CN carries the authored copy; the other seven language files omit
    /// this key. ApplyJson restores just this family before overlay, so
    /// switching away from zh-CN falls back to English instead of retaining
    /// Chinese, and the existing UI16-22 fallback lists remain untouched.
    /// </summary>
    public partial class AppLang
    {
        public string CustomizeSaveFailedNotice { get; set; } =
            "Could not save the layout changes. Your edits are still here; try again.";

        /// <summary>Restores only the UI25 exit-feedback caption before a language file is overlaid.</summary>
        internal void RestoreUi25Fallback()
        {
            var defaults = new AppLang();
            CustomizeSaveFailedNotice = defaults.CustomizeSaveFailedNotice;
        }
    }
}
