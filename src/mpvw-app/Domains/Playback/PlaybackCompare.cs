using mpv_winrt;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Interpolation;
using System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Press-and-hold original comparison. Only effects that can be bypassed
/// without destroying their owner state take part: the current file's video
/// filters, NVIDIA script switches, the file interpolation override and the
/// DLSS 5 presentation-only overlay. On release each bypass is restored only
/// when nobody changed it meanwhile; a file change drops saved filter values
/// outright, so an old chain is never written to the next file.
/// </summary>
internal sealed class PlaybackCompare
{
    private MpvPlayer? _player;
    private bool _active;
    private bool _vfChanged;
    private string? _vfBefore;
    private bool _shadersChanged;
    private string? _shadersBefore;
    private bool _debandChanged;
    private string? _debandBefore;
    private bool _deinterlaceChanged;
    private string? _deinterlaceBefore;
    private bool _vsrChanged;
    private bool _vsrBefore;
    private bool _hdrChanged;
    private NvidiaHdrRequest _hdrBefore;
    private bool _rifeChanged;
    private bool? _rifeBefore;
    private bool _dlssChanged;
    private bool _dlssBefore;

    internal bool IsHolding => _active;

    internal bool TryBegin(MpvPlayer player)
    {
        if (_active) return true;
        Forget();
        _player = player;
        try
        {
            var vf = Read(player, "vf");
            if (!string.IsNullOrWhiteSpace(vf) && SetLocal(player, "vf", ""))
            {
                _vfChanged = true;
                _vfBefore = vf;
            }

            var shaders = Read(player, "glsl-shaders");
            if (!string.IsNullOrWhiteSpace(shaders) && SetLocal(player, "glsl-shaders", ""))
            {
                _shadersChanged = true;
                _shadersBefore = shaders;
            }

            var deband = Read(player, "deband");
            if (deband is not null && !string.Equals(deband, "no", StringComparison.OrdinalIgnoreCase)
                && SetLocal(player, "deband", "no"))
            {
                _debandChanged = true;
                _debandBefore = deband;
            }

            var deinterlace = Read(player, "deinterlace");
            if (deinterlace is not null && !string.Equals(deinterlace, "no", StringComparison.OrdinalIgnoreCase)
                && SetLocal(player, "deinterlace", "no"))
            {
                _deinterlaceChanged = true;
                _deinterlaceBefore = deinterlace;
            }

            if (PlaybackEnhancements.Vsr(player) == true)
            {
                _vsrBefore = true;
                PlaybackEnhancements.SendVsr(player, false);
                _vsrChanged = true;
            }

            if (PlaybackEnhancements.Hdr(player) is { } hdr && hdr != NvidiaHdrRequest.Off)
            {
                _hdrBefore = hdr;
                PlaybackEnhancements.SendHdr(player, NvidiaHdrRequest.Off);
                _hdrChanged = true;
            }

            if (InterpolationHub.PlaybackEnabled)
            {
                _rifeBefore = InterpolationHub.FileEnabledOverride;
                InterpolationHub.SetFileEnabled(false);
                _rifeChanged = true;
            }

            if (Dlss5PreviewHub.Enabled && !Dlss5PreviewHub.ShowOriginal)
            {
                _dlssBefore = Dlss5PreviewHub.ShowOriginal;
                Dlss5PreviewHub.ShowOriginal = true;
                _dlssChanged = true;
            }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not start original comparison");
        }

        _active = true;
        return true;
    }

    /// <summary>Releases the hold and restores everything that is still ours.</summary>
    internal void End()
    {
        var player = _player;
        RestoreSession();
        if (player is not null)
        {
            try
            {
                if (_vfChanged && string.IsNullOrWhiteSpace(Read(player, "vf")))
                    RestoreLocal(player, "vf", _vfBefore);
                if (_shadersChanged && string.IsNullOrWhiteSpace(Read(player, "glsl-shaders")))
                    RestoreLocal(player, "glsl-shaders", _shadersBefore);
                if (_debandChanged && string.Equals(Read(player, "deband"), "no", StringComparison.OrdinalIgnoreCase))
                    RestoreLocal(player, "deband", _debandBefore);
                if (_deinterlaceChanged
                    && string.Equals(Read(player, "deinterlace"), "no", StringComparison.OrdinalIgnoreCase))
                    RestoreLocal(player, "deinterlace", _deinterlaceBefore);
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "Could not restore original comparison");
            }
        }

        Forget();
    }

    /// <summary>
    /// A new file started under an active hold. Session effects go back to
    /// their saved state, but the old file's filter values are deliberately
    /// not written anywhere; the next file starts from its own defaults.
    /// </summary>
    internal void EndFile()
    {
        RestoreSession();
        Forget();
    }

    private void RestoreSession()
    {
        try
        {
            var player = _player;
            if (player is not null)
            {
                if (_vsrChanged) PlaybackEnhancements.SendVsr(player, _vsrBefore);
                if (_hdrChanged) PlaybackEnhancements.SendHdr(player, _hdrBefore);
            }

            if (_rifeChanged) InterpolationHub.SetFileEnabled(_rifeBefore);
            if (_dlssChanged) Dlss5PreviewHub.ShowOriginal = _dlssBefore;
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not restore session effects for comparison");
        }
    }

    private void Forget()
    {
        _player = null;
        _active = false;
        _vfChanged = false;
        _vfBefore = null;
        _shadersChanged = false;
        _shadersBefore = null;
        _debandChanged = false;
        _debandBefore = null;
        _deinterlaceChanged = false;
        _deinterlaceBefore = null;
        _vsrChanged = false;
        _hdrChanged = false;
        _rifeChanged = false;
        _rifeBefore = null;
        _dlssChanged = false;
        _dlssBefore = false;
    }

    private static string? Read(MpvPlayer player, string property) =>
        player.TryGetPropertyString(property, out var value) ? value : null;

    private static bool SetLocal(MpvPlayer player, string property, string value)
    {
        var before = Read(player, property) ?? string.Empty;
        if (!player.TrySetFileOption(property, value)) return false;
        if (string.Equals(Read(player, property) ?? string.Empty, value, StringComparison.Ordinal)) return true;
        player.TrySetFileOption(property, before);
        return false;
    }

    private static void RestoreLocal(MpvPlayer player, string property, string? value)
    {
        if (value is null) return;
        player.TrySetFileOption(property, value);
    }
}
