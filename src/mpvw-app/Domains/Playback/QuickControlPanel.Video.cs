using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Settings;
using mpv_winui.Domains.MpvConf;
using System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The quick panel groups picture adjustments, video filters and framing.
/// </summary>
public sealed partial class QuickControlPanel
{
    private void BuildPanelVideo(StackPanel root)
    {
        var lang = AppContext.AppLang;

        StackPanel PictureAdjustment(string label, string property) =>
            PanelSliderRow(label, NumberOption(property, QuickControlDefaults.PictureTrim), -100, 100, 1);

        root.Children.Add(PanelGroup(
            lang.SectionVideoImage,
            PictureAdjustment(lang.PanelBrightness, "brightness"),
            PictureAdjustment(lang.PanelContrast, "contrast"),
            PictureAdjustment(lang.PanelSaturation, "saturation")));

        var advancedPicture = new StackPanel { Spacing = PopupMetric("MpvSpaceS") };
        advancedPicture.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.PanelHue, NumberOption("hue", QuickControlDefaults.PictureTrim), -100, 100, 1)));
        advancedPicture.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.SettingsPictureGamma, NumberOption("gamma", QuickControlDefaults.PictureTrim), -100, 100, 1)));
        var rotation = ChoiceOption("video-rotate", "0");
        var zoom = NumberOption("video-zoom", 0);
        var zoomKnown = zoom.CurrentValue.IsKnown;
        var zoomOwned = zoom.IsMpvConfManaged();
        void Rotate()
        {
            var current = rotation.CurrentValue;
            if (current.IsKnown)
            {
                rotation.SetCommand(current.Value switch
                {
                    "90" => "180",
                    "180" => "270",
                    "270" => "0",
                    _ => "90",
                });
            }
        }

        root.Children.Add(PanelOptionCard(PanelButtonRow(
            PanelIconButton(lang.PanelRotate, "\uF13E", Rotate, rotation.IsMpvConfManaged(), rotation.CurrentValue.IsKnown),
            PanelIconButton(lang.PanelZoomIn, "\uF8C5",
                () => AdjustFileNumber(zoom, 0.1), zoomOwned, zoomKnown),
            PanelIconButton(lang.PanelZoomOut, "\uF8C7",
                () => AdjustFileNumber(zoom, -0.1), zoomOwned, zoomKnown),
            PanelIconButton(lang.PanelZoomReset, "\uEE8D", zoom.ResetCommand, zoomOwned, zoomKnown))));
        var aspect = ChoiceOption("video-aspect-override", "-2");
        var ratios = new (string Value, string Label)[]
        {
            ("-2", lang.OptionValueAspectAuto), ("16:9", "16:9"), ("4:3", "4:3"),
            ("2.35", "2.35:1"), ("1", "1:1"),
        };
        FieldReadResult<string> ReadRatio()
        {
            var current = aspect.CurrentValue;
            if (!current.IsKnown || !double.TryParse(current.Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value)) return current;
            var tag = value switch
            {
                -2 => "-2",
                _ when Math.Abs(value - 16d / 9) < 0.0001 => "16:9",
                _ when Math.Abs(value - 4d / 3) < 0.0001 => "4:3",
                _ when Math.Abs(value - 2.35) < 0.0001 => "2.35",
                _ when Math.Abs(value - 1) < 0.0001 => "1",
                _ => current.Value,
            };
            return FieldReadResult<string>.Known(tag);
        }
        root.Children.Add(PanelOptionCard(PanelChoiceRow(lang.SettingsAspect, aspect with { ReadCurrent = ReadRatio }, ratios)));
        root.Children.Add(PanelExpander(lang.MoreSettings, advancedPicture));
    }

    internal void BuildEnhancement(StackPanel root)
    {
        _panelDlss5Hint = null;
        BuildEnhancementOverview(root);
    }

    internal void BuildFilters(StackPanel root)
    {
        var lang = AppContext.AppLang;
        // The detailed effect toggles and geometry belong behind the same
        // disclosure as the less-used colour controls; the common three stay
        // on the first screen.
        FieldReadResult<bool> ReadEffect(string property, VideoFilterMode effect) =>
            ReadProperty(MediaPlayer, property, raw =>
            {
                var mode = VideoFilterSnapshot.Parse(raw).Mode;
                return FieldReadResult<bool>.Known(mode == effect || mode == VideoFilterMode.SharpenAndBlur);
            });

        ControlDescriptor<bool> Effect(string key, VideoFilterMode effect) =>
            new(key, ControlScope.CurrentFile, ControlSource.Composite,
                () => ReadEffect("vf", effect),
                FieldReadResult<bool>.Known(false),
                () => ReadEffect("option-info/vf/default-value", effect),
                on =>
                {
                    var live = ReadFilterChain("vf");
                    if (live.IsKnown)
                    {
                        var snapshot = VideoFilterSnapshot.Parse(live.Value);
                        MediaPlayer?.TrySetFileOption("vf", snapshot.Compose(snapshot.Toggle(effect, on)));
                    }
                },
                IsAdvanced: true,
                () => MpvConfOverrides.IsUserOwned("vf"));
        var sharpen = Effect("sharpen", VideoFilterMode.Sharpen);
        var blur = Effect("blur", VideoFilterMode.Blur);
        ToggleButton? sharpenButton = null;
        ToggleButton? blurButton = null;
        void RefreshEffects()
        {
            RefreshToggle(sharpenButton!, sharpen.CurrentValue);
            RefreshToggle(blurButton!, blur.CurrentValue);
        }
        sharpenButton = PanelToggleButton(lang.PanelSharpen, "\uF47D", sharpen, RefreshEffects);
        blurButton = PanelToggleButton(lang.PanelBlur, "\uF8FB", blur, RefreshEffects);

        var post = PanelToggleButton(
            lang.PanelPost,
            "\uF489",
            BooleanOption("deband", isAdvanced: true));

        var deinterlace = PanelToggleButton(
            lang.SettingsDeinterlace,
            "\uF2BE",
            BooleanOption("deinterlace", isAdvanced: true));

        root.Children.Add(PanelOptionCard(PanelButtonRow(sharpenButton, blurButton)));
        root.Children.Add(PanelOptionCard(PanelButtonRow(post, deinterlace)));
    }

    private ToggleSwitch CreateDlssSwitch(TextBlock status)
    {
        var lang = AppContext.AppLang;
        _panelDlss5Status = status;
        AutomationProperties.SetAutomationId(status, "PlaybackDlss5Status");
        _panelDlss5Toggle = new ToggleSwitch
        {
            // The card title already names the control; repeating On/Off
            // beside the thumb only widens an already narrow row.
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(_panelDlss5Toggle, "PlaybackDlss5Toggle");
        AutomationProperties.SetName(_panelDlss5Toggle, lang.ShellDlss5Name);
        _panelDlss5Toggle.Toggled += PanelDlss5_Toggled;

        ToolTipService.SetToolTip(_panelDlss5Toggle, lang.QuickGlobal);
        RefreshDlss5Card();
        EnsurePanelProbe();
        return _panelDlss5Toggle;
    }

    private void BuildDlssActions(StackPanel root)
    {
        var lang = AppContext.AppLang;
        _panelDlss5Compare = new Button
        {
            MinWidth = 0,
            Height = 32,
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = PopupMetric("MpvPopupCaptionFontSize"),
        };
        AutomationProperties.SetAutomationId(_panelDlss5Compare, "PlaybackDlss5Compare");
        ToolTipService.SetToolTip(_panelDlss5Compare, lang.SettingsDlss5CompareDesc);
        _panelDlss5Compare.Click += (_, _) =>
            Dlss5PreviewHub.ShowOriginal = !Dlss5PreviewHub.ShowOriginal;

        var settingsLabel = $"{lang.ShellDlss5Name} · {lang.SettingsTitle}";
        var iconContent = new FontIcon
        {
            Glyph = "\uE713",
            FontSize = PopupMetric("MpvPopupIconSize"),
        };
        var gear = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { iconContent, new TextBlock { Text = settingsLabel } },
            },
            MinWidth = 0,
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(gear, settingsLabel);
        AutomationProperties.SetName(gear, settingsLabel);
        AutomationProperties.SetAutomationId(gear, "PlaybackDlss5Settings");
        gear.Click += (_, _) => Dlss5SettingsRequested?.Invoke();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(gear);
        actions.Children.Add(_panelDlss5Compare);
        root.Children.Add(actions);
        RefreshDlss5Card();
    }

    private string? _panelDlss5Hint;
    private bool _panelProbeRequested;
    private bool _panelProbeInFlight;
    private Button? _panelDlss5Compare;

    /// <summary>
    /// The quick panel can be the first DLSS 5 surface in a fresh session. Use
    /// the same deduplicated probe as the settings card, once per shown video
    /// page, rather than requiring the user to visit settings first. A ready
    /// probe, an in-progress verification or an existing attempt is left
    /// untouched; this is UI on-demand triggering, not a second probe.
    /// </summary>
    private async void EnsurePanelProbe()
    {
        if (_panelProbeRequested
            || Dlss5PreviewHub.Probe.NgxStatus != Dlss5NgxStatus.Unknown
            || Dlss5PreviewHub.Verification.State != Dlss5VerificationState.NotAttempted)
        {
            return;
        }

        _panelProbeRequested = true;
        _panelProbeInFlight = true;
        RefreshDlss5Card();
        try
        {
            await SettingsDlss5Actions.ReprobeAsync();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 panel probe failed");
        }
        finally
        {
            _panelProbeInFlight = false;
            if (IsLoaded) RefreshDlss5Card();
        }
    }

    private void PanelDlss5_Toggled(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(sender, _panelDlss5Toggle) || _panelDlss5Updating || _panelDlss5Toggle is not { } toggle)
        {
            return;
        }

        _panelDlss5Updating = true;
        try
        {
            if (toggle.IsOn)
            {
                _panelDlss5Hint = null;
                if (!Dlss5BridgeSupport.CanPreview(Dlss5PreviewHub.Probe))
                {
                    toggle.IsOn = false;
                    return;
                }

                if (!Dlss5PreviewHub.TryBeginPreview(out var blocked))
                {
                    toggle.IsOn = false;
                    _panelDlss5Hint = blocked.Block is Dlss5MediaBlock.NoFile
                        or Dlss5MediaBlock.NoVideoFrame
                        or Dlss5MediaBlock.NoVideoTrack
                        or Dlss5MediaBlock.AudioCover
                        or Dlss5MediaBlock.PlayerMissing
                        ? AppContext.AppLang.SettingsDlss5NeedsVideo
                        : AppContext.AppLang.PanelDlss5Check;
                    return;
                }
            }
            else
            {
                _panelDlss5Hint = null;
                Dlss5PreviewHub.Enabled = false;
            }
        }
        finally
        {
            _panelDlss5Updating = false;
            RefreshDlss5Card();
        }
    }

    private void RefreshDlss5Card()
    {
        if (_panelDlss5Toggle is not { } toggle || _panelDlss5Status is not { } status)
        {
            return;
        }

        var lang = AppContext.AppLang;
        var verification = Dlss5PreviewHub.Verification;
        var enabled = Dlss5PreviewHub.Enabled;
        // As in Components, a successful loader probe is not a verified frame.
        var component = Dlss5ComponentInspector.Inspect(
            Dlss5PreviewHub.Settings.RuntimeFolder, Dlss5PreviewHub.Probe, verification);
        var canPreview = component.HasCompletePayload && component.ProbeCompleted
            && Dlss5BridgeSupport.CanPreview(Dlss5PreviewHub.Probe);
        var inProgress = verification.State == Dlss5VerificationState.InProgress;
        var failed = verification.State == Dlss5VerificationState.Failed;
        var probing = _panelProbeInFlight
            || SettingsDlss5Actions.ProbeRunning
            || (Dlss5PreviewHub.Probe.NgxStatus == Dlss5NgxStatus.Unknown && !_panelProbeRequested);
        var hdr = MediaPlayer is { } player
                  && player.TryGetPropertyString("video-out-params", out var outputParams)
                  && Dlss5FramePipeline.OutputIsPq(outputParams);
        var hdrSuffix = hdr ? " · HDR" : string.Empty;

        _panelDlss5Updating = true;
        try
        {
            toggle.IsOn = enabled && !failed;
            toggle.IsEnabled = !inProgress && ((enabled && !failed) || canPreview);
        }
        finally
        {
            _panelDlss5Updating = false;
        }

        var componentText = Dlss5ComponentText.Status(component);
        ToolTipService.SetToolTip(status, componentText);
        status.Text =
            (!component.HasCompletePayload ? componentText
            : probing ? lang.PanelDlss5Probing
            : !enabled && !string.IsNullOrEmpty(_panelDlss5Hint) ? _panelDlss5Hint
            : inProgress || (enabled && verification.State == Dlss5VerificationState.NotAttempted) ? lang.PanelDlss5Starting
            : component.Status == Dlss5ComponentStatus.Verified ? lang.PanelDlss5Available
            : failed || !canPreview ? lang.PanelDlss5Check
            : componentText) + hdrSuffix;
        if (_panelDlss5Compare is { } compare)
        {
            var original = Dlss5PreviewHub.ShowOriginal;
            compare.Content = original ? lang.PanelDlss5CompareEnhanced : lang.PanelDlss5CompareOriginal;
            compare.Visibility = enabled || original
                ? Visibility.Visible
                : Visibility.Collapsed;
            AutomationProperties.SetName(compare, original
                ? lang.PanelDlss5CompareEnhanced
                : lang.PanelDlss5CompareOriginal);
        }
    }
}
