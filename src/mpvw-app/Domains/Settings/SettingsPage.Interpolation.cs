using Microsoft.Windows.Storage.Pickers;
using mpv_winui.Domains.Interpolation;
using mpv_winui.Domains.Settings.Controls;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The RIFE card under 视频 → 滤镜与着色器.
///
/// <para>**What it offers, and what it refuses to offer.** RIFE v4.10 at 2x is
/// the only chain with measurements behind it; 3x/4x and v4.6 are not offered
/// because they were either below real time or wrong (4A3's brightness defect).
/// The card shows the state it can actually observe — the core the process
/// loaded, whether that core has a vapoursynth filter, the imported runtime,
/// and whether `@mpvw-rife` is in the live chain — instead of reporting the
/// switch position as the result.</para>
///
/// <para>**Nothing is bundled.** A runtime folder the user already has is
/// pointed at; the core is the optional 0.42.0 build kept in its own directory.
/// The production `mpv-2.dll` is never replaced.</para>
/// </summary>
public sealed partial class SettingsPage
{
    private const string InterpStatusKey = "InterpStatus";
    private const string InterpEnableKey = "ActionInterpEnable";
    private const string InterpRuntimeKey = "ActionInterpRuntime";
    private const string InterpCoreKey = "ActionInterpCore";
    private const string InterpUseCoreKey = "ActionInterpUseCore";
    private const string InterpModelKey = "InterpModel";
    private const string InterpReprobeKey = "ActionInterpReprobe";

    private Option? _interpStatusRow;
    private Option? _interpEnableRow;
    private Option? _interpRuntimeRow;
    private Option? _interpCoreRow;
    private Option? _interpUseCoreRow;
    private Option? _interpReprobeRow;

    private List<Option> BuildInterpolationOptions()
    {
        var lang = AppContext.AppLang;
        var rows = new List<Option>();

        _interpStatusRow = new Option
        {
            Key = InterpStatusKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpStatus,
            Description = lang.SettingsInterpStatusUnavailable,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.None,
        };
        rows.Add(_interpStatusRow);

        _interpEnableRow = new Option
        {
            Key = InterpEnableKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpEnable,
            Description = lang.SettingsInterpEnableDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsInterpToggle,
            ActionHandler = _ =>
            {
                // Enabling with no runtime would leave a switch whose stated
                // effect cannot happen; the status line already says why.
                if (!InterpolationHub.Enabled && !InterpolationHub.Runtime.Ready)
                {
                    RefreshInterpolationStatus();
                    return;
                }

                InterpolationHub.Enabled = !InterpolationHub.Enabled;
                RefreshInterpolationStatus();
            },
            ActionStatus = () => InterpolationHub.Enabled
                ? lang.SettingsDlss5On
                : lang.SettingsDlss5Off,
        };
        rows.Add(_interpEnableRow);

        _interpRuntimeRow = new Option
        {
            Key = InterpRuntimeKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpRuntime,
            Description = lang.SettingsInterpRuntimeDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.Browse,
            ActionHandler = _ => PickInterpolationRuntimeAsync(),
            ActionStatus = DescribeInterpolationRuntime,
        };
        rows.Add(_interpRuntimeRow);

        _interpCoreRow = new Option
        {
            Key = InterpCoreKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpCore,
            Description = lang.SettingsInterpCoreDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsInterpPickCore,
            ActionHandler = _ => PickInterpolationCoreAsync(),
            ActionStatus = DescribeInterpolationCore,
        };
        rows.Add(_interpCoreRow);

        _interpUseCoreRow = new Option
        {
            Key = InterpUseCoreKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpCoreChoice,
            Description = lang.SettingsInterpCoreChoiceDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsInterpToggle,
            ActionHandler = _ =>
            {
                if (string.IsNullOrEmpty(InterpolationHub.Settings.CoreFile))
                {
                    PickInterpolationCoreAsync();
                    return;
                }

                InterpolationHub.SetUseAlternateCore(!InterpolationHub.Settings.UseAlternateCore);
                RefreshInterpolationStatus();
            },
            ActionStatus = () => InterpolationHub.Settings.UseAlternateCore
                ? lang.SettingsInterpUseAlternate
                : lang.SettingsInterpUseProduction,
        };
        rows.Add(_interpUseCoreRow);

        rows.Add(new Option
        {
            Key = InterpModelKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpModel,
            Description = lang.SettingsInterpModelValue,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.None,
        });

        _interpReprobeRow = new Option
        {
            Key = InterpReprobeKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsInterpReprobe,
            Description = lang.SettingsInterpReprobeDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsInterpReprobe,
            ActionHandler = _ =>
            {
                InterpolationHub.Reprobe();
                RefreshInterpolationStatus();
            },
            ActionStatus = () => string.Empty,
        };
        rows.Add(_interpReprobeRow);

        InterpolationHub.Changed -= OnInterpolationChanged;
        InterpolationHub.Changed += OnInterpolationChanged;
        RefreshInterpolationStatus();
        return rows;
    }

    private void OnInterpolationChanged() => DispatcherQueue?.TryEnqueue(RefreshInterpolationStatus);

    private void RefreshInterpolationStatus()
    {
        if (_interpStatusRow is { } row)
        {
            row.Description = BuildInterpolationStatusText();
        }

        _interpEnableRow?.NotifyActionStatusChanged();
        _interpRuntimeRow?.NotifyActionStatusChanged();
        _interpCoreRow?.NotifyActionStatusChanged();
        _interpUseCoreRow?.NotifyActionStatusChanged();
        _interpReprobeRow?.NotifyActionStatusChanged();
    }

    internal static string BuildInterpolationStatusText()
    {
        var lang = AppContext.AppLang;
        var read = AppContext.GetMpvProperty;
        if (read is null)
        {
            return lang.SettingsInterpStatusUnavailable;
        }

        var lines = new List<string>();
        var corePath = InterpolationHub.ActualCorePath;
        var mpvVersion = Read(read, "mpv-version");
        lines.Add(string.Format(CultureInfo.CurrentCulture,
            lang.SettingsInterpCoreActualFormat,
            InterpolationSupport.DescribeCore(corePath, mpvVersion)));

        var supports = InterpolationSupport.CoreSupportsVapourSynth(Read(read, "option-info/vf"));
        lines.Add(supports ? lang.SettingsInterpCoreSupported : lang.SettingsInterpCoreUnsupported);
        if (InterpolationHub.RestartPending)
        {
            lines.Add(lang.SettingsInterpCoreRestart);
        }

        var runtime = InterpolationHub.Runtime;
        lines.Add(runtime.Ready
            ? lang.SettingsInterpRuntimeReady
            : string.Format(CultureInfo.CurrentCulture, lang.SettingsInterpRuntimeIssueFormat,
                DescribeRuntimeIssue(runtime)));
        if (supports && runtime.Ready && InterpolationHub.PlaybackEnabled && !InterpolationRuntime.IsConfigured)
        {
            lines.Add(lang.SettingsInterpCoreRestart);
        }

        if (!InterpolationHub.PlaybackEnabled)
        {
            lines.Add(lang.SettingsInterpStatusOff);
        }
        else
        {
            var vf = Read(read, "vf");
            var filters = Read(read, "filters");
            var outputFps = ReadDouble(read, "estimated-vf-fps");
            var sourceFps = ReadDouble(read, "container-fps");
            if (InterpolationSupport.FilterIsActive(vf, filters, outputFps, sourceFps))
            {
                lines.Add(string.Format(CultureInfo.CurrentCulture, lang.SettingsInterpStatusMountedFormat,
                    Read(read, "estimated-vf-fps") ?? "?",
                    Read(read, "frame-drop-count") ?? "?"));
            }
            else if (InterpolationSupport.IsMounted(vf))
            {
                lines.Add(string.IsNullOrEmpty(InterpolationHub.LastFailure)
                    ? lang.SettingsInterpStatusWaiting
                    : lang.SettingsInterpStatusFailed);
            }
            else
            {
                lines.Add(lang.SettingsInterpStatusWaiting);
            }
        }

        return string.Join("\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));
    }

    private static string DescribeInterpolationRuntime()
    {
        var lang = AppContext.AppLang;
        var runtime = InterpolationHub.Runtime;
        if (string.IsNullOrWhiteSpace(InterpolationHub.Settings.RuntimeFolder))
        {
            return lang.SettingsInterpRuntimeNone;
        }

        return runtime.Ready
            ? lang.SettingsInterpRuntimeReady
            : string.Format(CultureInfo.CurrentCulture, lang.SettingsInterpRuntimeIssueFormat,
                DescribeRuntimeIssue(runtime));
    }

    private static string DescribeRuntimeIssue(InterpolationRuntimeState state) =>
        string.IsNullOrWhiteSpace(state.Detail) ? state.Issue ?? "unknown" : state.Detail;

    private static string DescribeInterpolationCore()
    {
        var lang = AppContext.AppLang;
        var settings = InterpolationHub.Settings;
        var selected = CoreBootstrap.ResolveSelectedCore(settings);
        var text = selected is null
            ? lang.SettingsInterpCoreNone
            : string.Format(CultureInfo.CurrentCulture, lang.SettingsInterpCoreSelectedFormat,
                System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(selected) ?? string.Empty) is { Length: > 0 } folder
                    ? folder
                    : "core",
                InterpolationSupport.ShortHash(selected));
        return InterpolationHub.RestartPending ? $"{text}\n{lang.SettingsInterpCoreRestart}" : text;
    }

    private async void PickInterpolationRuntimeAsync()
    {
        try
        {
            var owner = SettingsWindow.Instance?.AppWindow.Id ?? App.Window!.AppWindow.Id;
            var picker = new FolderPicker(owner);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is not { Length: > 0 } path)
            {
                return;
            }

            InterpolationHub.SetRuntimeFolder(path);
            RefreshInterpolationStatus();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "Interpolation runtime picker failed");
        }
    }

    private async void PickInterpolationCoreAsync()
    {
        try
        {
            var owner = SettingsWindow.Instance?.AppWindow.Id ?? App.Window!.AppWindow.Id;
            var picker = new FileOpenPicker(owner);
            picker.FileTypeFilter.Add(".dll");
            var file = await picker.PickSingleFileAsync();
            if (file?.Path is not { Length: > 0 } source)
            {
                return;
            }

            try
            {
                var imported = CoreBootstrap.Import(source);
                InterpolationHub.SetCoreFile(imported);
                InterpolationHub.SetUseAlternateCore(true);
            }
            catch (InvalidOperationException ex)
            {
                AppContext.AppLogger.Warn("Interpolation core rejected: {0}", ex.Message);
            }

            RefreshInterpolationStatus();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "Interpolation core picker failed");
        }
    }
}

/// <summary>
/// Keys owned by the RIFE card. Kept in one place because the browse tier, the
/// content group caption and the settings page itself all have to agree on the
/// same set; a row missing from one of them is either unreachable or filed
/// under the shader half of the leaf.
/// </summary>
internal static class InterpolationOptionKeys
{
    internal static readonly HashSet<string> All = new(StringComparer.Ordinal)
    {
        "InterpStatus",
        "ActionInterpEnable",
        "ActionInterpRuntime",
        "ActionInterpCore",
        "ActionInterpUseCore",
        "InterpModel",
        "ActionInterpReprobe",
    };
}
