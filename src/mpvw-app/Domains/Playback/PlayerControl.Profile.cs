using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Infrastructure.Common.View;
using Windows.Foundation;
using Windows.UI;

namespace mpv_winui.Domains.Playback;

public sealed partial class PlayerControl
{
    private BarProfiles? _profiles;
    private BarProfile _barProfile = BarProfile.Default;
    private BarProfile? _draft;
    private BarMode? _barMode;
    private bool PreviewAvailable => !_audioOnly && _barProfile.Options.Preview
        && (AppContext.AppSetting.EnableVideoPreview || AppContext.AppSetting.EnableVideoBuiltInPreview);

    private void ApplyBarProfile()
    {
        var mode = _audioOnly ? BarMode.Music : _fullScreenActive ? BarMode.Fullscreen : BarMode.Video;
        var profile = _compactMode ? BarProfile.Default
            : _draft ?? (_profiles ??= ControlBarProfileStore.Load()).For(mode);
        var options = profile.Options;
        if (_barMode != mode || options.Remaining != _barProfile.Options.Remaining)
        {
            _showRemainingTime = options.Remaining;
            UpdateTimeToggleAccessibility();
            UpdateTimeTexts(MediaPlayer?.Position() ?? 0, MediaPlayer?.Duration() ?? 0);
        }

        var changed = _barProfile.Options != options;
        _barMode = mode;
        _barProfile = profile;
        // Keep canvases measured, so restoring marks needs no seek or resize.
        ChapterMarksCanvas.Opacity = options.Chapters ? 1 : 0;
        AbLoopMarksCanvas.Opacity = options.AbLoop ? 1 : 0;
        BufferingProgressBar.Opacity = options.Buffering ? 1 : 0;
        ApplyBarBackground();
        if (!changed || _appearancePreview) return;
        if (!options.Preview) ClearPreview();
        if (_overlayMode)
        {
            _hideDelayTimer.Stop();
            ShowControlPanel();
            RestartOverlayIdleTimer();
        }
    }

    internal bool UsesShellBarBackground => _barProfile.Options.Background == BarBackground.Default;
    internal double BarBackgroundOpacity => _barProfile.Options.Opacity / 100d;

    private void ApplyBarBackground()
    {
        if (_compactMode && !_overlayMode) return;
        var overlay = _overlayMode || (_appearancePreview && _fullScreenActive);
        var background = _barProfile.Options.Background;
        if (!_appearancePreview && App.Window is MainWindow window && ReferenceEquals(window.PlayerBar, this))
            window.ApplyShellBarSurfaces();

        if (!overlay && UsesShellBarBackground && !_appearancePreview)
        {
            ControlPanelGradient.Background = null;
            return;
        }
        var gradient = background == BarBackground.Gradient || (overlay && UsesShellBarBackground);
        var color = overlay ? Color.FromArgb(255, 0, 0, 0)
            : ((SolidColorBrush)ThemeResource.Brush(this, "MpvShellBarBrush")).Color;
        var alpha = (byte)Math.Round((gradient ? 230 : 255) * BarBackgroundOpacity);
        var fill = Color.FromArgb(alpha, color.R, color.G, color.B);
        ControlPanelGradient.Background = gradient
            ? new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Offset = 0, Color = Color.FromArgb(0, color.R, color.G, color.B) },
                    new GradientStop { Offset = 1, Color = fill },
                },
            }
            : new SolidColorBrush(fill);
    }
}
