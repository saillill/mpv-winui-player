using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Dlss5;

/// <summary>Why an enable attempt was refused before a host was started.</summary>
internal enum Dlss5MediaBlock
{
    None,
    PlayerMissing,
    NoFile,
    NoVideoFrame,
    NoVideoTrack,
    AudioCover,
    ProbeFailed,
}

/// <summary>One video track as the media gate sees it.</summary>
internal sealed record Dlss5MediaTrack(
    bool Selected,
    string? Codec,
    int Width,
    int Height,
    double FramesPerSecond,
    bool AlbumArt = false,
    bool Image = false);

/// <summary>
/// The facts the gate asks for. They are values, not player objects, so the
/// decision can be tested without a window and the player page is the only
/// place that touches WinRT.
/// </summary>
internal sealed record Dlss5MediaFacts(
    string? Path,
    string? VideoParams,
    bool? AlbumArt,
    bool? Image,
    IReadOnlyList<Dlss5MediaTrack> VideoTracks);

/// <summary>A refusal reason or a ready answer.</summary>
internal sealed record Dlss5MediaDecision(bool IsReady, Dlss5MediaBlock Block)
{
    internal static readonly Dlss5MediaDecision Ready = new(true, Dlss5MediaBlock.None);

    internal static Dlss5MediaDecision Blocked(Dlss5MediaBlock block) => new(false, block);
}

/// <summary>
/// Decides whether "enable DLSS 5" has a real video frame to work with.
///
/// <para>**Why path + current video params, not idle-active or dwidth.** A stale
/// idle surface can still report 960x540, and mpv sets idle-active around a
/// pause as well as around a file change (the library code documents that
/// exact flicker). The path is the fact that says a file/stream is loaded;
/// video-params is the fact that the video output currently has a frame. Size
/// alone is never accepted.</para>
///
/// <para>**Audio covers are not video.** An audio file can expose a selected
/// video track for its cover; albumart/image and an image codec are refused so
/// a music file does not start the DLSS host. Paused video is allowed because
/// pause is not part of this decision; a network stream is allowed because its
/// path is non-empty and its selected video track is real.</para>
/// </summary>
internal static class Dlss5MediaGate
{
    /// <summary>
    /// The narrow "a frame can be requested" test. It is deliberately just
    /// path + current video-params: no width/height fallback, because those are
    /// exactly the idle leftovers that produced a false capture failure.
    /// </summary>
    internal static bool HasCurrentFrame(string? path, string? videoParams) =>
        !string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(videoParams);

    internal static Dlss5MediaDecision Evaluate(Dlss5MediaFacts facts)
    {
        if (!HasCurrentFrame(facts.Path, facts.VideoParams))
        {
            return string.IsNullOrWhiteSpace(facts.Path)
                ? Dlss5MediaDecision.Blocked(Dlss5MediaBlock.NoFile)
                : Dlss5MediaDecision.Blocked(Dlss5MediaBlock.NoVideoFrame);
        }

        if (facts.AlbumArt == true || facts.Image == true)
        {
            return Dlss5MediaDecision.Blocked(Dlss5MediaBlock.AudioCover);
        }

        var selected = facts.VideoTracks.Where(track => track.Selected).ToList();
        if (selected.Count == 0)
        {
            return Dlss5MediaDecision.Blocked(Dlss5MediaBlock.NoVideoTrack);
        }

        // A cover-art track can be selected without the albumart property being
        // readable (older mpv builds). Its codec is the fallback signal.
        if (selected.All(track => track.AlbumArt || track.Image || IsImageCodec(track.Codec)))
        {
            return Dlss5MediaDecision.Blocked(Dlss5MediaBlock.AudioCover);
        }

        return Dlss5MediaDecision.Ready;
    }

    private static bool IsImageCodec(string? codec) => codec?.Trim().ToLowerInvariant() switch
    {
        "mjpeg" or "jpeg" or "jpg" or "png" or "bmp" or "webp" or "gif" or "avif" => true,
        _ => false,
    };
}
