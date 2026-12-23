using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The window's taskbar thumbnail toolbar: the three native buttons the Shell
/// draws under the hover preview.
///
/// <para><b>Why this is not in <c>Platform/Win32</c>.</b> It would have to name
/// <see cref="TaskbarThumbnailCommand"/>, whose ids are the Shell's wire
/// contract, and <c>Platform</c> may not reference any domain. The Win32 calls
/// themselves are the same kind <c>PiPWindow.Resize.cs</c> and
/// <c>MpvPlayerPage_Display.cs</c> already make from this directory.</para>
///
/// <para><b>One bar per window, one owner.</b> The Shell gives a window one
/// toolbar and lets its buttons be added exactly once - they cannot be added,
/// removed or reordered afterwards, only updated - so an instance is created per
/// window (<see cref="TaskbarThumbnailPresenter"/>) and lives as long as that
/// window does. <see cref="Dispose"/> removes the subclass and releases the COM
/// object; the buttons themselves belong to the window and go with it.</para>
///
/// <para><b>Explorer restarts.</b> A restart destroys every taskbar button and
/// with it every thumbnail toolbar, while the object keeps answering S_OK. The
/// Shell broadcasts a registered <c>TaskbarCreated</c> message for exactly this,
/// so the bar re-adds then instead of waiting for the next player event.</para>
///
/// <para><b>Clicks.</b> The Shell sends <c>WM_COMMAND</c> with
/// <c>HIWORD(wParam) == THBN_CLICKED</c> and <c>LOWORD(wParam)</c> the button id.
/// WinUI has no handler for that message, so it is caught in the subclass; the
/// handler returns 0 so it does not reach the framework either.</para>
/// </summary>
internal sealed unsafe class TaskbarThumbnailBar : IDisposable
{
    private static readonly NLog.Logger _logger = NLog.LogManager.GetLogger("App");

    private const uint WM_COMMAND = 0x0111;
    private const int WM_NCDESTROY = 0x0082;

    /// <summary>
    /// A private message the window posts to itself after the Shell has finished
    /// broadcasting <c>TaskbarCreated</c>, to re-add the buttons from outside that
    /// broadcast.
    ///
    /// <para>The value is in <c>WM_APP</c>+ because it must not collide with a
    /// message WinUI or the Shell sends this window; it is private to this class
    /// and never leaves it.</para>
    /// </summary>
    private static readonly uint ReAddMessage = PInvoke.RegisterWindowMessage("mpvw.TaskbarThumbnailReAdd");

    private const uint THBN_CLICKED = 0x1800;
    private const nuint SubclassId = 52123;
    private const int MaximumTipLength = 259;

    private readonly HWND _hwnd;
    private readonly Action<TaskbarThumbnailCommand> _clicked;
    private readonly Action _taskbarRecreated;
    private readonly uint _taskbarCreatedMessage;
    private readonly nint _subclassRefData;
    private ITaskbarList3* _taskbar;
    private bool _buttonsAdded;
    private bool _disposed;
    private HICON _previousIcon;
    private HICON _playIcon;
    private HICON _pauseIcon;
    private HICON _nextIcon;
    private (byte R, byte G, byte B) _iconColour;
    private TaskbarThumbnailButtonState? _appliedState;
    private (string Previous, string Play, string Pause, string Next) _appliedTips;

    internal TaskbarThumbnailBar(HWND hwnd, Action<TaskbarThumbnailCommand> clicked, Action taskbarRecreated)
    {
        _hwnd = hwnd;
        _clicked = clicked;
        _taskbarRecreated = taskbarRecreated;
        _taskbarCreatedMessage = PInvoke.RegisterWindowMessage("TaskbarCreated");

        // ThumbBarAddButtons needs the window to be on the taskbar, which it is
        // not while it is still being constructed. The buttons are therefore
        // added lazily by the first Apply that finds a visible window, and again
        // after an Explorer restart.
        _subclassRefData = GCHandle.ToIntPtr(GCHandle.Alloc(this));
        PInvoke.SetWindowSubclass(_hwnd, &SubclassProc, SubclassId, (nuint)_subclassRefData);
    }

    /// <summary>True once the Shell has accepted the buttons.</summary>
    internal bool IsOnTaskbar => _buttonsAdded;

    /// <summary>
    /// Forgets the toolbar without tearing anything down, so the next
    /// <see cref="Apply"/> adds it again.
    ///
    /// <para>Needed because a hidden window loses its taskbar button, and the
    /// button is what owns the toolbar: the main window hides for the whole of
    /// picture-in-picture, and the audio mini window hides whenever the user
    /// returns to the main window. Nothing tells this object either way - there
    /// is no notification for "your taskbar button is back" - so the owner says
    /// so, at the moment it shows the window.</para>
    /// </summary>
    internal void Invalidate()
    {
        _buttonsAdded = false;
        _appliedState = null;
    }

    /// <summary>
    /// Pushes the current state to the Shell. Safe to call as often as the player
    /// changes its mind: an identical state is dropped, and a window not yet on
    /// the taskbar (still being created, hidden for PiP) is retried rather than
    /// reported as applied.
    /// </summary>
    internal void Apply(
        TaskbarThumbnailButtonState state,
        (byte R, byte G, byte B) iconColour,
        (string Previous, string Play, string Pause, string Next) tips)
    {
        if (_disposed)
        {
            return;
        }

        if (!_buttonsAdded)
        {
            if (!TryAddButtons(state, iconColour, tips))
            {
                // No taskbar button yet. Forget the last published state so the
                // first add carries the live one.
                _appliedState = null;
                return;
            }

            return;
        }

        if (_appliedState == state && _iconColour == iconColour && _appliedTips == tips)
        {
            return;
        }

        if (_iconColour != iconColour)
        {
            RebuildIcons(iconColour);
        }

        var buttons = BuildButtons(state, tips);
        try
        {
            fixed (THUMBBUTTON* buffer = buttons)
            {
                _taskbar->ThumbBarUpdateButtons(_hwnd, (uint)buttons.Length, buffer);
            }
        }
        catch (Exception)
        {
            // The toolbar this object believes it added is gone (Explorer
            // restarted between the add and this update). Drop both so the next
            // Apply adds again, and do not claim the state was published.
            _buttonsAdded = false;
            _appliedState = null;
            ReleaseTaskbar();
            return;
        }

        _appliedState = state;
        _appliedTips = tips;
        _iconColour = iconColour;
    }

    private bool TryAddButtons(
        TaskbarThumbnailButtonState state,
        (byte R, byte G, byte B) iconColour,
        (string Previous, string Play, string Pause, string Next) tips)
    {
        if (_taskbar == null)
        {
            if (TaskbarList.CreateInstance<ITaskbarList3>(out var created).Failed || created == null)
            {
                return false;
            }

            _taskbar = created;

            // Every other ITaskbarList method requires it.
            _taskbar->HrInit();
        }

        if (!PInvoke.IsWindowVisible(_hwnd))
        {
            return false;
        }

        if (!RebuildIcons(iconColour))
        {
            return false;
        }

        var buttons = BuildButtons(state, tips);
        try
        {
            fixed (THUMBBUTTON* buffer = buttons)
            {
                _taskbar->ThumbBarAddButtons(_hwnd, (uint)buttons.Length, buffer);
            }
        }
        catch (Exception addFailed)
        {
            // Two possibilities, and they need opposite handling: the window has
            // no taskbar button yet (the usual case while it is still being
            // created), or the toolbar from an earlier add survived the window
            // being hidden and shown again, in which case the Shell refuses a
            // second add and only updates are allowed. An update that succeeds
            // tells them apart without guessing.
            if (!TryUpdateButtons(buttons))
            {
                _logger.Warn(addFailed, "taskbar: the Shell refused the thumbnail toolbar for this window");
                return false;
            }
        }

        _buttonsAdded = true;
        _appliedState = state;
        _appliedTips = tips;
        _iconColour = iconColour;

        // Logged because this is the one event with no visible symptom when it
        // does not happen: the window simply has no toolbar, and a hover shows a
        // bare preview. Also the line that proves an Explorer restart brought the
        // buttons back.
        _logger.Info(
            "taskbar: added three buttons to {Hwnd} (icons {Pixels}px, marks {R},{G},{B})",
            (long)_hwnd.Value,
            PInvoke.GetDpiForWindow(_hwnd) >= 144 ? TaskbarThumbnailGlyphs.DefaultPixels * 2 : TaskbarThumbnailGlyphs.DefaultPixels,
            iconColour.R,
            iconColour.G,
            iconColour.B);

        return true;
    }

    private bool TryUpdateButtons(THUMBBUTTON[] buttons)
    {
        try
        {
            fixed (THUMBBUTTON* buffer = buttons)
            {
                _taskbar->ThumbBarUpdateButtons(_hwnd, (uint)buttons.Length, buffer);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ReleaseTaskbar()
    {
        if (_taskbar != null)
        {
            _taskbar->Release();
            _taskbar = null;
        }
    }

    private THUMBBUTTON[] BuildButtons(
        TaskbarThumbnailButtonState state,
        (string Previous, string Play, string Pause, string Next) tips)
    {
        var buttons = new THUMBBUTTON[3];
        Fill(ref buttons[0], TaskbarThumbnailCommand.Previous, _previousIcon, tips.Previous, state.PreviousEnabled);
        Fill(
            ref buttons[1],
            TaskbarThumbnailCommand.PlayPause,
            state.ShowingPauseGlyph ? _pauseIcon : _playIcon,
            state.ShowingPauseGlyph ? tips.Pause : tips.Play,
            state.PlayPauseEnabled);
        Fill(ref buttons[2], TaskbarThumbnailCommand.Next, _nextIcon, tips.Next, state.NextEnabled);
        return buttons;
    }

    private static void Fill(
        ref THUMBBUTTON button,
        TaskbarThumbnailCommand command,
        HICON icon,
        string tip,
        bool enabled)
    {
        button.dwMask = THUMBBUTTONMASK.THB_ICON | THUMBBUTTONMASK.THB_TOOLTIP | THUMBBUTTONMASK.THB_FLAGS;
        button.iId = (uint)command;
        button.iBitmap = 0;
        button.hIcon = icon;

        var tipSpan = button.szTip.AsSpan();
        tipSpan.Clear();
        var text = tip.Length > MaximumTipLength ? tip[..MaximumTipLength] : tip;
        text.AsSpan().CopyTo(tipSpan);

        button.dwFlags = enabled ? THUMBBUTTONFLAGS.THBF_ENABLED : THUMBBUTTONFLAGS.THBF_DISABLED;
    }

    private bool RebuildIcons((byte R, byte G, byte B) colour)
    {
        // The Shell scales the bitmap it is given, so one mark is rendered at the
        // size the button will draw it: 16 px at 96 DPI, 32 px at 150% and above.
        var pixels = PInvoke.GetDpiForWindow(_hwnd) >= 144
            ? TaskbarThumbnailGlyphs.DefaultPixels * 2
            : TaskbarThumbnailGlyphs.DefaultPixels;

        DestroyIcons();
        _previousIcon = CreateIcon(TaskbarThumbnailCommand.Previous, pauseGlyph: false, pixels, colour);
        _playIcon = CreateIcon(TaskbarThumbnailCommand.PlayPause, pauseGlyph: false, pixels, colour);
        _pauseIcon = CreateIcon(TaskbarThumbnailCommand.PlayPause, pauseGlyph: true, pixels, colour);
        _nextIcon = CreateIcon(TaskbarThumbnailCommand.Next, pauseGlyph: false, pixels, colour);
        return !_previousIcon.IsNull && !_playIcon.IsNull && !_pauseIcon.IsNull && !_nextIcon.IsNull;
    }

    private static HICON CreateIcon(
        TaskbarThumbnailCommand command,
        bool pauseGlyph,
        int pixels,
        (byte R, byte G, byte B) colour)
    {
        var bgra = TaskbarThumbnailGlyphs.Render(command, pauseGlyph, pixels, colour.R, colour.G, colour.B);

        var colourBits = CreateDib(pixels, 32, out var colourBitmap);
        if (colourBits == null || colourBitmap.IsNull)
        {
            DeleteBitmap(colourBitmap);
            return default;
        }

        Marshal.Copy(bgra, 0, (nint)colourBits, bgra.Length);

        // A 32bpp icon with a straight-alpha colour bitmap still needs a mask
        // bitmap; all-zero means "the colour bitmap decides".
        var maskBits = CreateDib(pixels, 1, out var maskBitmap);
        if (maskBits != null)
        {
            new Span<byte>((void*)maskBits, ((pixels + 7) / 8) * pixels).Clear();
        }

        var info = new ICONINFO
        {
            fIcon = true,
            hbmColor = colourBitmap,
            hbmMask = maskBitmap,
        };

        // The raw overload on purpose: the safe-handle one would destroy the
        // icon when it went out of scope, which is the icon being returned.
        var icon = PInvoke.CreateIconIndirect(&info);

        // CreateIconIndirect copies both bitmaps.
        DeleteBitmap(colourBitmap);
        DeleteBitmap(maskBitmap);
        return icon;
    }

    /// <summary>
    /// Creates a top-down DIB section and returns its bits. A 1bpp section's row
    /// stride is rounded up to four bytes, which is why the caller cannot assume
    /// <c>width * height</c>.
    /// </summary>
    private static void* CreateDib(int pixels, ushort bitsPerPixel, out HBITMAP bitmap)
    {
        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = pixels,
                biHeight = -pixels,
                biPlanes = 1,
                biBitCount = bitsPerPixel,
                biCompression = 0,
            },
        };

        void* bits = null;
        bitmap = PInvoke.CreateDIBSection(default, &bmi, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
        return bits;
    }

    private static void DeleteBitmap(HBITMAP bitmap)
    {
        if (!bitmap.IsNull)
        {
            PInvoke.DeleteObject((HGDIOBJ)(nint)bitmap.Value);
        }
    }

    private void DestroyIcons()
    {
        Destroy(ref _previousIcon);
        Destroy(ref _playIcon);
        Destroy(ref _pauseIcon);
        Destroy(ref _nextIcon);

        static void Destroy(ref HICON icon)
        {
            if (!icon.IsNull)
            {
                PInvoke.DestroyIcon(icon);
                icon = default;
            }
        }
    }

    private bool HandleMessage(uint message, WPARAM wParam)
    {
        if (message == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
        {
            // Explorer restarted: every thumbnail toolbar is gone and the object
            // this class holds describes nothing. Both are dropped, so the next
            // Apply creates a fresh object and adds the buttons to it.
            //
            // The re-add is posted rather than done here, for two reasons: this
            // runs inside the Shell's broadcast, where the taskbar may not be
            // ready to accept buttons yet, and adding buttons re-enters this same
            // window procedure. Posting runs it after the broadcast has finished.
            _buttonsAdded = false;
            _appliedState = null;
            ReleaseTaskbar();

            if (!_disposed)
            {
                PInvoke.PostMessage(_hwnd, ReAddMessage, default, default);
            }

            return false;
        }

        if (message == ReAddMessage)
        {
            // Logged because the alternative - waiting for the next player event -
            // looks identical to "the toolbar is broken" whenever the player is
            // paused and therefore emits nothing for hours.
            _logger.Info("taskbar: Explorer restarted, re-adding the buttons to {Hwnd}", (long)_hwnd.Value);
            _taskbarRecreated();
            return true;
        }

        if (message != WM_COMMAND)
        {
            return false;
        }

        // HIWORD(wParam) is the notification code, LOWORD(wParam) the button id.
        if (((uint)wParam.Value >> 16) != THBN_CLICKED)
        {
            return false;
        }

        if (TaskbarThumbnailPolicy.FromButtonId((uint)wParam.Value & 0xFFFF) is not { } command)
        {
            return false;
        }

        _clicked(command);
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProc(
        HWND hWnd,
        uint uMsg,
        WPARAM wParam,
        LPARAM lParam,
        nuint uIdSubclass,
        nuint dwRefData)
    {
        if (dwRefData != 0)
        {
            try
            {
                if (GCHandle.FromIntPtr((nint)dwRefData).Target is TaskbarThumbnailBar bar
                    && bar.HandleMessage(uMsg, wParam))
                {
                    return default;
                }
            }
            catch
            {
                // A managed exception must never unwind into the window
                // procedure: WinUI reports that as a stowed exception with no
                // stack and no log line.
            }
        }

        if (uMsg == WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(hWnd, &SubclassProc, uIdSubclass);
        }

        return PInvoke.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_taskbar != null)
        {
            // There is no "remove buttons" call: the toolbar is a property of the
            // window. Releasing the interface object is the whole COM teardown;
            // the icons are destroyed because the Shell copied them.
            _taskbar->Release();
            _taskbar = null;
        }

        _buttonsAdded = false;
        DestroyIcons();
        PInvoke.RemoveWindowSubclass(_hwnd, &SubclassProc, SubclassId);

        if (_subclassRefData != 0)
        {
            GCHandle.FromIntPtr(_subclassRefData).Free();
        }
    }
}
