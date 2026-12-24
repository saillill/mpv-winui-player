using System;
using System.IO;

namespace mpv_winui.Domains.SettingsModel
{
    /// <summary>Shipped screenshot defaults shared by AppSettings and MpvSettings.</summary>
    internal static class ScreenshotDefaults
    {
        /// <summary>The template in data/mpv.conf; the settings row's empty choice means this.</summary>
        internal const string Template = "MPV-%P-N%n";

        /// <summary>The app's default screenshot directory under the user's Pictures folder.</summary>
        internal static string Directory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    }
}
