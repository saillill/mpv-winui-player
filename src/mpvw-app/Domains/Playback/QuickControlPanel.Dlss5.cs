using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Infrastructure.Controls;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Nested DLSS 5 detail in the quick control panel. All rows are the same ten
/// RenoDX [RenoDX.DLSS5] keys as the settings page; no other key is written.
/// </summary>
public sealed partial class QuickControlPanel
{
    private readonly List<Action> _dlss5Refreshers = [];
    private bool _dlss5PanelUpdating;

    private void ConfigResult(bool success)
    {
        var lang = AppContext.AppLang;
        FooterRow.Text = success ? lang.QuickGlobal : lang.QuickGlobal + " " + lang.QuickWriteError;
        RefreshDlss5Sliders();
    }

    private void BuildDlss5Settings(StackPanel root)
    {
        _dlss5Refreshers.Clear();
        _dlss5PanelRefresh = RefreshDlss5Sliders;
        Dlss5RenoDxConfig.Reload();
        var lang = AppContext.AppLang;

        var path = Dlss5RenoDxConfig.IniPath(Dlss5HostFolder.Resolve(Dlss5PreviewHub.Settings.RuntimeFolder));
        var canEdit = System.IO.File.Exists(path);
        var note = new TextBlock
        {
            Text = canEdit ? lang.SettingsDlss5NextStart : lang.QuickNoIni,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        root.Children.Add(note);
        if (!canEdit) return;
        var fields = new StackPanel { Spacing = 4 };
        root.Children.Add(fields);
        root = fields;

        var mask = new ToggleSwitch
        {
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0,
            IsOn = Dlss5RenoDxConfig.GetBool("NRAutoMask"),
        };
        AutomationProperties.SetAutomationId(mask, "PlaybackDlss5CharacterMask");
        AutomationProperties.SetName(mask, lang.SettingsDlss5CharacterMask);
        var maskHeader = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        maskHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        maskHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        maskHeader.Children.Add(new TextBlock
        {
            Text = lang.SettingsDlss5CharacterMask,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        Grid.SetColumn(mask, 1);
        maskHeader.Children.Add(mask);
        root.Children.Add(PanelOptionCard(maskHeader));

        ToggleSwitch? maskToggle = mask;
        void ApplyMask()
        {
            if (_dlss5PanelUpdating)
            {
                return;
            }
            ConfigResult(Dlss5RenoDxConfig.SetBool("NRAutoMask", maskToggle?.IsOn == true));
        }
        mask.Toggled += (_, _) => ApplyMask();
        _dlss5Refreshers.Add(() => mask.IsOn = Dlss5RenoDxConfig.GetBool("NRAutoMask"));

        AddConfigSlider(root, "NRSkinStructure", lang.SettingsDlss5Skin, -1, 1, 0.05, enabled: () => maskToggle?.IsOn == true);
        AddConfigSlider(root, "NRIntensity", lang.SettingsDlss5NrIntensity, 0, 1, 0.05);
        AddConfigSlider(root, "NRLocalTone", lang.SettingsDlss5NrTone, 0, 2, 0.05);
        AddConfigSlider(root, "NRLocalStructure", lang.SettingsDlss5NrStructure, 0, 2, 0.05);
        AddConfigSlider(root, "NRTransferStrength", lang.SettingsDlss5NrDetail, 0, 1, 0.05);
        AddConfigSlider(root, "NRColorStrength", lang.SettingsDlss5NrColour, 0, 1, 0.05);

        var advanced = new StackPanel { Spacing = PopupMetric("MpvSpaceS") };
        AddConfigChoice(advanced, "NRDetailStability", lang.SettingsDlss5NrStability,
            [("0", lang.SettingsDlss5NrStabilityAuto), ("1", lang.SettingsDlss5NrStabilityOff),
             ("2", lang.SettingsDlss5NrStabilityAlways)]);
        AddConfigChoice(advanced, "NRPasses", lang.SettingsDlss5NrPasses,
            [("1", "1"), ("2", "2"), ("3", "3"), ("4", "4")]);
        AddConfigSlider(advanced, "NRResolutionScale", lang.SettingsDlss5NrResolution, 0.33, 1, 0.01);
        root.Children.Add(PanelExpander(lang.SettingsDlss5AdvancedGroup, advanced));

        var reset = new Button { Content = lang.SettingsDlss5RenoDxReset };
        AutomationProperties.SetAutomationId(reset, "PlaybackDlss5Reset");
        reset.Click += (_, _) =>
        {
            ConfigResult(Dlss5RenoDxConfig.ResetDefaults());
        };
        var apply = new Button { Content = lang.PanelDlss5Apply };
        AutomationProperties.SetAutomationId(apply, "PlaybackDlss5Apply");
        apply.Click += (_, _) => Dlss5PreviewHub.RequestHostRestart();
        root.Children.Add(reset);
        root.Children.Add(apply);
        _dlss5Refreshers.Add(() => apply.IsEnabled = Dlss5PreviewHub.Enabled);
        RefreshDlss5Sliders();
    }

    private void RefreshDlss5Sliders()
    {
        _dlss5PanelUpdating = true;
        try
        {
            foreach (var refresh in _dlss5Refreshers)
            {
                refresh();
            }
        }
        finally
        {
            _dlss5PanelUpdating = false;
        }
    }

    private FrameworkElement AddConfigSlider(StackPanel root, string key, string label,
        double min, double max, double step, Func<bool>? enabled = null)
    {
        var slider = new WheelSafeSlider
        {
            Minimum = min,
            Maximum = max,
            StepFrequency = step,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.Resources["SliderTrackThemeHeight"] = PopupMetric("MpvSpaceS");
        var number = new NumberBox
        {
            Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 2,
            MinWidth = 0, Width = 96, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        };
        var reset = PanelResetButton(label);
        DescribeField(slider, label, false);
        DescribeField(number, label, false);
        AutomationProperties.SetAutomationId(slider, $"Playback{key}Slider");
        AutomationProperties.SetAutomationId(number, $"Playback{key}Value");
        var dragging = false;
        void Refresh()
        {
            var value = Dlss5RenoDxConfig.GetDouble(key);
            var on = enabled?.Invoke() ?? true;
            if (!dragging || !on)
            {
                dragging = false;
                slider.Value = value;
                number.Value = value;
            }
            slider.IsEnabled = number.IsEnabled = reset.IsEnabled = on;
        }
        void Write(double value)
        {
            if (_dlss5PanelUpdating || !slider.IsEnabled || !double.IsFinite(value)) return;
            value = Math.Round(min + Math.Round((value - min) / step, MidpointRounding.AwayFromZero) * step, 2);
            ConfigResult(Dlss5RenoDxConfig.SetDouble(key, value));
        }
        slider.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(
            (_, _) => dragging = true), true);
        void FinishDrag(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
        {
            if (!dragging) return;
            dragging = false;
            if (slider.IsLoaded && slider.Value != Dlss5RenoDxConfig.GetDouble(key)) Write(slider.Value);
        }
        slider.AddHandler(PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(FinishDrag), true);
        slider.AddHandler(PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(FinishDrag), true);
        slider.ValueChanged += (_, args) =>
        {
            if (_dlss5PanelUpdating) return;
            if (dragging) number.Value = Math.Round(args.NewValue, 2);
            else Write(args.NewValue);
        };
        number.ValueChanged += (_, args) =>
        {
            if (dragging || _dlss5PanelUpdating) return;
            if (double.IsFinite(args.NewValue)) Write(args.NewValue);
            else RefreshDlss5Sliders();
        };
        reset.Click += (_, _) => Write(Dlss5RenoDxConfig.FieldFor(key).Default);
        _dlss5Refreshers.Add(Refresh);
        root.Children.Add(PanelSliderLayout(label, slider, number, reset));
        return slider;
    }

    private void AddConfigChoice(StackPanel root, string key, string label,
        (string Value, string Label)[] choices)
    {
        var box = new ComboBox
        {
            MinWidth = 132,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        foreach (var choice in choices)
        {
            box.Items.Add(new ComboBoxItem { Content = choice.Label, Tag = choice.Value });
        }
        DescribeField(box, label, false);
        void Refresh()
        {
            var value = Math.Round(Dlss5RenoDxConfig.GetDouble(key)).ToString(CultureInfo.InvariantCulture);
            for (var i = 0; i < box.Items.Count; i++)
            {
                var tag = (box.Items[i] as ComboBoxItem)?.Tag as string;
                if (tag == value)
                {
                    box.SelectedIndex = i;
                    break;
                }
            }
        }
        _dlss5Refreshers.Add(Refresh);
        box.SelectionChanged += (_, _) =>
        {
            if (_dlss5PanelUpdating || box.SelectedItem is not ComboBoxItem { Tag: string tag }
                || !double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                return;
            }
            ConfigResult(Dlss5RenoDxConfig.SetDouble(key, value));
        };
        root.Children.Add(PanelOptionCard(PanelSection(label, box)));
    }
}
