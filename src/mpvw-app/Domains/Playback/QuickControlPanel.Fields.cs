using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winrt;
using mpv_winui.Domains.MpvConf;
using System;

namespace mpv_winui.Domains.Playback;

public sealed partial class QuickControlPanel
{
    private ControlDescriptor<T> FileOption<T>(
        string property,
        Func<string, FieldReadResult<T>> parse,
        Func<T, string> format,
        T neutral,
        bool isAdvanced = false) =>
        new(
            property,
            ControlScope.CurrentFile,
            ControlSource.MpvProperty,
            () => ReadProperty(MediaPlayer, property, parse),
            FieldReadResult<T>.Known(neutral),
            () => MpvConfOverrides.ReadConfiguredValue(property) is { } configured
                ? parse(configured)
                : ReadProperty(MediaPlayer, $"option-info/{property}/default-value", parse),
            value => MediaPlayer?.TrySetFileOption(property, format(value)),
            isAdvanced,
            () => MpvConfOverrides.IsUserOwned(property));

    internal static FieldReadResult<T> ReadProperty<T>(
        MpvPlayer? player,
        string property,
        Func<string, FieldReadResult<T>> parse) =>
        player is not null && player.TryGetPropertyString(property, out var value)
            ? parse(value)
            : FieldReadResult<T>.Unknown($"{property} unavailable");

    private ControlDescriptor<double> NumberOption(string property, double neutral, bool isAdvanced = false) =>
        FileOption(property, raw => ControlValueCodec.ReadDouble(raw), ControlValueCodec.FormatNumber, neutral, isAdvanced);

    private ControlDescriptor<string> ChoiceOption(string property, string neutral, bool isAdvanced = false) =>
        FileOption(property, raw => ControlValueCodec.ReadChoice(raw), value => value, neutral, isAdvanced);

    private ControlDescriptor<bool> BooleanOption(string property, bool neutral = false, bool isAdvanced = false) =>
        FileOption(property, raw => ControlValueCodec.ReadBool(raw), value => value ? "yes" : "no", neutral, isAdvanced);

    private static void AdjustFileNumber(ControlDescriptor<double> field, double delta)
    {
        var current = field.CurrentValue;
        if (current.IsKnown)
        {
            field.SetCommand(current.Value + delta);
        }
    }

    private static void DescribeField(FrameworkElement element, string label, bool configOwned)
    {
        AutomationProperties.SetName(element, label);
        var help = configOwned ? $"{label} · {AppContext.AppLang.PanelMpvConfSource}" : label;
        ToolTipService.SetToolTip(element, help);
        if (configOwned)
        {
            AutomationProperties.SetHelpText(element, AppContext.AppLang.PanelMpvConfSource);
        }
    }

    private static string FieldLabel(string label, bool configOwned) =>
        configOwned ? $"{label} (mpv.conf)" : label;

    private ComboBox BindChoice(ComboBox box, string label, ControlDescriptor<string> field)
    {
        void Refresh()
        {
            var current = field.CurrentValue;
            box.IsEnabled = current.IsKnown;
            box.PlaceholderText = current.IsKnown ? label : UnknownLabel;
            SelectTag(box, current.IsKnown ? current.Value : null);
        }

        DescribeField(box, label, field.IsMpvConfManaged());
        Refresh();
        box.SelectionChanged += (_, _) =>
        {
            if (PanelUpdating || box.SelectedItem is not ComboBoxItem { Tag: string value })
            {
                return;
            }
            PanelUpdating = true;
            try
            {
                field.SetCommand(value);
                Refresh();
            }
            finally
            {
                PanelUpdating = false;
            }
        };
        return box;
    }

    private Grid PanelChoiceRow(
        string label,
        ControlDescriptor<string> field,
        params (string Value, string Label)[] choices) =>
        PanelSection(
            FieldLabel(label, field.IsMpvConfManaged()),
            BindChoice(PanelChoiceSelector(label, choices), label, field));
}
