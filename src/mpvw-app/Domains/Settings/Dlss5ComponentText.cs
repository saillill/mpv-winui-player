using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using System;
using System.Globalization;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The sentences the component centre's DLSS 5 entry may use.
///
/// <para>Kept out of the panel so the ladder in
/// <see cref="Dlss5ComponentStatus"/> is the only thing that decides what is
/// claimed; this class only names the state. The failure sentence is the same
/// one the playback InfoBar uses, via
/// <see cref="SettingsPage.DescribeDlss5Failure"/>, so the two surfaces cannot
/// disagree.</para>
/// </summary>
internal static class Dlss5ComponentText
{
    internal static string Status(Dlss5ComponentState state)
    {
        var lang = AppContext.AppLang;
        return state.Status switch
        {
            Dlss5ComponentStatus.HostMissing => lang.ComponentsDlss5StateMissingHost,
            Dlss5ComponentStatus.PayloadIncomplete => string.Format(
                CultureInfo.CurrentCulture,
                lang.ComponentsDlss5StateIncomplete,
                string.Join(", ", state.MissingFiles)),
            Dlss5ComponentStatus.Checking => lang.ComponentsDlss5StateChecking,
            Dlss5ComponentStatus.LoadFailed => string.Format(
                CultureInfo.CurrentCulture,
                lang.ComponentsDlss5StateUnloadable,
                DescribeProbe(state.ProbeStatus)),
            Dlss5ComponentStatus.Loaded => lang.ComponentsDlss5StateLoaded,
            Dlss5ComponentStatus.Verifying => lang.ComponentsDlss5StateVerifying,
            Dlss5ComponentStatus.Verified => lang.ComponentsDlss5StateVerified,
            Dlss5ComponentStatus.VerificationFailed => string.Format(
                CultureInfo.CurrentCulture,
                lang.SettingsDlss5VerificationFailed,
                SettingsPage.DescribeDlss5Failure(state.Verification)),
            _ => lang.ComponentsDlss5StateChecking,
        };
    }

    internal static string Location(Dlss5ComponentState state)
    {
        var lang = AppContext.AppLang;
        return string.Format(
            CultureInfo.CurrentCulture,
            state.IsCustomFolder
                ? lang.ComponentsDlss5CustomLocationFormat
                : lang.ComponentsDlss5DefaultLocationFormat,
            state.Folder);
    }

    internal static string Diagnostics(Dlss5ComponentState state)
    {
        var lang = AppContext.AppLang;
        var host = state.HasHost ? lang.ComponentsDlss5Present : lang.ComponentsDlss5Absent;
        var payload = state.HasCompletePayload
            ? lang.ComponentsDlss5Present
            : string.Join(", ", state.MissingFiles);
        var load = state.ProbeCompleted
            ? DescribeProbe(state.ProbeStatus)
            : lang.ComponentsDlss5StateChecking;
        var playback = state.Verification.State switch
        {
            Dlss5VerificationState.Verified => lang.ComponentsDlss5Verified,
            Dlss5VerificationState.InProgress => lang.SettingsDlss5Verifying,
            Dlss5VerificationState.Failed => lang.SettingsDlss5VerificationFailedShort,
            _ => lang.ComponentsDlss5NotVerified,
        };

        return string.Join("\n", new[]
        {
            $"{lang.ComponentsDlss5HostFile}: {host}",
            $"{lang.ComponentsDlss5PayloadFiles}: {payload}",
            $"{lang.ComponentsDlss5LoadState}: {load}",
            $"{lang.ComponentsDlss5PlaybackState}: {playback}",
        });
    }

    private static string DescribeProbe(Dlss5NgxStatus status)
    {
        var lang = AppContext.AppLang;
        return status switch
        {
            Dlss5NgxStatus.Loaded => lang.SettingsDlss5RuntimeNgx,
            Dlss5NgxStatus.RuntimeMissing => lang.SettingsDlss5RuntimeMissing,
            Dlss5NgxStatus.RuntimeUnloadable => lang.SettingsDlss5RuntimeUnloadable,
            Dlss5NgxStatus.RuntimeShim => lang.SettingsDlss5RuntimeShim,
            Dlss5NgxStatus.CoreMissing => lang.SettingsDlss5NgxCoreMissing,
            Dlss5NgxStatus.CoreIncomplete => lang.SettingsDlss5NgxCoreIncomplete,
            _ => lang.ComponentsDlss5StateChecking,
        };
    }
}
