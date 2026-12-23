namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI32 settings-reset confirmation copy names the exact scope the reset
    /// targets. English is the declared default and zh-CN carries the authored
    /// text; the other seven language files omit this key. ApplyJson restores
    /// only this property before overlay so switching away from zh-CN falls
    /// back to English instead of retaining Chinese.
    /// </summary>
    public partial class AppLang
    {
        public string SettingsResetScopeConfirm { get; set; } =
            "Reset the settings in {0} to their defaults?";

        /// <summary>Restores only the UI32 scope-neutral reset confirmation before a language file is overlaid.</summary>
        internal void RestoreUi32Fallback()
        {
            var defaults = new AppLang();
            SettingsResetScopeConfirm = defaults.SettingsResetScopeConfirm;
        }
    }
}
