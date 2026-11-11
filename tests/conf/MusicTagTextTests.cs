using System.Linq;
using NUnit.Framework;
using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// The library's artist column read empty for files whose performer tags were fine.
/// These cases are the raw values that made that happen, so the rules that clean them
/// up are pinned rather than assumed.
/// </summary>
[TestFixture]
public sealed class MusicTagTextTests
{
    /// <summary>
    /// The exact shape the shell property store returned for a FLAC with many
    /// performer frames: the same name repeated, semicolon-separated. A row must show
    /// the name once.
    /// </summary>
    [Test]
    public void ARepeatedPerformerRunCollapsesToOneName()
    {
        var raw = string.Join("; ", Enumerable.Repeat("DAOKO×米津玄師", 39));

        Assert.That(MusicTagText.FirstArtist(raw), Is.EqualTo("DAOKO×米津玄師"));
    }

    [Test]
    public void TwoPerformersYieldTheFirst() =>
        Assert.That(
            MusicTagText.FirstArtist("DAOKO; 米津玄師"),
            Is.EqualTo("DAOKO"));

    /// <summary>
    /// A comma inside one name must not split it. This is the same rule the tag writer
    /// documents for its own field, and it is why the comma is only a separator when
    /// nothing else joins the value.
    /// </summary>
    [Test]
    public void ABandNameWithACommaSurvives() =>
        Assert.That(
            MusicTagText.FirstArtist("Earth, Wind & Fire"),
            Is.EqualTo("Earth, Wind & Fire"));

    [Test]
    public void ACommaListWithoutAnAmpersandSplits() =>
        Assert.That(
            MusicTagText.FirstArtist("Artist One, Artist Two"),
            Is.EqualTo("Artist One"));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase(";;;")]
    public void NothingUsableBecomesEmpty(string? raw) =>
        Assert.That(MusicTagText.FirstArtist(raw), Is.Empty);

    [Test]
    public void APlainNameIsReturnedUnchanged() =>
        Assert.That(MusicTagText.FirstArtist("DAOKO"), Is.EqualTo("DAOKO"));

    /// <summary>
    /// The album artist is the value most tracks carry, so one mistagged file cannot
    /// rename the album.
    /// </summary>
    [Test]
    public void TheDominantAlbumArtistWins() =>
        Assert.That(
            MusicTagText.DominantAlbumArtist(["DAOKO", "DAOKO", "Someone Else"]),
            Is.EqualTo("DAOKO"));

    [Test]
    public void BlankAlbumArtistsAreIgnored() =>
        Assert.That(
            MusicTagText.DominantAlbumArtist(["", "  ", "DAOKO"]),
            Is.EqualTo("DAOKO"));

    [Test]
    public void NoAlbumArtistAtAllIsEmpty() =>
        Assert.That(MusicTagText.DominantAlbumArtist([null, "", " "]), Is.Empty);
}
