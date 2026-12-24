using mpv_winrt;
using mpv_winui.Domains.Interpolation;
using System;

namespace mpv_winui.Domains.Playback;

/// <summary>Session script switches temporarily borrowed by the current file.
/// The panel can be closed and reopened without losing their previous values.</summary>
internal sealed class PlaybackEnhancements
{
    internal const string VsrKey = "user-data/mpvw/vsr-auto";
    internal const string HdrKey = "user-data/hdr-auto/mode";
    private (bool Prior, bool Requested)? _vsr;
    private (NvidiaHdrRequest Prior, NvidiaHdrRequest Requested)? _hdr;

    internal static string? Read(MpvPlayer? player, string key) =>
        player is not null && player.TryGetPropertyString(key, out var value) ? value : null;

    internal static bool? Vsr(MpvPlayer? player) => NvidiaUserData.Flag(Read(player, VsrKey));
    internal static NvidiaHdrRequest? Hdr(MpvPlayer? player) => NvidiaUserData.HdrMode(Read(player, HdrKey));

    internal static void SendVsr(MpvPlayer player, bool value) =>
        player.Command(["no-osd", "set", VsrKey, value ? "yes" : "no"]);

    internal static void SendHdr(MpvPlayer player, NvidiaHdrRequest value) =>
        player.Command(["script-message-to", "hdr_auto", "mode", value.ToString().ToLowerInvariant()]);

    internal void SetVsr(MpvPlayer player, bool value)
    {
        if (Vsr(player) is not { } live) return;
        _vsr = (_vsr is { } old && live == old.Requested ? old.Prior : live, value);
        SendVsr(player, value);
    }

    internal void SetHdr(MpvPlayer player, NvidiaHdrRequest value)
    {
        if (Hdr(player) is not { } live) return;
        _hdr = (_hdr is { } old && live == old.Requested ? old.Prior : live, value);
        SendHdr(player, value);
    }

    internal void EndFile(MpvPlayer? player)
    {
        // Do not undo a later command from Settings or the video menu.
        var vsr = _vsr;
        var hdr = _hdr;
        _vsr = null;
        _hdr = null;
        InterpolationHub.SetFileEnabled(null);
        if (player is null) return;
        try
        {
            if (vsr is { } v && Vsr(player) == v.Requested) SendVsr(player, v.Prior);
            if (hdr is { } h && Hdr(player) == h.Requested) SendHdr(player, h.Prior);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not restore the playback script switches");
        }
    }
}
