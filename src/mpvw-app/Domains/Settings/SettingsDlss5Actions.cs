using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using System;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The two actions the DLSS 5 card used to own, now shared by the settings row
/// and the component centre's local entry.
///
/// <para>There is one probe implementation and one folder picker. The component
/// centre must not grow a second copy: the settings row is still reachable from
/// search and the user layout, and two probes racing would publish different
/// answers for the same folder.</para>
/// </summary>
internal static class SettingsDlss5Actions
{
    private static bool _probeRunning;

    internal static bool ProbeRunning => _probeRunning;

    /// <summary>Runs the host's own probe and publishes the result to every surface.</summary>
    internal static async Task ReprobeAsync()
    {
        if (_probeRunning)
        {
            return;
        }

        _probeRunning = true;
        try
        {
            var folder = Dlss5PreviewHub.Settings.RuntimeFolder;
            var result = await Task.Run(() =>
            {
                // The host folder is the payload: the probe starts the host once,
                // reads the adapter it opened and the entry points it found in its
                // own nvngx files, and exits. It presents nothing, so it is not
                // evidence of a frame.
                var probe = Dlss5HostFolder.Probe(folder, TimeSpan.FromSeconds(20));
                var error = probe.NgxStatus == Dlss5NgxStatus.Loaded ? string.Empty : probe.NgxDetail;
                return (Probe: probe, Error: error);
            });

            Dlss5PreviewHub.PublishProbe(result.Probe);
            // A stored "on" from a session that had a runtime must not survive a
            // probe that says the runtime is gone. The hub keeps the session's
            // verdict when the probe still names the same file.
            if (Dlss5PreviewHub.Settings.Enabled && !Dlss5BridgeSupport.CanPreview(result.Probe))
            {
                Dlss5PreviewHub.Enabled = false;
            }

            if (!string.IsNullOrEmpty(result.Error))
            {
                AppContext.AppLogger.Warn("DLSS 5 probe: {0}", result.Error);
            }
        }
        finally
        {
            _probeRunning = false;
        }
    }

    /// <summary>
    /// Records the folder the user chose and probes it. Nothing is copied or
    /// downloaded, and choosing a folder turns the session switch off until the
    /// new payload gets its own explicit attempt.
    /// </summary>
    internal static async Task PickFolderAsync()
    {
        try
        {
            var owner = SettingsWindow.Instance?.AppWindow.Id ?? App.Window!.AppWindow.Id;
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(owner);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is not { Length: > 0 } path)
            {
                return;
            }

            Dlss5PreviewHub.SetRuntimeFolder(path);
            await ReprobeAsync();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "DLSS 5 runtime picker failed");
        }
    }

    /// <summary>
    /// Clears the custom path so the deployed <c>dlss5-host</c> is used again.
    /// No file is deleted; the old folder is simply no longer referenced.
    /// </summary>
    internal static async Task UseDefaultFolderAsync()
    {
        Dlss5PreviewHub.SetRuntimeFolder(string.Empty);
        await ReprobeAsync();
    }
}
