namespace mpv_winui.Domains.SettingsModel
{
    /// <summary>
    /// B01 home and navigation preferences. Stored as one versioned JSON value
    /// and normalized by <see cref="HomeNavigationPreferences"/> at every read.
    /// </summary>
    public partial class AppSettings
    {
        public string HomeNavigationPreferences
        {
            get => _dataSetting.GetValue(nameof(HomeNavigationPreferences), string.Empty);
            set => _dataSetting.SetValue(nameof(HomeNavigationPreferences), value);
        }
    }
}