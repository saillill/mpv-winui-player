using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// P0i zoom menu state contract. The four constants below are the exact
/// MPV_FORMAT_STRING values read back from the shipped mpv-2.dll after the
/// corresponding SetAspectRatio tags; see the P0i delivery probe logs.
/// </summary>
[TestFixture]
public sealed class AspectRatioOverrideMenuStateTests
{
    private static readonly string[] PresetTags = ["no", "4:3", "16:9", "16:10"];

    [Test]
    public void ReadsTheLiveMpvPropertyRatherThanAnAppOwnedSetting()
    {
        Assert.That(AspectRatioOverrideMenuState.PropertyName, Is.EqualTo("video-aspect-override"));
        Assert.That(AspectRatioOverrideMenuState.AutoTag, Is.EqualTo("no"));
    }

    [TestCase("no", "-2.000000")]
    [TestCase("4:3", "1.333333")]
    [TestCase("16:9", "1.777778")]
    [TestCase("16:10", "1.600000")]
    public void MatchingPresetReadbackChecksExactlyThatOnePreset(string expected, string raw)
    {
        Assert.That(AspectRatioOverrideMenuState.MatchTag(raw), Is.EqualTo(expected));

        foreach (var candidate in PresetTags)
        {
            Assert.That(
                AspectRatioOverrideMenuState.IsChecked(raw, candidate),
                Is.EqualTo(candidate == expected),
                $"candidate={candidate} readback={raw}");
        }
    }

    [Test]
    public void SurroundingWhitespaceDoesNotHideAnExactReadback()
    {
        Assert.That(AspectRatioOverrideMenuState.MatchTag("  1.777778\r\n"), Is.EqualTo("16:9"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("unavailable")]
    [TestCase("auto")]
    [TestCase("16:9")]
    [TestCase("NaN")]
    [TestCase("Infinity")]
    public void UnavailableOrUnrecognisedReadbackChecksNothing(string? raw)
    {
        Assert.That(AspectRatioOverrideMenuState.MatchTag(raw), Is.Null);

        foreach (var candidate in PresetTags)
        {
            Assert.That(AspectRatioOverrideMenuState.IsChecked(raw, candidate), Is.False, candidate);
        }
    }

    [TestCase("2.350000")] // 2.35:1 from mpv's own aspect menu
    [TestCase("1.850000")] // custom numeric ratio
    [TestCase("1.777700")] // 16:9 spelled as a shortened custom numeric value
    [TestCase("1.777800")]
    [TestCase("1.777779")] // adjacent six-decimal value, not 16:9's own readback
    [TestCase("1.333300")]
    [TestCase("1.333334")]
    [TestCase("1.599999")]
    [TestCase("1.600001")]
    [TestCase("0.000000")] // mpv special value: disable aspect handling
    [TestCase("-1.000000")] // mpv special value: prefer container aspect
    [TestCase("-2.000001")]
    [TestCase("3.200000")]
    public void CustomOrMismatchedOverrideChecksNoPreset(string raw)
    {
        Assert.That(AspectRatioOverrideMenuState.MatchTag(raw), Is.Null);

        foreach (var candidate in PresetTags)
        {
            Assert.That(AspectRatioOverrideMenuState.IsChecked(raw, candidate), Is.False, candidate);
        }
    }

    [Test]
    public void AReadbackOnlyEverChecksItsOwnKnownTag()
    {
        Assert.That(AspectRatioOverrideMenuState.IsChecked("1.777778", "no"), Is.False);
        Assert.That(AspectRatioOverrideMenuState.IsChecked("-2.000000", "unknown"), Is.False);
        Assert.That(AspectRatioOverrideMenuState.IsChecked(null, "no"), Is.False);
    }
}
