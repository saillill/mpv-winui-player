using System;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Playback.Cards;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// A Jellyfin film has to reach the Video library, and the extension test cannot take it
/// there.
///
/// <para><b>The defect these pin.</b> Measured in the acceptance run against a real isolated
/// Jellyfin 10.11.8: the server listed the film, the browser built the card - the play-chain
/// log read <c>jellyfin card id=54651748… name='Probe Movie' folder=False kind=Video</c> - and
/// the Video library drew nothing. The cause is that a Jellyfin card's path is
/// <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c>, an identity with no extension, so
/// <c>MediaKinds.IsVideo</c> and <c>MediaKinds.IsAudio</c> both answer false and the card is
/// filed under neither half. Every item a Jellyfin server can offer had the same fate; the
/// earlier round missed it because that run signed in and browsed but never looked at the
/// library the cards land in.</para>
///
/// <para><b>Why the fixtures look the way they do.</b> The identity shape is taken from the
/// real run (<c>jellyfin:&lt;guid&gt;/&lt;32 hex&gt;</c>), and the extension cases use the
/// same strings a share produces, because the rule must not trade one library for the
/// other: the fix is "ask the card's own kind when it has no extension", not "stop using
/// extensions".</para>
/// </summary>
[TestFixture]
public class RemoteCardKindsTests
{
    private const string VideoIdentity =
        "jellyfin:cf9a354e-4623-46dd-a65d-5bcd8555eda6/54651748ef788d34cd43fc0921740db2";

    private const string AudioIdentity =
        "jellyfin:cf9a354e-4623-46dd-a65d-5bcd8555eda6/1f0c2a90b3d24e0f9a7c5510ab6e33d1";

    /// <summary>
    /// The same two shapes on the other media server's scheme. Emby's cards have the same defect
    /// for the same reason - <c>emby:&lt;sourceId&gt;/&lt;itemId&gt;</c> has no extension - so the
    /// rule has to be one rule, and these pin that an Emby identity takes the same branch.
    /// </summary>
    private const string EmbyVideoIdentity =
        "emby:cf9a354e462346dda65d5bcd8555eda6/54651748ef788d34cd43fc0921740db2";

    private const string EmbyAudioIdentity =
        "emby:cf9a354e462346dda65d5bcd8555eda6/1f0c2a90b3d24e0f9a7c5510ab6e33d1";

    [Test]
    public void AnEmbyFilmReachesTheVideoLibraryAndAnEmbyTrackTheMusicOne()
    {
        Assert.That(
            RemoteCardKinds.Belongs(EmbyVideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.True);

        Assert.That(
            RemoteCardKinds.Belongs(EmbyVideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.False);

        Assert.That(
            RemoteCardKinds.Belongs(EmbyAudioIdentity, isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.True);

        Assert.That(
            RemoteCardKinds.Belongs(EmbyAudioIdentity, isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.False);
    }

    /// <summary>
    /// The two schemes are decided by the same branch but are not interchangeable: an Emby
    /// identity is not a Jellyfin one, so a card is routed to the client that can resolve it.
    ///
    /// <para>The "is this a file on this machine" rule is asserted through the same predicate
    /// <c>LibraryEntry</c> uses for it, because that type needs WinUI and is not linked into this
    /// project - and asserting the two schemes here is what keeps the answer honest without
    /// dragging a window into a test.</para>
    /// </summary>
    [Test]
    public void TheTwoServerSchemesAreRecognisedApart()
    {
        Assert.That(JellyfinIdentity.IsJellyfinPath(EmbyVideoIdentity), Is.False);
        Assert.That(EmbyIdentity.IsEmbyPath(VideoIdentity), Is.False);
        Assert.That(EmbyIdentity.IsEmbyPath(EmbyVideoIdentity), Is.True);
        Assert.That(JellyfinIdentity.IsJellyfinPath(VideoIdentity), Is.True);
    }

    /// <summary>
    /// The regression itself: a video identity belongs to the video half, and to the music
    /// half only if nothing else is on offer.
    /// </summary>
    [Test]
    public void AJellyfinFilmReachesTheVideoLibrary()
    {
        Assert.That(
            RemoteCardKinds.Belongs(VideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.True,
            "the server said Video; the video library must take it");

        Assert.That(
            RemoteCardKinds.Belongs(VideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.False,
            "and the music library must not, or every film appears twice");
    }

    /// <summary>And the mirror image, so the fix cannot be "put everything in Video".</summary>
    [Test]
    public void AJellyfinTrackReachesTheMusicLibraryOnly()
    {
        Assert.That(
            RemoteCardKinds.Belongs(AudioIdentity, isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.True);

        Assert.That(
            RemoteCardKinds.Belongs(AudioIdentity, isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.False);
    }

    /// <summary>
    /// A source configured for both halves offers each item once, to its own half - the case
    /// the acceptance run's source was configured for (<c>Kinds = 3</c>).
    /// </summary>
    [Test]
    public void ASourceForBothHalvesFilesEachItemOnce()
    {
        Assert.That(
            RemoteCardKinds.Belongs(VideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: true, wantVideo: true),
            Is.True);

        // "Belongs to both libraries" is not what this returns - it returns "belongs to the
        // one asking", and the page asks once per library. The video identity asked by the
        // music half is still refused, which is what keeps one film off the music grid.
        Assert.That(
            RemoteCardKinds.Belongs(VideoIdentity, isVideo: true, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.False);
    }

    /// <summary>
    /// A folder or an action card is offered to both halves, on both protocols: what is
    /// inside it is not known until it is opened, which is the exception the WebDAV round
    /// already had to make.
    /// </summary>
    [TestCase(VideoIdentity, TestName = "JellyfinFolderGoesToBoth")]
    [TestCase("https://dav.example.test/media/albums/", TestName = "WebDavCollectionGoesToBoth")]
    [TestCase(@"\\nas\media\Music", TestName = "ShareFolderGoesToBoth")]
    public void ACollectionIsOfferedToBothHalves(string path)
    {
        Assert.That(
            RemoteCardKinds.Belongs(path, isVideo: false, isFolderEntry: true, wantAudio: true, wantVideo: false),
            Is.True);

        Assert.That(
            RemoteCardKinds.Belongs(path, isVideo: true, isFolderEntry: true, wantAudio: false, wantVideo: true),
            Is.True);
    }

    /// <summary>
    /// The extension rule survives for everything that HAS an extension - including a
    /// Jellyfin-looking entry flag on a path that is not an identity, which must not become
    /// a way to smuggle a file into a library the path does not name.
    /// </summary>
    [Test]
    public void APathWithAnExtensionIsStillDecidedByTheExtension()
    {
        Assert.That(
            RemoteCardKinds.Belongs(@"D:\Media\a.mp4", isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.True,
            "the extension decides, not the entry's flag");

        Assert.That(
            RemoteCardKinds.Belongs(@"D:\Media\a.mp4", isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.False);

        Assert.That(
            RemoteCardKinds.Belongs(@"\\nas\media\a.flac", isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false),
            Is.True);

        Assert.That(
            RemoteCardKinds.Belongs(@"\\nas\media\a.flac", isVideo: true, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.False,
            "a share's audio file is not a video because an entry said so");

        Assert.That(
            RemoteCardKinds.Belongs("https://dav.example.test/x/a.mkv", isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true),
            Is.True);
    }

    /// <summary>
    /// A card the server did not classify lands in the music half here rather than nowhere -
    /// the same "claims one half" answer a folder-less item has always had - and is never
    /// silently dropped, which is the failure mode that cost this round its first attempt.
    /// </summary>
    [Test]
    public void AnUnclassifiedJellyfinItemIsNotDropped()
    {
        var belongsSomewhere =
            RemoteCardKinds.Belongs(VideoIdentity, isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false)
            || RemoteCardKinds.Belongs(VideoIdentity, isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true);

        Assert.That(belongsSomewhere, Is.True, "an unclassified item must still be reachable");
    }

    /// <summary>An empty path is nobody's card, and must not throw on the way to that answer.</summary>
    [TestCase(null)]
    [TestCase("")]
    public void AnEmptyPathBelongsToNoLibrary(string? path)
    {
        Assert.That(
            RemoteCardKinds.Belongs(path, isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: true),
            Is.False);

        Assert.DoesNotThrow(() => RemoteCardKinds.Belongs(path, true, false, true, true));
    }
}
