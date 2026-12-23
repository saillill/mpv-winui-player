using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// The taskbar thumbnail toolbar's rules.
///
/// <para>The states below are the ones the ticket names - idle, stopped, a
/// queue of one, playing, paused - and each is a claim about what the Shell is
/// told. Nothing here needs a window: the toolbar's job is to publish these three
/// booleans and a glyph choice, and every one of them is decided before Win32 is
/// involved.</para>
///
/// <para>The button ids are asserted as values rather than as enum names because
/// they are the id the Shell echoes in <c>WM_COMMAND</c> and the id
/// <see cref="TaskbarThumbnailPolicy.FromButtonId"/> maps back; renaming the enum
/// is safe, renumbering it is not.</para>
/// </summary>
[TestFixture]
public class TaskbarThumbnailPolicyTests
{
    private static TaskbarThumbnailSnapshot Playing(int items) => new(HasMedia: true, IsPaused: false, items);

    private static TaskbarThumbnailSnapshot Paused(int items) => new(HasMedia: true, IsPaused: true, items);

    [Test]
    public void Idle_GreysAllThree_AndShowsPlay()
    {
        var state = TaskbarThumbnailPolicy.For(TaskbarThumbnailSnapshot.Idle);

        Assert.That(state.PreviousEnabled, Is.False, "nothing is loaded, so there is no queue to step through");
        Assert.That(state.PlayPauseEnabled, Is.False, "there is nothing to play");
        Assert.That(state.NextEnabled, Is.False);
        Assert.That(state.ShowingPauseGlyph, Is.False, "an idle player offers play, not pause");
    }

    /// <summary>
    /// Stopping is not the same message as never having loaded: mpv reports
    /// <c>idle-active=yes</c> after <c>stop</c> too. The rule is the one the
    /// snapshot carries, so both arrive here as <c>HasMedia=false</c> and must
    /// produce the same three grey buttons.
    /// </summary>
    [Test]
    public void Stopped_LooksExactlyLikeIdle()
    {
        var stopped = TaskbarThumbnailPolicy.For(new TaskbarThumbnailSnapshot(HasMedia: false, IsPaused: false, PlaylistItemCount: 3));

        Assert.That(stopped, Is.EqualTo(TaskbarThumbnailPolicy.For(TaskbarThumbnailSnapshot.Idle)),
            "stop leaves the playlist in place; the buttons still have nothing to act on");
    }

    [Test]
    public void OneItem_DisablesPreviousAndNext_ButPlayPauseStaysLive()
    {
        var state = TaskbarThumbnailPolicy.For(Playing(items: 1));

        Assert.That(state.PreviousEnabled, Is.False);
        Assert.That(state.NextEnabled, Is.False);
        Assert.That(state.PlayPauseEnabled, Is.True, "a one-item queue can still be paused");
    }

    [Test]
    public void EmptyPlaylistWithMedia_DisablesPreviousAndNext()
    {
        // Not a state a user reaches normally, but a file can be playing with the
        // playlist already emptied by another window. Zero items is not "more
        // than one".
        var state = TaskbarThumbnailPolicy.For(Playing(items: 0));

        Assert.That(state.PreviousEnabled, Is.False);
        Assert.That(state.NextEnabled, Is.False);
        Assert.That(state.PlayPauseEnabled, Is.True);
    }

    [Test]
    public void QueueWithMoreThanOneItem_EnablesAllThree()
    {
        var state = TaskbarThumbnailPolicy.For(Playing(items: 7));

        Assert.That(state.PreviousEnabled, Is.True);
        Assert.That(state.PlayPauseEnabled, Is.True);
        Assert.That(state.NextEnabled, Is.True);
    }

    /// <summary>
    /// The ends of the queue are not special: mpv's <c>playlist-prev</c> and
    /// <c>playlist-next</c> stop advancing rather than fail, and the app's own
    /// control bar draws the pair as available for the whole queue. A rule that
    /// disabled them at the ends would disagree with the bar a few pixels away.
    /// </summary>
    [TestCase(2, 0)]
    [TestCase(2, 1)]
    [TestCase(9, 0)]
    [TestCase(9, 8)]
    public void EndsOfTheQueue_AreNotSpecial(int items, int index)
    {
        _ = index; // the snapshot has no index on purpose; the rule must not want one
        var state = TaskbarThumbnailPolicy.For(Playing(items));

        Assert.That(state.PreviousEnabled, Is.True);
        Assert.That(state.NextEnabled, Is.True);
    }

    [Test]
    public void Playing_ShowsThePauseGlyph()
    {
        Assert.That(TaskbarThumbnailPolicy.For(Playing(items: 2)).ShowingPauseGlyph, Is.True);
    }

    [Test]
    public void Paused_ShowsThePlayGlyph()
    {
        Assert.That(TaskbarThumbnailPolicy.For(Paused(items: 2)).ShowingPauseGlyph, Is.False);
    }

    [Test]
    public void PauseKeepsItsButtons_InBothDirections()
    {
        // A pause click must not change what is available: the queue and the
        // loaded file are the same either way.
        var playing = TaskbarThumbnailPolicy.For(Playing(items: 4));
        var paused = TaskbarThumbnailPolicy.For(Paused(items: 4));

        Assert.That(paused.PreviousEnabled, Is.EqualTo(playing.PreviousEnabled));
        Assert.That(paused.NextEnabled, Is.EqualTo(playing.NextEnabled));
        Assert.That(paused.PlayPauseEnabled, Is.EqualTo(playing.PlayPauseEnabled));
    }

    [Test]
    public void ButtonIds_AreTheShellWireValues()
    {
        Assert.That((int)TaskbarThumbnailCommand.Previous, Is.Zero, "the id is echoed in WM_COMMAND; renumbering breaks the mapping");
        Assert.That((int)TaskbarThumbnailCommand.PlayPause, Is.EqualTo(1));
        Assert.That((int)TaskbarThumbnailCommand.Next, Is.EqualTo(2));
    }

    [TestCase(0u, TaskbarThumbnailCommand.Previous)]
    [TestCase(1u, TaskbarThumbnailCommand.PlayPause)]
    [TestCase(2u, TaskbarThumbnailCommand.Next)]
    public void FromButtonId_MapsTheThreeIds(uint id, TaskbarThumbnailCommand expected)
    {
        Assert.That(TaskbarThumbnailPolicy.FromButtonId(id), Is.EqualTo(expected));
    }

    [TestCase(3u)]
    [TestCase(0xFFFFu)]
    public void FromButtonId_RejectsEverythingElse(uint id)
    {
        Assert.That(TaskbarThumbnailPolicy.FromButtonId(id), Is.Null,
            "a WM_COMMAND from any other control must not be mistaken for a transport click");
    }

    [Test]
    public void ShouldExecute_FollowsThePublishedState()
    {
        var idle = TaskbarThumbnailPolicy.For(TaskbarThumbnailSnapshot.Idle);
        var playing = TaskbarThumbnailPolicy.For(Playing(items: 2));
        var single = TaskbarThumbnailPolicy.For(Playing(items: 1));

        Assert.That(TaskbarThumbnailPolicy.ShouldExecute(idle, TaskbarThumbnailCommand.PlayPause), Is.False);
        Assert.That(TaskbarThumbnailPolicy.ShouldExecute(playing, TaskbarThumbnailCommand.PlayPause), Is.True);
        Assert.That(TaskbarThumbnailPolicy.ShouldExecute(playing, TaskbarThumbnailCommand.Next), Is.True);
        Assert.That(TaskbarThumbnailPolicy.ShouldExecute(single, TaskbarThumbnailCommand.Next), Is.False);
    }

    /// <summary>
    /// The one property that must hold for every state: no button is ever both
    /// disabled and executable, and the pause/play mark never appears on a
    /// button that cannot be clicked.
    /// </summary>
    [Test]
    public void EveryState_IsSelfConsistent()
    {
        foreach (var hasMedia in new[] { false, true })
        {
            foreach (var paused in new[] { false, true })
            {
                for (var items = 0; items < 4; items++)
                {
                    var snapshot = new TaskbarThumbnailSnapshot(hasMedia, paused, items);
                    var state = TaskbarThumbnailPolicy.For(snapshot);

                    foreach (var command in Enum.GetValues<TaskbarThumbnailCommand>())
                    {
                        Assert.That(
                            TaskbarThumbnailPolicy.ShouldExecute(state, command),
                            Is.EqualTo(state.IsEnabled(command)),
                            $"{snapshot}: {command}");
                    }

                    if (!state.PlayPauseEnabled)
                    {
                        Assert.That(state.ShowingPauseGlyph, Is.False,
                            $"{snapshot}: a disabled play/pause button must not advertise pause");
                    }
                }
            }
        }
    }
}
