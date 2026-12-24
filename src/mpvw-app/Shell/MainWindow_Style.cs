using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.View;

namespace mpv_winui
{
    public sealed partial class MainWindow
    {
        public override void UpdateTheme()
        {
            base.UpdateTheme();
            _windowsManager.UpdateTheme();
            ApplyShellBackdropVeil();
            ApplyShellThemeSurfaces();
        }

        /// <summary>
        /// Repaints the two shell surfaces whose colour is written from code.
        ///
        /// <para>Everything else here is markup and follows the element theme by itself.
        /// These two are assignments - the pane lives inside a template, and the search
        /// field's rule has to beat a Style setter - so a theme change does not reach them
        /// on its own. Without this, switching the theme in Settings left the pane and the
        /// search rule in the old theme until the next restart.</para>
        /// </summary>
        private void ApplyShellThemeSurfaces()
        {
            if (FindByName(ShellNav, "RootSplitView") is SplitView split)
            {
                ApplyPaneBackground(split);
            }

            ApplySearchFieldSurface();
        }

        public override void UpdateBackdrop()
        {
            base.UpdateBackdrop();
            _windowsManager.UpdateBackdrop();
            ApplyShellBackdropVeil();
        }

        /// <summary>
        /// Chooses between the shell's two surface sets according to whether a
        /// system backdrop is actually in play.
        ///
        /// The main window and the settings window set their backdrop through
        /// the same <c>WindowStyleManager.ApplyBackdrop</c>, but only the
        /// settings window ever showed it: its surfaces are Transparent, while
        /// this window painted SolidBackgroundFillColorBase over everything. An
        /// opaque fill over Mica hides it completely, so "the main window has no
        /// Mica" was a painting problem, not a backdrop problem.
        ///
        /// Both sets exist in markup, stacked, and this only flips which one is
        /// visible. That is deliberate: a brush cannot be looked up from a theme
        /// dictionary in code (the indexer resolves against the application
        /// theme, not the element's, and this file's window switches
        /// RequestedTheme on its content root), so writing
        /// <c>ShellContentVeil.Background = someBrush</c> would silently paint
        /// the wrong theme's colour - the failure this app has already been
        /// through once, see the ClearValue note in ChangeFullWindow.
        ///
        /// Which set: with no backdrop (Mica unavailable, transparency effects
        /// off, or the user chose None) the window sits on a solid colour and a
        /// translucent surface there reads as washed-out grey, so the solid set
        /// wins. With a backdrop the veils win, and the wallpaper tints them.
        /// The RELATIONSHIP between the three blocks - pane darkest, content
        /// lightest, bar between - is identical in both sets.
        ///
        /// Five surfaces, and each one is a pair: Body carries the right-hand
        /// part of the title row, the content view carries the band above the
        /// page, the content base is the fill the page itself sees, the bar is
        /// the third block, and the pane is the column down the left edge plus
        /// the title row's share of it.
        ///
        /// The pane joined this list later, and the reason it can: its veil is
        /// the same construction as the other four - an opaque fill and a
        /// translucent one on the same rectangle, one visible at a time - so the
        /// pane shows the backdrop without anything being repainted from code.
        /// What the pane must NOT become is a hole: the veil is a coat over the
        /// backdrop, never a Transparent surface, so the wallpaper is still read
        /// through a tint that keeps the nav labels legible.
        /// </summary>
        private void ApplyShellBackdropVeil()
        {
            var hasBackdrop = _styleManager?.HasBackdrop == true;

            SwitchSurface(ShellBodyBase, !hasBackdrop);
            SwitchSurface(ShellBodyVeil, hasBackdrop);
            SwitchSurface(ShellContentBase, !hasBackdrop);
            SwitchSurface(ShellContentVeil, hasBackdrop);
            ApplyPaneSurfaces();
            ApplyShellBarSurfaces();

            // The framework's own pane fill is the second half of this: the column
            // above is BEHIND the NavigationView, so with the pane still painted
            // opaquely by the template the column's veil would only ever be seen
            // through it. Transparent hands the pane's appearance back to the
            // column, and the pair above then decides which of the two fills the
            // backdrop is seen through.
            if (FindByName(ShellNav, "RootSplitView") is SplitView split)
            {
                ApplyPaneBackground(split);
            }
        }

        /// <summary>
        /// Which of the pane's two fills is the one on screen.
        ///
        /// <para>Two questions, one writer. The pane is off screen when it has no width
        /// and it is a veil when a backdrop is in play, and both facts land on the same
        /// rectangle - so answering them in two places is what produces a pane that is
        /// opaque in one shape and translucent in the other, or a veil left visible over
        /// a closed rail. ApplyPaneWidth calls this for the width and
        /// ApplyShellBackdropVeil calls it for the backdrop; neither writes a Visibility
        /// itself.</para>
        /// </summary>
        private void ApplyPaneSurfaces()
        {
            var hasBackdrop = _styleManager?.HasBackdrop == true;
            var onScreen = _paneWidth > 0;

            // The fly-out takes the OPAQUE fill even when a backdrop is in play.
            //
            // A veil is a coat over something: it needs the page behind it to be
            // seen through, and the in-layout pane has exactly that. The fly-out
            // does not - it is a panel lifted over the page, so what would show
            // through it is the same page it is covering, and the veil reads as no
            // background at all. Reported against the hamburger's pane, which had
            // nothing of its own to sit on.
            //
            // PaneIsOverlay, not FloatingByToggle: the fill question is "is the page
            // behind this pane", and the answer is yes in Compact as well as in Minimal.
            // FloatingByToggle also demands Minimal because it guards the GEOMETRY, where
            // a stale flag in Compact makes the rail report the open width; asking it here
            // left an 806 DIP window's overlay pane painting the translucent veil over the
            // library cards.
            var opaque = !hasBackdrop || PaneIsOverlay;

            SwitchSurface(ShellNavColumn, onScreen && opaque);
            SwitchSurface(ShellNavColumnVeil, onScreen && !opaque);

            // ...and the SplitView's own fill has to answer the same question, because
            // these two rects are drawn BEHIND the NavigationView and therefore behind
            // the page as well. In an overlay pane the page is what shows through them:
            // measured with the hamburger's fly-out open on an 820x900 window, the
            // library cards' thumbnails were still readable through the pane, and the
            // bright-pixel count over the pane's rows was identical open and closed -
            // 6749 against 6749. So the fly-out's opaque fill is the SplitView's, and it
            // has to be repainted as the pane opens and closes, which is why this call
            // lives here rather than only on the backdrop and theme paths.
            if (FindByName(ShellNav, "RootSplitView") is SplitView split)
            {
                ApplyPaneBackground(split);
            }
        }

        /// <summary>
        /// The bar, which has one condition more than the other three: full
        /// window hides its surface entirely, because there the bar floats over
        /// the picture and its own gradient is what separates it from the video.
        /// Two callers set that condition (ChangeFullWindow both ways), so it is
        /// kept in a field and this is the single place that turns it plus the
        /// backdrop into two Visibilities.
        /// </summary>
        internal void ApplyShellBarSurfaces()
        {
            var hasBackdrop = _styleManager?.HasBackdrop == true;

            var useShell = _shellBarSurfacesAllowed && ShellPlayerBar.UsesShellBarBackground;
            ShellBarSolid.Opacity = ShellBarVeil.Opacity = ShellPlayerBar.BarBackgroundOpacity;
            SwitchSurface(ShellBarSolid, useShell && !hasBackdrop);
            SwitchSurface(ShellBarVeil, useShell && hasBackdrop);
        }

        private static void SwitchSurface(UIElement surface, bool visible)
        {
            surface.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

private void MainWindow_SettingChanged(string key, object? value)
        {
            if (key == nameof(AppContext.AppSetting.BackdropType))
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    _styleManager?.UpdateBackdrop();
                    _settingsWindow?.UpdateBackdrop();
                    ApplyShellBackdropVeil();
                });
            }
            else if (key == nameof(AppContext.AppSetting.WindowPiP)
                || key == nameof(AppContext.AppSetting.WindowPiPSize))
            {
                DispatcherQueue.TryEnqueue(() => ApplyPiP());
            }
            else if (key == nameof(AppContext.AppSetting.UiFont))
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    _styleManager?.UpdateUiFont();
                    _settingsWindow?.UpdateUiFont();
                });
            }
            else if (key == nameof(AppContext.AppSetting.ControlBarLayout))
            {
                // The floor no longer depends on the layout (see
                // MainWindow_Size.GetMinLogicalWidth), but the bar's own height
                // does, and a layout switch re-measures the shell. Re-applying is
                // one call and keeps this subscription honest rather than leaving
                // a handler that exists only to do nothing.
                DispatcherQueue.TryEnqueue(() =>
                {
                    this.SetWindowMinSize(GetMinLogicalWidth(), GetMinLogicalHeight());
                });
            }
            else if (key == nameof(AppContext.AppSetting.HomeNavigationPreferences))
            {
                // B01: rebuild the sidebar and the current home page without
                // restarting playback or navigating the frame.
                DispatcherQueue.TryEnqueue(() =>
                {
                    BuildShellNavigation();
                    ActivePlayer?.RefreshHomeNavigationPreferences();
                });
            }
        }
    }
}
