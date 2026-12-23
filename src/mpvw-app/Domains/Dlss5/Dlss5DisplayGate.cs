using System;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The decision that keeps third-party startup UI out of the video rectangle.
///
/// <para>ReShade draws its splash and RenoDX its toast into the same swap-chain
/// buffer the host reads back, so the returned frame is not "the effect chain's
/// output" until those overlays are gone. The host therefore keeps processing
/// frames (warming feature 18 and the shaders) while the player continues to
/// show mpv's own picture; this gate decides when the processed picture may
/// cover it.</para>
///
/// <para>Pure by construction: a real machine measured the splash still fading
/// at 7.9 s, the first ENGAGED verdict at 12 s, and the RenoDX toast lasting
/// 3.4 s when it was enabled. Those numbers belong in one place a test can pin,
/// not in an `if` inside a frame loop.</para>
/// </summary>
internal static class Dlss5DisplayGate
{
    /// <summary>
    /// ReShade 6.8 keeps its splash for the compile plus five seconds after the
    /// runtime is created. The measured maximum on the installed host was
    /// 7.9 s, so 9 s is the ceiling plus a small margin.
    /// </summary>
    internal static readonly TimeSpan StartupOverlayCeiling = TimeSpan.FromSeconds(9);

    /// <summary>
    /// ReShade 6.8.0 draws the same startup banner again when its runtime is
    /// recreated for a host swap-chain resize (maximize, fullscreen or restore).
    /// The measured 7.9 s ceiling therefore restarts for every host runtime,
    /// not only for the first one in the process.
    /// </summary>
    internal static readonly TimeSpan ReloadOverlayCeiling = TimeSpan.FromSeconds(9);

    /// <summary>
    /// A quiet margin after the first verified frame. RenoDX's toast lasted
    /// 3.4 s after ENGAGED with notices enabled; `UiDoNotDisturb=1` is the
    /// supported setting that removes it. Two seconds covers a notice that a
    /// future add-on build still draws while the configuration is applied.
    /// </summary>
    internal static readonly TimeSpan PostVerificationQuietPeriod = TimeSpan.FromSeconds(2);

    /// <summary>
    /// True when a real feature-18 evaluation has succeeded, RenoDX still says
    /// ENGAGED (or did not publish a state at all), and both quiet periods have
    /// elapsed. The caller must still discard any frame captured before this
    /// returned true.
    /// </summary>
    internal static bool CanOpen(
        bool verified,
        bool runtimeEvidence,
        string? nrState,
        TimeSpan sinceGateStart,
        TimeSpan sinceVerified)
    {
        return CanOpenCore(verified, runtimeEvidence, nrState, sinceGateStart, sinceVerified,
                           StartupOverlayCeiling);
    }

    /// <summary>
    /// The same decision after a host runtime recreation. It uses a fresh gate
    /// timestamp and fresh runtime evidence; an earlier runtime's verification
    /// cannot satisfy it.
    /// </summary>
    internal static bool CanOpenAfterReload(
        bool verified,
        bool runtimeEvidence,
        string? nrState,
        TimeSpan sinceReload,
        TimeSpan sinceVerified)
    {
        return CanOpenCore(verified, runtimeEvidence, nrState, sinceReload, sinceVerified,
                           ReloadOverlayCeiling);
    }

    private static bool CanOpenCore(
        bool verified,
        bool runtimeEvidence,
        string? nrState,
        TimeSpan sinceGateStart,
        TimeSpan sinceVerified,
        TimeSpan overlayCeiling)
    {
        if (!verified || !runtimeEvidence)
        {
            return false;
        }

        // An empty state is tolerated for a build that does not write the
        // verdict line; any positive state other than ENGAGED is not.
        if (!string.IsNullOrEmpty(nrState)
            && !string.Equals(nrState, "ENGAGED", StringComparison.Ordinal))
        {
            return false;
        }

        return sinceGateStart >= overlayCeiling
            && sinceVerified >= PostVerificationQuietPeriod;
    }
}
