using Microsoft.UI.Windowing;
using System;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    private PiPWindow? _pipWindow;

    /// <summary>Enters or exits the dedicated picture-in-picture window.</summary>
    public void ApplyPiP()
    {
        if (AppContext.AppSetting.WindowPiP)
        {
            EnterPiP();
        }
        else
        {
            ExitPiP();
        }
    }

    private void EnterPiP()
    {
        // Startup ApplyPiP() can now only run after initialization, but keep
        // the guard so any future early call path cannot race AttachSwapChain.
        if (!_isPlayerInitialized)
        {
            return;
        }

        if (_pipWindow is null)
        {
            _pipWindow = new PiPWindow();
            _pipWindow!.Attach(_mediaPlayer);
            _pipWindow.VideoPanel.CompositionScaleChanged += PiPView_CompositionScaleChanged;
        }
        else
        {
            // Re-attach after an exit detached the window. Attach is idempotent
            // when the same player is already attached (e.g. a WindowPiPSize
            // change while PiP is active).
            _pipWindow!.Attach(_mediaPlayer);
            // ExitPiP unsubscribes on every exit while keeping the window object,
            // so re-entering must subscribe again or DPI/scale changes stop
            // reaching the swap chain after the first PiP session.
            _pipWindow.VideoPanel.CompositionScaleChanged -= PiPView_CompositionScaleChanged;
            _pipWindow.VideoPanel.CompositionScaleChanged += PiPView_CompositionScaleChanged;
        }

        var (width, height) = ComputeDefaultPiPSize();
        var pipWindow = _pipWindow!;

        // Move the existing composition swap chain into the PiP window; libmpv
        // keeps rendering to it, so no second render context is needed.
        _mediaPlayer.AttachSwapChain(pipWindow.VideoPanel);
        _mediaPlayer.UpdateSize((uint)width, (uint)height);
        pipWindow.ShowPiP(width, height);
        UpdatePiPPanelScale();

        // The PiP window has its own taskbar button, therefore its own hover
        // preview, therefore its own three buttons - driving the same player.
        // The main window is hidden on the next line, which discards its own
        // toolbar; it is re-added when the main window comes back.
        UpdatePiPTaskbarThumbnails();

        if (App.Window is MainWindow mainWindow)
        {
            mainWindow.HideForPiP();
        }

        PlayerControl.UpdatePiPBar();
    }

    private void ExitPiP()
    {
        // ApplyPiP() is also called on startup when WindowPiP is false; if we
        // never entered PiP there is nothing to tear down, and re-attaching
        // the swap chain here races mpv initialization (crash in
        // AttachSwapChain when mpv is not created yet).
        if (_pipWindow is null)
        {
            return;
        }

        if (_pipWindow is { } pipWindow)
        {
            _pipWindow.VideoPanel.CompositionScaleChanged -= PiPView_CompositionScaleChanged;
            _pipWindow.HidePiP();
            _pipWindow.Detach();
        }

        // Re-attach the swap chain to the main window's video surface.
        _mediaPlayer.AttachSwapChain(PlayerView);

        if (App.Window is MainWindow mainWindow)
        {
            mainWindow.RestoreFromPiP();
        }

        // The main window's taskbar button comes back with it, so its toolbar has
        // to be re-added; the PiP window keeps its own until it is hidden.
        ReattachMainTaskbarThumbnails();

        // Defer sizing until the main window is shown and PlayerView has been
        // re-measured: running UpdateMainViewSize while the window was still
        // hidden read ActualWidth=0, leaving the video rendered at the
        // swap-chain's fallback size in the top-left corner.
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            UpdatePeekVideoTarget(_peekVideoRequested, force: true);

            PlayerControl.RefreshAdaptiveState();
            PlayerControl.SetOverlayMode(_isFullWindow || _isFullScreen);
            PlayerControl.ShowControlPanel();
        });

        // WinUI 3: hiding and re-showing a window that is in the FullScreen
        // presenter leaves the XAML content island stale - the video swap
        // chain keeps rendering, but the overlay (control bar) stops painting
        // and stops receiving pointer events. Cycling the presenter forces
        // the content island to rebuild, which restores the overlay.
        if (_isFullScreen)
        {
            _appWindow.SetPresenter(AppWindowPresenterKind.Default);
            _appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }

        PlayerControl.UpdatePiPBar();
    }

    private void PiPView_CompositionScaleChanged(Microsoft.UI.Xaml.Controls.SwapChainPanel sender, object args)
    {
        UpdatePiPPanelScale();
    }

    private void UpdatePiPPanelScale()
    {
        if (_pipWindow is { } pipWindow)
        {
            _mediaPlayer.UpdateSwapChainScale(
                (float)pipWindow.VideoPanel.CompositionScaleX,
                (float)pipWindow.VideoPanel.CompositionScaleY);
        }
    }

    private void UpdateMainViewSize()
    {
        UpdatePlayerViewSize(new ViewSize(
            PlayerView.ActualWidth,
            PlayerView.ActualHeight,
            PlayerView.CompositionScaleX,
            PlayerView.CompositionScaleY));
    }

    /// <summary>
    /// Default PiP size as a proportion of the main window's display work
    /// area so it scales across different resolutions. The three presets map
    /// to 15% / 25% / 35% of the work-area width; height follows 16:9 and the
    /// window re-fits to the current video aspect on entry.
    /// </summary>
    private (int Width, int Height) ComputeDefaultPiPSize()
    {
        var fraction = ParsePiPSizeFraction(AppContext.AppSetting.WindowPiPSize);
        DisplayArea area;
        try
        {
            area = DisplayArea.GetFromWindowId(
                App.Window is MainWindow mainWindow ? mainWindow.AppWindow.Id : _appWindow.Id,
                DisplayAreaFallback.Nearest);
        }
        catch (Exception)
        {
            area = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        }

        var work = area.WorkArea;
        var maxWidth = Math.Max(320, (int)(work.Width / 2.0));
        var width = Math.Clamp((int)(work.Width * fraction), 320, maxWidth);
        var height = Math.Max(180, (int)(width / (16.0 / 9.0)));
        return (width, height);
    }

    private static double ParsePiPSizeFraction(string value)
    {
        return value switch
        {
            "320x180" => 0.15,
            "640x360" => 0.35,
            _ => 0.25,
        };
    }

    private void ClosePiPWindow()
    {
        if (_pipWindow is { } pipWindow)
        {
            pipWindow.VideoPanel.CompositionScaleChanged -= PiPView_CompositionScaleChanged;
            pipWindow.Detach();

            // The toolbar's COM object and its window subclass belong to this
            // window's handle, so they are released before the window goes.
            DisposePiPTaskbarThumbnails();

            pipWindow.CloseForTeardown();
            _pipWindow = null;
        }
    }
}
