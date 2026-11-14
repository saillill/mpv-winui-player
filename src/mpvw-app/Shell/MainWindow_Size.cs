using Microsoft.UI.Windowing;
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
        /// </summary>
        private const int MIN_LOGICAL_WIDTH = 500;

        public const int MIN_LOGICAL_HEIGHT = 250;

        private int GetMinLogicalWidth() => MIN_LOGICAL_WIDTH;

        private int _x;
        private int _y;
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
            if (!args.DidSizeChange && !args.DidPositionChange)
            {
                return;
            }

            if (sender.Presenter.Kind is AppWindowPresenterKind.Overlapped)
            {
                var overlappedPresenter = AppWindow.Presenter.As<OverlappedPresenter>();
                if (overlappedPresenter != null)
                {
                    if (overlappedPresenter.State is OverlappedPresenterState.Restored)
                    {
                        _x = sender.Position.X;
                        _y = sender.Position.Y;
                        _w = sender.Size.Width;
                        _h = sender.Size.Height;

                        // The aspect fit listens here too: this is the only place
                        // that sees every size, and it is where the difference
                        // between the fit's own resize and the user's is decided.
                        NoteWindowSize(sender.Size.Width, sender.Size.Height);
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
                this.SetWindowMinSize(GetMinLogicalWidth(), MIN_LOGICAL_HEIGHT);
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
            this.SetWindowMinSize(GetMinLogicalWidth(), MIN_LOGICAL_HEIGHT);
        }
    }
}
