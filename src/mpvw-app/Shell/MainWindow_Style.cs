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

            SwitchSurface(ShellNavColumn, onScreen && !hasBackdrop);
            SwitchSurface(ShellNavColumnVeil, onScreen && hasBackdrop);
        }

        /// <summary>
        /// The bar, which has one condition more than the other three: full
        /// window hides its surface entirely, because there the bar floats over
        /// the picture and its own gradient is what separates it from the video.
        /// Two callers set that condition (ChangeFullWindow both ways), so it is
        /// kept in a field and this is the single place that turns it plus the
        /// backdrop into two Visibilities.
        /// </summary>
        private void ApplyShellBarSurfaces()
        {
            var hasBackdrop = _styleManager?.HasBackdrop == true;

            SwitchSurface(ShellBarSolid, _shellBarSurfacesAllowed && !hasBackdrop);
            SwitchSurface(ShellBarVeil, _shellBarSurfacesAllowed && hasBackdrop);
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
                    this.SetWindowMinSize(GetMinLogicalWidth(), MIN_LOGICAL_HEIGHT);
                });
            }
        }
    }
}
