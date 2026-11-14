using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace mpv_winui.Domains.Playback;

/// <summary>Audio page of the quick-control panel (preset, device, equalizer).</summary>
public sealed partial class QuickControlPanel
{
    private ComboBox? _panelAudioDeviceBox;

    private void BuildPanelAudio(StackPanel root)
    {
        var lang = AppContext.AppLang;

        _panelAudioDeviceBox = PanelAudioDeviceSelector();

        var presetBox = PanelEqPresetSelector();

        // Two placeholder-led selectors side by side: EQ preset + audio
        // device, mirroring each other instead of a toggle switch.
        var topRow = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.Children.Add(presetBox);
        Grid.SetColumn(_panelAudioDeviceBox, 1);
        topRow.Children.Add(_panelAudioDeviceBox);
        root.Children.Add(PanelOptionCard(topRow));

        // Ten equal star columns fill the card edge-to-edge; every band
        // stays centered in its own column (no left/right drift).
        root.Children.Add(PanelOptionCard(PanelEqBandGrid()));

        // Channel layout picker: a real selector instead of a cycle button so
        // the current layout is visible and any value can be chosen directly.
        var channelBox = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = lang.SettingsAudioChannels,
        };
        AutomationProperties.SetName(channelBox, lang.SettingsAudioChannels);
        var channelLayouts = new (string Value, string Label)[]
        {
            ("stereo", "stereo"),
            ("5.1", "5.1"),
            ("7.1", "7.1"),
            ("auto", lang.OptionValueChannelsAuto),
        };
        foreach (var (value, label) in channelLayouts)
        {
            channelBox.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        }
        channelBox.SelectionChanged += (_, _) =>
        {
            if (channelBox.SelectedItem is ComboBoxItem { Tag: string value })
            {
                MediaPlayer?.Command("set", "audio-channels", value);
            }
        };
        // Channels and audio delay share one row card: the audio page must
        // fit the fixed pivot height without scrolling (EQ card is the tall
        // one), so full-width cards are reserved for the EQ alone.
        var channelsSection = PanelSection(lang.SettingsAudioChannels, channelBox);
        var delaySection = PanelSliderRow(lang.SettingsAudioDelay, "audio-delay", -10, 10, 0.1);
        var pair = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.Children.Add(channelsSection);
        Grid.SetColumn(delaySection, 1);
        pair.Children.Add(delaySection);
        root.Children.Add(PanelOptionCard(pair));
    }

    private void ApplyPanelPreset(double[] gains)
    {
        for (var i = 0; i < EqGains.Count && i < gains.Length; i++)
        {
            EqGains[i] = gains[i];
        }
        PanelUpdating = true;
        try
        {
            var bands = EqualizerBands;
            for (var i = 0; i < bands.Count && i < gains.Length; i++)
            {
                bands[i].Value = gains[i];
            }
        }
        finally
        {
            PanelUpdating = false;
        }
        ApplyEqualizer?.Invoke();
    }
}
