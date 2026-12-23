using Microsoft.UI.Xaml.Controls;

namespace mpv_winui.Domains.Playback;

/// <summary>Audio page of the quick-control panel (output, sync and equalizer).</summary>
public sealed partial class QuickControlPanel
{
    private ComboBox? _panelAudioDeviceBox;

    private void BuildPanelAudio(StackPanel root)
    {
        var lang = AppContext.AppLang;

        if (MediaPlayer?.GetAudioTracks() is { Count: > 0 } tracks)
            BuildPanelMusicTracks(root, tracks);
        FooterRow.Text = lang.QuickDevice;

        var device = ChoiceOption("audio-device", "auto", isAdvanced: true);
        _panelAudioDeviceBox = PanelAudioDeviceSelector(device);

        var channelsSection = PanelChoiceRow(
            lang.SettingsAudioChannels,
            ChoiceOption("audio-channels", "auto-safe", isAdvanced: true),
            ("auto-safe", lang.OptionValueAutoSafe),
            ("auto", lang.OptionValueAuto),
            ("stereo", "stereo"),
            ("5.1", "5.1"),
            ("7.1", "7.1"));
        var delaySection = PanelSliderRow(
            lang.SettingsAudioDelay,
            NumberOption("audio-delay", QuickControlDefaults.AudioDelay),
            -10,
            10,
            0.1);
        root.Children.Add(PanelGroup(
            lang.SettingsGroupAudioOutput,
            PanelSection(FieldLabel(lang.SettingsAudioDevice, device.IsMpvConfManaged()), _panelAudioDeviceBox),
            channelsSection,
            delaySection));
        root.Children.Add(PanelExpander(lang.PanelEqualizer, PanelEqualizerCard()));
    }

}
