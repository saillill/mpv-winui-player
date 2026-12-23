using mpv_winui.Domains.Settings.Controls;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// Builds the value editor for one row.
///
/// <para>The page does not re-implement a single editor. Every control here is
/// the one the classic list already uses, so a row's read, write, validation,
/// dependency gate and language refresh are the same code on both surfaces --
/// which is what makes "the sample page is not a mock" checkable instead of
/// asserted.</para>
///
/// <para><see cref="Shape"/> exists because three controls draw their own header
/// (they were written before the card chrome existed and they include a title),
/// and three fill the row's width underneath the label. A factory that only
/// picked a control would put a second title on the first group and squeeze the
/// second into the right-hand column.</para>
/// </summary>
internal static class OptionEditorFactory
{
    internal static bool OwnsSurface(Option? option) =>
        option?.Type is OptionType.Color or OptionType.CheckList or OptionType.Components;

    internal static bool IsParameter(SettingsShellItem item) =>
        item.NavigationTag is null && item.CustomContent is null && !item.Wide
        && item.Setting is { } setting && !OwnsSurface(setting)
        && !setting.PickFolder && !setting.PickFile && !setting.OpenFolder
        && setting.Type is OptionType.Integer or OptionType.Double or OptionType.String
            or OptionType.StringList or OptionType.Boolean;

    internal enum RowShape
    {
        /// <summary>Label and description left, control right.</summary>
        Inline,

        /// <summary>Label and description above, control across the card below.</summary>
        Wide,

        /// <summary>The control draws its own title and description; the row adds none.</summary>
        FullRow,
    }

    internal static OptionControlBase Create(Option option)
    {
        if (option.RangeSlider && option.Type is OptionType.Double or OptionType.Integer)
        {
            return new SettingsShellSliderNumberBoxControl { Setting = option };
        }

        OptionControlBase control = option.Type switch
        {
            OptionType.Boolean => new OptionBooleanControl(),
            OptionType.String => new OptionStringControl(),
            OptionType.Integer => new OptionIntegerControl(),
            OptionType.Double => new OptionDoubleControl(),
            OptionType.StringList => new OptionStringListControl(),
            OptionType.Color => new OptionColorControl(),
            OptionType.Action => new OptionActionControl(),
            OptionType.CheckList => new OptionCheckListControl(),
            OptionType.Layout => new OptionLayoutControl(),
            OptionType.MultiList => new OptionMultiListControl(),
            OptionType.ShaderList => new OptionShaderListControl(),
            OptionType.Components => new ComponentCenterControl(),
            // OptionType has no other member; a new one would fail to compile
            // here rather than render an empty row at runtime.
            _ => new OptionStringControl(),
        };
        control.Setting = option;
        return control;
    }

    internal static RowShape ShapeFor(Option option) => option.Type switch
    {
        _ when option.RangeSlider => RowShape.FullRow,
        // Let path fields flex under the label while actions keep their natural width.
        _ when option.Key == nameof(mpv_winui.AppContext.AppSetting.ScreenshotDirectory) => RowShape.Wide,
        _ when option.PickFolder || option.PickFile || option.OpenFolder => RowShape.Wide,
        // These three draw their own title: the colour expander, the checklist
        // and the component centre. Hosting them in the inline columns would
        // print the row's label twice.
        OptionType.Color or OptionType.CheckList or OptionType.Components => RowShape.FullRow,
        // Style cards, the multi-entry list and the shader chain all need the
        // card's full width; they are legible only under their own label.
        OptionType.Layout or OptionType.MultiList or OptionType.ShaderList => RowShape.Wide,
        _ => RowShape.Inline,
    };
}
