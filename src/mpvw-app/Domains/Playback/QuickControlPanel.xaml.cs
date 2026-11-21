using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Xaml;

namespace mpv_winui.Domains.Playback;

/// <summary>One equalizer band shown by the quick-control audio page.</summary>
public sealed class EqualizerBand : INotifyPropertyChanged
{
    private double _value;

    public EqualizerBand(string band, double value, bool isKnown = true)
    {
        Band = band;
        _value = value;
        IsKnown = isKnown;
    }

    public string Band { get; }
    public bool IsKnown { get; private set; }

    /// <summary>Current gain formatted for the label above the slider.</summary>
    public string ValueText =>
        !IsKnown ? AppContext.AppLang.UnknownValue
            : _value == 0d
            ? "0"
            : _value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    public double Value
    {
        get => _value;
        set
        {
            if (Math.Abs(_value - value) < 0.0001)
            {
                return;
            }
            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
            ValueChanged?.Invoke(value);
        }
    }

    public void UpdateFromPlayer(double value, bool isKnown)
    {
        if (_value == value && IsKnown == isKnown)
        {
            return;
        }
        _value = value;
        IsKnown = isKnown;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
    }

    public Action<double>? ValueChanged { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// Content shell for the quick-control flyout. PlayerControl builds the
/// audio/video/subtitle sections through the Build* methods below; the
/// section builders live in QuickControlPanel.Audio/Video/Subtitles partials.
/// </summary>
public sealed partial class QuickControlPanel : UserControl
{
    public ObservableCollection<EqualizerBand> EqualizerBands { get; } = [];

    /// <summary>Player wiring set by PlayerControl before the panel is built.</summary>
    public mpv_winrt.MpvPlayer? MediaPlayer
    {
        get;
        set;
    }

    internal bool PanelUpdating
    {
        get;
        set;
    }

    public QuickControlPanel()
    {
        InitializeComponent();
    }

    /// <summary>Panel that PlayerControl fills with the quick-control sections.</summary>
    public StackPanel ContentPanel => ContentRoot;

    public void BuildAudio(StackPanel root) => BuildPanelAudio(root);

    public void BuildVideo(StackPanel root) => BuildPanelVideo(root);

    public void BuildSubtitles(StackPanel root) => BuildPanelSubtitles(root);

    /// <summary>Playback page for a song: shuffle, repeat, speed, gapless.</summary>
    public void BuildMusicPlay(StackPanel root) => BuildPanelMusicPlay(root);

    /// <summary>Quality page for a song: device, exclusive, rate, ReplayGain.</summary>
    public void BuildMusicQuality(StackPanel root) => BuildPanelMusicQuality(root);

    /// <summary>Equalizer page for a song: preset, bands, level offset.</summary>
    public void BuildMusicEqualizer(StackPanel root) => BuildPanelMusicEqualizer(root);

    /// <summary>Audio-track page, emitted only for a multi-track song.</summary>
    internal void BuildMusicTracks(StackPanel root, IReadOnlyList<mpv_winrt.MpvTrack> tracks) =>
        BuildPanelMusicTracks(root, tracks);

    internal static void BuildLyricsOffset(StackPanel root, ControlDescriptor<double> field)
    {
        var lang = AppContext.AppLang;
        root.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.MusicLyricOffset, field,
            SongLyricTiming.Minimum, SongLyricTiming.Maximum, SongLyricTiming.Step)));
        root.Children.Add(new TextBlock
        {
            Text = lang.MusicLyricOffsetHelp,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        });
    }

}
