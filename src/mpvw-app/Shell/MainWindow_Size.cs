using Microsoft.UI.Windowing;
using mpv_winui.Domains.Playback;
using Microsoft.UI.Xaml;
using mpv_winui.Infrastructure.Common.View;
using System;
using Windows.Graphics;
using WinRT;

namespace mpv_winui
{
    public sealed partial class MainWindow
    {
        /// <summary>
        /// The window's floor, in logical pixels.
        ///
        /// <para><b>500, and it does not depend on the control-bar layout.</b> It
        /// used to be a content floor (250 for the classic bar, 400 for the
        /// centred one) plus a FULL pane width of 320, giving 570 and 720. That
        /// arithmetic was wrong about the pane: NavigationView is
        /// PaneDisplayMode=Auto with a 760 compact threshold, so below 760 the
        /// pane is the overlay shape and occupies NO content column at all - the
        /// content gets the whole window. The old figure was reserving 320 DIP of
        /// room for something that was not taking any.</para>
        ///
        /// <para>500 is where the library page still reads: it is the width the
        /// reference screenshots use for their narrowest state (495), where the
        /// hero shrinks to its small tier and the action row folds into an
        /// overflow menu. Below that the page would be showing a state nobody
        /// designed, so the window stops rather than inventing one.</para>
        ///
        /// <para>Height deliberately stays 250. The window already carries a title
        /// bar and the control bar, so it is the width that breaks first.</para>
        ///
        /// <para>The settings window is its own window with its own floor
        /// (SettingsWindow, currently 720 x 480) and is not governed by this.</para>
        ///
        /// <para><b>THE MUSIC PAGE HAS ITS OWN, LARGER FLOOR AND IT WINS.</b> That
        /// page's geometry is a square sleeve plus a fixed-height header, and the
        /// user asked for it to stop shrinking rather than to keep compressing:
        /// "give the song page a minimum height that includes its top and bottom
        /// margins, and once the window reaches it, stop". 250 is below what that
        /// page needs, so while a song is playing the floor is raised to the
        /// number the page computes - see <see cref="MusicPageMinimumHeight"/>. The
        /// floor is a property of the window, not of the page, because
        /// PreferredMinimumHeight applies to every resize path: dragging an edge,
        /// a snap layout and a keyboard resize all obey it, whereas a MinHeight on
        /// a child would only stop the child.</para>
        /// </summary>
        private const int MIN_LOGICAL_WIDTH = 500;

        public const int MIN_LOGICAL_HEIGHT = 250;

        /// <summary>
        /// What the music page needs from a window, or 0 when it is not the page
        /// on screen.
        ///
        /// Set by <c>MpvPlayerPage</c> as it enters and leaves the music page:
        /// only that page knows the sleeve it arrived at and the header it has to
        /// fit above it. Zero means "not showing", and the floor falls back to
        /// <see cref="MIN_LOGICAL_HEIGHT"/>.
        /// </summary>
        public int MusicPageMinimumHeight { get; set; }

        /// <summary>
        /// The WIDTH the music page needs, or 0 when it is not the page on screen.
        ///
        /// <para>The height floor alone was not enough. The page's two blocks are the
        /// same width, so a window narrower than two sleeves plus their gap makes the
        /// layout's own fit branch shrink the sleeve - and the lyric rows the height
        /// floor was sized for go with it. The width is therefore a floor too, and it
        /// comes from the same three-row derivation.</para>
        /// </summary>
        public int MusicPageMinimumWidth { get; set; }

        /// <summary>The floor in force right now: the music page's while it is up.</summary>
        private int GetMinLogicalWidth() =>
            MusicPageMinimumWidth > MIN_LOGICAL_WIDTH ? MusicPageMinimumWidth : MIN_LOGICAL_WIDTH;

        /// <summary>The floor in force right now: the music page's while it is up.</summary>
        private int GetMinLogicalHeight() =>
            MusicPageMinimumHeight > MIN_LOGICAL_HEIGHT ? MusicPageMinimumHeight : MIN_LOGICAL_HEIGHT;

        /// <summary>
        /// Pushes the current floor at the presenter.
        ///
        /// The three call sites that set it are all lifecycle moments - body
        /// loaded, XamlRoot changed, theme applied - and none of them fires when
        /// the music page comes or goes. This is the one the page calls for that,
        /// so a page change does not have to fake one of those events to be heard.
        /// </summary>
        public void ReapplyWindowMinimumSize() =>
            this.SetWindowMinSize(GetMinLogicalWidth(), GetMinLogicalHeight());

        private int _x;
        private int _y;
        // Track the width borrowed by the queue separately from the user's saved size.
        internal int QueueExtraPixels { get; private set; }
        private bool _restoreQueueWidth;

        // The NavigationView template changes its top border at its width
        // breakpoints even when the pane is hidden. Keep those breakpoints
        // relative to the video, or a queue can change the image height.
        private (double Compact, double Expanded)? _normalNavThresholds;

        internal void SetQueueColumn(double width)
        {
            if (width == 0 && _normalNavThresholds is null) return;
            var normal = _normalNavThresholds ?? (Compact: ShellNav.CompactModeThresholdWidth,
                Expanded: ShellNav.ExpandedModeThresholdWidth);
            if (width > 0)
            {
                _normalNavThresholds = normal;
                ShellNav.ExpandedModeThresholdWidth = normal.Expanded + width;
                ShellNav.CompactModeThresholdWidth = normal.Compact + width;
            }
            else
            {
                ShellNav.CompactModeThresholdWidth = normal.Compact;
                ShellNav.ExpandedModeThresholdWidth = normal.Expanded;
                _normalNavThresholds = null;
            }
        }

        internal event Action? QueueSpaceChanged;
        private bool _queueLayoutPending;
        private bool _resizingQueue;

        // AppWindow and XamlRoot can report the same transition in either
        // order. Use the final presenter, work area and rasterization scale.
        private void ScheduleQueueLayout()
        {
            if (_resizingQueue || _queueLayoutPending || (QueueSpaceChanged is null && !_restoreQueueWidth)) return;
            _queueLayoutPending = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                _queueLayoutPending = false;
                if (_restoreQueueWidth) RestoreQueueWidth();
                QueueSpaceChanged?.Invoke();
            });
        }

        internal void RestoreQueueWidth() => SetQueueWidth(0);

        internal void SetQueueWidth(int requested)
        {
            var window = AppWindow;
            _restoreQueueWidth = requested == 0 && QueueExtraPixels > 0;
            if (window.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored })
            {
                // The restored bounds still include the old column. Never
                // subtract it from a maximized, minimized or fullscreen size.
                return;
            }

            var size = window.Size;
            var previous = QueueExtraPixels;
            try
            {
                var area = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Nearest).WorkArea;
                var extra = QueueWindowLayout.ResolveExtra(window.Position.X, size.Width, previous,
                    requested, area.X, area.Width);
                if (extra == previous) return;

                var baseWidth = Math.Max(MinPhysicalWidth(), size.Width - previous);
                var target = new SizeInt32(baseWidth + extra, size.Height);
                _resizingQueue = true;
                QueueExtraPixels = extra;
                window.Resize(target);
                if (window.Size.Width != target.Width)
                {
                    // A host constraint rejected the expansion. Don't take the
                    // missing pixels out of the video column.
                    QueueExtraPixels = 0;
                    window.Resize(new SizeInt32(baseWidth, size.Height));
                }
                _restoreQueueWidth = false;
            }
            catch (Exception ex)
            {
                QueueExtraPixels = previous;
                AppContext.AppLogger.Error(ex, "Cannot adjust queue window width");
            }
            finally
            {
                _resizingQueue = false;
            }
        }

        private int _w;
        private int _h;

        private void SetupWindowSize()
        {
            var lastRect = string.Empty;
            try
            {
                if (AppContext.AppSetting.WindowRememberSize)
                {
                    lastRect = AppContext.AppSetting.WindowPositionAndSize;
                    if (!string.IsNullOrEmpty(lastRect))
                    {
                        int[] v = Array.ConvertAll(lastRect.Split(','), int.Parse);
                        if (v.Length == 4)
                        {
                            _x = v[0];
                            _y = v[1];
                            _w = v[2];
                            _h = v[3];
                            if (_w > 0 && _h > 0)
                            {
                                var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
                                var width = Math.Min(Math.Max(100, _w), Math.Max(100, workArea.Width - 40));
                                var height = Math.Min(Math.Max(100, _h), Math.Max(100, workArea.Height - 40));
                                var x = Math.Clamp(_x, workArea.X, workArea.X + workArea.Width - width);
                                var y = Math.Clamp(_y, workArea.Y, workArea.Y + workArea.Height - height);
                                AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Error(ex, "restore window position and size failed, saved={}", lastRect);
            }

            this.Body.Loaded += Body_Startup_Loaded;
            this.Body.Loaded += Body_Loaded;
            this.Body.Unloaded += Body_Unloaded;

            AppWindow.Changed += Size_AppWindow_Changed;
            Closed += Size_Window_Closed;
            InstallAspectRatioSubclass();
        }

        private void Size_AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (!args.DidSizeChange && !args.DidPositionChange && !args.DidPresenterChange)
            {
                return;
            }

            ScheduleQueueLayout();
            if (sender.Presenter.Kind is AppWindowPresenterKind.Overlapped)
            {
                var overlappedPresenter = AppWindow.Presenter.As<OverlappedPresenter>();
                if (overlappedPresenter != null)
                {
                    if (overlappedPresenter.State is OverlappedPresenterState.Restored)
                    {
                        _x = sender.Position.X;
                        _y = sender.Position.Y;
                        _w = Math.Max(1, sender.Size.Width - QueueExtraPixels);
                        _h = sender.Size.Height;

                        // The aspect fit listens here too: this is the only place
                        // that sees every size, and it is where the difference
                        // between the fit's own resize and the user's is decided.
                        NoteWindowSize(_w, _h);
                    }
                }
            }

            if (AppContext.AppLogger.IsTraceEnabled)
            {
                AppContext.AppLogger.Debug("window last rect: x={},y={},w={},h={}.", _x, _y, _w, _h);
            }
        }

        private void Size_Window_Closed(object sender, WindowEventArgs args)
        {
            Closed -= Size_Window_Closed;
            AppWindow.Changed -= Size_AppWindow_Changed;
            RemoveAspectRatioSubclass();

            SaveWindowPositionAndSize();
        }

        private void Body_Startup_Loaded(object sender, RoutedEventArgs e)
        {
            if (AppContext.AppSetting.WindowStartMaximized
                && string.IsNullOrEmpty(AppContext.AppSetting.WindowPositionAndSize)
                && AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }
        }

        public void SaveWindowPositionAndSize()
        {
            try
            {
                if (AppContext.AppSetting.WindowRememberSize)
                {
                    AppContext.AppSetting.WindowPositionAndSize = $"{_x},{_y},{_w},{_h}";
                }
                if (AppContext.AppLogger.IsTraceEnabled)
                {
                    AppContext.AppLogger.Debug("save window position and size: x={},y={},w={},h={}.", _x, _y, _w, _h);
                }
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Error(ex, "save window position and size failed");
            }
        }

        private void Body_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement body)
            {
                body.XamlRoot?.Changed += RootGridXamlRoot_Changed;
                this.SetWindowMinSize(GetMinLogicalWidth(), GetMinLogicalHeight());
            }
        }

        private void Body_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement body)
            {
                body.XamlRoot?.Changed -= RootGridXamlRoot_Changed;
            }
        }

        private void RootGridXamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args)
        {
            this.SetWindowMinSize(GetMinLogicalWidth(), GetMinLogicalHeight());
            ScheduleQueueLayout();
        }
    }
}
