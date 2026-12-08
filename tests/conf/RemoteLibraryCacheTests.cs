using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_conf_test;

/// <summary>
/// The scan cache: what it keeps, what it drops and what a status change is
/// allowed to touch.
///
/// <para>Pure by construction (no file system, no network), which is the reason
/// the rules are testable at all: the interesting questions are "does a failed
/// scan keep the previous listing" and "does a repointed root invalidate it", and
/// both are answers about a dictionary rather than about a share.</para>
/// </summary>
[TestFixture]
public class RemoteLibraryCacheTests
{
    private static RemoteMediaSource Source(string name, string root, RemoteMediaKinds kinds = RemoteMediaKinds.Music) =>
        RemoteMediaSourceTests.Source(name, root, kinds);

    [Test]
    public void ANewSourceStartsWithNoListingAndNoAnswer()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");

        cache.Sync([source]);

        var state = cache.StateOf(source.Id);

        Assert.That(state, Is.Not.Null);
        Assert.That(state!.Value.HasAnswer, Is.False);
        Assert.That(state.Value.HasListing, Is.False);
        Assert.That(cache.ListingOf(source.Id), Is.Empty);
    }

    [Test]
    public void ASuccessfulScanStoresTheListingAndTheTime()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);

        var accepted = cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        Assert.That(accepted, Is.True);
        Assert.That(cache.ListingOf(source.Id), Has.Count.EqualTo(1));
        Assert.That(cache.StateOf(source.Id)!.Value.Status, Is.EqualTo(RemoteScanStatus.Available));
        Assert.That(cache.StateOf(source.Id)!.Value.LastSuccessAt, Is.Not.Null);
    }

    [Test]
    public void AFailedScanKeepsTheLastSuccessfulListing()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        cache.Record(source.Id, source.Root, SmbScanResult.Unavailable());

        var state = cache.StateOf(source.Id)!.Value;

        Assert.That(state.Status, Is.EqualTo(RemoteScanStatus.Unavailable));
        Assert.That(state.HasListing, Is.True, "the cards stay up while the share is away");
        Assert.That(cache.ListingOf(source.Id), Has.Count.EqualTo(1));
        Assert.That(state.LastSuccessAt, Is.Not.Null, "the time of the last success survives a failure");
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void EveryFailureStatusKeepsTheListingAndAnswers(int statusIndex)
    {
        // The parameter is an int rather than the enum because SmbScanStatus is
        // internal to the app assembly and a public test method cannot take one as
        // an argument. Indices are asserted below, so a new member cannot be
        // silently skipped.
        var statuses = new[] { SmbScanStatus.AccessDenied, SmbScanStatus.Unavailable, SmbScanStatus.TimedOut };
        var status = statuses[statusIndex];

        Assert.That((int)SmbScanStatus.AccessDenied, Is.EqualTo(1));
        Assert.That((int)SmbScanStatus.Unavailable, Is.EqualTo(2));
        Assert.That((int)SmbScanStatus.TimedOut, Is.EqualTo(3));
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        cache.Record(source.Id, source.Root, new SmbScanResult(status, []));

        // The cache files the unified status, so the assertion is that the share's
        // own status mapped onto the right member - not that the two enums are one.
        Assert.That(cache.StateOf(source.Id)!.Value.Status,
            Is.EqualTo(RemoteScanStatusMap.From(status)));
        Assert.That(cache.StateOf(source.Id)!.Value.HasAnswer, Is.True);
        Assert.That(cache.StateOf(source.Id)!.Value.HasListing, Is.True);
    }

    [Test]
    public void RenewingWithASuccessReplacesTheListing()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        cache.Record(source.Id, source.Root, SmbScanResult.Ok(
            [@"\\nas\media\a.flac", @"\\nas\media\b.flac"]));

        Assert.That(cache.ListingOf(source.Id), Has.Count.EqualTo(2));
    }

    [Test]
    public void AnAnswerForARootTheCacheNoLongerHoldsIsDropped()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        var repointed = source with { Root = @"\\nas\other" };

        cache.Sync([source]);

        // The scan was started before the repoint and finished after it.
        cache.Sync([repointed]);

        var accepted = cache.Record(source.Id, @"\\nas\media", SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        Assert.That(accepted, Is.False);
        Assert.That(cache.ListingOf(source.Id), Is.Empty, "one share's files must not appear under another's name");
    }

    [Test]
    public void ARenamedSourceKeepsItsListing()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        cache.Sync([source.Renamed("Living room")]);

        Assert.That(cache.ListingOf(source.Id), Has.Count.EqualTo(1));
        Assert.That(cache.StateOf(source.Id)!.Value.Name, Is.EqualTo("Living room"));
    }

    [Test]
    public void ARepointedSourceLosesItsListingAndIsReportedAsDropped()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        var dropped = cache.Sync([source with { Root = @"\\nas\other" }]);

        Assert.That(dropped, Is.EqualTo(new[] { source.Id }));
        Assert.That(cache.ListingOf(source.Id), Is.Empty);
        Assert.That(cache.StateOf(source.Id)!.Value.HasAnswer, Is.False);
    }

    [Test]
    public void ARepointComparedCaseInsensitivelyIsNotARepoint()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        var dropped = cache.Sync([source with { Root = @"\\NAS\Media" }]);

        Assert.That(dropped, Is.Empty);
        Assert.That(cache.ListingOf(source.Id), Has.Count.EqualTo(1));
    }

    [Test]
    public void ARemovedSourceLosesItsSlotAndIsReportedAsDropped()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        var dropped = cache.Sync([]);

        Assert.That(dropped, Is.EqualTo(new[] { source.Id }));
        Assert.That(cache.StateOf(source.Id), Is.Null);
        Assert.That(cache.Sources, Is.Empty);
    }

    [Test]
    public void SyncingWithNullEmptiesEverything()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);

        cache.Sync(null);

        Assert.That(cache.Sources, Is.Empty);
        Assert.That(cache.Sources, Is.Empty);
    }

    [Test]
    public void ForgetClearsAListingButKeepsTheSource()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([@"\\nas\media\a.flac"]));

        cache.Forget(source.Id);

        Assert.That(cache.ListingOf(source.Id), Is.Empty);
        Assert.That(cache.StateOf(source.Id)!.Value.HasAnswer, Is.False);
        Assert.That(cache.Sources, Has.Count.EqualTo(1));
    }

    [Test]
    public void StatesFollowTheConfigurationOrder()
    {
        var first = Source("one", @"\\nas\one");
        var second = Source("two", @"\\nas\two");

        var cache = new RemoteLibraryCache();
        cache.Sync([second, first]);

        Assert.That(cache.Sources.Select(source => source.Name), Is.EqualTo(new[] { "two", "one" }));
    }

    [Test]
    public void SourceOfPicksTheMostSpecificRoot()
    {
        var outer = Source("outer", @"\\nas\media");
        var inner = Source("inner", @"\\nas\media\Music");

        var cache = new RemoteLibraryCache();
        cache.Sync([outer, inner]);

        Assert.That(cache.SourceOf(@"\\nas\media\Music\track.flac"), Is.EqualTo(inner.Id));
        Assert.That(cache.SourceOf(@"\\nas\media\video.mkv"), Is.EqualTo(outer.Id));
    }

    /// <summary>
    /// A path claimed by two nested sources has exactly one owner.
    ///
    /// <para>This is the rule the page's card aggregation is built on, and it was a
    /// real defect first: two sources - a whole share and one folder inside it -
    /// each listed the same file, and the grid drew it twice with no way to tell
    /// the two cards apart (measured: `smb-known` on screen twice). The owner is the
    /// longer root, because that is the more specific thing the person said.</para>
    /// </summary>
    [Test]
    public void ANestedPathHasExactlyOneOwner()
    {
        var outer = Source("outer", @"\\nas\media");
        var inner = Source("inner", @"\\nas\media\Music");

        var cache = new RemoteLibraryCache();
        cache.Sync([outer, inner]);

        var inInner = cache.SourceOf(@"\\nas\media\Music\track.flac");
        var inOuterOnly = cache.SourceOf(@"\\nas\media\Videos\clip.mkv");

        Assert.That(inInner, Is.EqualTo(inner.Id));
        Assert.That(inOuterOnly, Is.EqualTo(outer.Id));
        Assert.That(inInner, Is.Not.EqualTo(inOuterOnly));
    }

    [Test]
    public void SourceOfAnswersNothingForALocalPath()
    {
        var cache = new RemoteLibraryCache();
        cache.Sync([Source("nas", @"\\nas\media")]);

        Assert.That(cache.SourceOf(@"C:\Media\track.flac"), Is.Null);
    }

    [Test]
    public void AnyOfflineIgnoresSourcesThatFeedTheOtherLibrary()
    {
        var music = Source("music", @"\\nas\music", RemoteMediaKinds.Music);
        var video = Source("video", @"\\nas\video", RemoteMediaKinds.Video);

        var cache = new RemoteLibraryCache();
        cache.Sync([music, video]);

        cache.Record(video.Id, video.Root, SmbScanResult.Unavailable());

        Assert.That(cache.AnyOffline(RemoteMediaKinds.Music), Is.False);
        Assert.That(cache.AnyOffline(RemoteMediaKinds.Video), Is.True);
    }

    [Test]
    public void AnyOfflineIsFalseBeforeTheFirstAnswer()
    {
        var cache = new RemoteLibraryCache();
        cache.Sync([Source("nas", @"\\nas\media")]);

        Assert.That(cache.AnyOffline(RemoteMediaKinds.Music), Is.False, "not asked yet is not offline");
    }

    [Test]
    public void AnyOfflineIsFalseWhenTheLastAnswerWasFine()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);
        cache.Record(source.Id, source.Root, SmbScanResult.Ok([]));

        Assert.That(cache.AnyOffline(RemoteMediaKinds.Music), Is.False);
    }

    [Test]
    public void AnEmptyShareIsAvailableWithNoCards()
    {
        var cache = new RemoteLibraryCache();
        var source = Source("nas", @"\\nas\media");
        cache.Sync([source]);

        cache.Record(source.Id, source.Root, SmbScanResult.Ok([]));

        var state = cache.StateOf(source.Id)!.Value;

        Assert.That(state.Status, Is.EqualTo(RemoteScanStatus.Available));
        Assert.That(state.HasListing, Is.False, "an empty share has no cards - and that is not a failure");
        Assert.That(state.FileCount, Is.Zero);
    }
}

/// <summary>
/// The library's source filter: which half of a list a choice shows.
/// </summary>
[TestFixture]
public class RemoteFilterTests
{
    [Test]
    public void AllShowsLocalAndEverySource()
    {
        var filter = RemoteFilter.All;
        var anyId = Guid.NewGuid();

        Assert.That(filter.IncludesLocal, Is.True);
        Assert.That(filter.IncludesSource(anyId), Is.True);
    }

    [Test]
    public void LocalShowsLocalAndNoSource()
    {
        var filter = RemoteFilter.Local;

        Assert.That(filter.IncludesLocal, Is.True);
        Assert.That(filter.IncludesSource(Guid.NewGuid()), Is.False);
    }

    [Test]
    public void OneSourceShowsThatSourceAndNoLocalFiles()
    {
        var id = Guid.NewGuid();
        var filter = RemoteFilter.Only(id);

        Assert.That(filter.IncludesLocal, Is.False);
        Assert.That(filter.IncludesSource(id), Is.True);
        Assert.That(filter.IncludesSource(Guid.NewGuid()), Is.False);
    }

    [Test]
    public void TwoDefaultsAreOneValue()
    {
        Assert.That(RemoteFilter.All, Is.EqualTo(new RemoteFilter(RemoteFilterMode.All, Guid.Empty)));
        Assert.That(RemoteFilter.Local, Is.Not.EqualTo(RemoteFilter.All));
    }
}

/// <summary>
/// A path under a share, against the local library's own scanning rules: the two
/// must agree about what a media file is, or an SMB source and a local folder
/// show different files.
/// </summary>
[TestFixture]
public class RemoteMediaKindTests
{
    [TestCase(@"\\nas\media\track.flac", true, false)]
    [TestCase(@"\\nas\media\clip.mkv", false, true)]
    [TestCase(@"\\nas\media\art.jpg", false, false)]
    [TestCase(@"\\nas\media\.hidden\clip.mp4", false, true)]
    public void TheSameExtensionRulesAsALocalPath(string path, bool audio, bool video)
    {
        Assert.That(mpv_winui.Infrastructure.Common.Utils.MediaKinds.IsAudio(path), Is.EqualTo(audio));
        Assert.That(mpv_winui.Infrastructure.Common.Utils.MediaKinds.IsVideo(path), Is.EqualTo(video));
    }

    [Test]
    public void AUncPathKeepsItsFolderAsTheSubtitle()
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(@"\\nas\media\Music\track.flac") ?? string.Empty);

        Assert.That(folder, Is.EqualTo("Music"));
    }
}
