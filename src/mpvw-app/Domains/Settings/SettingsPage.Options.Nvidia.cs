using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The NVIDIA rows and the line that reports what mpv is actually doing with
/// them.
///
/// <para>**Why a status row exists.** The two switches are requests: the bundled
/// scripts decide per file whether to mount a filter, and they decline for
/// reasons a switch cannot express. A card that showed only "on" would report
/// the request as the result, so the row reports mpv's own reading instead --
/// including when the honest answer is "cannot tell yet".</para>
///
/// <para>**Why it is the description line.** <see cref="Option.Description"/>
/// notifies and the card template binds it OneWay, so a live status line costs
/// one string assignment instead of a list rebuild.</para>
/// </summary>
public sealed partial class SettingsPage
{
    /// <summary>Row key for the status line; a key with no AppSettings property.</summary>
    private const string NvidiaStatusKey = "NvidiaEnhanceStatus";

    /// <summary>
    /// The keys that belong to the NVIDIA card. The browse tier asks this per
    /// row, and it has to be a set: the three settings reach mpv through three
    /// different channels, so nothing about their names groups them.
    /// </summary>
    private static readonly HashSet<string> NvidiaEnhanceKeys = new(StringComparer.Ordinal)
    {
        nameof(AppContext.AppSetting.VsrAutoEnabled),
        nameof(AppContext.AppSetting.HdrAutoMode),
        nameof(AppContext.AppSetting.HdrAutoLog),
        NvidiaStatusKey,
        Dlss5StatusKey,
        Dlss5PickKey,
        Dlss5ReprobeKey,
        Dlss5StrengthKey,
        Dlss5RateKey,
        Dlss5UseKey,
    };

    /// <summary>
    /// How often the status line re-reads mpv while the card is on screen. The
    /// scripts act on load, on a seek ending and on a resize ending, so nothing
    /// it reports changes faster.
    /// </summary>
    private static readonly TimeSpan NvidiaStatusInterval = TimeSpan.FromSeconds(2);

    private DispatcherTimer? _nvidiaStatusTimer;

    /// <summary>The one status row the timer writes into.</summary>
    private Option? _nvidiaStatusRow;

    private List<Option> BuildNvidiaOptions()
    {
        var lang = AppContext.AppLang;
        _nvidiaStatusRow = new Option
        {
            Key = NvidiaStatusKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsNvidiaStatus,
            // Replaced by the first refresh, so the card is never blank.
            Description = lang.SettingsNvidiaStatusUnavailable,
            // Read-only: no editor renders beside the text. Action with no
            // action draws a label and a description and nothing else.
            Type = OptionType.Action,
            ActionKind = OptionActionKind.None,
        };

        var rows = new List<Option>();
        rows.AddRange(BuildDlss5Options());
        rows.Add(_nvidiaStatusRow);
        RefreshNvidiaStatus();
        return rows;
    }

    /// <summary>
    /// True while the status row is on screen.
    ///
    /// Decided from the resolved page's keys rather than from an anchor or a
    /// caption: the status row can be the first row of its page, the last, or
    /// moved elsewhere by the user's own layout, and none of that changes which
    /// page is being displayed. A page that is a single ordinary row renders
    /// directly on the category overview, so it counts as showing too.
    /// </summary>
    private bool NvidiaCardIsShowing(SettingsBrowsePage? page) => !_customizeMode
        && string.IsNullOrWhiteSpace(SearchBox?.Text)
        && page is not null
        && (page.Keys.Contains(NvidiaStatusKey, StringComparer.Ordinal)
            || page.Keys.Contains(InterpStatusKey, StringComparer.Ordinal));

    /// <summary>
    /// Starts or stops the refresh to match what is on screen.
    ///
    /// Called from the single place that resolves the browse view, so every path
    /// off the card -- another section, search, customize mode, back -- stops
    /// the timer here instead of each one remembering to. A page being shown
    /// also refreshes once, so the line is never a stale reading from a previous
    /// visit.
    /// </summary>
    private void SyncNvidiaStatusTimer(SettingsBrowsePage? page)
    {
        if (!NvidiaCardIsShowing(page))
        {
            StopNvidiaStatusTimer();
            return;
        }

        if (_nvidiaStatusTimer is null)
        {
            _nvidiaStatusTimer = new DispatcherTimer { Interval = NvidiaStatusInterval };
            _nvidiaStatusTimer.Tick += (_, _) => RefreshNvidiaStatus();
        }

        if (!_nvidiaStatusTimer.IsEnabled)
        {
            _nvidiaStatusTimer.Start();
        }

        RefreshNvidiaStatus();
    }

    /// <summary>Stops the refresh. Also called when the page unloads or the settings window closes.</summary>
    private void StopNvidiaStatusTimer() => _nvidiaStatusTimer?.Stop();

    /// <summary>
    /// Re-reads mpv and republishes the line. Assigning the description is the
    /// whole update: the value notifies and the card's binding re-reads it.
    /// </summary>
    private void RefreshNvidiaStatus()
    {
        // The DLSS 5 row shares this refresh: it needs no mpv property, but it
        // lives on the same card, and one timer is one thing to start and stop.
        RefreshDlss5Status();
        RefreshInterpolationStatus();

        if (_nvidiaStatusRow is not { } row)
        {
            return;
        }

        row.Description = BuildNvidiaStatusText();
    }

    /// <summary>
    /// The status text, from mpv's own properties.
    ///
    /// Every value goes through <c>AppContext.GetMpvProperty</c>, which the
    /// player page installs and clears; when it is absent -- the settings window
    /// can be open with no player behind it -- the line says so.
    ///
    /// The two switches are read from the live <c>user-data</c> keys first and
    /// fall back to the stored settings, because both can be changed outside
    /// this window: the right-click menu sends <c>hdr_auto</c> a new mode for the
    /// session, and <c>vsr_auto</c> itself reports what it was told. A
    /// <c>user-data</c> value read as a string arrives quoted, so both spellings
    /// are accepted (see <see cref="NvidiaUserData"/>).
    /// </summary>
    private static string BuildNvidiaStatusText()
    {
        var lang = AppContext.AppLang;
        var read = AppContext.GetMpvProperty;
        if (read is null)
        {
            return lang.SettingsNvidiaStatusUnavailable;
        }

        var snapshot = ReadNvidiaSnapshot(read);
        var report = NvidiaReport.Evaluate(snapshot);
        var text = string.Format(CultureInfo.CurrentCulture, lang.SettingsNvidiaStatusFormat,
            lang.SettingsVsrAuto, Describe(report.Vsr, report.VsrScale),
            lang.SettingsHdrAutoMode, Describe(report.Hdr, null));

        var output = DescribeOutput(read, snapshot);
        return output is null ? text : $"{text}\n{output}";
    }

    /// <summary>
    /// One line for what mpv can be observed to be outputting, or null when
    /// nothing is playing and there is nothing to describe.
    /// </summary>
    private static string? DescribeOutput(Func<string, string?> read, NvidiaSnapshot snapshot)
    {
        if (!snapshot.VideoLoaded)
        {
            return null;
        }

        var lang = AppContext.AppLang;
        var parts = new[] { Read(read, "current-vo"), snapshot.TargetGamma }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part!)
            .ToList();
        var value = parts.Count == 0 ? lang.SettingsNvidiaStatusOutputUnknown : string.Join(" · ", parts);
        return string.Format(CultureInfo.CurrentCulture, lang.SettingsNvidiaStatusOutputFormat,
            lang.SettingsNvidiaStatusOutput, value);
    }

    internal static NvidiaSnapshot ReadNvidiaSnapshot(Func<string, string?> read)
    {
        var width = ReadInt(read, "video-params/w");
        return new NvidiaSnapshot(
            FilterChain: Read(read, "vf"),
            VideoLoaded: width is not null,
            Width: width,
            Height: ReadInt(read, "video-params/h"),
            SourceGamma: Read(read, "video-params/gamma"),
            SourceSigPeak: ReadDouble(read, "video-params/sig-peak"),
            SourceMaxLuma: ReadDouble(read, "video-params/max-luma"),
            TargetGamma: Read(read, "video-target-params/gamma"),
            DisplayColorKind: NvidiaUserData.Unquote(Read(read, "user-data/mpvw/color-kind")),
            // A hand-written vf line outranks both scripts -- but only when
            // nothing is in the chain; see NvidiaReport.
            FilterChainOwnedByConfig: MpvConfOverrides.IsUserOwned("vf"),
            VsrRequested: NvidiaUserData.Flag(Read(read, "user-data/mpvw/vsr-auto"))
                ?? AppContext.AppSetting.VsrAutoEnabled,
            HdrRequest: NvidiaUserData.HdrMode(Read(read, "user-data/hdr-auto/mode"))
                ?? ParseHdrRequest(AppContext.AppSetting.HdrAutoMode));
    }

    internal static string Describe(NvidiaStatus status, double? scale)
    {
        var lang = AppContext.AppLang;
        return status switch
        {
            NvidiaStatus.NoVideo => lang.SettingsNvidiaStatusNoVideo,
            NvidiaStatus.Off => lang.SettingsNvidiaStatusOff,
            NvidiaStatus.Mounted => scale is > 1
                ? string.Format(CultureInfo.CurrentCulture, lang.SettingsNvidiaStatusMountedScaled,
                    scale.Value.ToString("0.###", CultureInfo.CurrentCulture))
                : lang.SettingsNvidiaStatusMounted,
            NvidiaStatus.MountedDisabled => lang.SettingsNvidiaStatusMountedDisabled,
            NvidiaStatus.Yielded => lang.SettingsNvidiaStatusYielded,
            NvidiaStatus.Above4K => lang.SettingsNvidiaStatusAbove4K,
            NvidiaStatus.SourceIsHdr => lang.SettingsNvidiaStatusSourceIsHdr,
            NvidiaStatus.DisplayNotHdr => lang.SettingsNvidiaStatusDisplayNotHdr,
            NvidiaStatus.ConfigOwned => lang.SettingsNvidiaStatusConfigOwned,
            _ => lang.SettingsNvidiaStatusPending,
        };
    }

    private static NvidiaHdrRequest ParseHdrRequest(string? mode) => mode switch
    {
        "on" => NvidiaHdrRequest.On,
        "off" => NvidiaHdrRequest.Off,
        _ => NvidiaHdrRequest.Auto,
    };

    /// <summary>One property as text, or null when mpv has no such value.</summary>
    private static string? Read(Func<string, string?> read, string name)
    {
        try
        {
            var value = read(name);
            return string.IsNullOrEmpty(value) ? null : value;
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "NVIDIA status read failed for {Property}", name);
            return null;
        }
    }

    private static int? ReadInt(Func<string, string?> read, string name) =>
        int.TryParse(Read(read, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static double? ReadDouble(Func<string, string?> read, string name) =>
        double.TryParse(Read(read, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}
