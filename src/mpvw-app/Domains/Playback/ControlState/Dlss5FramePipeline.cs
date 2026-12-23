using System;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// What the player's own video chain does to the picture, and what size the
/// enhancement should therefore ask mpv for.
///
/// <para>**Why this exists as values.** Round 14 measured that the installed
/// player runs NVIDIA VSR and RTX HDR as two <c>d3d11vpp</c> filters, so its
/// video output is 3840x2160 in PQ (BT.2020) rather than the 1920x1080 BT.709
/// the source contains. Round 15 read <c>dwidth/dheight</c> (3840x2160), copied
/// that buffer as if it were a 1080p one and displayed the result, which is the
/// strip/colour defect this round is fixing. The decisions that prevent it are
/// pure functions of what mpv reports, so they are pinned by tests rather than
/// re-derived at every call site.</para>
/// </summary>
internal static class Dlss5FramePipeline
{
    /// <summary>
    /// The largest picture the enhancement processes. Above this the frame cost
    /// (capture, two IPC payloads, one bitmap upload) grows with the pixel count
    /// while the effect chain's own output does not, so the cap is a rate
    /// decision, not a quality claim.
    /// </summary>
    internal const int MaximumProcessingWidth = 1920;

    internal const int MaximumProcessingHeight = 1080;

    /// <summary>The filter labels the player's own chain mounts.</summary>
    internal const string VsrFilter = "@vsr";

    internal const string HdrFilter = "@hdr";

    /// <summary>
    /// Aspect-preserving fit of a video size inside the processing cap, with
    /// even dimensions (chroma subsampling and the effect chain both want them)
    /// and no upscaling. A size that already fits is returned unchanged, so a
    /// 1280x720 source is not silently resampled.
    /// </summary>
    internal static (int Width, int Height) Fit(int videoWidth, int videoHeight)
    {
        if (videoWidth <= 0 || videoHeight <= 0)
        {
            return (0, 0);
        }

        var scale = Math.Min(
            (double)MaximumProcessingWidth / videoWidth,
            (double)MaximumProcessingHeight / videoHeight);
        if (scale >= 1.0)
        {
            return (videoWidth, videoHeight);
        }

        var width = (int)Math.Round(videoWidth * scale, MidpointRounding.AwayFromZero);
        var height = (int)Math.Round(videoHeight * scale, MidpointRounding.AwayFromZero);
        width &= ~1;
        height &= ~1;
        return (Math.Max(2, width), Math.Max(2, height));
    }

    /// <summary>
    /// True when mpv's output carries an HDR transfer function. The 8-bit
    /// screenshot of a PQ or HLG output is HDR-encoded; displaying it as SDR
    /// washes the picture out, which is the second half of round 15's defect.
    /// Read from mpv's own <c>video-out-params</c> text, tolerant about shape:
    /// a missing or unparsable value means "SDR" and the native side checks
    /// again before it copies anything.
    /// </summary>
    internal static bool OutputIsHdr(string? videoOutParams)
    {
        var gamma = ReadStringField(videoOutParams, "\"gamma\"");
        return gamma is "pq" or "st2084" or "hlg";
    }

    /// <summary>PQ output is the only HDR transfer this preview can process.</summary>
    internal static bool OutputIsPq(string? videoOutParams) =>
        ReadStringField(videoOutParams, "\"gamma\"") is "pq" or "st2084";

    /// <summary>HLG is HDR, but this bridge's HDR10 path does not accept it.</summary>
    internal static bool OutputIsHlg(string? videoOutParams) =>
        ReadStringField(videoOutParams, "\"gamma\"") == "hlg";

    /// <summary>
    /// True when the output is larger than the video frame, i.e. something in
    /// the chain is upscaling it (VSR's 2x). Used to decide whether the session
    /// has to take that filter out of the chain.
    /// </summary>
    internal static bool OutputIsUpscaled(int outputWidth, int videoWidth) =>
        videoWidth > 0 && outputWidth > videoWidth;

    /// <summary>Reads a width/height pair out of mpv's <c>video-params</c> text.</summary>
    internal static (int Width, int Height) ParseVideoSize(string? videoParams)
    {
        var width = ReadIntField(videoParams, "\"w\"");
        var height = ReadIntField(videoParams, "\"h\"");
        return (width, height);
    }

    private static int ReadIntField(string? json, string quotedKey)
    {
        if (string.IsNullOrEmpty(json))
        {
            return 0;
        }

        var at = json.IndexOf(quotedKey, StringComparison.Ordinal);
        if (at < 0)
        {
            return 0;
        }
        at += quotedKey.Length;
        at = json.IndexOf(':', at);
        if (at < 0)
        {
            return 0;
        }
        at++;
        var start = at;
        while (at < json.Length && (char.IsDigit(json[at]) || json[at] == '-'))
        {
            at++;
        }
        return int.TryParse(json.AsSpan(start, at - start), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
    }

    private static string ReadStringField(string? json, string quotedKey)
    {
        if (string.IsNullOrEmpty(json))
        {
            return string.Empty;
        }

        var at = json.IndexOf(quotedKey, StringComparison.Ordinal);
        if (at < 0)
        {
            return string.Empty;
        }
        at = json.IndexOf(':', at + quotedKey.Length);
        if (at < 0)
        {
            return string.Empty;
        }
        var open = json.IndexOf('"', at + 1);
        if (open < 0)
        {
            return string.Empty;
        }
        var close = json.IndexOf('"', open + 1);
        if (close < 0)
        {
            return string.Empty;
        }
        return json.Substring(open + 1, close - open - 1);
    }
}
