using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Jellyfin source record, end to end: what a source of this protocol is, what the
/// configuration file keeps, and what an edit preserves.
///
/// <para>The failure this guards against is a data one, not a UI one: a record that loses
/// its identity on save re-scans as a new source, and a record whose token is carried to a
/// different server is a credential offered somewhere it was never issued.</para>
/// </summary>
[TestFixture]
public class RemoteSourceJellyfinTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private string _scratch = null!;

    [SetUp]
    public void SetUp()
    {
        _scratch = Path.Combine(Path.GetTempPath(), "mpvw-jf-store-" + Guid.NewGuid().ToString("N"));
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

    private static RemoteMediaSource JellyfinSource(string root = "http://127.0.0.1:8096/") => new(
        SourceId,
        "Home Jellyfin",
        root,
        RemoteMediaKinds.Music | RemoteMediaKinds.Video,
        RemoteProtocols.Jellyfin)
    {
        JellyfinUserId = "a4db184679a44f8ca4da69311fbddbcd",
    };

    [Test]
    public void TheProtocolIsKnownAndHttpShaped()
    {
        Assert.That(RemoteProtocols.IsKnown(RemoteProtocols.Jellyfin), Is.True);
        Assert.That(RemoteProtocols.IsHttp(RemoteProtocols.Jellyfin), Is.True);
        Assert.That(RemoteProtocols.IsHttp(RemoteProtocols.WebDav), Is.True);
        Assert.That(RemoteProtocols.IsHttp(RemoteProtocols.Smb), Is.False);
    }

    [Test]
    public void ARecordKnowsWhatItIs()
    {
        var source = JellyfinSource();

        Assert.That(source.IsJellyfin, Is.True);
        Assert.That(source.IsWebDav, Is.False);
        Assert.That(source.IsHttpProtocol, Is.True);
        Assert.That(source.HasJellyfinUser, Is.True);
        Assert.That(source.JellyfinServer!.Uri.AbsoluteUri, Is.EqualTo("http://127.0.0.1:8096/"));
    }

    /// <summary>
    /// A Jellyfin card's path is an item identity, so "does this source contain this path"
    /// is a question about which source the identity names - not a string prefix. Answering
    /// it with the URI rule would say no for every card the source produced.
    /// </summary>
    [Test]
    public void ContainsAnswersForItsOwnItemsAndOnlyItsOwn()
    {
        var source = JellyfinSource();

        var mine = JellyfinIdentity.Format(SourceId, "77ee1ccb4a2aa06e99521827a55d38c3");
        var someoneElses = JellyfinIdentity.Format(
            Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9"), "77ee1ccb4a2aa06e99521827a55d38c3");

        Assert.That(source.Contains(mine), Is.True);
        Assert.That(source.Contains(someoneElses), Is.False,
            "the same item id on another source is another item");

        Assert.That(source.Contains("http://127.0.0.1:8096/Videos/x/stream"), Is.False,
            "a stream URL is not an item identity");
        Assert.That(source.Contains(null), Is.False);
        Assert.That(source.Contains(string.Empty), Is.False);
    }

    [Test]
    public void CreatingFromFieldsNormalisesTheAddress()
    {
        Assert.That(RemoteMediaSource.TryCreate(
            "Home", "http://127.0.0.1:8096", RemoteMediaKinds.Video, RemoteProtocols.Jellyfin,
            out var created, out var error), Is.True, error.ToString());

        Assert.That(created!.Root, Is.EqualTo("http://127.0.0.1:8096/"));
        Assert.That(created.Protocol, Is.EqualTo(RemoteProtocols.Jellyfin));
        Assert.That(created.JellyfinUserId, Is.Empty, "a new source has not signed in yet");
    }

    [Test]
    public void CreatingRefusesANonHttpAddressWithItsOwnReason()
    {
        Assert.That(RemoteMediaSource.TryCreate(
            "Home", @"\\nas\media", RemoteMediaKinds.Video, RemoteProtocols.Jellyfin,
            out _, out var error), Is.False);

        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidJellyfinRoot),
            "a WebDAV-only message would tell the person to enter a folder URL");
    }

    /// <summary>
    /// A Base URL sub-path is part of the address, so two deployments under one host are two
    /// sources - and repointing from one to the other is a repoint, not a duplicate.
    /// </summary>
    [Test]
    public void TwoBaseUrlsOnOneHostAreTwoSources()
    {
        var one = JellyfinSource("https://host/jellyfin");
        var two = JellyfinSource("https://host/other");

        Assert.That(one.HasRoot("https://host/jellyfin/"), Is.True);
        Assert.That(one.HasRoot("https://host/other/"), Is.False);
        Assert.That(two.HasRoot("https://host/other"), Is.True, "the trailing slash is insignificant");
    }

    // ---- persistence -----------------------------------------------------------

    /// <summary>
    /// The data contract: the top-level array is still the only source configuration, and a
    /// Jellyfin record round-trips through it with its id, its address and its user id.
    /// </summary>
    [Test]
    public async Task RoundTripsAJellyfinRecordThroughTheFile()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([JellyfinSource()]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text.TrimStart(), Does.StartWith("["), "still a top-level array");
        Assert.That(text, Does.Contain("\"Protocol\": \"jellyfin\""));
        Assert.That(text, Does.Contain("\"JellyfinUserId\": \"a4db184679a44f8ca4da69311fbddbcd\""));

        var load = await store.LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Has.Count.EqualTo(1));

        var read = load.Sources[0];

        Assert.That(read.Id, Is.EqualTo(SourceId));
        Assert.That(read.Name, Is.EqualTo("Home Jellyfin"));
        Assert.That(read.Root, Is.EqualTo("http://127.0.0.1:8096/"));
        Assert.That(read.Protocol, Is.EqualTo(RemoteProtocols.Jellyfin));
        Assert.That(read.JellyfinUserId, Is.EqualTo("a4db184679a44f8ca4da69311fbddbcd"));
        Assert.That(read.Kinds, Is.EqualTo(RemoteMediaKinds.Music | RemoteMediaKinds.Video));
    }

    /// <summary>
    /// An existing SMB or WebDAV file must save to the same bytes. The Jellyfin field is
    /// written only when it is set, so a list that never used Jellyfin gains no diff.
    /// </summary>
    [Test]
    public async Task AnSmbListWritesNoJellyfinField()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        var smb = new RemoteMediaSource(SourceId, "Share", @"\\nas\media", RemoteMediaKinds.Music);

        await store.SaveAsync([smb]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text, Does.Not.Contain("JellyfinUserId"));
        Assert.That(text, Does.Not.Contain("Protocol"), "an SMB record still writes no protocol");
    }

    [Test]
    public async Task AWebDavListWritesNoJellyfinField()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        var dav = new RemoteMediaSource(
            SourceId, "Dav", "https://host/dav/", RemoteMediaKinds.Video, RemoteProtocols.WebDav);

        await store.SaveAsync([dav]);

        var text = await File.ReadAllTextAsync(FilePath);

        Assert.That(text, Does.Not.Contain("JellyfinUserId"));
        Assert.That(text, Does.Contain("\"Protocol\": \"webdav\""));
    }

    /// <summary>
    /// A hand-edited user id of the wrong shape composes a request path that names a
    /// different route, so it is refused at load rather than at the first request.
    /// </summary>
    [Test]
    public async Task RefusesAMalformedUserIdOnLoad()
    {
        await File.WriteAllTextAsync(FilePath, $$"""
            [
              {
                "Id": "{{SourceId:D}}",
                "Name": "Home",
                "Root": "http://127.0.0.1:8096/",
                "Kinds": 3,
                "Protocol": "jellyfin",
                "JellyfinUserId": "not-an-id"
              }
            ]
            """, new UTF8Encoding(false));

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.True);
    }

    /// <summary>
    /// A user id left behind by a protocol switch is dropped rather than refused: the record
    /// is otherwise valid, and keeping it would put a Jellyfin field on a share.
    /// </summary>
    [Test]
    public async Task DropsAUserIdThatTheProtocolCannotUse()
    {
        await File.WriteAllTextAsync(FilePath, $$"""
            [
              {
                "Id": "{{SourceId:D}}",
                "Name": "Share",
                "Root": "\\\\nas\\media",
                "Kinds": 1,
                "JellyfinUserId": "a4db184679a44f8ca4da69311fbddbcd"
              }
            ]
            """, new UTF8Encoding(false));

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources[0].JellyfinUserId, Is.Empty);
        Assert.That(load.Sources[0].Protocol, Is.EqualTo(RemoteProtocols.Smb), "absent protocol is still SMB");
    }

    /// <summary>
    /// Editing a source keeps its id: a rename or a library change is an edit, and its cache,
    /// its credential and its row position go with the id.
    /// </summary>
    [Test]
    public void EditingKeepsTheId()
    {
        var original = JellyfinSource();

        var renamed = original.Renamed("Living room");

        Assert.That(renamed.Id, Is.EqualTo(original.Id));
        Assert.That(renamed.Name, Is.EqualTo("Living room"));
        Assert.That(renamed.JellyfinUserId, Is.EqualTo(original.JellyfinUserId));
    }

    [Test]
    public void UpsertRefusesAMalformedUserId()
    {
        var bad = JellyfinSource() with { JellyfinUserId = "nope" };

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([], bad));
    }

    /// <summary>
    /// Repointing a source at another server is allowed - an edit is not a duplicate of
    /// itself - and the credential rule is what invalidates the old token.
    /// </summary>
    [Test]
    public void UpsertAllowsRepointingAndRefusesARealDuplicate()
    {
        var original = JellyfinSource("https://one.example.net/");
        var repointed = original with { Root = "https://two.example.net/" };

        Assert.DoesNotThrow(() => RemoteMediaSourceStore.Upsert([original], repointed),
            "an edit is not a duplicate of itself, and repointing is a normal edit");

        // A SECOND record over the same address is the duplicate: two rows scanning one
        // server would list everything twice with no way to tell the rows apart.
        var other = JellyfinSource("https://one.example.net/") with
        {
            Id = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9"),
        };

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([original], other));
    }

    // ---- cache -----------------------------------------------------------------

    /// <summary>
    /// The cache's slot is keyed by root AND account: two accounts on one server see
    /// different libraries, so an account change has to invalidate the listing the previous
    /// one produced.
    /// </summary>
    [Test]
    public void AnAccountChangeDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = JellyfinSource();

        cache.Sync([before]);

        Assert.That(cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["jellyfin:a/b"])), Is.True);
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.EqualTo(1));

        var after = before with { JellyfinUserId = "62efd974bbfb483dbaf934ec79eb4466" };

        var dropped = cache.Sync([after]);

        Assert.That(dropped, Does.Contain(before.Id),
            "the previous account's listing is not the current account's");
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    /// <summary>A server change drops it too, for the same reason and a stronger one.</summary>
    [Test]
    public void AServerChangeDropsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = JellyfinSource("https://one.example.net/");

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["jellyfin:a/b"]));

        var after = before with { Root = "https://two.example.net/" };

        Assert.That(cache.Sync([after]), Does.Contain(before.Id));
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.Zero);
    }

    /// <summary>A rename is not a repoint: the listing is about the files, not the name.</summary>
    [Test]
    public void ARenameKeepsTheCachedListing()
    {
        var cache = new RemoteLibraryCache();

        var before = JellyfinSource();

        cache.Sync([before]);
        cache.Record(before.Id, before.Root, RemoteScanResult.Ok(["jellyfin:a/b"]));

        Assert.That(cache.Sync([before.Renamed("Living room")]), Is.Empty);
        Assert.That(cache.StateOf(before.Id)!.Value.FileCount, Is.EqualTo(1));
    }
}
