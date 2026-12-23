namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// Width-only decision for an ordinary inline setting row. Pure so the
/// narrow/wide hysteresis can be tested without a XAML tree.
/// </summary>
internal static class SettingsShellRowLayout
{
    internal const double MinimumLabelWidth = 180;
    internal const double MaximumLabelWidth = 360;
    internal const double InlineEditorMaxWidth = 360;
    internal const double Gap = 12;
    internal const double Hysteresis = 24;

    internal static double InlineEditorCap(double desiredWidth) =>
        desiredWidth <= 0 ? 0 : System.Math.Min(desiredWidth, InlineEditorMaxWidth);

    internal static double RequiredWidth(double editorWidth, double labelWidth, double chromeWidth)
    {
        var label = System.Math.Clamp(labelWidth, MinimumLabelWidth, MaximumLabelWidth);
        return chromeWidth + System.Math.Max(0, editorWidth) + label + Gap;
    }

    /// <summary>
    /// A stacked row needs less width to return to the inline side-by-side
    /// layout than it needed to leave it. That hysteresis prevents a
    /// SizeChanged / DesiredSize loop at the exact threshold.
    /// </summary>
    internal static bool ShouldStack(
        bool currentlyStacked,
        double availableWidth,
        double editorWidth,
        double labelWidth,
        double chromeWidth)
    {
        if (availableWidth <= 0 || editorWidth <= 0)
        {
            return currentlyStacked;
        }
        var required = RequiredWidth(editorWidth, labelWidth, chromeWidth);
        return currentlyStacked
            ? availableWidth < required + Hysteresis
            : availableWidth < required;
    }
}
