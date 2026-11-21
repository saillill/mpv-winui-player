using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using mpv_winui.Domains.MpvConf;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The music pages of the quick-control panel.
///
/// A picture gets three pages about the picture; a song gets four about the
/// sound. Keeping them apart rather than adding music rows to the audio page
/// is what "give the music mode its own pages" asked for, and it keeps every
/// page short enough to fit the fixed panel height without scrolling.
/// </summary>
public sealed partial class QuickControlPanel
{
    /// <summary>Playback page: shuffle, repeat, speed, gapless.</summary>
    private void BuildPanelMusicPlay(StackPanel root)
    {
        var lang = AppContext.AppLang;

        var shuffle = new ControlDescriptor<bool>(
            "shuffle", ControlScope.PlaybackSession, ControlSource.MpvProperty,
            () => ReadProperty(MediaPlayer, "shuffle", raw => ControlValueCodec.ReadBool(raw)),
            FieldReadResult<bool>.Known(false),
            () => ReadProperty(MediaPlayer, "option-info/shuffle/default-value", raw => ControlValueCodec.ReadBool(raw)),
            value => MediaPlayer?.SetShuffle(value), false,
            () => MpvConfOverrides.IsUserOwned("shuffle"));

        FieldReadResult<string> ReadRepeat(string prefix = "", string suffix = "")
        {
            var file = ReadProperty(MediaPlayer, $"{prefix}loop-file{suffix}", raw => ControlValueCodec.ReadLoop(raw));
            var queue = ReadProperty(MediaPlayer, $"{prefix}loop-playlist{suffix}", raw => ControlValueCodec.ReadLoop(raw));
            if (!file.IsKnown || !queue.IsKnown)
            {
                return FieldReadResult<string>.Unknown("loop state unavailable");
            }

            return FieldReadResult<string>.Known(file.Value ? "one" : queue.Value ? "all" : "off");
        }

        var repeat = new ControlDescriptor<string>(
            "repeat", ControlScope.PlaybackSession, ControlSource.Composite,
            () => ReadRepeat(), FieldReadResult<string>.Known("off"),
            () => ReadRepeat("option-info/", "/default-value"),
            value => MediaPlayer?.SetRepeatState(value switch
            {
                "all" => RepeatState.All,
                "one" => RepeatState.One,
                _ => RepeatState.None,
            }),
            false,
            () => MpvConfOverrides.IsUserOwned("loop-file") || MpvConfOverrides.IsUserOwned("loop-playlist"));
        root.Children.Add(PanelGroup(PanelToggleButton(lang.MoreShuffle, "\uEF37", shuffle),
            PanelChoiceRow(lang.MoreRepeat, repeat,
            ("off", lang.OsdLoopOff),
            ("all", lang.OsdLoopPlaylist),
            ("one", lang.OsdLoopFile))));

        root.Children.Add(PanelGroup(PanelSliderRow(
            lang.PanelSpeed, NumberOption("speed", QuickControlDefaults.Speed), 0.5, 2, 0.1),
            PanelChoiceRow(
            lang.SettingsAudioGapless, ChoiceOption("gapless-audio", "weak", isAdvanced: true),
            ("no", lang.OptionValueAudioGaplessNo),
            ("weak", lang.OptionValueAudioGaplessWeak),
            ("yes", lang.OptionValueAudioGaplessYes))));
    }

    /// <summary>Quality page: device, output format, ReplayGain, and audio delay.</summary>
    private void BuildPanelMusicQuality(StackPanel root)
    {
        var lang = AppContext.AppLang;
        var device = ChoiceOption("audio-device", "auto", isAdvanced: true);
        root.Children.Add(PanelGroup(PanelSection(
            FieldLabel(lang.SettingsAudioDevice, device.IsMpvConfManaged()),
            PanelAudioDeviceSelector(device)),
            PanelToggleButton(lang.SettingsAudioExclusive, "\uEB43", BooleanOption("audio-exclusive", isAdvanced: true)),
            PanelChoiceRow(
            lang.SettingsAudioSampleRate, ChoiceOption("audio-samplerate", "0", isAdvanced: true),
            ("0", lang.OptionValueAuto),
            ("44100", "44.1 kHz"),
            ("48000", "48 kHz"),
            ("96000", "96 kHz"),
            ("192000", "192 kHz"))));
        root.Children.Add(PanelGroup(PanelChoiceRow(
            lang.SettingsReplaygain, ChoiceOption("replaygain", "no", isAdvanced: true),
            ("no", lang.OptionValueOff),
            ("track", lang.OptionValueReplaygainTrack),
            ("album", lang.OptionValueReplaygainAlbum)),
            PanelSliderRow(lang.PanelRgPreamp, NumberOption("replaygain-preamp", 0, isAdvanced: true), -10, 10, 0.1),
            PanelToggleButton(
            lang.PanelRgClip, "\uF194", BooleanOption("replaygain-clip", isAdvanced: true))));
        root.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.SettingsAudioDelay, NumberOption("audio-delay", QuickControlDefaults.AudioDelay), -10, 10, 0.1)));
    }

    /// <summary>Equalizer page: preset, the ten bands, and the level offset.</summary>
    private void BuildPanelMusicEqualizer(StackPanel root)
    {
        var lang = AppContext.AppLang;

        root.Children.Add(PanelGroup(PanelEqPresetSelector(), PanelEqBandGrid()));

        var preamp = new ControlDescriptor<double>(
            "eq-preamp", ControlScope.CurrentFile, ControlSource.Composite,
            () => ReadEqualizer(MediaPlayer, "af").Select(state => state.Preamp),
            FieldReadResult<double>.Known(QuickControlDefaults.EqualizerPreamp),
            () => ReadEqualizer(MediaPlayer, "option-info/af/default-value").Select(state => state.Preamp),
            value => ChangePanelEqualizer(live => new EqualizerState(value, live.Gains)),
            true,
            () => MpvConfOverrides.IsUserOwned("af"));
        root.Children.Add(PanelOptionCard(PanelSliderRow(lang.PanelEqPreamp, preamp, -12, 12, 0.5)));
    }

    /// <summary>
    /// Audio-track chooser for songs with more than one audio stream.
    ///
    /// It lives here, not on the status bar: the bar entry is hidden in music
    /// mode and appears as this page only when the file actually has a choice.
    /// </summary>
    private void BuildPanelMusicTracks(StackPanel root, IReadOnlyList<mpv_winrt.MpvTrack> tracks)
    {
        var lang = AppContext.AppLang;
        var choices = new (string Value, string Label)[tracks.Count];
        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            var title = string.IsNullOrWhiteSpace(track.Title) ? lang.UnknownValue : track.Title;
            var label = string.IsNullOrWhiteSpace(track.Lang)
                ? $"{track.Index}  {title}  {track.Codec}"
                : $"{track.Index}  {title}  {track.Lang}  {track.Codec}";
            choices[i] = (track.Index.ToString(CultureInfo.InvariantCulture), label);
        }

        root.Children.Add(PanelOptionCard(PanelChoiceRow(
            lang.ControlBarIconTracks, ChoiceOption("aid", "auto"), choices)));
    }
}
