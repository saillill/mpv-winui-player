using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace mpv_winui.Domains.Playback;

/// <summary>One equalizer band shown by the quick-control audio page.</summary>
public sealed class EqualizerBand : INotifyPropertyChanged
{
    private double _value;

    public EqualizerBand(string band, double value)
    {
        Band = band;
        _value = value;
    }

    public string Band { get; }

    /// <summary>Current gain formatted for the label above the slider.</summary>
    public string ValueText =>
        _value == 0d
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
            ValueChanged?.Invoke(value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
        }
    }

    /// <summary>PlayerControl subscribes to keep _eqGains in sync.</summary>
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

    public Action? ApplyEqualizer
    {
        get;
        set;
    }

    /// <summary>Shared 10-band gain state kept in sync with PlayerControl's equalizer.</summary>
    public IList<double> EqGains
    {
        get;
        set;
    } = new List<double>(10) { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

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

    /// <summary>Lyrics page for a song: the sync slider and what it does.</summary>
    public void BuildMusicLyrics(StackPanel root) => BuildPanelMusicLyrics(root);
}
