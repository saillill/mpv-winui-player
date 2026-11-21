using System;

namespace mpv_winui.Domains.Playback;

internal enum ControlBarMediaKind
{
    Video,
    Audio,
}

/// <summary>
/// Media-specific availability for the control bar.
///
/// <para>Width tiers answer "does it fit". This policy answers "does it apply
/// to what is playing". Video buttons disappear for audio instead of moving to
/// the overflow menu, so the music bar cannot offer a meaningless action.</para>
/// </summary>
internal static class ControlBarButtonPolicy
{
    public const string AudioMiniId = "audio-mini";
    public const string MusicQueueId = "music-queue";
    public const string MusicLyricsId = "music-lyrics";
    public const string TracksId = "tracks";
    public const string AspectId = "aspect";
    public const string VideoPipId = "pip";
    public const string FullWindowId = "fullwindow";
    public const string FullScreenId = "fullscreen";

    public static bool IsAvailable(
        string id,
        ControlBarMediaKind mediaKind,
        int audioTrackCount)
    {
        if (id.Equals(AudioMiniId, StringComparison.OrdinalIgnoreCase)
            || id.Equals(MusicLyricsId, StringComparison.OrdinalIgnoreCase))
        {
            return mediaKind == ControlBarMediaKind.Audio;
        }

        if (mediaKind == ControlBarMediaKind.Video)
        {
            return true;
        }

        return id.ToLowerInvariant() switch
        {
            TracksId or AspectId or VideoPipId or FullWindowId or FullScreenId => false,
            _ => true,
        };
    }

    /// <summary>The audio-track chooser is a panel page only for multi-track songs.</summary>
    public static bool ShowsAudioTrackEntry(
        ControlBarMediaKind mediaKind,
        int audioTrackCount) =>
        mediaKind == ControlBarMediaKind.Audio && audioTrackCount > 1;
}
