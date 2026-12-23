using mpv_winui.Domains.Playback;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// What the component centre may say about the local DLSS 5 payload.
///
/// <para>**Why this is separate from the probe.** The probe answers "did the
/// host start and find its entry points"; it does not answer "did a real frame
/// come out". The same distinction the settings card already makes between
/// <see cref="Dlss5NgxStatus"/> and <see cref="Dlss5VerificationState"/> is kept
/// here, and the status ladder below deliberately orders "files present" before
/// "loadable" before "verified in playback". A folder whose files exist is not a
/// verified runtime, and the UI must not be able to say it is.</para>
///
/// <para>**Why an empty configured folder is not "not installed".** The
/// application ships the host at <c>&lt;install&gt;\dlss5-host</c>; an empty
/// preference means "use that folder", not "the user has not imported a
/// runtime". <see cref="Dlss5HostFolder.Resolve"/> is the one place that decides
/// this, and this state only reports what it resolved.</para>
/// </summary>
internal enum Dlss5ComponentStatus
{
    /// <summary>The resolved folder does not contain dlss5-host.exe.</summary>
    HostMissing,

    /// <summary>The host exists but at least one payload file is missing.</summary>
    PayloadIncomplete,

    /// <summary>The files are there; the probe has not answered for this folder yet.</summary>
    Checking,

    /// <summary>The files are there but the host could not load the runtime.</summary>
    LoadFailed,

    /// <summary>The runtime loaded; no real frame has been verified this session.</summary>
    Loaded,

    /// <summary>A real-frame attempt is running.</summary>
    Verifying,

    /// <summary>A real frame was produced and shown by the feature-18 backend.</summary>
    Verified,

    /// <summary>A real-frame attempt ran and failed.</summary>
    VerificationFailed,
}

/// <summary>One inspection of the resolved host folder, the last probe and the session verdict.</summary>
internal sealed record Dlss5ComponentState(
    string Folder,
    bool IsCustomFolder,
    bool HasHost,
    IReadOnlyList<string> MissingFiles,
    Dlss5NgxStatus ProbeStatus,
    bool ProbeCompleted,
    Dlss5Verification Verification)
{
    /// <summary>True when every file the host needs is present. Not "usable" and not "verified".</summary>
    internal bool HasCompletePayload => HasHost && MissingFiles.Count == 0;

    /// <summary>Only a successful real frame sets this; a loaded DLL does not.</summary>
    internal bool IsVerifiedInPlayback => Verification.State == Dlss5VerificationState.Verified;

    /// <summary>
    /// The one status the UI may show. The order is the contract:
    /// missing host, incomplete payload, verification result, then probe load
    /// state. A folder that merely exists never reaches <see cref="Loaded"/>.
    /// </summary>
    internal Dlss5ComponentStatus Status
    {
        get
        {
            if (!HasHost)
            {
                return Dlss5ComponentStatus.HostMissing;
            }

            if (MissingFiles.Count > 0)
            {
                return Dlss5ComponentStatus.PayloadIncomplete;
            }

            if (Verification.State == Dlss5VerificationState.Verified)
            {
                return Dlss5ComponentStatus.Verified;
            }

            if (Verification.State == Dlss5VerificationState.InProgress)
            {
                return Dlss5ComponentStatus.Verifying;
            }

            if (Verification.State == Dlss5VerificationState.Failed)
            {
                return Dlss5ComponentStatus.VerificationFailed;
            }

            if (!ProbeCompleted || ProbeStatus == Dlss5NgxStatus.Unknown)
            {
                return Dlss5ComponentStatus.Checking;
            }

            return ProbeStatus == Dlss5NgxStatus.Loaded
                ? Dlss5ComponentStatus.Loaded
                : Dlss5ComponentStatus.LoadFailed;
        }
    }
}

/// <summary>
/// Reads the component state from the same two sources the settings card uses:
/// <see cref="Dlss5HostFolder.Resolve"/> for the folder and
/// <see cref="Dlss5HostFolder.Scan"/> for the payload. It never starts the host
/// and never asks for an enhancement.
/// </summary>
internal static class Dlss5ComponentInspector
{
    internal static Dlss5ComponentState Inspect(
        string? configuredFolder,
        Dlss5BridgeProbe? probe,
        Dlss5Verification? verification,
        string? baseDirectory = null,
        string? environmentOverride = null)
    {
        var folder = Dlss5HostFolder.Resolve(configuredFolder, baseDirectory, environmentOverride);
        var files = Dlss5HostFolder.Scan(folder);
        var missing = files.Where(file => !file.Present).Select(file => file.Name).ToArray();
        var hasHost = Dlss5HostFolder.HasExecutable(folder);
        var probeCompleted = ProbeAnswersFor(probe, folder);

        return new Dlss5ComponentState(
            folder,
            !string.IsNullOrWhiteSpace(configuredFolder),
            hasHost,
            missing,
            probe?.NgxStatus ?? Dlss5NgxStatus.Unknown,
            probeCompleted,
            verification ?? Dlss5Verification.NotAttempted);
    }

    /// <summary>
    /// A probe answers for the folder it was run against. A stale probe must not
    /// make a newly chosen folder look loaded, which is why the paths are
    /// compared rather than only the status.
    /// </summary>
    private static bool ProbeAnswersFor(Dlss5BridgeProbe? probe, string folder)
    {
        if (probe is null || string.IsNullOrWhiteSpace(probe.Runtime.RequestedPath))
        {
            return false;
        }

        try
        {
            return string.Equals(
                Path.GetFullPath(probe.Runtime.RequestedPath),
                Path.GetFullPath(folder),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
