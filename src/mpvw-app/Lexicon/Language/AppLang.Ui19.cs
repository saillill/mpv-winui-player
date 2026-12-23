namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI19 short copy for the configuration &amp; tools secondary pages: two
    /// concise configuration-row descriptions and four component-centre
    /// labels. English is the declared default and zh-CN carries the authored
    /// copy; the other seven language files omit these six keys.
    /// ApplyJson restores just this family before overlay, so switching away
    /// from zh-CN cannot retain Chinese. Presentation-only: no option key,
    /// getter, setter, handler or config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellUi19ConfigImportHelp { get; set; } =
            "Restore settings from a file; matching saved values are replaced.";

        public string ShellUi19ConfigMpvConfHelp { get; set; } =
            "Lines written here take precedence over the settings window.";

        public string ShellUi19CatalogTitle { get; set; } = "Component catalog";

        public string ShellUi19GroupComponents { get; set; } = "Components & models";

        public string ShellUi19Details { get; set; } = "Details";

        public string ShellUi19Notes { get; set; } = "Notes";

        /// <summary>Restores only the UI19 caption family before a language file is overlaid.</summary>
        internal void RestoreUi19Fallback()
        {
            var defaults = new AppLang();
            ShellUi19ConfigImportHelp = defaults.ShellUi19ConfigImportHelp;
            ShellUi19ConfigMpvConfHelp = defaults.ShellUi19ConfigMpvConfHelp;
            ShellUi19CatalogTitle = defaults.ShellUi19CatalogTitle;
            ShellUi19GroupComponents = defaults.ShellUi19GroupComponents;
            ShellUi19Details = defaults.ShellUi19Details;
            ShellUi19Notes = defaults.ShellUi19Notes;
        }
    }
}
