using System;

namespace mpv_winui.Domains.Playback
{
    /// <summary>The three mpv screenshot flags the four UI entries map to.</summary>
    internal static class ScreenshotModes
    {
        internal const string Subtitles = "subtitles";
        internal const string Video = "video";
        internal const string Window = "window";

        internal static bool IsSupported(string? mode) =>
            string.Equals(mode, Subtitles, StringComparison.Ordinal)
            || string.Equals(mode, Video, StringComparison.Ordinal)
            || string.Equals(mode, Window, StringComparison.Ordinal);
    }

    /// <summary>Pure validation for the native synchronous screenshot result.</summary>
    internal static class ScreenshotCaptureContract
    {
        internal static string? ValidateNativeResult(int returnCode, string? fileName, string? error)
        {
            if (returnCode < 0)
            {
                var reason = string.IsNullOrWhiteSpace(error) ? "mpv screenshot failed" : error.Trim();
                return $"{reason} (rc {returnCode})";
            }

            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.IsNullOrWhiteSpace(error)
                    ? "mpv returned no screenshot filename"
                    : error.Trim();
            }

            return null;
        }
    }
}
