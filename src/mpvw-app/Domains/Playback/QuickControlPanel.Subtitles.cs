using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback;

/// <summary>Subtitle page of the quick-control panel (font, size, sync, move).</summary>
public sealed partial class QuickControlPanel
{
    private ComboBox? _panelFontBox;

    private void BuildPanelSubtitles(StackPanel root)
    {
        var lang = AppContext.AppLang;
        var fontField = ChoiceOption("sub-font", "sans-serif");
        var currentFont = fontField.CurrentValue;
        var fonts = new List<string>
        {
            "sans-serif", "Segoe UI", "Microsoft YaHei", "SimSun", "DengXian",
            "SimHei", "Consolas", "Source Han Sans SC", "LXGW WenKai Mono Lite",
        };
        if (currentFont.IsKnown && !fonts.Contains(currentFont.Value))
        {
            fonts.Add(currentFont.Value);
        }

        _panelFontBox = new ComboBox
        {
            IsEditable = true,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = currentFont.IsKnown,
            ItemsSource = fonts,
            SelectedItem = currentFont.IsKnown ? currentFont.Value : null,
            PlaceholderText = currentFont.IsKnown ? string.Empty : UnknownLabel,
        };
        DescribeField(_panelFontBox, lang.SettingsSubFont, fontField.IsMpvConfManaged());
        void SetFont(string? font)
        {
            if (!PanelUpdating && !string.IsNullOrWhiteSpace(font))
            {
                fontField.SetCommand(font);
                var live = fontField.CurrentValue;
                PanelUpdating = true;
                try
                {
                    if (live.IsKnown && !fonts.Contains(live.Value))
                    {
                        fonts.Add(live.Value);
                        _panelFontBox.ItemsSource = null;
                        _panelFontBox.ItemsSource = fonts;
                    }
                    _panelFontBox.SelectedItem = live.IsKnown ? live.Value : null;
                    _panelFontBox.Text = live.IsKnown ? live.Value : string.Empty;
                    _panelFontBox.PlaceholderText = live.IsKnown ? string.Empty : UnknownLabel;
                    _panelFontBox.IsEnabled = live.IsKnown;
                }
                finally
                {
                    PanelUpdating = false;
                }
            }
        }
        _panelFontBox.SelectionChanged += (_, _) =>
            SetFont(_panelFontBox.SelectedItem as string);
        _panelFontBox.TextSubmitted += (_, args) =>
        {
            args.Handled = true;
            SetFont(args.Text);
        };

        var sizeField = NumberOption("sub-font-size", 42);
        var currentSize = sizeField.CurrentValue;
        var sizeBox = new NumberBox
        {
            Minimum = 1,
            Maximum = currentSize.IsKnown ? Math.Max(200, currentSize.Value) : 200,
            Value = currentSize.IsKnown ? currentSize.Value : double.NaN,
            IsEnabled = currentSize.IsKnown,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            Width = 110,
            PlaceholderText = currentSize.IsKnown ? string.Empty : UnknownLabel,
        };
        DescribeField(sizeBox, lang.SettingsSubFontSize, sizeField.IsMpvConfManaged());
        sizeBox.ValueChanged += (_, _) =>
        {
            if (PanelUpdating || double.IsNaN(sizeBox.Value))
            {
                return;
            }
            sizeField.SetCommand(sizeBox.Value);
            var live = sizeField.CurrentValue;
            PanelUpdating = true;
            try
            {
                sizeBox.Value = live.IsKnown ? live.Value : double.NaN;
                sizeBox.IsEnabled = live.IsKnown;
                sizeBox.PlaceholderText = live.IsKnown ? string.Empty : UnknownLabel;
            }
            finally
            {
                PanelUpdating = false;
            }
        };

        var fontRow = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        fontRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fontRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fontRow.Children.Add(_panelFontBox);
        Grid.SetColumn(sizeBox, 1);
        fontRow.Children.Add(sizeBox);

        var bold = PanelToggleButton(
            lang.SettingsSubBold,
            "\uE8D4",
            BooleanOption("sub-bold"));
        var italic = PanelToggleButton(
            lang.SettingsSubItalic,
            "\uE8DB",
            BooleanOption("sub-italic"));
        var position = NumberOption("sub-pos", QuickControlDefaults.SubtitlePosition);
        var margin = NumberOption("sub-margin-x", QuickControlDefaults.SubtitleMarginX);
        var positionOwned = position.IsMpvConfManaged();
        var marginOwned = margin.IsMpvConfManaged();
        var positionKnown = position.CurrentValue.IsKnown;
        var marginKnown = margin.CurrentValue.IsKnown;
        var resetPos = PanelIconButton(ResetFieldLabel(lang.SettingsSubPos), "\uE777", () =>
        {
            position.ResetCommand();
            margin.ResetCommand();
        }, positionOwned || marginOwned, positionKnown && marginKnown);
        root.Children.Add(PanelGroup(PanelSection(
            FieldLabel(lang.SettingsSubFont, fontField.IsMpvConfManaged() || sizeField.IsMpvConfManaged()), fontRow),
            PanelButtonRow(bold, italic)));

        root.Children.Add(PanelOptionCard(PanelSliderRow(
            lang.SettingsSubDelay, NumberOption("sub-delay", QuickControlDefaults.SubDelay), -10, 10, 0.1)));

        Button PadButton(string glyph, string name, Action click, bool configOwned, bool isKnown)
        {
            var size = PopupMetric("MpvPopupPositionButtonSize");
            var b = new Button
            {
                Content = new FontIcon { Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont },
                Width = size,
                Height = size,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(PopupMetric("MpvSpaceXs")),
                IsEnabled = isKnown,
            };
            DescribeField(b, name, configOwned);
            b.Click += (_, _) => click();
            return b;
        }

        var padSize = 3 * PopupMetric("MpvPopupPositionButtonSize");
        var pad = new Grid
        {
            Width = padSize,
            Height = padSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        for (var r = 0; r < 3; r++)
        {
            pad.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        for (var c = 0; c < 3; c++)
        {
            pad.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        var up = PadButton("\uF19C", lang.PanelMoveUp, () => AdjustFileNumber(position, -1), positionOwned, positionKnown);
        var down = PadButton("\uF149", lang.PanelMoveDown, () => AdjustFileNumber(position, 1), positionOwned, positionKnown);
        var left = PadButton("\uF15C", lang.PanelMoveLeft, () => AdjustFileNumber(margin, -5), marginOwned, marginKnown);
        var right = PadButton("\uF182", lang.PanelMoveRight, () => AdjustFileNumber(margin, 5), marginOwned, marginKnown);
        Grid.SetRow(up, 0);
        Grid.SetColumn(up, 1);
        Grid.SetRow(left, 1);
        Grid.SetColumn(left, 0);
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 2);
        Grid.SetRow(down, 2);
        Grid.SetColumn(down, 1);
        pad.Children.Add(up);
        pad.Children.Add(left);
        pad.Children.Add(right);
        pad.Children.Add(down);
        root.Children.Add(PanelGroup(PanelSection(FieldLabel(lang.PanelMove, positionOwned || marginOwned), pad),
            PanelButtonRow(resetPos)));

    }
}
