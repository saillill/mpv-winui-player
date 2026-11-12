using Microsoft.UI.Xaml;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// Puts the two fills that carry the stage back in step with whether
        /// there is anything on it.
        /// </summary>
        /// <remarks>
        /// <para>Every list surface on this page is transparent, so that the
        /// shell's own surfaces - an opaque base, or a veil over the system
        /// backdrop - are what colour them. That leaves exactly two places
        /// where the page still owes a fill, and both depend on the same
        /// question: is there a picture.</para>
        ///
        /// <para><b>VideoSurfaceBase</b> is the dark tint behind the swap
        /// chain. It has to be there while a file is loaded, because a
        /// letterboxed picture needs a defined edge and a letterbox is meant
        /// to be black. It must NOT be there otherwise: thirty per cent black
        /// over the shell's veil is enough to turn the backdrop muddy, and an
        /// idle stage is precisely where the backdrop is meant to show.</para>
        ///
        /// <para><b>StageCover</b> is the opposite case - the user pressed
        /// back to browse while something kept playing. The picture is still
        /// live behind the list, and it lives inside this page rather than
        /// behind it, so without a fill it would show through the rows.</para>
        ///
        /// <para>The two are never both on: the cover only appears when the
        /// library is up, and the tint only matters when it is not. Both are
        /// switched by <see cref="UIElement.Visibility"/> rather than by
        /// repainting a brush, for the reason recorded on
        /// <c>MpvShellContentVeilBrush</c>: a theme-dictionary lookup from
        /// code resolves against the application theme, while the window
        /// switches RequestedTheme on its own content root.</para>
        /// </remarks>
        internal void RefreshStageSurfaces()
        {
            var hasPicture = _playbackActive;

            // The swap chain is a surface, not a brush: with nothing loaded
            // mpv still presents black frames into it, so it is opaque no
            // matter what is painted behind it. Fading the panel out is the
            // only way to let the shell's veil through, and Opacity is the
            // one property that can be changed without detaching the chain
            // or reparenting the panel.
            if (PlayerView is not null)
            {
                PlayerView.Opacity = hasPicture ? 1.0 : 0.0;
            }

            if (VideoSurfaceBase is not null)
            {
                VideoSurfaceBase.Visibility = hasPicture && !_libraryVisible
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            if (StageCover is not null)
            {
                StageCover.Visibility = hasPicture && _libraryVisible
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
    }
}
