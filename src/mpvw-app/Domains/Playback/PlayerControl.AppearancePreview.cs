using System.Linq;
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
        // The preview has no playback callbacks. Track the actual timeline after a
        // Viewbox resize or a time-label width change, not the pre-layout width.
        bar.ChapterMarksCanvas.SizeChanged += (_, _) => bar.UpdateChapterMarks();
        bar.AbLoopMarksCanvas.SizeChanged += (_, _) => bar.UpdateAbLoopMarks();
        bar.RefreshAppearancePreview();
        return bar;
    }

    internal string PreviewProfile(BarMode mode, BarProfile draft, double width)
    {
        _draft = draft;
        _audioOnly = mode == BarMode.Music;
        _audioTrackCount = 1;
        _showVideoTools = !_audioOnly;
        _fullScreenActive = mode == BarMode.Fullscreen;
        Width = width;
        Height = 120;
        ControlPanelGrid.RequestedTheme = _fullScreenActive ? ElementTheme.Dark : ElementTheme.Default;
        RefreshAppearancePreview();
        VisualStateManager.GoToState(this, _fullScreenActive ? "FullScreenState" : "NonFullScreenState", false);
        return string.Join(" · ", OverflowCommands().Select(command => command.Label()));
    }

    internal void RefreshAppearancePreview()
    {
        _profiles = null;
        ApplyPlayerStyle();
        ApplyControlBarStyle();
        ControlPanelGrid.Visibility = Visibility.Visible;
        ControlPanelGrid.Opacity = 1;
        UpdateTimeTexts(38, 100);
        ProgressSlider.Maximum = 100;
        ProgressSlider.Value = 38;
        if (_draft is not null)
        {
            BufferingProgressBar.IsIndeterminate = false;
            BufferingProgressBar.Maximum = 100;
            BufferingProgressBar.Value = 68;
            BufferingProgressBar.Visibility = Visibility.Visible;
            UpdateChapterMarks(force: true);
            UpdateAbLoopMarks();
        }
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
