using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Infrastructure.Controls;
using mpv_winui.Infrastructure.Common.View;
using System;
using System.Linq;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Shared control factories for the quick-control sections. Cards use the
/// app-wide MpvCardStyle so the panel stays consistent with the rest of the UI.
/// </summary>
public sealed partial class QuickControlPanel
{
    /// <summary>Bundled Fluent icon font (verified codepoints, see QuickControlPanel.xaml).</summary>
    internal static readonly FontFamily PanelIconFont = new(IconFonts.FluentSystemIconsUri);

    private static string UnknownLabel => AppContext.AppLang.UnknownValue;

    private FieldReadResult<string> ReadFilterChain(string property) =>
        ReadProperty(MediaPlayer, property, raw => FieldReadResult<string>.Known(raw));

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
    private ComboBox PanelAudioDeviceSelector(ControlDescriptor<string> field)
    {
        var box = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = AppContext.AppLang.SettingsAudioDevice,
        };
        box.Items.Add(new ComboBoxItem
        {
            Content = AppContext.AppLang.OptionValueAuto,
            Tag = "auto",
        });

        var devices = AppContext.GetAudioDevices?.Invoke();
        if (devices is not null)
        {
            foreach (var device in devices)
            {
                var label = string.IsNullOrWhiteSpace(device.Description) ? device.Name : device.Description;
                box.Items.Add(new ComboBoxItem { Content = label, Tag = device.Name });
            }
        }

        return BindChoice(box, AppContext.AppLang.SettingsAudioDevice, field);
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

    private StackPanel PanelEqualizerGroup() =>
        PanelGroupWithCard(AppContext.AppLang.PanelEqualizer, PanelEqualizerCard());

    private Border PanelEqualizerCard()
    {
        var configOwned = MpvConfOverrides.IsUserOwned("af");
        var presetLabel = FieldLabel(AppContext.AppLang.PanelPreset, configOwned);
        var rows = new StackPanel { Spacing = PopupMetric("MpvSpaceCompact") };
        rows.Children.Add(PanelSection(presetLabel, PanelEqPresetSelector(configOwned)));
        rows.Children.Add(PanelEqBandGrid());
        return PanelOptionCard(rows);
    }

    private ComboBox PanelEqPresetSelector(bool configOwned)
    {
        var box = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _panelEqPreset = box;
        var label = AppContext.AppLang.PanelPresetFont;
        DescribeField(box, label, configOwned);
        foreach (var preset in EqPresets)
        {
            box.Items.Add(new ComboBoxItem { Content = EqPresetLabel(preset.Id), Tag = preset.Gains });
        }

        var custom = new ComboBoxItem { Content = AppContext.AppLang.OptionValueCustom };
        box.Items.Add(custom);
        RefreshPanelEqualizer();
        box.SelectionChanged += (_, _) =>
        {
            if (!PanelUpdating && box.SelectedItem is ComboBoxItem { Tag: double[] gains })
            {
                ChangePanelEqualizer(live => new EqualizerState(live.Preamp, gains));
            }
        };
        return box;
    }

    private Grid PanelEqBandGrid()
    {
        var read = ReadEqualizer(MediaPlayer, "af");
        var bands = EqualizerBands;
        bands.Clear();
        var grid = new Grid();
        for (var i = 0; i < EqBandLabels.Length; i++)
        {
            var index = i;
            var band = new EqualizerBand(EqBandLabels[i], read.IsKnown ? read.Value.Gains[i] : 0, read.IsKnown);
            band.ValueChanged += value =>
            {
                if (!PanelUpdating)
                {
                    ChangePanelEqualizer(live =>
                    {
                        var gains = live.Gains.ToArray();
                        gains[index] = value;
                        return new EqualizerState(live.Preamp, gains);
                    });
                }
            };
            bands.Add(band);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cell = new ContentControl
            {
                Content = band,
                ContentTemplate = (DataTemplate)Resources["EqualizerBandTemplate"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = read.IsKnown,
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private ComboBox? _panelEqPreset;

    private void ChangePanelEqualizer(Func<EqualizerState, EqualizerState> edit)
    {
        WriteEqualizer(MediaPlayer, edit);
        RefreshPanelEqualizer();
    }

    private void RefreshPanelEqualizer()
    {
        var read = ReadEqualizer(MediaPlayer, "af");
        var wasUpdating = PanelUpdating;
        PanelUpdating = true;
        try
        {
            if (_panelEqPreset is { } box)
            {
                box.IsEnabled = read.IsKnown;
                box.PlaceholderText = UnknownLabel;
                var index = read.IsKnown
                    ? Array.FindIndex(EqPresets, preset => read.Value.GainsEqual(preset.Gains))
                    : -1;
                box.SelectedIndex = !read.IsKnown ? -1 : index < 0 ? EqPresets.Length : index;
            }
            for (var i = 0; i < EqualizerBands.Count; i++)
            {
                EqualizerBands[i].UpdateFromPlayer(read.IsKnown ? read.Value.Gains[i] : 0, read.IsKnown);
            }
        }
        finally
        {
            PanelUpdating = wasUpdating;
        }
    }

    internal static FieldReadResult<EqualizerState> ReadEqualizer(mpv_winrt.MpvPlayer? player, string property) =>
        ReadProperty(player, property, raw => FieldReadResult<EqualizerState>.Known(EqualizerState.Parse(raw)));

    internal static void WriteEqualizer(mpv_winrt.MpvPlayer? player, Func<EqualizerState, EqualizerState?> edit)
    {
        if (player is not null && player.TryGetPropertyString("af", out var live))
        {
            player.TrySetFileOption("af", EqualizerState.UpdateChain(live, edit(EqualizerState.Parse(live))));
        }
    }

    private static StackPanel PanelGroup(params UIElement[] controls) =>
        PanelGroup(string.Empty, controls);

    private static StackPanel PanelGroup(string title, params UIElement[] controls)
    {
        var rows = new StackPanel { Spacing = PopupMetric("MpvSpaceCompact") };
        foreach (var control in controls)
        {
            rows.Children.Add(control);
        }

        return PanelGroupWithCard(title, PanelOptionCard(rows));
    }

    private static StackPanel PanelGroupWithCard(string title, UIElement card)
    {
        var group = new StackPanel { Spacing = PopupMetric("MpvSpaceXs") };
        if (!string.IsNullOrWhiteSpace(title))
        {
            group.Children.Add(new TextBlock
            {
                Text = title,
                Style = (Style)Application.Current.Resources["MpvSectionHeaderStyle"],
                Margin = new Thickness(4, 8, 4, 4),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        group.Children.Add(card);
        return group;
    }

    /// <summary>Disclosure for the rows that are useful but not needed for a first glance.</summary>
    private static Expander PanelExpander(string title, UIElement content)
    {
        var expander = new Expander
        {
            Header = new TextBlock
            {
                Text = title,
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
            },
            Content = content,
            IsExpanded = false,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 0),
        };
        AutomationProperties.SetName(expander, title);
        return expander;
    }

    private static Border PanelOptionCard(UIElement content) => new()
    {
        // Narrow horizontal cards: tighter vertical padding keeps single-row
        // controls (slider + value + reset) snug without clipping the slider.
        MinHeight = Math.Max(40, PopupMetric("MpvPopupRowMinHeight")),
        Padding = new Thickness(12, 8, 12, 8),
        Style = (Style)Application.Current.Resources["MpvCardStyle"],
        Child = content,
    };

    private static Button PanelIconButton(
        string label, string glyph, Action click, bool configOwned = false, bool isKnown = true)
    {
        var button = new Button
        {
            Content = new FontIcon
            {
                Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont,
            },
            MinHeight = 40,
            MinWidth = 88,
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(6),
            IsEnabled = isKnown,
        };
        DescribeField(button, label, configOwned);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>
    /// Apply the initial state before attaching the write handlers.
    /// A readback updates the same toggle for pointer, keyboard and UI Automation.
    /// </summary>
    private ToggleButton PanelToggleButton(
        string label,
        string glyph,
        ControlDescriptor<bool> field,
        Action? refreshGroup = null)
    {
        var caption = new TextBlock
        {
            FontSize = PopupMetric("MpvPopupLabelFontSize"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new ToggleButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = PopupMetric("MpvSpaceCompact"),
                Children =
                {
                    new FontIcon { Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont },
                    caption,
                },
            },
            MinHeight = 40,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(6),
        };
        var configOwned = field.IsMpvConfManaged();
        DescribeField(button, label, configOwned);
        RefreshToggle(button, field.CurrentValue);
        void OnToggle(object sender, RoutedEventArgs args)
        {
            if (PanelUpdating)
            {
                return;
            }
            PanelUpdating = true;
            try
            {
                field.SetCommand(button.IsChecked == true);
                RefreshToggle(button, field.CurrentValue);
                refreshGroup?.Invoke();
            }
            finally
            {
                PanelUpdating = false;
            }
        }
        button.Checked += OnToggle;
        button.Unchecked += OnToggle;
        return button;
    }

    private static void RefreshToggle(ToggleButton button, FieldReadResult<bool> current)
    {
        button.IsEnabled = current.IsKnown;
        button.IsChecked = current.IsKnown ? current.Value : null;
        var caption = (TextBlock)((StackPanel)button.Content).Children[1];
        var label = FieldLabel(AutomationProperties.GetName(button), !string.IsNullOrEmpty(AutomationProperties.GetHelpText(button)));
        caption.Text = current.IsKnown
            ? current.Value ? $"✓ {label}" : label
            : $"{label} · {UnknownLabel}";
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
        // Keep a common editor edge while allowing longer translated labels to wrap.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 0 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = labelText,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontSize = PopupMetric("MpvPopupLabelFontSize"),
        });
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>
    /// Horizontal slider row backed by one mpv property: label | slider | live
    /// value | reset. The neutral value is explicit because zero is not the
    /// neutral value for speed or subtitle position.
    /// </summary>
    private static StackPanel PanelSliderRow(
        string label,
        ControlDescriptor<double> field,
        double min,
        double max,
        double step)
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
        var configOwned = field.IsMpvConfManaged();
        DescribeField(slider, label, configOwned);

        var value = new TextBlock
        {
            FontSize = PopupMetric("MpvPopupCaptionFontSize"),
            MinWidth = 40,
            TextAlignment = TextAlignment.Right,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var reset = PanelResetButton(label);

        void Refresh()
        {
            var current = field.CurrentValue;
            value.Text = current.IsKnown ? ControlValueCodec.FormatNumber(current.Value) : UnknownLabel;
            slider.Visibility = current.IsKnown ? Visibility.Visible : Visibility.Collapsed;
            reset.IsEnabled = current.IsKnown && field.NeutralValue.IsKnown;
            if (current.IsKnown)
            {
                slider.Minimum = Math.Min(min, current.Value);
                slider.Maximum = Math.Max(max, current.Value);
                slider.Value = current.Value;
            }
        }

        var updating = false;
        void WriteAndRefresh(Action write)
        {
            updating = true;
            try
            {
                write();
                Refresh();
            }
            finally
            {
                updating = false;
            }

        }

        Refresh();
        slider.ValueChanged += (_, args) =>
        {
            if (!updating)
            {
                WriteAndRefresh(() => field.SetCommand(args.NewValue));
            }
        };
        reset.Click += (_, _) => WriteAndRefresh(field.ResetCommand);

        return PanelSliderLayout(FieldLabel(label, configOwned), slider, value, reset);
    }

    /// <summary>Windows-Settings-like continuous row: label/value/reset above, slider full width below.</summary>
    internal static StackPanel PanelSliderLayout(
        string labelText, FrameworkElement slider, FrameworkElement value, Button reset)
    {
        var header = new Grid
        {
            ColumnSpacing = PopupMetric("MpvSpaceXs"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = labelText,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontSize = PopupMetric("MpvPopupLabelFontSize"),
        });
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(value, 1);
        header.Children.Add(value);
        Grid.SetColumn(reset, 2);
        header.Children.Add(reset);
        var body = new StackPanel
        {
            Spacing = PopupMetric("MpvSpaceXxs"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        body.Children.Add(header);
        slider.HorizontalAlignment = HorizontalAlignment.Stretch;
        body.Children.Add(slider);
        return body;
    }

    private static Button PanelResetButton(string fieldLabel, bool configOwned = false)
    {
        var reset = new Button
        {
            Content = new FontIcon
            {
                Glyph = "\uE777",
                FontSize = PopupMetric("MpvPopupLabelFontSize"),
                FontFamily = PanelIconFont,
            },
            Width = PopupMetric("MpvPopupResetButtonSize"),
            Height = PopupMetric("MpvPopupResetButtonSize"),
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(PopupMetric("MpvSpaceXxs")),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DescribeField(reset, string.Format(AppContext.AppLang.ResetFieldFormat, fieldLabel), configOwned);
        return reset;
    }

    /// <summary>Selects an item by tag, optionally adding a live value the list did not know.</summary>
    private static void SelectTag(ComboBox box, string? value)
    {
        ComboBoxItem? match = null;
        foreach (var item in box.Items)
        {
            if (item is ComboBoxItem { Tag: string tag } candidate
                && string.Equals(tag, value, StringComparison.OrdinalIgnoreCase))
            {
                match = candidate;
                break;
            }
        }

        if (match is null && value is not null)
        {
            match = new ComboBoxItem { Content = value, Tag = value };
            box.Items.Add(match);
        }

        box.SelectedItem = match;
        if (match is null)
        {
            box.SelectedIndex = -1;
        }
    }

}
