using Microsoft.UI.Xaml;
using System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace mpv_winui.Infrastructure.Common.Utils
{
    internal class Win32WindowHelper
    {
        public static nint GetHwnd(Window window) => WinRT.Interop.WindowNative.GetWindowHandle(window);

        /// <summary>
        /// Paints the window class background, which is what shows in the gap while the
        /// window is being resized.
        ///
        /// <para><b>The flicker.</b> WinUI 3 renders through DirectComposition, and during a
        /// live resize the compositor can present a frame that is larger or smaller than the
        /// content it has. What is exposed in that gap is not the XAML root - it is the
        /// window's own background, which the window class defaults to black. In the light
        /// theme a black flash is merely ugly; in the dark theme it is indistinguishable
        /// from a crash, because the app is dark and the gap is pure black. This is the
        /// long-standing framework issue microsoft/microsoft-ui-xaml#5148 rather than a
        /// defect in this app's XAML.</para>
        ///
        /// <para><b>The mitigation</b> is the one suggested in that issue: give the window
        /// class a background brush in the content colour, so the frame the compositor
        /// exposes during the resize is content-coloured instead of black. It cannot remove
        /// the extra frame; it makes that frame stop reading as a fault.</para>
        ///
        /// <para>The brush is owned by the window class and must outlive this call, so it is
        /// deliberately never deleted - the class holds it for the process's lifetime. The
        /// colour is passed in because this helper does not know the theme.</para>
        /// </summary>
        /// <param name="window">The window whose class background changes.</param>
        /// <param name="rgb">0x00BBGGRR, the order Win32 expects.</param>
        public static unsafe void SetClassBackground(Window window, uint rgb)
        {
            var brush = PInvoke.CreateSolidBrush(new COLORREF(rgb));

            if (brush.IsNull)
            {
                return;
            }

            PInvoke.SetClassLongPtr(new HWND(GetHwnd(window)), GET_CLASS_LONG_INDEX.GCLP_HBRBACKGROUND, (nint)brush.Value);
        }

        public static void SetForegroundWindow(Window window)
        {
            PInvoke.SetForegroundWindow(new HWND(GetHwnd(window)));
        }

        /// <summary>
        /// Show a window WITHOUT taking the foreground: it becomes visible and is laid out
        /// normally, and `GetForegroundWindow()` keeps pointing at whatever had it.
        ///
        /// Needed because `Window.Activate()` is the only thing that makes a WinUI window appear
        /// at launch -- skipping it leaves no window at all (measured: the automation harness
        /// then times out with "no window after 20s"). So an automated launch has to show the
        /// window, and must do it without stealing the foreground from whatever the user is
        /// running: a game in exclusive fullscreen drops its display mode and its controller the
        /// moment a window takes the foreground.
        /// </summary>
        public static void ShowNoActivate(Window window)
        {
            PInvoke.ShowWindow(new HWND(GetHwnd(window)), SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        }

        /// <summary>
        /// A minimized window still reports AppWindow.IsVisible, so callers
        /// skip the Show() branch and SetForegroundWindow only lights up the
        /// taskbar entry — restore it explicitly first.
        /// </summary>
        public static void RestoreIfMinimized(Window window)
        {
            var hwnd = new HWND(GetHwnd(window));
            if (PInvoke.IsIconic(hwnd))
            {
                PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
            }
        }

        private static void ShowWindow(Window window, int value)
        {
            PInvoke.ShowWindow(new HWND(GetHwnd(window)), (SHOW_WINDOW_CMD)value);
        }

        public static HMONITOR GetMonitor(Window window)
        {
            var hwnd = new HWND(GetHwnd(window));
            return PInvoke.MonitorFromWindow(hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        }

        public static uint GetDisplayFrequency(HMONITOR hMonitor, uint value = 60)
        {
            if (hMonitor == IntPtr.Zero)
            {
                return value;
            }

            unsafe
            {
                MONITORINFOEXW info = new()
                {
                };
                info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);

                if (!PInvoke.GetMonitorInfo(hMonitor, (MONITORINFO*)&info))
                {
                    return value;
                }

                DEVMODEW dm = new()
                {
                    dmSize = (ushort)sizeof(DEVMODEW)
                };

                if (!PInvoke.EnumDisplaySettings(info.szDevice.ToString(), ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS, ref dm))
                {
                    return value;
                }

                return dm.dmDisplayFrequency;
            }
        }
    }
}
