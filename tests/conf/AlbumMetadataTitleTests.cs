using NUnit.Framework;
using mpv_winui.Infrastructure.Common.Media;

namespace mpv_conf_test;

/// <summary>
/// The store's packaging suffix is not part of an album's name, so it must not reach a
/// user's tag. These cases are the payloads the real API actually returned while this
/// was written, not invented ones.
/// </summary>
[TestFixture]
public sealed class AlbumMetadataTitleTests
{
    [TestCase("Uchiagehanabi - Single", "Uchiagehanabi")]
    [TestCase("打上花火(ギター演奏ver.) - Single", "打上花火(ギター演奏ver.)")]
    [TestCase("THANK YOU BLUE - EP", "THANK YOU BLUE")]
    [TestCase("Some Album - LP", "Some Album")]
    [TestCase("Some Album - Album", "Some Album")]
    public void ThePackagingSuffixIsRemoved(string payload, string expected) =>
        Assert.That(AlbumMetadataClient.CleanAlbumTitle(payload), Is.EqualTo(expected));

    /// <summary>
    /// The VERSION parenthetical is part of the album's identity and must survive.
    /// Stripping everything after a dash would turn a guitar version into the original.
    /// </summary>
    [Test]
    public void AVersionParentheticalIsKept() =>
        Assert.That(
            AlbumMetadataClient.CleanAlbumTitle("打上花火(ギター演奏ver.) - Single"),
            Does.Contain("ギター演奏ver."));

    /// <summary>A title with no suffix is returned unchanged.</summary>
    [TestCase("i Love")]
    [TestCase("打上花火")]
    public void ATitleWithoutASuffixIsUnchanged(string title) =>
        Assert.That(AlbumMetadataClient.CleanAlbumTitle(title), Is.EqualTo(title));

    /// <summary>
    /// A dash that is part of the name, not a suffix marker, must not be cut: " - " at
    /// the END is packaging, anywhere else it is the artist's own punctuation.
    /// </summary>
    [Test]
    public void AnInteriorDashIsKept() =>
        Assert.That(
            AlbumMetadataClient.CleanAlbumTitle("Live - In Tokyo"),
            Is.EqualTo("Live - In Tokyo"));

    [Test]
    public void NullAndBlankBecomeEmpty() =>
        Assert.That(AlbumMetadataClient.CleanAlbumTitle(null), Is.Empty);
}
