using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class VideoFilterStateTests
{
    [Test]
    public void ParsesBothFiltersAsAConflict()
    {
        var state = VideoFilterSnapshot.Parse(
            "lavfi=[unsharp=5:5:1.0],lavfi=[gblur=sigma=1.0]");

        Assert.That(state.Mode, Is.EqualTo(VideoFilterMode.SharpenAndBlur));
    }

    [Test]
    public void OtherFiltersArePreserved()
    {
        var state = VideoFilterSnapshot.Parse(
            "lavfi=[eq=brightness=0.1],lavfi=[unsharp=5:5:1.0]");

        Assert.That(state.PreservedFilters, Is.EqualTo(new[] { "lavfi=[eq=brightness=0.1]" }));
        Assert.That(state.Compose(VideoFilterMode.Blur),
            Is.EqualTo("lavfi=[eq=brightness=0.1],@mpvw-blur:lavfi=[gblur=sigma=1.0]"));
    }

    [Test]
    public void PreservesMpvLengthQuotedGraphsContainingCommas()
    {
        const string unrelated = "lavfi=graph=%25%scale=640:360,hflip,vflip";
        var state = VideoFilterSnapshot.Parse($"{unrelated},lavfi=[unsharp=5:5:1.0]");

        Assert.That(state.PreservedFilters, Is.EqualTo(new[] { unrelated }));
    }

    [Test]
    public void PreservesLabeledExternalEffectsAndRespectsDisabledPanelEffects()
    {
        const string external = "@face-softening:lavfi=graph=%13%gblur=sigma=2";
        var state = VideoFilterSnapshot.Parse($"{external},@mpvw-sharpen:!lavfi=graph=%15%unsharp=5:5:1.0");

        Assert.That(state.Mode, Is.EqualTo(VideoFilterMode.None));
        Assert.That(state.Compose(VideoFilterMode.Sharpen), Is.EqualTo($"{external},@mpvw-sharpen:lavfi=[unsharp=5:5:1.0]"));
    }

    [Test]
    public void TurningOnOneEffectTurnsTheOtherOff()
    {
        var state = VideoFilterSnapshot.Parse("lavfi=[unsharp=5:5:1.0]");

        var mode = state.Toggle(VideoFilterMode.Blur, isOn: true);

        Assert.That(mode, Is.EqualTo(VideoFilterMode.Blur));
        Assert.That(state.Compose(mode), Does.Not.Contain("unsharp"));
    }

    [Test]
    public void ConflictingLiveStateCanBeResolvedByTurningOneOff()
    {
        var state = VideoFilterSnapshot.Parse(
            "lavfi=[unsharp=5:5:1.0],lavfi=[gblur=sigma=1.0]");

        Assert.That(state.Toggle(VideoFilterMode.Sharpen, isOn: false),
            Is.EqualTo(VideoFilterMode.Blur));
        Assert.That(state.Toggle(VideoFilterMode.Blur, isOn: false),
            Is.EqualTo(VideoFilterMode.Sharpen));
    }
}
