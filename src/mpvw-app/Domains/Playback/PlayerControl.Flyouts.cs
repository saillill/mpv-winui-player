using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Equalizer / audio-subtitle delay / custom playback-rate flyout handlers.
/// Split from PlayerControl.xaml.cs (audit C5) without behavior changes.
/// </summary>
public sealed partial class PlayerControl
{
    // ===== Equalizer =====
    private readonly ObservableCollection<EqualizerBand> _equalizerFlyoutBands = [];
    private bool _eqUpdating;

    private void EqualizerFlyout_Opened(object sender, object e)
    {
        EqualizerBandsPanel.ItemsSource = _equalizerFlyoutBands;
        _equalizerFlyoutBands.Clear();
        var state = QuickControlPanel.ReadEqualizer(MediaPlayer, "af");
        var labels = QuickControlPanel.EqBandLabels;
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var band = new EqualizerBand(labels[i], state.IsKnown ? state.Value.Gains[i] : 0, state.IsKnown);
            band.ValueChanged += value =>
            {
                if (!_eqUpdating && band.IsKnown)
                {
                    ChangeFlyoutEqualizer(live =>
                    {
                        var gains = live.Gains.ToArray();
                        gains[index] = value;
                        return new EqualizerState(live.Preamp, gains);
                    });
                }
            };
            _equalizerFlyoutBands.Add(band);
        }
        EqualizerBandsPanel.IsEnabled = state.IsKnown;
    }

    private void ChangeFlyoutEqualizer(Func<EqualizerState, EqualizerState?> edit)
    {
        QuickControlPanel.WriteEqualizer(MediaPlayer, edit);
        var read = QuickControlPanel.ReadEqualizer(MediaPlayer, "af");
        _eqUpdating = true;
        try
        {
            EqualizerBandsPanel.IsEnabled = read.IsKnown;
            for (var i = 0; i < _equalizerFlyoutBands.Count; i++)
            {
                _equalizerFlyoutBands[i].UpdateFromPlayer(read.IsKnown ? read.Value.Gains[i] : 0, read.IsKnown);
            }
        }
        finally
        {
            _eqUpdating = false;
        }
    }

    private void EqualizerReset_Click(object sender, RoutedEventArgs e) =>
        ChangeFlyoutEqualizer(_ => EqualizerState.Flat);

    private void EqualizerOff_Click(object sender, RoutedEventArgs e) =>
        ChangeFlyoutEqualizer(_ => null);

    // ===== Audio / subtitle delay =====
    private bool _delaySliderUpdating;

    private void DelayFlyout_Opened(object? sender, object e)
    {
        _delaySliderUpdating = true;
        AudioDelaySlider.Value = AppContext.AppSetting.AudioDelay;
        SubDelaySlider.Value = AppContext.AppSetting.SubDelay;
        _delaySliderUpdating = false;
    }

    private void AudioDelaySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_delaySliderUpdating)
        {
            return;
        }
        var value = Math.Round(e.NewValue, 1);
        AppContext.AppSetting.AudioDelay = value;
        AppContext.SendMpvCommand($"no-osd set audio-delay {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    private void SubDelaySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_delaySliderUpdating)
        {
            return;
        }
        var value = Math.Round(e.NewValue, 1);
        AppContext.AppSetting.SubDelay = value;
        AppContext.SendMpvCommand($"no-osd set sub-delay {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    private void DelayReset_Click(object sender, RoutedEventArgs e)
    {
        AudioDelaySlider.Value = 0;
        SubDelaySlider.Value = 0;
    }

    // ===== Custom playback rate =====
    private async void CustomRateItem_Click(object sender, RoutedEventArgs e)
    {
        var box = new TextBox { PlaceholderText = "e.g. 1.3 or 16" };
        var dialog = new ContentDialog
        {
            Title = AppContext.AppLang.CustomRate,
            Content = box,
            PrimaryButtonText = AppContext.AppLang.Ok,
            CloseButtonText = AppContext.AppLang.Cancel,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary
            && double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rate)
            && rate > 0 && rate <= 100)
        {
            MediaPlayer?.Command(["set", "speed", rate.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)]);
        }
    }
}
