using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace mpv_winui.Domains.Playback;

/// <summary>Audio page of the quick-control panel (preset, device, equalizer).</summary>
public sealed partial class QuickControlPanel
{
    private ComboBox? _panelAudioDeviceBox;

    private void BuildPanelAudio(StackPanel root)
    {
        var lang = AppContext.AppLang;

        var device = ChoiceOption("audio-device", "auto", isAdvanced: true);
        _panelAudioDeviceBox = PanelAudioDeviceSelector(device);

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
        var channelsSection = PanelChoiceRow(
            lang.SettingsAudioChannels,
            ChoiceOption("audio-channels", "auto-safe", isAdvanced: true),
            ("auto-safe", lang.OptionValueAutoSafe),
            ("auto", lang.OptionValueAuto),
            ("stereo", "stereo"),
            ("5.1", "5.1"),
            ("7.1", "7.1"));
        // Channels and audio delay share one row card: the audio page must
        // fit the fixed pivot height without scrolling (EQ card is the tall
        // one), so full-width cards are reserved for the EQ alone.
        var delaySection = PanelSliderRow(
            lang.SettingsAudioDelay,
            NumberOption("audio-delay", QuickControlDefaults.AudioDelay),
            -10,
            10,
            0.1);
        var pair = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.Children.Add(channelsSection);
        Grid.SetColumn(delaySection, 1);
        pair.Children.Add(delaySection);
        root.Children.Add(PanelOptionCard(pair));
    }

}
