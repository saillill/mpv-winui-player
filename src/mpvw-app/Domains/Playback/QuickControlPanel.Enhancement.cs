using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Interpolation;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Settings;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback;

public sealed partial class QuickControlPanel
{
    private enum Effect { Vsr, Hdr, Dlss5, Rife }
    private sealed record EffectRow(ToggleSwitch Switch, TextBlock Status);
    private readonly Dictionary<Effect, EffectRow> _rows = [];
    private readonly Dictionary<Effect, Button> _arrows = [];
    private Effect? _detail;
    private DispatcherTimer? _effectTimer;
    private ComboBox? _hdrModes;
    private TextBlock? _diagnostics;
    private bool _refreshing;
    private readonly Dictionary<Effect, Func<bool>> _readbacks = [];
    internal PlaybackEnhancements Effects { get; set; } = null!;

    private static string Title(Effect effect)
    {
        var lang = AppContext.AppLang;
        return effect switch
        {
            Effect.Vsr => lang.SettingsVsrAuto,
            Effect.Hdr => lang.SettingsHdrAutoMode,
            Effect.Dlss5 => lang.ShellDlss5Name,
            _ => lang.QuickRife,
        };
    }

    private static TextBlock Caption() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        VerticalAlignment = VerticalAlignment.Center,
    };

    private void BuildEnhancementOverview(StackPanel root)
    {
        FooterRow.Text = AppContext.AppLang.QuickScope;
        foreach (var effect in Enum.GetValues<Effect>()) AddEffectRow(root, effect);
        var lang = AppContext.AppLang;
        var reset = new Button
        {
            Content = new TextBlock { Text = lang.QuickReset, TextWrapping = TextWrapping.Wrap },
        };
        DescribeField(reset, lang.QuickReset, false);
        AutomationProperties.SetAutomationId(reset, "PlaybackEffectsReset");
        reset.Click += (_, _) =>
        {
            if (MpvConfOverrides.IsUserOwned("vf")) return;
            var defaults = AppContext.AppSetting;
            if (_rows[Effect.Vsr].Switch.IsEnabled) ChangeEffect(Effect.Vsr, defaults.VsrAutoEnabled);
            if (_rows[Effect.Hdr].Switch.IsEnabled && NvidiaUserData.HdrMode(defaults.HdrAutoMode) is { } mode)
                ChangeEffect(Effect.Hdr, mode != NvidiaHdrRequest.Off, mode);
            InterpolationHub.SetFileEnabled(null);
            RefreshEffects();
        };
        reset.IsEnabled = !MpvConfOverrides.IsUserOwned("vf");
        var defaultsLink = new Button { Content = lang.QuickEditDefaults };
        DescribeField(defaultsLink, lang.SettingsDefaultsLink, false);
        AutomationProperties.SetAutomationId(defaultsLink, "PlaybackEffectsDefaults");
        defaultsLink.Click += (_, _) => PlaybackDefaultsRequested?.Invoke();
        root.Children.Add(PanelButtonRow(reset, defaultsLink));
        root.Children.Add(PanelCompareButton());
        StartEffects();
    }

    private void AddEffectRow(StackPanel root, Effect effect)
    {
        var title = Title(effect);
        var status = Caption();
        var label = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(new TextBlock
        {
            Text = title, TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
        });
        label.Children.Add(status);
        var toggle = effect == Effect.Dlss5 ? CreateDlssSwitch(status) : new ToggleSwitch
        {
            MinWidth = 0, OnContent = string.Empty, OffContent = string.Empty,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (effect != Effect.Dlss5)
        {
            DescribeField(toggle, title, false);
            AutomationProperties.SetAutomationId(toggle, $"Playback{effect}Toggle");
            AutomationProperties.SetAutomationId(status, $"Playback{effect}Status");
            toggle.Toggled += (_, _) =>
            {
                if (_refreshing || !_rows.TryGetValue(effect, out var row) || row.Switch != toggle) return;
                ChangeEffect(effect, toggle.IsOn);
            };
        }
        _rows.Add(effect, new(toggle, status));
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(label);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        if (_detail is null)
        {
            var arrow = new Button
            {
                Content = new FontIcon { Glyph = "\uE76C", FontSize = 12 },
                Width = 32, Height = 36, MinWidth = 0, Padding = new Thickness(4),
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
            };
            DescribeField(arrow, $"{title} · {AppContext.AppLang.ShellOpenDetails}", false);
            AutomationProperties.SetAutomationId(arrow, $"Playback{effect}Details");
            arrow.Click += (_, _) => ShowEffectDetail(effect);
            _arrows[effect] = arrow;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(arrow);
        }
        root.Children.Add(PanelOptionCard(grid));
    }

    private void ShowEffectDetail(Effect effect)
    {
        ClearPage();
        _detail = effect;
        var lang = AppContext.AppLang;
        var root = PageHost;
        HeaderTitle.Text = Title(effect);
        BackButton.Visibility = Visibility.Visible;
        DragHint.Visibility = Visibility.Collapsed;
        FooterRow.Text = effect == Effect.Dlss5 ? lang.QuickGlobal : lang.QuickFile;
        AddEffectRow(root, effect);
        if (effect == Effect.Dlss5)
        {
            BuildDlssActions(root);
            BuildDlss5Settings(root);
        }
        else
        {
            var help = Caption();
            help.Text = effect switch
            {
                Effect.Hdr => lang.SettingsHelpHdrAutoMode,
                Effect.Vsr => lang.SettingsHelpVsrAuto,
                _ => lang.SettingsInterpEnableDesc,
            };
            root.Children.Add(help);
            if (effect == Effect.Hdr)
            {
                _hdrModes = PanelChoiceSelector(Title(effect),
                    ("Off", lang.OptionValueOff), ("Auto", lang.OptionValueAuto), ("On", lang.OptionValueOn));
                _hdrModes.SelectionChanged += (sender, _) =>
                {
                    if (!_refreshing && ReferenceEquals(sender, _hdrModes) && _hdrModes.SelectedItem is ComboBoxItem { Tag: string tag }
                        && Enum.TryParse<NvidiaHdrRequest>(tag, out var mode))
                        ChangeEffect(effect, mode != NvidiaHdrRequest.Off, mode);
                };
                root.Children.Add(PanelOptionCard(PanelSection(lang.SettingsHdrAutoMode, _hdrModes)));
            }
            _diagnostics = Caption();
            root.Children.Add(PanelGroup(effect == Effect.Rife ? lang.SettingsInterpStatus : lang.SettingsNvidiaStatus, _diagnostics));
        }
        StartEffects();
        PageScroll.ChangeView(null, 0, null, true);
        BackButton.Focus(FocusState.Programmatic);
    }

    private void StartEffects()
    {
        RefreshEffects();
        _effectTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _effectTimer.Tick += OnEffectTick;
        _effectTimer.Start();
    }

    private void StopEffects()
    {
        if (_effectTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= OnEffectTick;
            _effectTimer = null;
        }
        _readbacks.Clear();
        _rows.Clear();
        _arrows.Clear();
        _diagnostics = null;
        _hdrModes = null;
    }

    private void OnEffectTick(object? sender, object e)
    {
        if (!ReferenceEquals(sender, _effectTimer) || !IsLoaded) return;
        RefreshEffects();
        foreach (var check in _readbacks.Values)
        {
            if (!check()) FooterRow.Text = AppContext.AppLang.QuickRetry;
        }
        _readbacks.Clear();
    }

    private void ChangeEffect(Effect effect, bool on, NvidiaHdrRequest? mode = null)
    {
        if (MediaPlayer is not { } player) return;
        var lang = AppContext.AppLang;
        FooterRow.Text = _detail is null ? lang.QuickScope : lang.QuickFile;
        try
        {
            switch (effect)
            {
                case Effect.Vsr:
                    Effects.SetVsr(player, on);
                    _readbacks[effect] = () => PlaybackEnhancements.Vsr(player) == on;
                    break;
                case Effect.Hdr:
                    var target = mode ?? (on ? NvidiaHdrRequest.Auto : NvidiaHdrRequest.Off);
                    Effects.SetHdr(player, target);
                    _readbacks[effect] = () => PlaybackEnhancements.Hdr(player) == target;
                    break;
                case Effect.Rife:
                    InterpolationHub.SetFileEnabled(on);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Quick enhancement command failed");
            FooterRow.Text = lang.QuickRetry;
        }
        // The HDR script acknowledges mode changes asynchronously.
        if (effect != Effect.Hdr) RefreshEffects();
    }

    private void RefreshEffects()
    {
        if (_refreshing || _detail == Effect.Dlss5 || _rows.Count == 0) return;
        _refreshing = true;
        try
        {
            var lang = AppContext.AppLang;
            string? Read(string key) => PlaybackEnhancements.Read(MediaPlayer, key);
            var snapshot = SettingsPage.ReadNvidiaSnapshot(Read);
            var report = NvidiaReport.Evaluate(snapshot);
            var vsr = PlaybackEnhancements.Vsr(MediaPlayer);
            var hdr = PlaybackEnhancements.Hdr(MediaPlayer);
            var owned = snapshot.FilterChainOwnedByConfig;
            void Update(Effect effect, bool? requested, bool available, string reason)
            {
                if (!_rows.TryGetValue(effect, out var row)) return;
                row.Switch.Visibility = requested.HasValue ? Visibility.Visible : Visibility.Collapsed;
                row.Switch.IsEnabled = available && requested.HasValue;
                row.Switch.IsOn = requested == true;
                row.Status.Text = requested is null ? lang.QuickReadError : reason;
                AutomationProperties.SetHelpText(row.Switch, row.Status.Text);
            }
            Update(Effect.Vsr, vsr, !owned && snapshot.VideoLoaded,
                owned ? lang.SettingsNvidiaStatusConfigOwned : SettingsPage.Describe(report.Vsr, report.VsrScale));
            Update(Effect.Hdr, hdr is null ? null : hdr != NvidiaHdrRequest.Off, !owned && snapshot.VideoLoaded,
                owned ? lang.SettingsNvidiaStatusConfigOwned : SettingsPage.Describe(report.Hdr, null));
            if (_hdrModes is { } box)
            {
                box.IsEnabled = hdr.HasValue && !owned && snapshot.VideoLoaded;
                SelectTag(box, hdr?.ToString());
            }
            if (_rows.ContainsKey(Effect.Rife))
            {
                var supported = InterpolationSupport.CoreSupportsVapourSynth(Read("option-info/vf"));
                var ready = InterpolationHub.Runtime.Ready;
                var enabled = InterpolationHub.PlaybackEnabled;
                var reason = owned ? lang.SettingsNvidiaStatusConfigOwned
                    : !supported ? lang.QuickNoCore
                    : !ready ? lang.QuickNoRuntime
                    : !InterpolationRuntime.IsConfigured ? lang.SettingsInterpCoreRestart
                    : !enabled ? lang.SettingsNvidiaStatusOff
                    : !string.IsNullOrEmpty(InterpolationHub.LastFailure) ? lang.SettingsInterpStatusFailed
                    : InterpolationSupport.IsMounted(snapshot.FilterChain) ? lang.SettingsNvidiaStatusMounted
                    : lang.SettingsNvidiaStatusPending;
                Update(Effect.Rife, enabled, !owned && (enabled ||
                    (supported && ready && InterpolationRuntime.IsConfigured && snapshot.VideoLoaded)), reason);
            }
            if (_diagnostics is { } info)
            {
                info.Text = _detail == Effect.Rife ? SettingsPage.BuildInterpolationStatusText()
                    : $"{snapshot.Width} × {snapshot.Height} · {snapshot.SourceGamma ?? UnknownLabel}\n" +
                      $"{lang.SettingsNvidiaStatusOutput} · {Read("current-vo") ?? UnknownLabel} · {snapshot.TargetGamma ?? UnknownLabel}";
            }
        }
        finally { _refreshing = false; }
    }
}
