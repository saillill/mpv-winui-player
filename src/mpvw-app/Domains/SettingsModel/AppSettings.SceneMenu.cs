using System;

namespace mpv_winui.Domains.SettingsModel
{
    public partial class AppSettings
    {
        /// <summary>
        /// A11: show the appended "Edit this menu" tail in the four right-click
        /// scenes. Off by default; the editors remain reachable from Settings
        /// > Shortcuts &amp; actions > Menu management.
        /// </summary>
        internal bool ShowSceneMenuEditEntry
        {
            get => _dataSetting.GetValue(nameof(ShowSceneMenuEditEntry), false);
            set => _dataSetting.SetValue(nameof(ShowSceneMenuEditEntry), value);
        }
    }
}