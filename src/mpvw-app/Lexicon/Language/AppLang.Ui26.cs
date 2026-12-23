namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI26 customize-layout surface copy. English is the declared default and
    /// zh-CN carries the authored text; the other seven language files omit
    /// these keys. ApplyJson restores this family before overlay, so switching
    /// away from zh-CN falls back to English instead of retaining Chinese, and
    /// the UI16-UI25 fallback lists remain untouched.
    /// </summary>
    public partial class AppLang
    {
        public string CustomizeTreeTitle { get; set; } = "Categories & folders";
        public string CustomizeTreeAdd { get; set; } = "Add";
        public string CustomizeTreeAddHint { get; set; } = "Add a folder or a new sidebar category";
        public string CustomizeHiddenBadge { get; set; } = "Hidden";

        /// <summary>Restores only the UI26 customize-layout captions before a language file is overlaid.</summary>
        internal void RestoreUi26Fallback()
        {
            var defaults = new AppLang();
            CustomizeTreeTitle = defaults.CustomizeTreeTitle;
            CustomizeTreeAdd = defaults.CustomizeTreeAdd;
            CustomizeTreeAddHint = defaults.CustomizeTreeAddHint;
            CustomizeHiddenBadge = defaults.CustomizeHiddenBadge;
        }
    }
}
