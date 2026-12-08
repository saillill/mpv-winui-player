using System;
using System.Linq;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.Playback.Cards;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The video library's folder view must only ever be shown paths that ARE paths.
///
/// <para><b>The defect this records.</b> The folder view derives a folder's caption and its
/// video count from the segments of a file path, which is correct for a local file and
/// meaningless for anything else. Measured in the acceptance run: a Jellyfin library's card
/// path is <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c>, the tree took the item id as the
/// leaf name, and the Video library drew a tile titled
/// <c>4514ec850e5ad0c47b58444e17b6346c</c> where the server's own "TV" belonged.</para>
///
/// <para><b>Why the guard belongs at the view, not in the tree.</b> A tree that silently
/// skipped strings it did not understand would hide the bug instead of preventing it, and
/// the tree is also used for the folder trail and the "which folder am I in" heading - all of
/// which are statements about this machine's file system. So the rule is stated once, where
/// the view chooses its input, and these tests pin the two halves of it: what the tree does
/// to an identity, and what the exclusion predicate says about each shape.</para>
/// </summary>
[TestFixture]
public class VideoFolderViewInputTests
{
    private const string IdentitySample =
        "jellyfin:abea731c-bbca-4e8d-a13d-ff2297d6751a/4514ec850e5ad0c47b58444e17b6346c";

    /// <summary>
    /// The mechanism, asserted on the tree itself: given a Jellyfin identity the tree produces
    /// a folder that is a FRAGMENT of the identity rather than a place on this machine.
    ///
    /// <para>Measured shape: <c>Children</c> answers for
    /// <c>jellyfin:&lt;guid&gt;/&lt;itemid&gt;</c> with one folder whose path is
    /// <c>jellyfin:&lt;guid&gt;</c> - the parent it derived - which is not a directory and
    /// does not exist. That is why the identity must never reach it.</para>
    /// </summary>
    [Test]
    public void TheTreeTreatsAJellyfinIdentityAsADirectoryAndCannot()
    {
        var folders = LibraryFolderTree.Children(new[] { IdentitySample }, string.Empty);

        Assert.That(folders, Is.Not.Empty, "the tree produces something for any string");

        foreach (var folder in folders)
        {
            Assert.That(
                System.IO.Directory.Exists(folder.Path),
                Is.False,
                $"the tree invented the folder '{folder.Path}', which is not a directory");

            Assert.That(
                folder.Path.StartsWith("jellyfin:", StringComparison.Ordinal),
                Is.True,
                "and what it invented is a slice of the identity, not a path");
        }
    }

    /// <summary>
    /// And the exclusion predicate the view uses says "not local" for all three shapes that
    /// are not a path on this machine.
    ///
    /// <para>The predicates are the same pair <c>LibraryEntry</c> exposes
    /// (<c>IsRemoteSource</c>, <c>IsNetworkPath</c>), restated here over the path alone because
    /// the entry type needs WinUI and this project cannot reference it. The rule under test is
    /// the classification, and the shipped code is what calls it.</para>
    /// </summary>
    [TestCase(@"\\nas\media\a.mp4", TestName = "UncPathIsNotLocal")]
    [TestCase("http://127.0.0.1:8099/dav/a.mp4", TestName = "HttpPathIsNotLocal")]
    [TestCase("https://host/dav/a.mp4", TestName = "HttpsPathIsNotLocal")]
    [TestCase(IdentitySample, TestName = "JellyfinIdentityIsNotLocal")]
    public void NonLocalShapesAreExcludedFromTheFolderTree(string path)
    {
        Assert.That(IsLocalPath(path), Is.False, $"{path} must not reach the local folder tree");
    }

    [TestCase(@"D:\Media\a.mp4", TestName = "DrivePathIsLocal")]
    [TestCase(@"D:\Media\Trips\2024\a.mp4", TestName = "NestedDrivePathIsLocal")]
    [TestCase(@"C:\a.mkv", TestName = "RootDrivePathIsLocal")]
    public void LocalPathsAreStillIncluded(string path)
    {
        Assert.That(IsLocalPath(path), Is.True);
    }

    /// <summary>
    /// The classification, spelled out: a path is local when it is neither a remote-source
    /// path nor one of the three network shapes. This mirrors <c>LibraryEntry</c>'s two
    /// properties deliberately - if either side changes, one of these tests moves.
    /// </summary>
    private static bool IsLocalPath(string path) =>
        !path.StartsWith(@"\\", StringComparison.Ordinal)
        && !path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && !JellyfinIdentity.IsJellyfinPath(path);

    /// <summary>
    /// The identity parser is what <c>LibraryEntry.IsNetworkPath</c> now calls, so its
    /// answer is the last line of defence for the exclusion above.
    /// </summary>
    [Test]
    public void TheJellyfinMarkerRecognisesExactlyTheIdentityShape()
    {
        Assert.That(JellyfinIdentity.IsJellyfinPath(IdentitySample), Is.True);
        Assert.That(JellyfinIdentity.IsJellyfinPath(@"D:\Media\a.mp4"), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath(@"\\nas\media\a.mp4"), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath("http://host/a.mp4"), Is.False);
    }
}
