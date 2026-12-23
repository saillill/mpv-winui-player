using NLog;

namespace mpv_winui
{
    /// <summary>
    /// The one member of the app's <c>AppContext</c> that the linked, testable
    /// DLSS 5 settings layer uses. The real class reaches into WinUI and the
    /// player; a settings file has no business opening either, so the test
    /// assembly gets this logger and nothing else.
    /// </summary>
    internal static class AppContext
    {
        internal static readonly Logger AppLogger = LogManager.GetLogger("Dlss5SettingsTest");
    }
}
