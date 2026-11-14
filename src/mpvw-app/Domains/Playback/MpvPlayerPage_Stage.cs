using Microsoft.UI.Xaml;

using mpv_winui.Infrastructure.Motion;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// What the last call to <see cref="RefreshStageSurfaces"/> decided, or null
        /// before the first one. Only a CHANGE from a known answer is a transition;
        /// the first call is just the page being built.
        /// </summary>
        private bool? _pictureShown;

        /// <summary>
        /// Puts the swap chain and the tint behind it back in step with whether
        /// the picture is on screen.
        /// </summary>
        /// <remarks>
        /// <para>Every surface on this page is transparent, so that the shell's
        /// own surfaces - an opaque base, or a veil over the system backdrop -
        /// are what colour them. That leaves exactly one thing the page still
        /// decides for itself, and it is the same question asked of two
        /// elements: is the picture showing.</para>
        ///
        /// <para>The swap chain is a surface, not a brush: with nothing loaded
        /// mpv still presents black frames into it, so it is opaque no matter
        /// what is painted behind it. Fading the panel out is the only way to
        /// let the shell's veil through, and Opacity is the one property that
        /// can be changed without detaching the chain or reparenting the
        /// panel.</para>
        ///
        /// <para><b>VideoSurfaceBase</b> is the dark tint behind that chain. It
        /// has to be there while a file is loaded, because a letterboxed
        /// picture needs a defined edge and a letterbox is meant to be black.
        /// It must NOT be there otherwise: thirty per cent black over the
        /// shell's veil is enough to turn the backdrop muddy, and an idle stage
        /// is precisely where the backdrop is meant to show.</para>
        ///
        /// <para>Browsing while something plays is the same fade, not a third
        /// state. It used to be covered by an opaque fill of its own; the cover
        /// hid the picture correctly and then took the backdrop with it, because
        /// it painted the content colour across the whole stage - measured with
        /// a file playing and the library up, the content read (45,46,44), the
        /// opaque base, from the title row down to the transport bar while the
        /// pane beside it carried the backdrop. A picture that is not shown is
        /// what Opacity 0 already means, so fading the chain instead leaves the
        /// library's own transparency working.</para>
        /// </remarks>
        internal void RefreshStageSurfaces()
        {
            var showPicture = _playbackActive && !_libraryVisible;

            var previous = _pictureShown;

            _pictureShown = showPicture;

            // The first call places the surfaces; it is not a transition. Everything
            // after it that changes the answer is, and those are the ones that fade -
            // including the one the peek card causes when it sends the page back to
            // the picture, which used to be the only visible half of a cross-fade
            // because the library was already animating out underneath it.
            var transition = previous is not null && previous != showPicture;

            var animate = transition && MotionGate.Resolve();

            // The tint goes UP before a fade-in and comes DOWN after a fade-out, in
            // both cases so that the picture never crosses a lighter surface on its
            // way. Collapsing it the instant the answer changes would swap the tint
            // for the shell's surface halfway through, which reads as a flash.
            if (showPicture && VideoSurfaceBase is not null)
            {
                VideoSurfaceBase.Visibility = Visibility.Visible;
            }

            if (PlayerView is null)
            {
                if (!showPicture && VideoSurfaceBase is not null)
                {
                    VideoSurfaceBase.Visibility = Visibility.Collapsed;
                }

                return;
            }

            if (!animate)
            {
                MotionBehaviors.Reset(PlayerView);

                PlayerView.Opacity = showPicture ? 1.0 : 0.0;

                if (!showPicture && VideoSurfaceBase is not null)
                {
                    VideoSurfaceBase.Visibility = Visibility.Collapsed;
                }

                return;
            }

            if (showPicture)
            {
                // From nothing, so the picture arrives over the library that is
                // fading out underneath it rather than appearing between two frames.
                PlayerView.Opacity = 0.0;

                MotionBehaviors.FadeIn(PlayerView);

                return;
            }

            MotionBehaviors.FadeOut(PlayerView, () =>
            {
                if (_pictureShown == false && VideoSurfaceBase is not null)
                {
                    VideoSurfaceBase.Visibility = Visibility.Collapsed;
                }
            });
        }
    }
}
