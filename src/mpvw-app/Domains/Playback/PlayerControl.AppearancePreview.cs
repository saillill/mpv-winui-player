using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;

namespace mpv_winui.Domains.Playback;

public sealed partial class PlayerControl
{
    private bool _appearancePreview;

    /// <summary>The real transport tree without a player, input, timers or media subscriptions.</summary>
    internal static PlayerControl CreateAppearancePreview()
    {
        var bar = new PlayerControl { _appearancePreview = true, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(bar, AccessibilityView.Raw);
        bar.RefreshAppearancePreview();
        return bar;
    }

    internal void RefreshAppearancePreview()
    {
        ApplyPlayerStyle();
        ApplyControlBarStyle();
        ControlPanelGrid.Visibility = Visibility.Visible;
        ControlPanelGrid.Opacity = 1;
        TimeElapsedElement.Text = "--:--";
        TimeRemainingElement.Text = "--:--";
        ProgressSlider.Value = 38;
        ProgressSlider.Maximum = 100;
        VolumeSlider.Value2 = 60;
        SuppressPreviewFocus(this);
    }

    private static void SuppressPreviewFocus(DependencyObject element)
    {
        if (element is Control control)
        {
            control.IsTabStop = false;
            AutomationProperties.SetAccessibilityView(control, AccessibilityView.Raw);
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            SuppressPreviewFocus(VisualTreeHelper.GetChild(element, i));
    }
}
