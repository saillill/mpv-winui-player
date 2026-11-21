using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The spring behind the lyric scroll.
///
/// This exists because the column bounced and nothing was checking. The spring
/// had no test at all: it was linked into no test project, so its damping could
/// be wrong - and it was, in two separate ways that both produced the same
/// symptom.
///
/// 1. The damping was <c>sqrt(stiffness) * 2.2</c>. That is over-damped on paper,
///    which is why it looked safe, and it is not the property that matters.
/// 2. <c>Target</c> carried the current velocity into the new move. Every line
///    change retargeted in mid-flight, so the new move began at speed, passed the
///    target, and came back. Measured on screen as the column lurching backwards
///    at every wrap: the "spring bounce" the user reported.
///
/// The two tests below are the ones that would have caught it: one asserts the
/// motion never passes its target, the other that a mid-flight retarget does not
/// either.
/// </summary>
[TestFixture]
public class LyricSpringTests
{
    /// <summary>Runs a spring to rest and returns every position it passed through.</summary>
    private static List<double> Travel(double from, double to, SpringParams parameters)
    {
        var spring = new LyricSpring();

        spring.Snap(from);

        spring.Target(to, parameters);

        var path = new List<double> { spring.Position };

        // 240 frames at 60 Hz is four seconds, which is longer than any of these
        // springs takes to settle even for a target a whole column away.
        for (var i = 0; i < 240 && !spring.AtRest; i++)
        {
            spring.Advance(1.0 / 60.0);

            path.Add(spring.Position);
        }

        return path;
    }

    [Test]
    public void TheMotionNeverPassesItsTarget()
    {
        // Downwards, the way the column travels as a song advances.
        foreach (var interval in new int?[] { null, 100, 300, 800, 4000 })
        {
            var path = Travel(0, 100, SpringParams.ForInterval(interval));

            var overshoot = path.Max() - 100.0;

            Assert.That(overshoot, Is.LessThan(0.01),
                $"an interval of {interval?.ToString() ?? "none"} overshot by {overshoot:F3} DIP, "
                + "which is the bounce at the end of every line");
        }
    }

    [Test]
    public void TheMotionNeverPassesItsTargetGoingUp()
    {
        // Upwards too: a seek, or a repeat that jumps back. A spring that overshoots
        // in one direction and not the other is not critically damped, it is tuned.
        foreach (var interval in new int?[] { null, 300, 4000 })
        {
            var path = Travel(100, 0, SpringParams.ForInterval(interval));

            var overshoot = 0.0 - path.Min();

            Assert.That(overshoot, Is.LessThan(0.01),
                $"an interval of {interval?.ToString() ?? "none"} overshot by {overshoot:F3} DIP going up");
        }
    }

    [Test]
    public void ARetargetInMidFlightDoesNotOvershootEither()
    {
        // The case that actually happened: a line arriving 250 ms after the previous
        // one, while the first glide is still running. Carrying the velocity across
        // makes this move pass its target even when a single move would not.
        var spring = new LyricSpring();

        spring.Snap(0);

        spring.Target(60, SpringParams.ForInterval(800));

        for (var i = 0; i < 15; i++)
        {
            spring.Advance(1.0 / 60.0);
        }

        var beforeRetarget = spring.Position;

        Assert.That(beforeRetarget, Is.GreaterThan(1.0),
            "the first glide must actually be moving when the retarget happens, "
            + "or this test is not testing a retarget");

        spring.Target(120, SpringParams.ForInterval(250));

        var path = new List<double> { spring.Position };

        for (var i = 0; i < 240 && !spring.AtRest; i++)
        {
            spring.Advance(1.0 / 60.0);

            path.Add(spring.Position);
        }

        Assert.That(path.Max() - 120.0, Is.LessThan(0.01),
            $"a retarget in mid-flight overshot by {path.Max() - 120.0:F3} DIP");
    }

    [Test]
    public void ARapidForwardRetargetKeepsItsSpeedAndStaysMonotonic()
    {
        // The fast passage: lines 100-200 ms apart, each one a row further down.
        // Resetting the velocity on every one of those retargets is the stop-start
        // tick the user sees as 抽搐.
        var spring = new LyricSpring();

        spring.Snap(0);

        spring.Target(60, SpringParams.ForInterval(100));

        for (var i = 0; i < 6; i++)
        {
            spring.Advance(1.0 / 60.0);
        }

        var speedBefore = spring.Velocity();

        Assert.That(speedBefore, Is.GreaterThan(1.0),
            "the first line must still be moving when the next one arrives");

        spring.Target(120, SpringParams.ForInterval(100));

        var speedAfter = spring.Velocity();

        Assert.That(speedAfter, Is.GreaterThan(speedBefore * 0.5),
            "a forward retarget must not drop the column's speed to zero");

        var path = new List<double> { spring.Position };

        for (var i = 0; i < 240 && !spring.AtRest; i++)
        {
            spring.Advance(1.0 / 60.0);

            path.Add(spring.Position);
        }

        Assert.That(path.Max(), Is.LessThanOrEqualTo(120.01),
            "carrying the speed must not pass the new target");

        for (var i = 1; i < path.Count; i++)
        {
            Assert.That(path[i], Is.GreaterThanOrEqualTo(path[i - 1] - 0.001),
                $"the column reversed at frame {i}: {path[i - 1]:F3} -> {path[i]:F3}");
        }
    }

    [Test]
    public void ACloseForwardRetargetStartsFromRest()
    {
        // Carrying speed into a target only a few DIP away would overshoot it.
        // The guard has to give up the speed in exactly that case.
        var spring = new LyricSpring();

        spring.Snap(0);

        spring.Target(60, SpringParams.ForInterval(100));

        for (var i = 0; i < 12; i++)
        {
            spring.Advance(1.0 / 60.0);
        }

        Assert.That(spring.Velocity(), Is.GreaterThan(1.0));

        spring.Target(spring.Position + 0.5, SpringParams.ForInterval(100));

        var path = new List<double> { spring.Position };

        for (var i = 0; i < 240 && !spring.AtRest; i++)
        {
            spring.Advance(1.0 / 60.0);

            path.Add(spring.Position);
        }

        Assert.That(path.Max(), Is.LessThanOrEqualTo(path[0] + 0.51),
            "a close retarget overshot; the speed should have been reset");
    }

    [Test]
    public void TheSpringSettlesOnTheTarget()
    {
        // A spring that never arrives is worse than one that bounces: the column
        // would stop short and the sung line would drift off the reading position.
        foreach (var interval in new int?[] { null, 300 })
        {
            var path = Travel(0, 100, SpringParams.ForInterval(interval));

            Assert.That(path[^1], Is.EqualTo(100.0).Within(0.01),
                $"an interval of {interval?.ToString() ?? "none"} stopped at {path[^1]:F2}");

            Assert.That(path.Count, Is.LessThan(120),
                "the glide took longer than two seconds to settle");
        }
    }
}
