using mpv_winui.Domains.Components;
using System;
using System.Globalization;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// UI-only component-centre display rules. Kept out of WinUI so the round's two
/// visible promises can be asserted without a window: a download shows its
/// real progress, and a finished success sentence (Installed / Uninstalled) does
/// not stay on the card forever. Runtime job state is the authority; this type
/// only decides what may be shown.
/// </summary>
internal static class ComponentCenterUiModel
{
    internal enum ActionKind { Settings, Install, Repair, Update, Retry, Cancel }
    internal readonly record struct Actions(ActionKind Primary, ActionKind? Maintenance, bool CanRemove);

    // Having a receipt is enough to offer removal. Only a verified installation
    // has a usable folder. New downloads require a supported, available source.
    internal static Actions ActionsFor(ComponentRow row, ComponentJob job, string? unavailable)
    {
        if (job.Running) return new(ActionKind.Cancel, null, false);
        var status = row.Inspection.Status;
        var local = status != ComponentInstallStatus.NotInstalled;
        var source = row.InCatalog && row.Definition.Payloads.Count > 0
            && ComponentAdapters.SupportsInstallation(row.Definition) && string.IsNullOrEmpty(unavailable);
        if (!source) return new(ActionKind.Settings, null, local);
        if (status == ComponentInstallStatus.Installed)
        {
            var update = row.Inspection.Installation?.Definition.Version != row.Definition.Version;
            return new(ActionKind.Settings, job.NeedsRetry ? ActionKind.Retry
                : update ? ActionKind.Update : ActionKind.Repair, true);
        }
        return new(job.NeedsRetry ? ActionKind.Retry : local ? ActionKind.Repair : ActionKind.Install, null, local);
    }

    internal static bool ValidSource(string text) =>
        string.IsNullOrWhiteSpace(text)
        || (Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url)
            && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0 && url.Fragment.Length == 0);

    internal const string DownloadingStage = "Downloading";
    internal const string VerifyingStage = "Verifying";

    internal static double ProgressPercent(long receivedBytes, long totalBytes)
    {
        if (totalBytes <= 0)
        {
            return 0;
        }

        var percent = 100d * receivedBytes / totalBytes;
        return Math.Clamp(percent, 0, 100);
    }

    internal static string ProgressStageLabel(string? stage, string downloading, string verifying, string installing) =>
        stage switch
        {
            DownloadingStage => downloading,
            VerifyingStage => verifying,
            _ => installing,
        };

    /// <summary>
    /// The status line while a job runs. With a known total it carries the
    /// rounded percentage; without one it stays indeterminate and shows just
    /// the stage, so "Downloading" is never rendered as "Downloading 0%".
    /// </summary>
    internal static string ProgressStatus(
        string? stage,
        long receivedBytes,
        long totalBytes,
        string downloading,
        string verifying,
        string installing)
    {
        var label = ProgressStageLabel(stage, downloading, verifying, installing);
        var percent = ProgressPercent(receivedBytes, totalBytes);
        return percent > 0
            ? label + " " + Math.Min(100, percent).ToString("0", CultureInfo.CurrentCulture) + "%"
            : label;
    }

    /// <summary>
    /// A runtime job message is actionable only while the runtime marks the job
    /// as needing a retry (a real failure or a user cancel). Installed /
    /// Uninstalled are terminal success sentences; the card's status line
    /// already reports the resulting state, so those are never repeated under
    /// the controls. This remains correct across a language switch because it
    /// keys on the retry flag, not on comparing today's localized sentence.
    /// </summary>
    internal static string? VisibleJobMessage(string? message, bool needsRetry) =>
        string.IsNullOrWhiteSpace(message) ? null : needsRetry ? message : null;
}
