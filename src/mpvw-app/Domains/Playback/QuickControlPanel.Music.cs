using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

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

        var shuffle = PanelToggleButton(lang.MoreShuffle, "\uEF37", on =>
        {
            AppContext.AppSetting.Mpv_shuffle = on;
            SetOption("shuffle", on ? "yes" : "no");
        });
        shuffle.IsChecked = AppContext.AppSetting.Mpv_shuffle;
        root.Children.Add(PanelOptionCard(shuffle));

        // Repeat has three states: mpv splits them over two options
        // (loop-playlist for all, loop-file for one), so one switch could not
        // say which of the two "on" meant.
        var repeat = PanelChoiceSelector(lang.MoreRepeat,
            ("off", lang.OsdLoopOff),
            ("all", lang.OsdLoopPlaylist),
            ("one", lang.OsdLoopFile));
        // From the player, not from the saved setting: mpv.conf may set
        // loop-file itself, and the settings store then disagrees with what
        // the song is actually doing. The bar's own repeat button reads the
        // player for the same reason.
        var current = MediaPlayer?.GetRepeatState();
        if (current is null)
        {
            current = AppContext.AppSetting.LoopFile
                ? RepeatState.One
                : AppContext.AppSetting.LoopPlaylist == "no" ? RepeatState.None : RepeatState.All;
        }
        repeat.SelectedIndex = current switch
        {
            RepeatState.One => 2,
            RepeatState.All => 1,
            _ => 0,
        };
        repeat.SelectionChanged += (_, _) =>
        {
            if (repeat.SelectedItem is not ComboBoxItem { Tag: string mode })
            {
                return;
            }
            AppContext.AppSetting.LoopPlaylist = mode == "all" ? "yes" : "no";
            AppContext.AppSetting.LoopFile = mode == "one";
            SetOption("loop-playlist", mode == "all" ? "inf" : "no");
            SetOption("loop-file", mode == "one" ? "inf" : "no");
        };
        root.Children.Add(PanelOptionCard(PanelSection(lang.MoreRepeat, repeat)));

        // Seeded from the saved speed: the slider's own range does not contain
        // zero, so it must never be built empty (see PanelPropertySlider).
        root.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.PanelSpeed,
            "speed",
            0.5,
            2,
            0.1,
            initial: AppContext.AppSetting.Speed)));

        var gapless = PanelChoiceSelector(lang.SettingsAudioGapless,
            ("no", lang.OptionValueAudioGaplessNo),
            ("weak", lang.OptionValueAudioGaplessWeak),
            ("yes", lang.OptionValueAudioGaplessYes));
        gapless.SelectedIndex = AppContext.AppSetting.AudioGapless switch
        {
            "no" => 0,
            "yes" => 2,
            _ => 1,
        };
        gapless.SelectionChanged += (_, _) =>
        {
            if (gapless.SelectedItem is ComboBoxItem { Tag: string value })
            {
                AppContext.AppSetting.AudioGapless = value;
                SetOption("gapless-audio", value);
            }
        };
        root.Children.Add(PanelOptionCard(PanelSection(lang.SettingsAudioGapless, gapless)));
    }

    /// <summary>Quality page: device, exclusive mode, sample rate, ReplayGain.</summary>
    private void BuildPanelMusicQuality(StackPanel root)
    {
        var lang = AppContext.AppLang;

        root.Children.Add(PanelOptionCard(PanelAudioDeviceSelector()));

        var exclusive = PanelToggleButton(lang.SettingsAudioExclusive, "\uEB43", on =>
        {
            AppContext.AppSetting.AudioExclusive = on;
            SetOption("audio-exclusive", on ? "yes" : "no");
        });
        exclusive.IsChecked = AppContext.AppSetting.AudioExclusive;
        root.Children.Add(PanelOptionCard(exclusive));

        // Auto is a real value (mpv's own default), so it belongs in the list
        // rather than behind a separate switch.
        var rate = PanelChoiceSelector(lang.SettingsAudioSampleRate,
            ("0", lang.OptionValueAuto),
            ("44100", "44.1 kHz"),
            ("48000", "48 kHz"),
            ("96000", "96 kHz"),
            ("192000", "192 kHz"));
        rate.SelectedIndex = AppContext.AppSetting.AudioSampleRate switch
        {
            44100 => 1,
            48000 => 2,
            96000 => 3,
            192000 => 4,
            _ => 0,
        };
        rate.SelectionChanged += (_, _) =>
        {
            if (rate.SelectedItem is ComboBoxItem { Tag: string value })
            {
                AppContext.AppSetting.AudioSampleRate = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                SetOption("audio-samplerate", value);
            }
        };
        root.Children.Add(PanelOptionCard(PanelSection(lang.SettingsAudioSampleRate, rate)));

        var replaygain = PanelChoiceSelector(lang.SettingsReplaygain,
            ("no", lang.OptionValueOff),
            ("track", lang.OptionValueReplaygainTrack),
            ("album", lang.OptionValueReplaygainAlbum));
        replaygain.SelectedIndex = AppContext.AppSetting.Replaygain switch
        {
            "track" => 1,
            "album" => 2,
            _ => 0,
        };
        replaygain.SelectionChanged += (_, _) =>
        {
            if (replaygain.SelectedItem is ComboBoxItem { Tag: string value })
            {
                AppContext.AppSetting.Replaygain = value;
                SetOption("replaygain", value);
            }
        };
        root.Children.Add(PanelOptionCard(PanelSection(lang.SettingsReplaygain, replaygain)));

        root.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.PanelRgPreamp,
            "replaygain-preamp",
            -10,
            10,
            0.1,
            value => AppContext.AppSetting.Mpv_replaygain_preamp = value,
            initial: AppContext.AppSetting.Mpv_replaygain_preamp)));

        var clip = PanelToggleButton(lang.PanelRgClip, "\uF194", on =>
        {
            AppContext.AppSetting.Mpv_replaygain_clip = on;
            SetOption("replaygain-clip", on ? "yes" : "no");
        });
        clip.IsChecked = AppContext.AppSetting.Mpv_replaygain_clip;
        root.Children.Add(PanelOptionCard(clip));
    }

    /// <summary>Equalizer page: preset, the ten bands, and the level offset.</summary>
    private void BuildPanelMusicEqualizer(StackPanel root)
    {
        var lang = AppContext.AppLang;

        root.Children.Add(PanelOptionCard(PanelEqPresetSelector()));

        root.Children.Add(PanelOptionCard(PanelEqBandGrid()));

        // Not an mpv option: the offset folds into the same filter graph as
        // the bands, so it goes through the shared writer that rebuilds the
        // whole 'af' string rather than through 'set <something>'.
        root.Children.Add(PanelOptionCard(DirectSlider(
            lang.PanelEqPreamp,
            -12,
            12,
            0.5,
            AppContext.AppSetting.EqPreamp,
            value =>
            {
                AppContext.AppSetting.EqPreamp = value;

                // Through the host, not a method of its own: the string this
                // rebuilds also carries the ten bands, and only the bar owns it.
                ApplyEqualizer?.Invoke();
            })));
    }

    /// <summary>Lyrics page: the one knob that moves the words against the audio.</summary>
    private void BuildPanelMusicLyrics(StackPanel root)
    {
        var lang = AppContext.AppLang;

        // Audio delay and lyric offset are one number seen from two sides:
        // mpv reports the file's own clock, so delaying the audio by n
        // seconds makes every line arrive n seconds after its own time. One
        // slider moves both, which is why it is no longer called audio delay.
        root.Children.Add(PanelOptionCard(DirectSlider(
            lang.PanelAvSync,
            -10,
            10,
            0.1,
            AppContext.AppSetting.AudioDelay,
            value =>
            {
                var seconds = Math.Round(value, 1);
                AppContext.AppSetting.AudioDelay = seconds;
                AppContext.SendMpvCommand(
                    $"no-osd set audio-delay {seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            })));

        root.Children.Add(PanelOptionCard(new TextBlock
        {
            Text = lang.SettingsHelpAudioDelay,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        }));
    }

    /// <summary>Sends one mpv option without going through the settings page.</summary>
    private void SetOption(string option, string value)
    {
        MediaPlayer?.Command("set", option, value);
    }

    /// <summary>
    /// A labelled slider that keeps its own value instead of writing an mpv
    /// option directly.
    ///
    /// Some knobs here are the app's own state - the equalizer offset and the
    /// lyric sync both feed a writer that composes them into something else,
    /// so 'set &lt;property&gt;' would be the wrong command.
    /// </summary>
    private Grid DirectSlider(string label, double min, double max, double step, double value, Action<double> onChanged)
    {
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            StepFrequency = step,
            Value = Math.Clamp(value, min, max),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.Resources["SliderTrackThemeHeight"] = 8.0;
        slider.ValueChanged += (_, e) =>
        {
            if (PanelUpdating)
            {
                return;
            }
            onChanged(Math.Round(e.NewValue / step) * step);
        };
        return PanelSection(label, slider);
    }
}
