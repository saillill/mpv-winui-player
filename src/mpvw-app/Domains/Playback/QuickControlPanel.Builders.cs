using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Infrastructure.Common.View;
using System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Shared control factories for the quick-control sections. Cards use the
/// app-wide MpvCardStyle so the panel stays consistent with the rest of the UI.
/// </summary>
public sealed partial class QuickControlPanel
{
    /// <summary>Bundled Fluent icon font (verified codepoints, see QuickControlPanel.xaml).</summary>
    internal static readonly FontFamily PanelIconFont = new(IconFonts.FluentSystemIconsUri);

    /// <summary>
    /// The ten frequencies the equalizer really has.
    ///
    /// superequalizer is a fixed ten-band filter running 31 Hz to 16 kHz, so
    /// these are the band centres whether the label says so or not. The audio
    /// page used to label the same ten sliders 60/170/310/600/1K/3K/6K/12K/14K/
    /// 16K, which was simply a different set of numbers on top of the same
    /// gains - two places to change and no way to tell which was right. The
    /// filter's own centres win.
    /// </summary>
    internal static readonly string[] EqBandLabels =
    [
        "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k",
    ];

    /// <summary>
    /// The preset curves offered by the panel and the flyout.
    ///
    /// Listed here rather than in each builder so the two surfaces cannot drift
    /// apart, and in the filter's own band order.
    /// </summary>
    internal static readonly (string Id, double[] Gains)[] EqPresets =
    [
        ("flat", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        ("rock", [4, 3, 2, 0, 0, -1, -1, 1, 3, 5]),
        ("pop", [2, 1, 0, -1, -1, 0, 1, 2, 3, 3]),
        ("jazz", [3, 2, 1, 1, 0, 0, 1, 2, 2, 3]),
        ("classical", [4, 3, 2, 1, 0, -1, -1, 0, 2, 4]),
        ("electronic", [5, 4, 3, 1, 0, -1, 0, 2, 3, 4]),
        ("hiphop", [5, 4, 3, 1, 0, 0, 0, 1, 2, 3]),
        ("acoustic", [4, 3, 2, 0, -1, -1, 0, 1, 2, 3]),
        ("vocal", [0, -2, 0, 3, 4, 4, 3, 2, 0, 0]),
        ("bass", [6, 5, 4, 2, 0, 0, 0, 0, 0, 0]),
        ("treble", [0, 0, 0, 0, 0, 1, 2, 3, 4, 5]),
        ("metal", [4, 2, 0, -1, -1, -1, 0, 2, 3, 4]),
    ];

    /// <summary>
    /// One of the shared popup metrics from Styles.xaml.
    ///
    /// The panel, the track selector and the volume strip are one visual family,
    /// so their font sizes, icon size and spacing live in one place. The track
    /// selector had drifted to 16/12/10 while this panel ran 16/14/11 for the
    /// same three roles; the fix is not to pick a winner but to stop each
    /// component spelling the numbers out. Read at build time rather than
    /// cached in a static, because the panel is rebuilt on a language change and
    /// a static would pin the first copy of the dictionary.
    /// </summary>
    internal static double PopupMetric(string key) => (double)Application.Current.Resources[key];

    /// <summary>
    /// Audio output device picker.
    ///
    /// Two pages need it - the picture page's audio tab and the music page's
    /// quality tab - and a device list is the kind of thing that silently
    /// diverges when it is written twice. The label falls back to the device
    /// name because mpv reports an empty description for some endpoints.
    /// </summary>
    private ComboBox PanelAudioDeviceSelector()
    {
        var box = new ComboBox
        {
            MinWidth = 160,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = AppContext.AppLang.SettingsAudioDevice,
        };
        AutomationProperties.SetName(box, AppContext.AppLang.SettingsAudioDevice);
        var devices = AppContext.GetAudioDevices?.Invoke();
        if (devices is not null)
        {
            foreach (var device in devices)
            {
                var label = string.IsNullOrWhiteSpace(device.Description) ? device.Name : device.Description;
                box.Items.Add(new ComboBoxItem { Content = label, Tag = device.Name });
            }
        }
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: string name })
            {
                MediaPlayer?.Command("set", "audio-device", name);
            }
        };
        return box;
    }

    /// <summary>
    /// Selector for one of a fixed set of mpv values.
    ///
    /// mpv takes strings for almost every enumerated option, so the caller
    /// supplies the pairs and the tag carries the value that goes on the
    /// command line - never the label, which is translated.
    /// </summary>
    private static ComboBox PanelChoiceSelector(string automationName, params (string Value, string Label)[] choices)
    {
        var box = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = automationName,
        };
        AutomationProperties.SetName(box, automationName);
        foreach (var (value, label) in choices)
        {
            box.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        }
        return box;
    }

    /// <summary>
    /// Preset dropdown for the ten equalizer bands.
    ///
    /// Shared by the audio page and the music page's equalizer page: both
    /// write the same ten gains, and a preset list written twice would let
    /// the two pages offer different curves for them.
    /// </summary>
    private ComboBox PanelEqPresetSelector()
    {
        var box = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = AppContext.AppLang.PanelPresetFont,
        };
        AutomationProperties.SetName(box, AppContext.AppLang.PanelPresetFont);
        foreach (var preset in EqPresets)
        {
            box.Items.Add(new ComboBoxItem { Content = EqPresetLabel(preset.Id), Tag = preset.Gains });
        }
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: double[] gains })
            {
                ApplyPanelPreset(gains);
            }
        };
        return box;
    }

    /// <summary>
    /// The ten vertical band sliders, one per superequalizer band.
    ///
    /// Also shared, for the same reason as the preset list: the two pages
    /// must move the same gains. Each slider writes straight into EqGains and
    /// asks the bar to rebuild the filter, so there is one copy of the state
    /// no matter which page is open.
    /// </summary>
    private Grid PanelEqBandGrid()
    {
        var bands = EqualizerBands;
        bands.Clear();
        for (var i = 0; i < EqBandLabels.Length; i++)
        {
            var index = i;
            var band = new EqualizerBand(EqBandLabels[i], EqGains[i]);
            band.ValueChanged += value =>
            {
                EqGains[index] = value;
                ApplyEqualizer?.Invoke();
            };
            bands.Add(band);
        }
        var grid = new Grid();
        for (var i = 0; i < bands.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cell = new ContentControl
            {
                Content = bands[i],
                ContentTemplate = (DataTemplate)Resources["EqualizerBandTemplate"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private Border PanelOptionCard(UIElement content) => new()
    {
        // Narrow horizontal cards: tighter vertical padding keeps single-row
        // controls (slider + value + reset) snug without clipping the slider.
        MinHeight = 40,
        Padding = (Thickness)Application.Current.Resources["MpvPopupContentPadding"],
        Style = (Style)Application.Current.Resources["MpvCardStyle"],
        Child = content,
    };

    private static Button PanelIconButton(string label, string glyph, Action click)
    {
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = PopupMetric("MpvSpaceCompact"),
                Children =
                {
                    new FontIcon { Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont },
                    new TextBlock { Text = label, FontSize = PopupMetric("MpvPopupLabelFontSize"), VerticalAlignment = VerticalAlignment.Center },
                },
            },
            MinHeight = 40,
            MinWidth = 88,
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(6),
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Large toggle button that fills with the accent color when checked.</summary>
    private static ToggleButton PanelToggleButton(string label, string glyph, Action<bool> onChange)
    {
        var button = new ToggleButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = PopupMetric("MpvSpaceCompact"),
                Children =
                {
                    new FontIcon { Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont },
                    new TextBlock { Text = label, FontSize = PopupMetric("MpvPopupLabelFontSize"), VerticalAlignment = VerticalAlignment.Center },
                },
            },
            MinHeight = 40,
            MinWidth = 92,
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(6),
        };
        AutomationProperties.SetName(button, label);
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var white = new SolidColorBrush(Microsoft.UI.Colors.White);
        button.Checked += (_, _) =>
        {
            button.Background = accent;
            button.Foreground = white;
            onChange(true);
        };
        button.Unchecked += (_, _) =>
        {
            button.ClearValue(Control.BackgroundProperty);
            button.ClearValue(Control.ForegroundProperty);
            onChange(false);
        };
        return button;
    }

    /// <summary>Lays buttons out in equal-width columns that fill the card.</summary>
    private static Grid PanelButtonRow(params FrameworkElement[] buttons)
    {
        // Equal star columns fill the card so every button row is balanced.
        var grid = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS"), HorizontalAlignment = HorizontalAlignment.Stretch };
        for (var i = 0; i < buttons.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttons[i].HorizontalAlignment = HorizontalAlignment.Stretch;
            buttons[i].MinWidth = 0;
            Grid.SetColumn(buttons[i], i);
            grid.Children.Add(buttons[i]);
        }
        return grid;
    }

    private static string EqPresetLabel(string id) => id switch
    {
        "flat" => AppContext.AppLang.OptionValueEqPresetFlat,
        "rock" => AppContext.AppLang.OptionValueEqPresetRock,
        "pop" => AppContext.AppLang.OptionValueEqPresetPop,
        "jazz" => AppContext.AppLang.OptionValueEqPresetJazz,
        "classical" => AppContext.AppLang.OptionValueEqPresetClassical,
        "electronic" => AppContext.AppLang.OptionValueEqPresetElectronic,
        "hiphop" => AppContext.AppLang.OptionValueEqPresetHipHop,
        "acoustic" => AppContext.AppLang.OptionValueEqPresetAcoustic,
        "vocal" => AppContext.AppLang.OptionValueEqPresetVocal,
        "bass" => AppContext.AppLang.OptionValueEqPresetBass,
        "treble" => AppContext.AppLang.OptionValueEqPresetTreble,
        "metal" => AppContext.AppLang.OptionValueEqPresetMetal,
        _ => id,
    };

    private static Grid PanelSection(string labelText, FrameworkElement content)
    {
        var grid = new Grid
        {
            ColumnSpacing = PopupMetric("MpvSpaceS"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // Fixed label column keeps every slider at the same start x and the
        // same width across the video/subtitle rows.
        //
        // 132 rather than 96: the music pages carry longer names than the
        // picture ones, and the translated ReplayGain labels run to about a
        // hundred and thirty pixels. Centred in 96 they were clipped rather
        // than shortened - the row read "eplayGain ...", missing its first
        // letter. The column grows leftwards, so every slider still starts on
        // the same line.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = labelText,
            // Centered in the fixed column: left-aligned short labels left a
            // large gap before the slider, right side felt cramped.
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            // No clipping: a label that still does not fit wraps instead of
            // losing its first or last letter.
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        });
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }

    private Slider PanelPropertySlider(string property, double min, double max, double step, string? automationName = null, Action<double>? onChanged = null, double? initial = null)
    {
        // Natural height: forcing 20px clipped the slider template's lower
        // half inside the card (user-reported cut).
        //
        // The value is set BEFORE the handler is attached, and that ordering is
        // the whole point: a Slider starts at 0, so a range that does not
        // contain 0 clamps the moment Minimum is assigned, which raised
        // ValueChanged and wrote the clamped value to mpv. Opening the music
        // panel set speed to 0.5 and played the track at half speed.
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = step };
        slider.Value = Math.Clamp(initial ?? min, min, max);
        // WinUI reads the track thickness from SliderTrackThemeHeight.
        slider.Resources["SliderTrackThemeHeight"] = 8.0;
        if (!string.IsNullOrEmpty(automationName))
        {
            AutomationProperties.SetName(slider, automationName);
        }
        slider.ValueChanged += (_, _) =>
        {
            if (PanelUpdating)
            {
                return;
            }
            var value = slider.Value;
            MediaPlayer?.Command("set", property, value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
            onChanged?.Invoke(value);
        };
        return slider;
    }

    /// <summary>
    /// Horizontal slider row: label | slider | live value | reset. The fixed
    /// label column keeps every slider at the same start x and width.
    /// </summary>
    private Grid PanelSliderRow(string label, string property, double min, double max, double step, Action<double>? onChanged = null, double? initial = null)
    {
        var slider = PanelPropertySlider(property, min, max, step, label, onChanged, initial);
        var value = new TextBlock
        {
            FontSize = PopupMetric("MpvPopupCaptionFontSize"),
            MinWidth = 32,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        value.Text = FormatSliderValue(slider.Value);
        slider.ValueChanged += (_, _) =>
            value.Text = FormatSliderValue(slider.Value);

        var reset = new Button
        {
            Content = new FontIcon
            {
                Glyph = "\uE777",
                FontSize = 12,
                FontFamily = PanelIconFont,
            },
            Width = 26,
            Height = 26,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(reset, AppContext.AppLang.Reset);
        ToolTipService.SetToolTip(reset, AppContext.AppLang.Reset);
        reset.Click += (_, _) =>
        {
            PanelUpdating = true;
            try
            {
                slider.Value = 0;
            }
            finally
            {
                PanelUpdating = false;
            }
            MediaPlayer?.Command("set", property, "0");
            onChanged?.Invoke(0);
        };

        var sliderArea = new Grid
        {
            ColumnSpacing = PopupMetric("MpvSpaceS"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        sliderArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sliderArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sliderArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        slider.HorizontalAlignment = HorizontalAlignment.Stretch;
        slider.VerticalAlignment = VerticalAlignment.Center;
        sliderArea.Children.Add(slider);
        Grid.SetColumn(value, 1);
        sliderArea.Children.Add(value);
        Grid.SetColumn(reset, 2);
        sliderArea.Children.Add(reset);
        return PanelSection(label, sliderArea);
    }

    /// <summary>Formats a slider value, normalizing negative zero to "0".</summary>
    private static string FormatSliderValue(double value) =>
        value == 0d
            ? "0"
            : value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

}
