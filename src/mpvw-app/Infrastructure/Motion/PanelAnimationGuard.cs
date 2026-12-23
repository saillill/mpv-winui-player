namespace mpv_winui.Infrastructure.Motion;

/// <summary>
/// Generation gate for the player panel's two animation channels.
///
/// Composition scoped batches and the XAML host storyboard complete
/// asynchronously. Stopping or replacing an animation does not revoke a
/// completion that is already queued, so every transition carries the
/// generation it started in and only the current generation may mutate the
/// panel. A stale completion must not collapse a newer reveal, clear its
/// visibility flag, or retire another transition's host storyboard handle.
/// </summary>
internal sealed class PanelAnimationGuard
{
    private long _generation;
    private bool _animating;
    private bool _showing;

    public bool IsAnimating => _animating;

    public bool IsShowing => _animating && _showing;

    public bool IsHiding => _animating && !_showing;

    /// <summary>True when the request is a direction change or a new transition.</summary>
    public bool ShouldStart(bool show) => !_animating || _showing != show;

    /// <summary>Starts a transition and returns the token both channels must present.</summary>
    public long Begin(bool show)
    {
        _generation++;
        _animating = true;
        _showing = show;
        return _generation;
    }

    /// <summary>
    /// True while this generation is current, including after the panel
    /// channel completed: the host channel finishes independently and still
    /// has to release its own final value for the same transition.
    /// </summary>
    public bool IsCurrent(long generation) => generation == _generation;

    /// <summary>
    /// Accepts exactly one panel completion per current transition. A stale
    /// token, an already retired transition, or the wrong direction is ignored.
    /// </summary>
    public bool Complete(long generation, bool show)
    {
        if (!IsCurrent(generation) || !_animating || _showing != show)
        {
            return false;
        }

        _animating = false;
        return true;
    }

    /// <summary>Revokes every in-flight completion before visuals are snapped.</summary>
    public void Cancel()
    {
        _generation++;
        _animating = false;
        _showing = false;
    }
}
