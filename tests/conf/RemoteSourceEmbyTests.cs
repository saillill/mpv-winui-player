using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Emby source record, end to end: what a source of this protocol is, what the configuration
/// file keeps, and what an edit preserves.
///
/// <para><b>Why the file matters more than the UI.</b> The failure this guards against is a data
/// one: a record that loses its identity on save re-scans as a new source, a record whose token
/// is carried to another server is a credential offered somewhere it was never issued, and a
/// save that rewrites an untouched SMB record is a diff a person did not ask for. All three are
/// properties of the file, not of a window.</para>
/// </summary>
[TestFixture]
public class RemoteSourceEmbyTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private const string UserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";
    private const string ServerId = "3e19fa0c5b7d4c62a8d1e7f4025b9c8a";

    private string _scratch = null!;

    [SetUp]
    public void SetUp()
    {
        _scratch = Path.Combine(Path.GetTempPath(), "mpvw-emby-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_scratch, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string FilePath => Path.Combine(_scratch, "remote-media-sources.json");

    private static RemoteMediaSource EmbySource(string root = "http://127.0.0.1:8096/") => new(
        SourceId,
        "Home Emby",
        root,
        RemoteMediaKinds.Music | RemoteMediaKinds.Video,
        RemoteProtocols.Emby)
    {
        EmbyUserId = UserId,
        EmbyServerId = ServerId,
    };

    [Test]
    public void TheProtocolIsKnownHttpShapedAndAMediaServer()
    {
        Assert.That(RemoteProtocols.IsKnown(RemoteProtocols.Emby), Is.True);
        Assert.That(RemoteProtocols.IsHttp(RemoteProtocols.Emby), Is.True);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.Emby), Is.True);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.Jellyfin), Is.True);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.WebDav), Is.False);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.Smb), Is.False);
    }

    [Test]
    public void ARecordKnowsWhatItIs()
    {
        var source = EmbySource();

        Assert.That(source.IsEmby, Is.True);
        Assert.That(source.IsJellyfin, Is.False);
        Assert.That(source.IsWebDav, Is.False);
        Assert.That(source.IsHttpProtocol, Is.True);
        Assert.That(source.HasEmbyUser, Is.True);
        Assert.That(source.EmbyServer!.ApiRootPath, Is.EqualTo("/emby/"));
    }

    /// <summary>
    /// An Emby card's path is an item identity, so "does this source contain this path" is a
    /// question about which source the identity names - not a string prefix.
    /// </summary>
    [Test]
    public void ContainsAnswersForItsOwnItemsAndOnlyItsOwn()
    {
        var source = EmbySource();

        var mine = EmbyIdentity.Format(SourceId, "77ee1ccb4a2aa06e99521827a55d38c3");
        var someoneElses = EmbyIdentity.Format(
            Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9"), "77ee1ccb4a2aa06e99521827a55d38c3");

        Assert.That(source.Contains(mine), Is.True);
        Assert.That(source.Contains(someoneElses), Is.False,
            "the same item id on another source is another item");

        Assert.That(source.Contains("http://127.0.0.1:8096/emby/Videos/x/stream"), Is.False,
            "a stream URL is not an item identity");
        Assert.That(source.Contains(null), Is.False);
        Assert.That(source.Contains(string.Empty), Is.False);
    }

    [Test]
    public void CreatingFromFieldsNormalisesTheAddress()
    {
        Assert.That(RemoteMediaSource.TryCreate(
            "Home", "http://127.0.0.1:8096/emby", RemoteMediaKinds.Video, RemoteProtocols.Emby,
            out var created, out var error), Is.True, error.ToString());

        Assert.That(created!.Root, Is.EqualTo("http://127.0.0.1:8096/"),
            "a pasted API address folds to the server address");
        Assert.That(created.Protocol, Is.EqualTo(RemoteProtocols.Emby));
        Assert.That(created.EmbyUserId, Is.Empty, "a new source has not signed in yet");
    }

    [Test]
    public void CreatingRefusesANonHttpAddressWithItsOwnReason()
    {
        Assert.That(RemoteMediaSource.TryCreate(
            "Home", @"\\nas\media", RemoteMediaKinds.Video, RemoteProtocols.Emby,
            out _, out var error), Is.False);

        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidEmbyRoot),
            "a message about a Jellyfin address would tell the person the wrong thing");
    }

    /// <summary>
    /// Two Emby deployments on one host under two Base URL paths are two sources, and the two
    /// spellings of one of them are one source.
    /// </summary>
    [Test]
    public void TwoBaseUrlsOnOneHostAreTwoSourcesAndTheApiSpellingIsTheSameOne()
    {
        var one = EmbySource("https://host/media");
        var two = EmbySource("https://host/other");

        Assert.That(one.HasRoot("https://host/media/"), Is.True);
        Assert.That(one.HasRoot("https://host/media/emby/"), Is.True,
            "the API spelling names the same deployment");
        Assert.That(one.HasRoot("https://host/other/"), Is.False);
        Assert.That(two.HasRoot("https://host/other"), Is.True, "the trailing slash is insignificant");
    }

    /// <summary>
    /// A Jellyfin address and an Emby address that happen to be one URL are still two protocols:
    /// the roots live in separate duplicate sets, because the two servers put their API in
    /// different places and a record cannot be both.
    /// </summary>
    [Test]
    public void TheTwoMediaServersDoNotCollideOnOneAddress()
    {
        var jellyfin = new RemoteMediaSource(
            SourceId, "Jellyfin", "http://127.0.0.1:8096/", RemoteMediaKinds.Video,
            RemoteProtocols.Jellyfin)
        {
            JellyfinUserId = "a4db184679a44f8ca4da69311fbddbcd",
        };

        var emby = EmbySource("http://127.0.0.1:8096/") with
        {
            Id = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9"),
        };

        Assert.DoesNotThrow(() => RemoteMediaSourceStore.Upsert([jellyfin], emby),
            "a Jellyfin server and an Emby server on one address are two sources");
    }

    // ---- persistence -----------------------------------------------------------

    [Test]
    public async Task RoundTripsAnEmbyRecordThroughTheFile()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([EmbySource()]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text.TrimStart(), Does.StartWith("["), "still a top-level array");
        Assert.That(text, Does.Contain("\"Protocol\": \"emby\""));
        Assert.That(text, Does.Contain($"\"EmbyUserId\": \"{UserId}\""));
        Assert.That(text, Does.Contain($"\"EmbyServerId\": \"{ServerId}\""));

        var load = await store.LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Has.Count.EqualTo(1));

        var read = load.Sources[0];

        Assert.That(read.Id, Is.EqualTo(SourceId));
        Assert.That(read.Name, Is.EqualTo("Home Emby"));
        Assert.That(read.Root, Is.EqualTo("http://127.0.0.1:8096/"));
        Assert.That(read.Protocol, Is.EqualTo(RemoteProtocols.Emby));
        Assert.That(read.EmbyUserId, Is.EqualTo(UserId));
        Assert.That(read.EmbyServerId, Is.EqualTo(ServerId));
    }

    /// <summary>
    /// The compatibility requirement, stated as bytes: an existing SMB, WebDAV or Jellyfin record
    /// gains no Emby member, so a save that touches nothing else produces the file it read.
    /// </summary>
    [Test]
    public async Task AnSmbListWritesNoEmbyField()
    {
        await RemoteMediaSourceStore.At(FilePath).SaveAsync(
            [new RemoteMediaSource(SourceId, "Share", @"\\nas\media", RemoteMediaKinds.Music)]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text, Does.Not.Contain("EmbyUserId"));
        Assert.That(text, Does.Not.Contain("EmbyServerId"));
        Assert.That(text, Does.Not.Contain("Protocol"), "an SMB record still writes no protocol");
    }

    [Test]
    public async Task AJellyfinListWritesNoEmbyField()
    {
        var jellyfin = new RemoteMediaSource(
            SourceId, "Jellyfin", "http://127.0.0.1:8096/", RemoteMediaKinds.Video,
            RemoteProtocols.Jellyfin)
        {
            JellyfinUserId = "a4db184679a44f8ca4da69311fbddbcd",
        };

        await RemoteMediaSourceStore.At(FilePath).SaveAsync([jellyfin]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text, Does.Not.Contain("Emby"));
        Assert.That(text, Does.Contain("\"JellyfinUserId\""));
    }

    /// <summary>
    /// A hand-edited Emby user id of the wrong shape composes a request path that names a
    /// different route, so it is refused at load rather than at the first request.
    /// </summary>
    [Test]
    public async Task RefusesAMalformedEmbyUserIdOnLoad()
    {
        await File.WriteAllTextAsync(FilePath, $$"""
            [
              {
                "Id": "{{SourceId:D}}",
                "Name": "Home",
                "Root": "http://127.0.0.1:8096/",
                "Kinds": 3,
                "Protocol": "emby",
                "EmbyUserId": "not-an-id"
              }
            ]
            """, new UTF8Encoding(false));

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.True);
    }

    /// <summary>
    /// A server id is informational - no route uses it - so a wrong-shaped one is dropped rather
    /// than failing the whole file. Refusing to load a working install over a display field would
    /// be a hard failure caused by something nothing depends on.
    /// </summary>
    [Test]
    public async Task DropsAMalformedEmbyServerIdWithoutFailingTheFile()
    {
        await File.WriteAllTextAsync(FilePath, $$"""
            [
              {
                "Id": "{{SourceId:D}}",
                "Name": "Home",
                "Root": "http://127.0.0.1:8096/",
                "Kinds": 3,
                "Protocol": "emby",
                "EmbyUserId": "{{UserId}}",
                "EmbyServerId": "not-an-id"
              }
            ]
            """, new UTF8Encoding(false));

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources[0].EmbyUserId, Is.EqualTo(UserId));
        Assert.That(load.Sources[0].EmbyServerId, Is.Empty);
    }

    /// <summary>
    /// Ids left behind by a protocol switch are dropped rather than refused: the record is
    /// otherwise valid, and keeping them would write a field for a source that cannot use it -
    /// or silently reappear if the protocol were switched back.
    /// </summary>
    [Test]
    public async Task DropsIdsThatTheProtocolCannotUse()
    {
        await File.WriteAllTextAsync(FilePath, $$"""
            [
              {
                "Id": "{{SourceId:D}}",
                "Name": "Share",
                "Root": "\\\\nas\\media",
                "Kinds": 1,
                "EmbyUserId": "{{UserId}}",
                "EmbyServerId": "{{ServerId}}",
                "JellyfinUserId": "a4db184679a44f8ca4da69311fbddbcd"
              }
            ]
            """, new UTF8Encoding(false));

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources[0].EmbyUserId, Is.Empty);
        Assert.That(load.Sources[0].EmbyServerId, Is.Empty);
        Assert.That(load.Sources[0].JellyfinUserId, Is.Empty);
        Assert.That(load.Sources[0].Protocol, Is.EqualTo(RemoteProtocols.Smb), "absent protocol is still SMB");
    }

    /// <summary>
    /// Switching a record from Emby to Jellyfin writes no Emby field on the way out, so the
    /// credential store is the only place the old account survives - and it is deleted by the
    /// dialog's decision, not by the file.
    /// </summary>
    [Test]
    public async Task SwitchingProtocolDropsTheEmbyFields()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([EmbySource()]);

        var load = await store.LoadAsync();

        var switched = load.Sources[0] with { Protocol = RemoteProtocols.Jellyfin };

        await store.SaveAsync([switched]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text, Does.Not.Contain("EmbyUserId"));
        Assert.That(text, Does.Not.Contain("EmbyServerId"));
        Assert.That(text, Does.Contain("\"Protocol\": \"jellyfin\""));
    }

    [Test]
    public void UpsertRefusesAMalformedEmbyUserId()
    {
        var bad = EmbySource() with { EmbyUserId = "nope" };

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([], bad));
    }

    [Test]
    public void EditingKeepsTheIdAndTheBinding()
    {
        var original = EmbySource();

        var renamed = original.Renamed("Living room");

        Assert.That(renamed.Id, Is.EqualTo(original.Id));
        Assert.That(renamed.EmbyUserId, Is.EqualTo(original.EmbyUserId));
        Assert.That(renamed.EmbyServerId, Is.EqualTo(original.EmbyServerId));
    }

    [Test]
    public void UpsertAllowsRepointingAndRefusesARealDuplicate()
    {
        var original = EmbySource("https://one.example.net/");
        var repointed = original with { Root = "https://two.example.net/" };

        Assert.DoesNotThrow(() => RemoteMediaSourceStore.Upsert([original], repointed),
            "an edit is not a duplicate of itself, and repointing is a normal edit");

        var other = EmbySource("https://one.example.net/") with
        {
            Id = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9"),
        };

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([original], other));
    }

    // ---- cache -----------------------------------------------------------------

    /// <summary>
    /// The cache's slot is keyed by root AND account: two accounts on one server see different
    /// libraries, so an account change has to invalidate the listing the previous one produced.
    /// This is the "an old account's cache must not cross into a new account" requirement.
    /// </summary>
    [Test]
    public void AnAccountChangeDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource();

        cache.Sync([before]);

        Assert.That(cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"])), Is.True);
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.EqualTo(1));

        var after = before with { EmbyUserId = "62efd974bbfb483dbaf934ec79eb4466" };

        var dropped = cache.Sync([after]);

        Assert.That(dropped, Does.Contain(before.Id),
            "the previous account's listing is not the current account's");
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    [Test]
    public void AServerChangeDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource("https://one.example.net/");

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"]));

        var after = before with { Root = "https://two.example.net/" };

        Assert.That(cache.Sync([after]), Does.Contain(before.Id));
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    /// <summary>
    /// A Base URL change on one host is a server change: the API lives under that path, and the
    /// listed items are that deployment's.
    /// </summary>
    [Test]
    public void ABaseUrlPathChangeDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource("https://host/media");

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"]));

        var after = before with { Root = "https://host/other/" };

        Assert.That(cache.Sync([after]), Does.Contain(before.Id));
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    [Test]
    public void ARenameKeepsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource();

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"]));

        Assert.That(cache.Sync([before.Renamed("Living room")]), Is.Empty);
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.EqualTo(1));
    }

    /// <summary>
    /// Switching a record between one protocol and another drops the listing: the files behind it
    /// are a different set of identities, and a card from the previous protocol's scheme would be
    /// routed to a client that cannot resolve it.
    /// </summary>
    [Test]
    public void AProtocolSwitchDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource();

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"]));

        var after = before with { Protocol = RemoteProtocols.Jellyfin };

        Assert.That(cache.Sync([after]), Does.Contain(before.Id));
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    /// <summary>
    /// A server that answers "not available" leaves the listing in place - the task's "keep the
    /// existing cache strategy while the same account is temporarily offline" - and only the
    /// status changes.
    /// </summary>
    [Test]
    public void AnOfflineAnswerKeepsTheLastListing()
    {
        var cache = new RemoteLibraryCache();

        var before = EmbySource();

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["emby:a/b"]));

        Assert.That(
            cache.Record(before.Id, before.Root, new RemoteScanResult(RemoteScanStatus.Unavailable, [])),
            Is.False, "the answer did not replace the listing");

        Assert.That(cache.ListingOf(before.Id), Has.Count.EqualTo(1));
        Assert.That(cache.StateOf(before.Id)!.Value.Status, Is.EqualTo(RemoteScanStatus.Unavailable));
        Assert.That(cache.AnyOffline(RemoteMediaKinds.Video), Is.True);
    }
}
