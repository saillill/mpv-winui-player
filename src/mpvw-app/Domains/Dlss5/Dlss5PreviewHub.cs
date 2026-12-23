using mpv_winui.Domains.Playback;
using System;
using System.Threading;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The one place the card and the player agree on the bridge.
///
/// <para>**Why a hub and not a property on the page.** The switch lives in the
/// settings window and the picture lives in the player window; the settings
/// window can outlive, precede or follow a player. A static hub with a change
/// event is the smallest seam that lets the switch act on a player that is not
/// the one that created it, and it keeps the persisted value in one place
/// (<see cref="Settings"/>) instead of in two windows' fields.</para>
///
/// <para>**What it deliberately does not hold.** No session, no process, no
/// device: those belong to the player page that shows the result, and they must
/// die with it. A static session would keep a GPU device alive after the window
/// closed, which is how a "preview" becomes a leak.</para>
///
/// <para>**Verification is memory-only and belongs to one runtime file.** The
/// card may not say "verified" because a file loaded; only the preview loop can
/// publish that, after a real frame. A restart, a new runtime folder or a
/// replaced file invalidates it -- a stored verdict would outlive the evidence
/// that produced it, which is exactly the failure round 5 measured.</para>
/// </summary>
internal static class Dlss5PreviewHub
{
    private static Dlss5BridgeSettings? _settings;
    private static Dlss5Verification _verification = Dlss5Verification.NotAttempted;
    private static bool _showOriginal;

    /// <summary>The persisted settings, loaded once.</summary>
    internal static Dlss5BridgeSettings Settings => _settings ??= Dlss5BridgeSettings.Load();

    /// <summary>The last probe result, so both windows describe the same machine.</summary>
    internal static Dlss5BridgeProbe Probe { get; private set; } = Dlss5BridgeProbe.Missing;

    /// <summary>
    /// Set by the player page (the only owner of the WinRT player object). The
    /// settings switch is in another window; this is how "is there really a
    /// video frame?" is answered without giving the settings page a player
    /// reference. Null means no player: an attempt is refused, not turned into
    /// a verification failure.
    /// </summary>
    internal static Func<Dlss5MediaDecision>? MediaProbe { get; set; }

    /// <summary>What this session's real-frame attempt has produced so far.</summary>
    internal static Dlss5Verification Verification => Volatile.Read(ref _verification);

    /// <summary>Raised when the switch, the runtime, the strength or the rate changes.</summary>
    internal static event Action? Changed;
    internal static event Action? RestartRequested;

    /// <summary>Explicit user Apply: restart the host once so persisted RenoDX keys are read again.</summary>
    internal static void RequestHostRestart()
    {
        if (Enabled)
        {
            RestartRequested?.Invoke();
        }
    }

    internal static bool Enabled
    {
        get => Settings.Enabled;
        set
        {
            if (Settings.Enabled == value)
            {
                return;
            }
            Settings.Enabled = value;
            Settings.Save();
            if (!value)
            {
                _showOriginal = false;
            }
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Presentation-only comparison: hide the enhanced overlay so mpv's own
    /// frame is visible, while the host, capture loop and verification stay
    /// alive. This is deliberately not persisted and never changes plugin
    /// parameters.
    /// </summary>
    internal static bool ShowOriginal
    {
        get => _showOriginal;
        set
        {
            if (_showOriginal == value)
            {
                return;
            }
            _showOriginal = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The explicit enable the user asked for, with the media gate first. A
    /// refusal leaves the switch off, the existing verdict untouched and no
    /// host process started; the caller shows the standard light hint.
    /// </summary>
    internal static bool TryBeginPreview(out Dlss5MediaDecision decision)
    {
        try
        {
            decision = MediaProbe?.Invoke()
                ?? Dlss5MediaDecision.Blocked(Dlss5MediaBlock.PlayerMissing);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 media probe failed");
            decision = Dlss5MediaDecision.Blocked(Dlss5MediaBlock.ProbeFailed);
        }

        if (!decision.IsReady)
        {
            AppContext.AppLogger.Info("DLSS 5 start refused before host: {0}", decision.Block);
            return false;
        }

        BeginPreviewCore();
        return true;
    }

    /// <summary>
    /// Compatibility entry for callers that only need the side effect. New
    /// paths use <see cref="TryBeginPreview"/> so they can tell the user why
    /// nothing started.
    /// </summary>
    internal static void BeginPreview() => _ = TryBeginPreview(out _);

    private static void BeginPreviewCore()
    {
        Volatile.Write(ref _verification, Dlss5Verification.Pending);
        if (!Settings.Enabled)
        {
            Settings.Enabled = true;
            Settings.Save();
        }
        Changed?.Invoke();
    }

    internal static void SetRuntimeFolder(string folder)
    {
        Settings.RuntimeFolder = folder ?? string.Empty;
        // A different payload is a different question: the old frame says nothing
        // about the file that just replaced it. The switch goes off with the
        // verdict, so the new file is only ever tried on the user's next click.
        Volatile.Write(ref _verification, Dlss5Verification.NotAttempted);
        Settings.Enabled = false;
        _showOriginal = false;
        Settings.Save();
        Changed?.Invoke();
    }

    internal static void SetStrength(int strength)
    {
        Settings.Strength = Dlss5BridgeSupport.ClampStrength(strength);
        Settings.Save();
        Changed?.Invoke();
    }

    internal static void SetFrameRate(int framesPerSecond)
    {
        Settings.FramesPerSecond = Dlss5BridgeSupport.ClampFrameRate(framesPerSecond);
        Settings.Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Publishes a probe. The verdict survives only when the probe still names
    /// the same runtime file: a reprobe of the same folder (the card does this
    /// when it opens) must not throw away a verification the session earned,
    /// while a replaced or moved payload must.
    /// </summary>
    internal static void PublishProbe(Dlss5BridgeProbe probe)
    {
        var next = probe ?? Dlss5BridgeProbe.Missing;
        // The first real probe after launch arrives with nothing to compare
        // against; it must not undo an enable the user just performed. Only a
        // probe that replaces an earlier runtime verdict can invalidate one.
        var hadRuntime = !string.IsNullOrWhiteSpace(Probe.Runtime.RequestedPath);
        if (hadRuntime && !Dlss5BridgeSupport.SameRuntimeIdentity(Probe, next))
        {
            Volatile.Write(ref _verification, Dlss5Verification.NotAttempted);
            // A preview that is still running was opened against the file that
            // used to be there. Its next successful frame would be attributed to
            // the replacement, so the switch goes off with the verdict and the
            // file that is there now gets its own explicit attempt.
            Settings.Enabled = false;
            _showOriginal = false;
        }
        Probe = next;
        Changed?.Invoke();
    }

    /// <summary>Called by the preview loop after a real frame succeeded or failed.</summary>
    internal static void PublishVerification(Dlss5Verification verification)
    {
        Volatile.Write(ref _verification, verification);
        Changed?.Invoke();
    }

    /// <summary>
    /// Which backend the badge may name, in the user's language. Kept here so
    /// the card's status line and the overlay's caption cannot disagree about
    /// whether DLSS ran.
    /// </summary>
    internal static string DescribeBackend(Dlss5BackendKind backend)
    {
        var lang = mpv_winui.AppContext.AppLang;
        return backend switch
        {
            Dlss5BackendKind.Ngx => lang.SettingsDlss5RuntimeNgx,
            Dlss5BackendKind.Fixture => lang.SettingsDlss5Fixture,
            _ => lang.SettingsDlss5RuntimeNone,
        };
    }
}
