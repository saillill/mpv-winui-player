using mpv_winui.Infrastructure.Motion;

namespace mpv_winui_test;

[TestFixture]
public sealed class PanelAnimationGuardTests
{
    [Test]
    public void LateConcealCannotCollapseAnInterruptedReveal()
    {
        var replay = new PanelSurfaceReplay();
        var conceal = replay.BeginConceal();
        var reveal = replay.BeginReveal();

        Assert.That(replay.Complete(revealToken: conceal, show: false), Is.False);
        Assert.That(replay.Guard.IsShowing, Is.True);
        Assert.That(replay.GridMounted, Is.True);

        Assert.That(replay.Complete(reveal, show: true), Is.True);
        Assert.That(replay.FlagVisible, Is.True);
        Assert.That(replay.GridMounted, Is.True);
        Assert.That(replay.IsUsable, Is.True);
    }

    [Test]
    public void OldRevealCannotClaimVisibilityAfterAConcealFinished()
    {
        var replay = new PanelSurfaceReplay();
        var staleReveal = replay.BeginReveal();
        var conceal = replay.BeginConceal();

        Assert.That(replay.Complete(conceal, show: false), Is.True);
        Assert.That(replay.Complete(staleReveal, show: true), Is.False);
        Assert.That(replay.FlagVisible, Is.False);
        Assert.That(replay.GridMounted, Is.False);
        Assert.That(replay.IsUsable, Is.False);
    }

    [Test]
    public void LeavingOverlayRevokesAQueuedConcealBeforeWindowedRepair()
    {
        var replay = new PanelSurfaceReplay();
        var oldConceal = replay.BeginConceal();

        replay.LeaveOverlay();
        Assert.That(replay.Guard.IsAnimating, Is.False);
        Assert.That(replay.Complete(oldConceal, show: false), Is.False);
        Assert.That(replay.FlagVisible, Is.True);
        Assert.That(replay.GridMounted, Is.True);
        Assert.That(replay.IsUsable, Is.True);
    }

    [Test]
    public void WindowedWakeAfterConcealNeedsARealRevealAndThenSettles()
    {
        var replay = new PanelSurfaceReplay();
        var conceal = replay.BeginConceal();
        Assert.That(replay.Complete(conceal, show: false), Is.True);
        Assert.That(replay.IsUsable, Is.False);

        var reveal = replay.BeginReveal();
        Assert.That(replay.GridMounted, Is.True, "the reveal must mount the grid before its completion");
        Assert.That(replay.Complete(reveal, show: true), Is.True);
        Assert.That(replay.FlagVisible, Is.True);
        Assert.That(replay.IsUsable, Is.True);
        Assert.That(replay.Guard.IsAnimating, Is.False);
    }

    [Test]
    public void SameDirectionDoesNotRestartAnActiveTransition()
    {
        var guard = new PanelAnimationGuard();
        var reveal = guard.Begin(true);

        Assert.That(guard.ShouldStart(true), Is.False);
        Assert.That(guard.ShouldStart(false), Is.True);
        Assert.That(guard.Begin(false), Is.GreaterThan(reveal));
    }

    [Test]
    public void CompletionIsAcceptedOnlyOnceForTheCurrentDirection()
    {
        var guard = new PanelAnimationGuard();
        var reveal = guard.Begin(true);

        Assert.That(guard.Complete(reveal, show: false), Is.False, "wrong direction");
        Assert.That(guard.Complete(reveal, show: true), Is.True);
        Assert.That(guard.Complete(reveal, show: true), Is.False, "duplicate completion");
        Assert.That(guard.IsAnimating, Is.False);
    }

    [Test]
    public void HostChannelMayStillReleaseAfterThePanelChannelCompleted()
    {
        var guard = new PanelAnimationGuard();
        var reveal = guard.Begin(true);
        Assert.That(guard.Complete(reveal, show: true), Is.True);

        Assert.That(guard.IsCurrent(reveal), Is.True);
        guard.Cancel();
        Assert.That(guard.IsCurrent(reveal), Is.False);
    }

    private sealed class PanelSurfaceReplay
    {
        public PanelAnimationGuard Guard { get; } = new();

        public bool FlagVisible { get; private set; } = true;

        public bool GridMounted { get; private set; } = true;

        public bool IsUsable => FlagVisible && GridMounted;

        public long BeginConceal()
        {
            var token = Guard.Begin(show: false);
            return token;
        }

        public long BeginReveal()
        {
            if (!Guard.ShouldStart(show: true))
            {
                return -1;
            }

            var token = Guard.Begin(show: true);
            // Mirrors StartPanelAnimation: showing mounts the grid immediately;
            // the completion only settles the logical flag.
            GridMounted = true;
            return token;
        }

        public bool Complete(long revealToken, bool show)
        {
            if (!Guard.Complete(revealToken, show))
            {
                return false;
            }

            if (show)
            {
                FlagVisible = true;
            }
            else
            {
                FlagVisible = false;
                GridMounted = false;
            }

            return true;
        }

        public void LeaveOverlay()
        {
            Guard.Cancel();
            FlagVisible = true;
            GridMounted = true;
        }
    }
}
