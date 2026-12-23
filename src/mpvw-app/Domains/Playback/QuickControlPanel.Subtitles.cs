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
        if (MediaPlayer?.GetSubtitleTracks() is { Count: > 0 } tracks)
        {
            var choices = new List<(string, string)> { ("no", lang.Off) };
            foreach (var track in tracks)
            {
                var id = track.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                choices.Add((id, $"{id}  {track.Lang}  {track.Title}  {track.Codec}".Trim()));
            }
            root.Children.Add(PanelGroup(
                PanelChoiceRow(lang.QuickMainSub, ChoiceOption("sid", "auto"), choices.ToArray()),
                PanelChoiceRow(lang.QuickSecondSub, ChoiceOption("secondary-sid", "no"), choices.ToArray())));
        }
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
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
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
        var resetPos = PanelResetButton(lang.SettingsSubPos, positionOwned || marginOwned);
        resetPos.IsEnabled = positionKnown && marginKnown;
        resetPos.Click += (_, _) =>
        {
            position.ResetCommand();
            margin.ResetCommand();
        };
        root.Children.Add(PanelGroup(
            lang.SettingsGroupSubtitleText,
            PanelSection(FieldLabel(lang.SettingsSubFont, fontField.IsMpvConfManaged()), _panelFontBox),
            PanelSection(FieldLabel(lang.SettingsSubFontSize, sizeField.IsMpvConfManaged()), sizeBox),
            PanelButtonRow(bold, italic)));

        root.Children.Add(PanelGroup(
            lang.SettingsSubtitleSyncSection,
            PanelSliderRow(lang.SettingsSubDelay, NumberOption("sub-delay", QuickControlDefaults.SubDelay), -10, 10, 0.1)));

        Button PadButton(string glyph, string name, Action click, bool configOwned, bool isKnown)
        {
            var size = PopupMetric("MpvPopupPositionButtonSize");
            var b = new Button
            {
                Content = new FontIcon { Glyph = glyph, FontSize = PopupMetric("MpvPopupIconSize"), FontFamily = PanelIconFont },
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

        var directions = PanelButtonRow(
            PadButton("\uF15C", lang.PanelMoveLeft, () => AdjustFileNumber(margin, -5), marginOwned, marginKnown),
            PadButton("\uF19C", lang.PanelMoveUp, () => AdjustFileNumber(position, -1), positionOwned, positionKnown),
            PadButton("\uF149", lang.PanelMoveDown, () => AdjustFileNumber(position, 1), positionOwned, positionKnown),
            PadButton("\uF182", lang.PanelMoveRight, () => AdjustFileNumber(margin, 5), marginOwned, marginKnown));
        var positionControls = new Grid { ColumnSpacing = PopupMetric("MpvSpaceS") };
        positionControls.ColumnDefinitions.Add(new ColumnDefinition());
        positionControls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        positionControls.Children.Add(directions);
        Grid.SetColumn(resetPos, 1);
        positionControls.Children.Add(resetPos);
        root.Children.Add(PanelExpander(
            lang.SettingsSubPos,
            PanelOptionCard(PanelSection(FieldLabel(lang.SettingsSubPos, positionOwned || marginOwned), positionControls))));
    }
}
