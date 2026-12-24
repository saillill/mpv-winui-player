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

    // ---------- glsl-shaders chain (A10) ----------

    [Test]
    public void EmptyOrWhitespaceShaderChainHasNoEntries()
    {
        Assert.That(ShaderChainSnapshot.Parse(null).Count, Is.Zero);
        Assert.That(ShaderChainSnapshot.Parse("  ").Compose(), Is.EqualTo(""));
    }

    [Test]
    public void ShaderChainRoundTripsOrderDuplicatesAndDisabledEntries()
    {
        const string raw = @"C:\Shaders\a.glsl;!C:\Shaders\b.glsl;C:\Shaders\a.glsl;\\nas\external.glsl";
        var chain = ShaderChainSnapshot.Parse(raw);
        Assert.That(chain.Count, Is.EqualTo(4));
        Assert.That(chain.Entries[1], Is.EqualTo(new ShaderChainEntry(@"C:\Shaders\b.glsl", false)));
        Assert.That(chain.Compose(), Is.EqualTo(raw));
    }

    [Test]
    public void TogglingOneShaderLeavesEveryOtherEntryInPlace()
    {
        var chain = ShaderChainSnapshot.Parse(@"C:\a.glsl;!C:\mine.glsl");
        var next = chain.WithEnabled(1, true);
        Assert.That(next.Compose(), Is.EqualTo(@"C:\a.glsl;C:\mine.glsl"));
        Assert.That(chain.WithEnabled(0, false).Compose(), Is.EqualTo(@"!C:\a.glsl;!C:\mine.glsl"));
        Assert.That(chain.WithEnabled(99, true), Is.SameAs(chain));
    }

    [Test]
    public void ShaderReadbackComparisonSeesAnEnabledFlagChange()
    {
        var chain = ShaderChainSnapshot.Parse(@"C:\a.glsl;C:\b.glsl");
        Assert.That(chain.SameEntries(ShaderChainSnapshot.Parse(@"C:\a.glsl;C:\b.glsl")), Is.True);
        Assert.That(chain.SameEntries(chain.WithEnabled(0, false)), Is.False);
        Assert.That(chain.WithEnabled(0, false).SameEntries(ShaderChainSnapshot.Parse(@"!C:\a.glsl;C:\b.glsl")), Is.True);
    }

    [TestCase(@"C:\Shaders\Anime4K_Clamp.glsl", "Anime4K_Clamp.glsl")]
    [TestCase(@"C:/Shaders/Anime4K_Clamp.glsl", "Anime4K_Clamp.glsl")]
    [TestCase("external.glsl", "external.glsl")]
    public void ShaderDisplayNameUsesTheFileNameWithoutChangingTheStoredPath(string path, string expected)
    {
        Assert.That(ShaderChainSnapshot.DisplayName(path), Is.EqualTo(expected));
    }
}
