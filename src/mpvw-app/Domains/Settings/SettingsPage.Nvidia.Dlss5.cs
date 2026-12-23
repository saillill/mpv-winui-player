using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings.Controls;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The DLSS 5 card: what this machine and this payload can actually do, and the
/// controls that change it.
///
/// <para>**What changed from the previous round, and why.** That round shipped a
/// read-only sentence built from a hard-coded verdict, and it said the video
/// path could never satisfy Neural Rendering. The research it rested on was
/// wrong in a way that mattered: community projects already run the same kernel
/// on this class of card by synthesising the guides a decoder does not produce,
/// and this machine's driver (621.47) is above the floor those projects state.
/// The correction is not a rewording. It is a real adapter -- probe, import,
/// parameters, process, fallback -- whose every claim comes from a measurement
/// taken here, and which says "community, unsigned" where that is the truth.</para>
///
/// <para>**Why the row is still honest about the missing half.** NVIDIA's own
/// SDK is not public and no DLSS-NR model is present in this machine's driver
/// payload; nothing is redistributed with this app. So the card distinguishes
/// four things that used to be one: an official signed runtime (usable when the
/// user supplies one), a community unsigned runtime, a forwarder that only looks
/// like one, and this app's own D3D12 self-check pass. The badge over the video
/// names the same backend the status line names.</para>
/// </summary>
public sealed partial class SettingsPage
{
    /// <summary>Row key for the status line; like the NVIDIA status row it has no AppSettings property.</summary>
    private const string Dlss5StatusKey = "NvidiaDlss5Status";

    private const string Dlss5PickKey = "ActionDlss5PickRuntime";
    private const string Dlss5ReprobeKey = "ActionDlss5Reprobe";
    private const string Dlss5StrengthKey = "ActionDlss5Strength";
    private const string Dlss5RateKey = "ActionDlss5Rate";
    private const string Dlss5UseKey = "ActionDlss5Preview";
    private const string Dlss5MaskKey = "ActionDlss5CharacterMask";
    private const string Dlss5SkinKey = "ActionDlss5Skin";
    private const string Dlss5CompareKey = "ActionDlss5Compare";
    private const string Dlss5RenoDxResetKey = "ActionDlss5RenoDxReset";
    private const string Dlss5ToneKey = "ActionDlss5RenoDxTone";
    private const string Dlss5StructureKey = "ActionDlss5RenoDxStructure";
    private const string Dlss5DetailKey = "ActionDlss5RenoDxDetail";
    private const string Dlss5ColourKey = "ActionDlss5RenoDxColour";
    private const string Dlss5StabilityKey = "ActionDlss5RenoDxStability";
    private const string Dlss5PassesKey = "ActionDlss5RenoDxPasses";
    private const string Dlss5ResolutionKey = "ActionDlss5RenoDxResolution";

    /// <summary>
    /// Where Windows keeps one subkey per display adapter, with the description
    /// and the driver version the driver itself registered.
    /// </summary>
    private const string DisplayClassKey =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    private static Task<Dlss5Machine>? _dlss5Probe;

    private Option? _dlss5Row;
    private Option? _dlss5PickRow;
    private Option? _dlss5StrengthRow;
    private Option? _dlss5RateRow;
    private Option? _dlss5UseRow;
    private Option? _dlss5CompareRow;

    /// <summary>
    /// The dispatcher captured on the UI thread. The preview loop publishes its
    /// verdict from a thread-pool thread, and reading <c>Page.DispatcherQueue</c>
    /// from there would be a cross-thread property read; this field is what the
    /// hub handler uses instead.
    /// </summary>
    private Microsoft.UI.Dispatching.DispatcherQueue? _dlss5Dispatcher;

    /// <summary>The adapter read, started once per session and shared by every visit to the card.</summary>
    private static Task<Dlss5Machine> Dlss5Probe => _dlss5Probe ??= Task.Run(ReadDlss5Machine);

    /// <summary>True once this page has attached its lifecycle handlers.</summary>
    private bool _dlss5LifetimeHooked;

    /// <summary>
    /// True between this page's <c>Unloaded</c> and its next <c>Loaded</c>. A
    /// refresh that was queued before the page went away must not touch the
    /// visual tree afterwards.
    /// </summary>
    private bool _dlss5PageUnloaded;

    /// <summary>
    /// Ties this page's subscription to its lifetime. The hub is static and the
    /// page is not: a closed settings window used to stay subscribed through
    /// <see cref="Dlss5PreviewHub.Changed"/>, and a later verdict then ran
    /// <see cref="RefreshDlss5Status"/> against a disposed visual tree. Round 17
    /// measured that as an 80004003 (E_POINTER) fail-fast after the settings
    /// window had been opened and closed several times.
    /// </summary>
    private void HookDlss5PageLifetime()
    {
        if (_dlss5LifetimeHooked)
        {
            return;
        }
        _dlss5LifetimeHooked = true;

        Loaded += (_, _) =>
        {
            _dlss5PageUnloaded = false;
            Dlss5PreviewHub.Changed -= OnDlss5HubChanged;
            Dlss5PreviewHub.Changed += OnDlss5HubChanged;
            RefreshDlss5Status();
        };
        Unloaded += (_, _) =>
        {
            _dlss5PageUnloaded = true;
            Dlss5PreviewHub.Changed -= OnDlss5HubChanged;
        };
    }

    /// <summary>
    /// Builds the card's rows and starts the adapter read plus the first bridge
    /// probe. Both are asynchronous and both publish into the rows that are on
    /// screen when they land.
    /// </summary>
    private List<Option> BuildDlss5Options()
    {
        var lang = AppContext.AppLang;
        var rows = new List<Option>();
        _dlss5Dispatcher = DispatcherQueue;
        HookDlss5PageLifetime();

        _dlss5Row = new Option
        {
            Key = Dlss5StatusKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Status,
            Description = lang.SettingsDlss5Reading,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.None,
        };
        rows.Add(_dlss5Row);

        _dlss5PickRow = new Option
        {
            Key = Dlss5PickKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5ChooseRuntime,
            Description = lang.SettingsDlss5ChooseRuntimeDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsDlss5ChooseRuntime,
            ActionHandler = _ => PickDlss5RuntimeAsync(),
            ActionStatus = () => DescribeDlss5Runtime(),
        };
        rows.Add(_dlss5PickRow);

        rows.Add(new Option
        {
            Key = Dlss5ReprobeKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Reprobe,
            Description = lang.SettingsDlss5ReprobeDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsDlss5Reprobe,
            // Fire-and-forget on purpose: the row shows progress through the
            // hub, and the handler is Action<Option>. Naming the parameter
            // keeps `_` a discard rather than an assignment to it.
            ActionHandler = option => _ = ReprobeDlss5Async(),
            ActionStatus = () => string.Empty,
        });

        _dlss5StrengthRow = new Option
        {
            Key = Dlss5StrengthKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5NrIntensity,
            Description = lang.SettingsDlss5NrIntensityDesc,
            // Actual RenoDX key, not the old host bridge's 0..100 blend. The
            // Generic 10.8.0 panel stops this key at 1.0.
            Type = OptionType.Double,
            Min = 0.0,
            Max = 1.0,
            Step = 0.05,
            RangeSlider = true,
            Getter = () => Dlss5RenoDxConfig.GetDouble("NRIntensity"),
            Setter = v => Dlss5RenoDxConfig.SetDouble("NRIntensity", (double)v!),
            ResetAction = () => Dlss5RenoDxConfig.SetDouble("NRIntensity",
                Dlss5RenoDxConfig.FieldFor("NRIntensity").Default),
        };
        rows.Add(_dlss5StrengthRow);

        var mask = new Option
        {
            Key = Dlss5MaskKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5CharacterMask,
            Description = lang.SettingsDlss5CharacterMaskDesc,
            Type = OptionType.Boolean,
            Getter = () => Dlss5RenoDxConfig.GetBool("NRAutoMask"),
            Setter = v => Dlss5RenoDxConfig.SetBool("NRAutoMask", v is true),
            ResetAction = () => Dlss5RenoDxConfig.SetBool("NRAutoMask", true),
        };
        rows.Add(mask);

        var skin = new Option
        {
            Key = Dlss5SkinKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Skin,
            Description = lang.SettingsDlss5SkinDesc,
            Type = OptionType.Double,
            Min = -1.0,
            Max = 1.0,
            Step = 0.05,
            RangeSlider = true,
            Getter = () => Dlss5RenoDxConfig.GetDouble("NRSkinStructure"),
            Setter = v => Dlss5RenoDxConfig.SetDouble("NRSkinStructure", (double)v!),
            ResetAction = () => Dlss5RenoDxConfig.SetDouble("NRSkinStructure",
                Dlss5RenoDxConfig.FieldFor("NRSkinStructure").Default),
        };
        rows.Add(skin);

        _dlss5CompareRow = new Option
        {
            Key = Dlss5CompareKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Compare,
            Description = lang.SettingsDlss5CompareDesc,
            Type = OptionType.Boolean,
            Getter = () => Dlss5PreviewHub.ShowOriginal,
            Setter = v => Dlss5PreviewHub.ShowOriginal = v is true,
        };
        rows.Add(_dlss5CompareRow);

        Option RenoDouble(string key, string label, string description, double min, double max, double step) =>
            new()
            {
                Key = key,
                Category = lang.SettingsCategoryVideo,
                Label = label,
                Description = description,
                Type = OptionType.Double,
                Min = min,
                Max = max,
                Step = step,
                RangeSlider = true,
                Getter = () => Dlss5RenoDxConfig.GetDouble(key switch
                {
                    Dlss5ToneKey => "NRLocalTone",
                    Dlss5StructureKey => "NRLocalStructure",
                    Dlss5DetailKey => "NRTransferStrength",
                    Dlss5ColourKey => "NRColorStrength",
                    Dlss5PassesKey => "NRPasses",
                    Dlss5ResolutionKey => "NRResolutionScale",
                    _ => "NRIntensity",
                }),
                Setter = v =>
                {
                    var mapped = key switch
                    {
                        Dlss5ToneKey => "NRLocalTone",
                        Dlss5StructureKey => "NRLocalStructure",
                        Dlss5DetailKey => "NRTransferStrength",
                        Dlss5ColourKey => "NRColorStrength",
                        Dlss5PassesKey => "NRPasses",
                        Dlss5ResolutionKey => "NRResolutionScale",
                        _ => "NRIntensity",
                    };
                    Dlss5RenoDxConfig.SetDouble(mapped, (double)v!);
                },
                ResetAction = () =>
                {
                    var mapped = key switch
                    {
                        Dlss5ToneKey => "NRLocalTone",
                        Dlss5StructureKey => "NRLocalStructure",
                        Dlss5DetailKey => "NRTransferStrength",
                        Dlss5ColourKey => "NRColorStrength",
                        Dlss5PassesKey => "NRPasses",
                        Dlss5ResolutionKey => "NRResolutionScale",
                        _ => "NRIntensity",
                    };
                    Dlss5RenoDxConfig.SetDouble(mapped, Dlss5RenoDxConfig.FieldFor(mapped).Default);
                },
            };

        var tone = RenoDouble(Dlss5ToneKey, lang.SettingsDlss5NrTone,
            lang.SettingsDlss5NrToneDesc, 0.0, 2.0, 0.05);
        var structure = RenoDouble(Dlss5StructureKey, lang.SettingsDlss5NrStructure,
            lang.SettingsDlss5NrStructureDesc, 0.0, 2.0, 0.05);
        var detail = RenoDouble(Dlss5DetailKey, lang.SettingsDlss5NrDetail,
            lang.SettingsDlss5NrDetailDesc, 0.0, 1.0, 0.05);
        var colour = RenoDouble(Dlss5ColourKey, lang.SettingsDlss5NrColour,
            lang.SettingsDlss5NrColourDesc, 0.0, 1.0, 0.05);
        var passes = RenoDouble(Dlss5PassesKey, lang.SettingsDlss5NrPasses,
            lang.SettingsDlss5NrPassesDesc, 1.0, 4.0, 1.0);
        var resolution = RenoDouble(Dlss5ResolutionKey, lang.SettingsDlss5NrResolution,
            lang.SettingsDlss5NrResolutionDesc, 0.33, 1.0, 0.01);
        var stability = new Option
        {
            Key = Dlss5StabilityKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5NrStability,
            Description = lang.SettingsDlss5NrStabilityDesc,
            Type = OptionType.StringList,
            AllowCustom = false,
            Choices = new List<OptionChoice>
            {
                new("0", lang.SettingsDlss5NrStabilityAuto),
                new("1", lang.SettingsDlss5NrStabilityOff),
                new("2", lang.SettingsDlss5NrStabilityAlways),
            },
            Getter = () => Math.Round(Dlss5RenoDxConfig.GetDouble("NRDetailStability"))
                .ToString(CultureInfo.InvariantCulture),
            Setter = v =>
            {
                if (int.TryParse(v as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode))
                {
                    Dlss5RenoDxConfig.SetDouble("NRDetailStability", mode);
                }
            },
            ResetAction = () => Dlss5RenoDxConfig.SetDouble("NRDetailStability", 0),
        };
        rows.Add(stability);
        rows.Add(tone);
        rows.Add(structure);
        rows.Add(detail);
        rows.Add(colour);
        rows.Add(passes);
        rows.Add(resolution);

        rows.Add(new Option
        {
            Key = Dlss5RenoDxResetKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5RenoDxReset,
            Description = lang.SettingsDlss5RenoDxResetDesc,
            Type = OptionType.Action,
            ActionKind = OptionActionKind.Button,
            ActionLabel = lang.SettingsDlss5RenoDxReset,
            ActionHandler = _ =>
            {
                Dlss5RenoDxConfig.ResetDefaults();
                foreach (var row in rows)
                {
                    row.NotifyValueChanged();
                }
            },
            ActionStatus = () => lang.SettingsDlss5NextStart,
        });

        _dlss5RateRow = new Option
        {
            Key = Dlss5RateKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Rate,
            Description = lang.SettingsDlss5RateDesc,
            // Three fixed cadences, because the loop is paced by mpv's presented
            // frames and cannot invent a rate between them. A combo rather than
            // a cycling button: the set is small, fixed, and worth seeing.
            Type = OptionType.StringList,
            AllowCustom = false,
            Choices = Dlss5BridgeSupport.FrameRateSteps
                .Select(rate => new OptionChoice(
                    rate.ToString(CultureInfo.InvariantCulture),
                    string.Format(CultureInfo.CurrentCulture, lang.ShellDlss5FpsFormat, rate)))
                .ToList(),
            Getter = () => Dlss5PreviewHub.Settings.FramesPerSecond.ToString(CultureInfo.InvariantCulture),
            Setter = v =>
            {
                if (int.TryParse(v as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rate))
                {
                    Dlss5PreviewHub.SetFrameRate(rate);
                }
            },
        };
        rows.Add(_dlss5RateRow);

        _dlss5UseRow = new Option
        {
            Key = Dlss5UseKey,
            Category = lang.SettingsCategoryVideo,
            Label = lang.SettingsDlss5Use,
            Description = lang.SettingsDlss5UseDesc,
            // A real switch, not a button that says "on" in a sentence. Turning
            // it on is the same explicit attempt the button used to start: one
            // frame through the preview loop, which is the only thing that can
            // verify the runtime. While that attempt is in progress the switch is
            // disabled (Q15), and a failure turns it back off from the player
            // page, which is what ValueChanged exists for.
            Type = OptionType.Boolean,
            Getter = () => Dlss5PreviewHub.Enabled,
            Setter = v =>
            {
                if (v is true)
                {
                    if (!Dlss5BridgeSupport.CanPreview(Dlss5PreviewHub.Probe))
                    {
                        RefreshDlss5Status();
                        return;
                    }

                    if (!Dlss5PreviewHub.TryBeginPreview(out var blocked))
                    {
                        ShowDlss5NeedsVideoHint(blocked);
                        RefreshDlss5Status();
                        return;
                    }
                }
                else
                {
                    Dlss5PreviewHub.Enabled = false;
                }

                RefreshDlss5Status();
            },
        };
        rows.Add(_dlss5UseRow);

        WatchDlss5Probe();
        if (!SettingsDlss5Actions.ProbeRunning)
        {
            _ = ReprobeDlss5Async();
        }
        else
        {
            RefreshDlss5Status();
        }

        Dlss5PreviewHub.Changed -= OnDlss5HubChanged;
        Dlss5PreviewHub.Changed += OnDlss5HubChanged;
        return rows;
    }

    private int _dlss5HintGeneration;

    /// <summary>
    /// A light, non-modal hint for a refused enable. It deliberately does not
    /// publish a failed verification: no frame was attempted, so the previous
    /// verification record (if any) stays as it was.
    /// </summary>
    private void ShowDlss5NeedsVideoHint(Dlss5MediaDecision decision)
    {
        if (_dlss5PageUnloaded)
        {
            return;
        }

        var lang = AppContext.AppLang;
        PageStatusBar.Severity = InfoBarSeverity.Informational;
        PageStatusBar.Message = lang.SettingsDlss5NeedsVideo;
        PageStatusBar.IsOpen = true;

        var generation = ++_dlss5HintGeneration;
        _ = CloseDlss5HintAsync(generation, lang.SettingsDlss5NeedsVideo);
    }

    private async Task CloseDlss5HintAsync(int generation, string message)
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        _dlss5Dispatcher?.TryEnqueue(() =>
        {
            if (!_dlss5PageUnloaded
                && generation == _dlss5HintGeneration
                && string.Equals(PageStatusBar.Message, message, StringComparison.Ordinal))
            {
                PageStatusBar.IsOpen = false;
            }
        });
    }

    private void OnDlss5HubChanged() => _dlss5Dispatcher?.TryEnqueue(RefreshDlss5Status);

    /// <summary>
    /// The window's own close path, in addition to <c>Unloaded</c>: a queued
    /// refresh must not run against a page whose window is gone.
    /// </summary>
    internal void DetachDlss5Hub()
    {
        _dlss5PageUnloaded = true;
        Dlss5PreviewHub.Changed -= OnDlss5HubChanged;
    }

    /// <summary>Publishes the verdict once the adapter read lands, on the UI thread.</summary>
    private void WatchDlss5Probe()
    {
        var probe = Dlss5Probe;
        if (probe.IsCompleted)
        {
            RefreshDlss5Status();
            return;
        }

        _ = probe.ContinueWith(
            _ => _dlss5Dispatcher?.TryEnqueue(RefreshDlss5Status),
            TaskScheduler.Default);
    }

    /// <summary>Re-publishes the card. Called with the other NVIDIA row's refresh.</summary>
    private void RefreshDlss5Status()
    {
        if (_dlss5PageUnloaded)
        {
            return;
        }
        if (_dlss5Row is { } row)
        {
            row.Description = BuildDlss5StatusText();
        }

        if (_dlss5UseRow is { } useRow)
        {
            // The switch is the honest state, and it is disabled while the
            // attempt it started is still running: a switch the user can flip
            // twice mid-verification would report a second request as a second
            // result. When there is nothing to start it stays off and disabled,
            // and the status line says which part is missing.
            var inProgress = Dlss5PreviewHub.Verification.State == Dlss5VerificationState.InProgress;
            useRow.IsEnabled = !inProgress
                && (Dlss5PreviewHub.Enabled || Dlss5BridgeSupport.CanPreview(Dlss5PreviewHub.Probe));
            // While the attempt runs the row shows a spinner instead of a switch:
            // the user asked for a verification, and a control that merely refused
            // input would read as "unavailable" rather than "in progress".
            useRow.Busy = inProgress;
            useRow.NotifyValueChanged();
            useRow.NotifyActionStatusChanged();
        }

        _dlss5PickRow?.NotifyActionStatusChanged();
        _dlss5StrengthRow?.NotifyValueChanged();
        _dlss5RateRow?.NotifyValueChanged();
        _dlss5CompareRow?.NotifyValueChanged();
    }

    /// <summary>
    /// The status text: every note that holds, then what was read, then the
    /// verdict for this session's real-frame attempt. The notes are computed by
    /// <see cref="Dlss5BridgeSupport.Evaluate(Dlss5BridgeProbe)"/>; nothing here
    /// is a constant decided at design time.
    /// </summary>
    private static string BuildDlss5StatusText()
    {
        var probe = Dlss5PreviewHub.Probe;
        var verification = Dlss5PreviewHub.Verification;
        var state = Dlss5ComponentInspector.Inspect(
            Dlss5PreviewHub.Settings.RuntimeFolder, probe, verification);
        var notes = Dlss5BridgeSupport.Evaluate(probe, verification);
        // Before the first probe the legacy note says "no runtime imported". An
        // empty preference is not that: it resolves to the deployed default
        // folder. Skip the note once the default folder actually holds a host.
        var text = string.Join(" · ", notes
            .Where(note => note != Dlss5BridgeNote.RuntimeNotConfigured || !state.HasHost)
            .Select(DescribeDlss5BridgeNote)
            .Where(note => !string.IsNullOrEmpty(note)));

        Dlss5Machine? machine = Dlss5Probe.IsCompletedSuccessfully ? Dlss5Probe.Result : null;
        var read = DescribeDlss5Machine(machine);
        var parts = new[] { Dlss5ComponentText.Status(state), text, read }
            .Where(part => !string.IsNullOrEmpty(part));
        return string.Join("\n", parts);
    }

    /// <summary>
    /// The failure in the user's language, from the stage the host named.
    /// Shared with the playback InfoBar, which must not print result codes,
    /// feature numbers or DLL paths; those stay in <see cref="Dlss5Verification.Detail"/>
    /// and the log.
    /// </summary>
    internal static string DescribeDlss5Failure(Dlss5Verification verification)
    {
        var lang = AppContext.AppLang;
        if (verification.Detail.Contains("HLG", StringComparison.OrdinalIgnoreCase))
        {
            return lang.SettingsDlss5HlgUnsupported;
        }
        return verification.Failure switch
        {
            Dlss5FailureKind.FeatureCreateRefused => lang.SettingsDlss5FailureFeatureCreate,
            Dlss5FailureKind.PlatformRejected => lang.SettingsDlss5FailurePlatform,
            Dlss5FailureKind.ArchitectureUnsupported => lang.SettingsDlss5FailureArchitecture,
            Dlss5FailureKind.OutOfMemory => lang.SettingsDlss5FailureMemory,
            // Both mean "the optional host did not come up"; the executable
            // name belongs in the settings diagnostics, not a playback toast.
            Dlss5FailureKind.BridgeMissing or Dlss5FailureKind.SessionRefused =>
                lang.SettingsDlss5FailureSession,
            Dlss5FailureKind.CaptureMissing => lang.SettingsDlss5FailureCapture,
            Dlss5FailureKind.CaptureUndecodable => lang.SettingsDlss5FailureDecode,
            Dlss5FailureKind.InvalidOutput => lang.SettingsDlss5FailureOutput,
            Dlss5FailureKind.Timeout => lang.SettingsDlss5FailureTimeout,
            _ => lang.SettingsDlss5VerificationFailedShort,
        };
    }

    private static string DescribeDlss5BridgeNote(Dlss5BridgeNote note)
    {
        var lang = AppContext.AppLang;
        return note switch
        {
            Dlss5BridgeNote.RuntimeNotConfigured => lang.SettingsDlss5RuntimeNone,
            Dlss5BridgeNote.RuntimeMissing => lang.SettingsDlss5RuntimeMissing,
            Dlss5BridgeNote.RuntimeUnloadable => lang.SettingsDlss5RuntimeUnloadable,
            Dlss5BridgeNote.RuntimeIsShim => lang.SettingsDlss5RuntimeShim,
            Dlss5BridgeNote.RuntimeIsCommunity => lang.SettingsDlss5RuntimeCommunity,
            Dlss5BridgeNote.NgxBackendNotBuilt => lang.SettingsDlss5NgxAbsent,
            Dlss5BridgeNote.NgxRuntimeLoaded => lang.SettingsDlss5NgxLoaded,
            Dlss5BridgeNote.NgxVerificationPending => lang.SettingsDlss5VerificationPending,
            Dlss5BridgeNote.NgxVerificationVerified => lang.SettingsDlss5VerificationVerified,
            Dlss5BridgeNote.NgxVerificationFailed => lang.SettingsDlss5VerificationFailedShort,
            Dlss5BridgeNote.NgxRuntimeMissing => lang.SettingsDlss5NgxRuntimeMissing,
            Dlss5BridgeNote.NgxRuntimeShim => lang.SettingsDlss5NgxRuntimeShim,
            Dlss5BridgeNote.NgxRuntimeUnloadable => lang.SettingsDlss5NgxRuntimeUnloadable,
            Dlss5BridgeNote.NgxCoreMissing => lang.SettingsDlss5NgxCoreMissing,
            Dlss5BridgeNote.NgxCoreIncomplete => lang.SettingsDlss5NgxCoreIncomplete,
            Dlss5BridgeNote.NgxContractStub => lang.SettingsDlss5NgxContractStub,
            Dlss5BridgeNote.NoNvidiaAdapter => lang.SettingsDlss5NoAdapter,
            Dlss5BridgeNote.GpuUnavailable => lang.SettingsDlss5GpuUnavailable,
            Dlss5BridgeNote.FixtureIsNotDlss => lang.SettingsDlss5Fixture,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// What was read: the adapter, its driver, then the runtime's own state and
    /// signature. An empty string when there is no adapter to describe -- the
    /// notes already say so, and repeating it would read as two findings.
    /// </summary>
    private static string DescribeDlss5Machine(Dlss5Machine? machine)
    {
        if (machine is not { } read || !read.NvidiaAdapterFound || string.IsNullOrWhiteSpace(read.AdapterName))
        {
            return string.Empty;
        }

        var lang = AppContext.AppLang;
        var text = string.Format(CultureInfo.CurrentCulture, lang.SettingsDlss5MachineFormat, read.AdapterName);
        return read.DriverVersion is { } driver
            ? $"{text} · {string.Format(CultureInfo.CurrentCulture, lang.SettingsDlss5DriverFormat, driver)}"
            : text;
    }

    /// <summary>
    /// One line for the runtime row's status: the chosen folder and the state
    /// the probe found, including the SHA-256 prefix of the file it judged. The
    /// hash is there because "the runtime you think you installed" and "the file
    /// Windows loaded" are not always the same file.
    /// </summary>
    private static string DescribeDlss5Runtime()
    {
        var state = Dlss5ComponentInspector.Inspect(
            Dlss5PreviewHub.Settings.RuntimeFolder,
            Dlss5PreviewHub.Probe,
            Dlss5PreviewHub.Verification);
        return $"{Dlss5ComponentText.Location(state)}\n{Dlss5ComponentText.Status(state)}";
    }

    /// <summary>
    /// Lets the user point at a payload they already have. Nothing is copied and
    /// nothing is downloaded: the folder is recorded and then read, which is what
    /// keeps this app out of the business of redistributing someone else's
    /// runtime.
    /// </summary>
    private async void PickDlss5RuntimeAsync() => await SettingsDlss5Actions.PickFolderAsync();

    /// <summary>Runs the bridge's own probe and publishes the result to both windows.</summary>
    private async Task ReprobeDlss5Async()
    {
        try
        {
            await SettingsDlss5Actions.ReprobeAsync();
        }
        finally
        {
            _dlss5Dispatcher?.TryEnqueue(RefreshDlss5Status);
        }
    }

    /// <summary>
    /// Reads the display adapters once and keeps the NVIDIA one.
    ///
    /// The display class registry rather than WMI or DXGI: it is the same data
    /// Win32_VideoController reports -- <c>DriverDesc</c> and <c>DriverVersion</c>
    /// per instance -- and it is a plain key read. WMI was tried first and threw
    /// <c>TypeInitializationException</c> out of <c>System.Management.MTAHelper</c>
    /// on this machine, which turned a failed read into "no NVIDIA adapter"; DXGI
    /// carries the name but not the driver version, and the version is a fact the
    /// card reports.
    /// </summary>
    private static Dlss5Machine ReadDlss5Machine()
    {
        try
        {
            using var displayClass = Registry.LocalMachine.OpenSubKey(DisplayClassKey);
            if (displayClass is null)
            {
                return new Dlss5Machine(Dlss5AdapterRead.Unreadable, null, null, null);
            }

            foreach (var instanceName in displayClass.GetSubKeyNames())
            {
                using var instance = displayClass.OpenSubKey(instanceName);
                if (instance?.GetValue("DriverDesc") is not string description
                    || !description.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var version = NvidiaDriverVersion.Parse(instance.GetValue("DriverVersion") as string);
                return new Dlss5Machine(Dlss5AdapterRead.Found, description, version?.Major, version?.Minor);
            }

            return new Dlss5Machine(Dlss5AdapterRead.NotFound, null, null, null);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 adapter read failed");
            return new Dlss5Machine(Dlss5AdapterRead.Unreadable, null, null, null);
        }
    }
}
