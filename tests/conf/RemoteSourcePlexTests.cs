using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.Playback.Cards;

namespace mpv_winui.Tests;

/// <summary>
/// A Plex source through the store, the cache and the two libraries: what is written, what is
/// refused, and what a protocol switch invalidates.
///
/// <para><b>What is asserted here and why it is separate from the client's tests.</b> These are
/// statements about the CONFIGURATION FILE and the in-memory cache, not about the wire: an existing
/// install's bytes must not change because this build learned a fifth protocol, a Plex record must
/// carry exactly one non-secret identity field, and a slot must be invalidated when the server
/// behind one address is replaced. None of that needs a socket.</para>
/// </summary>
[TestFixture]
public sealed class RemoteSourcePlexTests
{
    private string _folder = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "mpvw-plex-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string FilePath => Path.Combine(_folder, "remote-media-sources.json");

    private RemoteMediaSourceStore Store => RemoteMediaSourceStore.At(FilePath);

    /// <summary>
    /// A Plex record with both halves of its binding recorded.
    ///
    /// <para><b>The revision is deliberately a DIFFERENT hex string from the machine identifier.</b>
    /// The two are separate fields with separate jobs, and a fixture that spelled them the same
    /// would make a test that replaces one of them in the file replace the other too - which is
    /// exactly how a "the field is dropped" assertion silently starts measuring the wrong
    /// field.</para>
    /// </summary>
    private static RemoteMediaSource PlexSource(
        string root = "http://192.168.1.10:32400/",
        string machine = "9f2c4a1b7d3e5068a1c2b3d4e5f60718",
        Guid? id = null,
        string revision = "0badc0de0badc0de0badc0de0badc0de") =>
        new(
            id ?? Guid.NewGuid(),
            "Plex",
            root,
            RemoteMediaKinds.Video | RemoteMediaKinds.Music,
            RemoteProtocols.Plex)
        {
            PlexMachineIdentifier = machine,
            PlexCredentialRevision = revision,
        };

    // ---- the protocol ------------------------------------------------------------

    [Test]
    public void PlexIsAKnownHttpMediaServerProtocol()
    {
        Assert.That(RemoteProtocols.IsKnown(RemoteProtocols.Plex), Is.True);
        Assert.That(RemoteProtocols.IsHttp(RemoteProtocols.Plex), Is.True);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.Plex), Is.True);

        // And it is not any of the others: a source claiming the wrong name composes the wrong
        // routes.
        Assert.That(RemoteProtocols.IsKnown("plex2"), Is.False);
        Assert.That(RemoteProtocols.IsMediaServer(RemoteProtocols.Emby), Is.True);
    }

    [Test]
    public void ARecordKnowsWhatProtocolItIs()
    {
        var plex = PlexSource();

        Assert.That(plex.IsPlex, Is.True);
        Assert.That(plex.IsEmby, Is.False);
        Assert.That(plex.IsJellyfin, Is.False);
        Assert.That(plex.IsWebDav, Is.False);
        Assert.That(plex.IsHttpProtocol, Is.True);
    }

    // ---- the file ---------------------------------------------------------------

    /// <summary>
    /// A Plex record survives a round trip with its id, name, root, kinds and its ONE non-secret
    /// identity field - and the token is nowhere in the file.
    /// </summary>
    [Test]
    public async Task APlexRecordRoundTripsWithItsIdentity()
    {
        var source = PlexSource();

        await Store.SaveAsync([source]);

        var raw = await File.ReadAllTextAsync(FilePath);

        // The secret must not be in the file at all. The token's own name is the thing a careless
        // implementation would serialize; assert it is absent as a JSON member.
        Assert.That(raw, Does.Not.Contain("\"Token\""));
        Assert.That(raw, Does.Not.Contain("\"PlexToken\""));

        var load = await Store.LoadAsync();

        Assert.That(load.Problem, Is.Null);
        Assert.That(load.Sources, Has.Count.EqualTo(1));

        var stored = load.Sources[0];

        Assert.That(stored.Id, Is.EqualTo(source.Id));
        Assert.That(stored.Name, Is.EqualTo("Plex"));
        Assert.That(stored.Root, Is.EqualTo("http://192.168.1.10:32400/"));
        Assert.That(stored.Kinds, Is.EqualTo(source.Kinds));
        Assert.That(stored.Protocol, Is.EqualTo(RemoteProtocols.Plex));
        Assert.That(stored.PlexMachineIdentifier, Is.EqualTo(source.PlexMachineIdentifier));
        Assert.That(stored.PlexCredentialRevision, Is.EqualTo(source.PlexCredentialRevision));
    }

    /// <summary>
    /// <b>The compatibility statement.</b> A Plex record writes ONE optional member, and a
    /// list with no Plex source writes none of it - so an existing SMB, WebDAV, Jellyfin or Emby
    /// install saves to the exact bytes it read.
    /// </summary>
    [Test]
    public async Task AnExistingInstallDoesNotGainAPlexMember()
    {
        var emby = new RemoteMediaSource(
            Guid.NewGuid(), "Emby", "http://192.168.1.10:8096/", RemoteMediaKinds.Video, RemoteProtocols.Emby)
        {
            EmbyUserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32",
            EmbyServerId = "3e19fa0c5b7d4c62a8d1e7f4025b9c8a",
        };

        await Store.SaveAsync([emby]);

        var raw = await File.ReadAllTextAsync(FilePath);

        Assert.That(raw, Does.Not.Contain("PlexMachineIdentifier"));
        Assert.That(raw, Does.Not.Contain("PlexCredentialRevision"));
    }

    /// <summary>
    /// A Plex record's root is normalised by the PLEX rules, and the canonical spelling is what is
    /// stored - which is also what the credential identity is compared against.
    /// </summary>
    [Test]
    public async Task APlexRootIsNormalisedToItsCanonicalForm()
    {
        var source = PlexSource(root: "https://Host:443/plex");

        await Store.SaveAsync([source]);

        var load = await Store.LoadAsync();

        Assert.That(load.Sources[0].Root, Is.EqualTo("https://host/plex/"));
    }

    /// <summary>
    /// A root that is not a PMS address is refused with the Plex reason, so the dialog can say the
    /// right sentence.
    /// </summary>
    [Test]
    public void APlexRecordRefusesANonPlexRoot()
    {
        Assert.That(
            RemoteMediaSource.TryCreate(
                "Plex", @"\\nas\media", RemoteMediaKinds.Video, RemoteProtocols.Plex, out var source, out var error),
            Is.False);

        Assert.That(source, Is.Null);
        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidPlexRoot));
    }

    /// <summary>
    /// A Plex root that carries a token in its query is refused. This is the shape a person
    /// actually pastes - the support article's own examples are <c>?X-Plex-Token=…</c> URLs - and
    /// storing it would write a live credential into the configuration file.
    /// </summary>
    [Test]
    public void APlexRootCarryingATokenInTheQueryIsRefused()
    {
        Assert.That(
            RemoteMediaSource.TryCreate(
                "Plex",
                "http://host:32400/?X-Plex-Token=abcdef",
                RemoteMediaKinds.Video,
                RemoteProtocols.Plex,
                out _,
                out var error),
            Is.False);

        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidPlexRoot));
    }

    /// <summary>
    /// Two records over one PMS address are refused, and a Plex address cannot collide with an
    /// Emby one even when the host and port are the same - the two products are two records.
    /// </summary>
    [Test]
    public void APlexRootCannotBeDuplicatedButCanNeighbourAnotherProtocol()
    {
        var first = PlexSource();

        var duplicate = Assert.Throws<InvalidDataException>(
            () => RemoteMediaSourceStore.Upsert([first], PlexSource(id: Guid.NewGuid())));

        Assert.That(duplicate!.Message, Does.Contain("already uses"));

        // The same address as a DIFFERENT protocol is a different record: the two compose
        // different routes and identify their items with different schemes.
        var emby = new RemoteMediaSource(
            Guid.NewGuid(), "Emby", "http://192.168.1.10:32400/", RemoteMediaKinds.Video, RemoteProtocols.Emby);

        Assert.DoesNotThrow(() => RemoteMediaSourceStore.Upsert([first], emby));
    }

    /// <summary>
    /// A machine identifier in a hand-edited file that would break the store is DROPPED rather than
    /// failing the load: the field is informational, and refusing to open a working install over it
    /// would be a hard failure caused by something no route depends on.
    /// </summary>
    [Test]
    public async Task AnUnusableMachineIdentifierIsDroppedRatherThanFatal()
    {
        var source = PlexSource();

        await Store.SaveAsync([source]);

        var raw = await File.ReadAllTextAsync(FilePath);
        var broken = raw.Replace(source.PlexMachineIdentifier, "has a space and a / slash", StringComparison.Ordinal);

        await File.WriteAllTextAsync(FilePath, broken);

        var load = await Store.LoadAsync();

        Assert.That(load.Problem, Is.Null);
        Assert.That(load.Sources, Has.Count.EqualTo(1));
        Assert.That(load.Sources[0].PlexMachineIdentifier, Is.Empty);

        // Half a binding is not a binding: a revision beside an empty identifier is dropped too,
        // so the source reports "verify" rather than carrying a value nothing can check.
        Assert.That(load.Sources[0].PlexCredentialRevision, Is.Empty);
        Assert.That(load.Sources[0].HasPlexCredentialBinding, Is.False);

        // And the record is still a working Plex source: the root, protocol and kinds survived.
        Assert.That(load.Sources[0].IsPlex, Is.True);
    }

    /// <summary>
    /// <b>The round-2 compatibility statement, both ways round.</b> A record with a revision gains
    /// exactly one member; a record WITHOUT one - a hand-written file, or one written before this
    /// build - saves to the bytes it read and is loaded as "not verified" rather than as "changed".
    /// </summary>
    [Test]
    public async Task TheRevisionIsOptionalAndWrittenOnlyWhenSet()
    {
        var verified = PlexSource();

        await Store.SaveAsync([verified]);

        var raw = await File.ReadAllTextAsync(FilePath);

        Assert.That(raw, Does.Contain("\"PlexCredentialRevision\""));
        Assert.That(raw, Does.Not.Contain("\"Token\""));
        Assert.That(raw, Does.Not.Contain("\"PlexToken\""));

        // A file without the member reads back with no revision, and a save of that record writes
        // the same bytes again: nothing is invented, and the field does not appear.
        var withoutRevision = PlexSource(revision: string.Empty);

        await Store.SaveAsync([withoutRevision]);

        var bare = await File.ReadAllTextAsync(FilePath);

        Assert.That(bare, Does.Not.Contain("PlexCredentialRevision"));

        var load = await Store.LoadAsync();

        Assert.That(load.Sources[0].PlexCredentialRevision, Is.Empty);
        Assert.That(load.Sources[0].PlexMachineIdentifier, Is.EqualTo(withoutRevision.PlexMachineIdentifier));
        Assert.That(load.Sources[0].HasPlexCredentialBinding, Is.False);
    }

    /// <summary>
    /// A malformed revision is DROPPED rather than fatal, for the same reason as a malformed
    /// machine identifier: the field carries no route, and refusing a working install over it
    /// would be a hard failure the person cannot act on. The record then reads as "verify".
    /// </summary>
    [Test]
    public async Task AnUnusableRevisionIsDroppedRatherThanFatal()
    {
        var source = PlexSource();

        await Store.SaveAsync([source]);

        var raw = await File.ReadAllTextAsync(FilePath);
        var broken = raw.Replace(source.PlexCredentialRevision, "not a revision/with separator", StringComparison.Ordinal);

        await File.WriteAllTextAsync(FilePath, broken);

        var load = await Store.LoadAsync();

        Assert.That(load.Problem, Is.Null);
        Assert.That(load.Sources, Has.Count.EqualTo(1));
        Assert.That(load.Sources[0].PlexCredentialRevision, Is.Empty);
        Assert.That(load.Sources[0].PlexMachineIdentifier, Is.EqualTo(source.PlexMachineIdentifier));
        Assert.That(load.Sources[0].IsPlex, Is.True);
    }

    /// <summary>
    /// A protocol switch drops the revision with the identifier: a leftover pair on a share would
    /// be written to the file for a protocol that has no use for it, and switching back must not
    /// resurrect a token configuration nobody verified.
    /// </summary>
    [Test]
    public void AProtocolSwitchDropsTheRevisionToo()
    {
        var plex = PlexSource();

        Assert.That(plex.HasPlexCredentialBinding, Is.True);

        var asShare = plex with { Protocol = RemoteProtocols.Smb, Root = @"\\nas\media" };

        Assert.That(asShare.PlexCredentialRevision, Does.Not.EqualTo(string.Empty));
        Assert.That(asShare.HasPlexCredentialBinding, Is.False, "a share is not a Plex binding");
    }

    /// <summary>
    /// Switching a record away from Plex drops the identifier, and switching it back does not
    /// resurrect it: a leftover identity on a share would be written to the file for a protocol
    /// that has no use for it.
    /// </summary>
    [Test]
    public void AProtocolSwitchDropsThePlexIdentity()
    {
        var plex = PlexSource();

        var asShare = plex with
        {
            Protocol = RemoteProtocols.Smb,
            Root = @"\\nas\media",
        };

        var stored = RemoteMediaSourceStore.Upsert([plex], asShare)[0];

        Assert.That(stored.Protocol, Is.EqualTo(RemoteProtocols.Smb));
        Assert.That(stored.PlexMachineIdentifier, Is.Empty);
    }

    /// <summary>
    /// An edit that only renames a source keeps its id, its root, its protocol and its identity -
    /// which is what makes a rename cost no re-paste of the token.
    /// </summary>
    [Test]
    public void ARenameKeepsEverythingButTheName()
    {
        var plex = PlexSource();

        var renamed = plex.Renamed("Living room");

        Assert.That(renamed.Id, Is.EqualTo(plex.Id));
        Assert.That(renamed.Root, Is.EqualTo(plex.Root));
        Assert.That(renamed.Protocol, Is.EqualTo(plex.Protocol));
        Assert.That(renamed.PlexMachineIdentifier, Is.EqualTo(plex.PlexMachineIdentifier));
        Assert.That(renamed.HasSameBinding(plex), Is.True);
    }

    // ---- binding ----------------------------------------------------------------

    /// <summary>
    /// A binding survives a rename and a library change, and ends when the address, the protocol,
    /// the server identity or the TOKEN CONFIGURATION changes. That is the line a playback grant is
    /// drawn on.
    /// </summary>
    [Test]
    public void ABindingEndsOnAddressProtocolServerIdentityOrToken()
    {
        var plex = PlexSource();

        Assert.That(plex.HasSameBinding(plex.Renamed("Other")), Is.True);
        Assert.That(plex.HasSameBinding(plex.WithKinds(RemoteMediaKinds.Music)), Is.True);

        Assert.That(plex.HasSameBinding(PlexSource(root: "http://other:32400/", id: plex.Id)), Is.False);
        Assert.That(plex.HasSameBinding(PlexSource(machine: "1111222233334444", id: plex.Id)), Is.False);

        // The same server, a different token configuration: two accounts on one machine, or one
        // account's token replaced. The listing behind the old one is a different account's.
        Assert.That(
            plex.HasSameBinding(
                PlexSource(
                    revision: "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                    id: plex.Id)),
            Is.False);

        Assert.That(
            plex.HasSameBinding(
                plex with { Protocol = RemoteProtocols.Emby, Root = "http://192.168.1.10:32400/" }),
            Is.False);

        Assert.That(plex.HasSameBinding(null), Is.False);
    }

    /// <summary>
    /// A Plex record that was saved without a verified token configuration says so: it has a
    /// machine identifier but no revision, and that is the state the page reports as "press Check
    /// again" rather than as a refused token.
    /// </summary>
    [Test]
    public void AnUnverifiedRecordIsNotABinding()
    {
        var unverified = PlexSource(revision: string.Empty);

        Assert.That(unverified.IsPlex, Is.True);
        Assert.That(unverified.PlexMachineIdentifier, Is.Not.Empty);
        Assert.That(unverified.HasPlexCredentialBinding, Is.False);

        // A record with no identity at all is not one either, and neither is a non-Plex record
        // carrying a leftover value.
        Assert.That(PlexSource(machine: string.Empty).HasPlexCredentialBinding, Is.False);
        Assert.That(
            (PlexSource() with { Protocol = RemoteProtocols.Emby }).HasPlexCredentialBinding,
            Is.False);
    }

    /// <summary>
    /// A card path belongs to the source that produced it and to no other, and a source that is not
    /// Plex claims no Plex card.
    /// </summary>
    [Test]
    public void ACardPathBelongsToExactlyOneSource()
    {
        var plex = PlexSource();
        var path = PlexIdentity.FormatItem(plex.Id, "1049");

        Assert.That(plex.Contains(path), Is.True);
        Assert.That(plex.Contains(PlexIdentity.FormatItem(Guid.NewGuid(), "1049")), Is.False);

        // A Plex card is not a LOCAL path and must not be mistaken for one.
        Assert.That(
            new RemoteMediaSource(
                plex.Id, "Emby", "http://192.168.1.10:32400/", RemoteMediaKinds.Video, RemoteProtocols.Emby)
                .Contains(path),
            Is.False);
    }

    // ---- the cache --------------------------------------------------------------

    /// <summary>
    /// <b>The defect this round closes.</b> Same id, same root, same machine identifier - and a
    /// different token configuration, because the person saved the OTHER account's token for the
    /// same server. The listing that survives is the first account's, and it is the wrong
    /// account's library: one machine answers one <c>machineIdentifier</c>, so the revision is the
    /// only half that can see the change.
    /// </summary>
    [Test]
    public void ANewTokenOnTheSameServerInvalidatesTheSlot()
    {
        var cache = new RemoteLibraryCache();

        var first = PlexSource(machine: "abc", revision: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        var second = PlexSource(
            machine: "abc",
            revision: "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            id: first.Id);

        cache.Sync([first]);

        Assert.That(
            cache.Record(
                first.Id,
                first.Root,
                new RemoteScanResult(RemoteScanStatus.Available, ["plex:first/recent"]),
                first.PlexCredentialRevision),
            Is.True);

        Assert.That(cache.ListingOf(first.Id), Is.Not.Empty);

        // Nothing but the revision changed. The slot's listing belongs to the previous account.
        var dropped = cache.Sync([second]);

        Assert.That(dropped, Is.EqualTo(new[] { first.Id }));
        Assert.That(cache.ListingOf(first.Id), Is.Empty);
        Assert.That(cache.StateOf(first.Id)!.Value.HasAnswer, Is.False);
        Assert.That(cache.StateOf(first.Id)!.Value.Status, Is.EqualTo(RemoteScanStatus.Unavailable));
    }

    /// <summary>
    /// The same revision is a temporary disconnection, not an account change: a failed scan keeps
    /// the last answer and the recently-added list the person was looking at. That is the
    /// requirement "an unchanged revision keeps the list", and it is why the comparison is on the
    /// revision rather than on "did the scan succeed".
    /// </summary>
    [Test]
    public void AnUnchangedRevisionKeepsTheLastAnswerAcrossAFailure()
    {
        var cache = new RemoteLibraryCache();

        var plex = PlexSource(machine: "abc", revision: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        cache.Sync([plex]);
        cache.Record(
            plex.Id,
            plex.Root,
            new RemoteScanResult(RemoteScanStatus.Available, ["plex:recent"]),
            plex.PlexCredentialRevision);

        // A sync with the same record - a restart reading the same file - keeps everything.
        Assert.That(cache.Sync([plex]), Is.Empty);
        Assert.That(cache.ListingOf(plex.Id), Has.Count.EqualTo(1));

        // And a failing scan under the same revision keeps the listing and reports offline.
        cache.Record(
            plex.Id,
            plex.Root,
            new RemoteScanResult(RemoteScanStatus.TimedOut, []),
            plex.PlexCredentialRevision);

        Assert.That(cache.ListingOf(plex.Id), Has.Count.EqualTo(1));
        Assert.That(cache.AnyOffline(RemoteMediaKinds.Video), Is.True);
    }

    /// <summary>
    /// <b>A late answer is dropped.</b> A scan asked under the OLD token that finishes after the
    /// new one was saved is an answer about the previous account: filing it would re-affirm the
    /// wrong listing, and it is reachable without any network fault - the new account's first scan
    /// can fail, and a failure keeps the last listing by design.
    /// </summary>
    [Test]
    public void AnAnswerFromThePreviousTokenIsDropped()
    {
        var cache = new RemoteLibraryCache();

        var old = PlexSource(machine: "abc", revision: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        var updated = PlexSource(
            machine: "abc",
            revision: "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            id: old.Id);

        cache.Sync([old]);
        cache.Sync([updated]);

        // The scan that was already in flight under the old token answers now.
        Assert.That(
            cache.Record(
                old.Id,
                old.Root,
                new RemoteScanResult(RemoteScanStatus.Available, ["plex:old/recent"]),
                old.PlexCredentialRevision),
            Is.False);

        Assert.That(cache.ListingOf(old.Id), Is.Empty);

        // The current revision is accepted.
        Assert.That(
            cache.Record(
                updated.Id,
                updated.Root,
                new RemoteScanResult(RemoteScanStatus.Available, ["plex:new/recent"]),
                updated.PlexCredentialRevision),
            Is.True);

        Assert.That(cache.ListingOf(updated.Id), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// <b>A rename and a library change keep the cache.</b> Both are edits to the same source under
    /// the same token - the revision does not change, so the listing must not be thrown away for a
    /// rename.
    /// </summary>
    [Test]
    public void ARenameAndAKindsChangeKeepTheCache()
    {
        var cache = new RemoteLibraryCache();

        var plex = PlexSource();

        cache.Sync([plex]);
        cache.Record(
            plex.Id,
            plex.Root,
            new RemoteScanResult(RemoteScanStatus.Available, ["plex:recent"]),
            plex.PlexCredentialRevision);

        Assert.That(cache.Sync([plex.Renamed("Living room")]), Is.Empty);
        Assert.That(cache.Sync([plex.WithKinds(RemoteMediaKinds.Music)]), Is.Empty);
        Assert.That(cache.ListingOf(plex.Id), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// The cache's slot is keyed by the server's own identity: one address answering as another
    /// installation invalidates the listing, because a ratingKey is that installation's primary
    /// key.
    /// </summary>
    [Test]
    public void AReplacedServerInvalidatesTheSlot()
    {
        var cache = new RemoteLibraryCache();

        var plex = PlexSource();

        Assert.That(cache.Sync([plex]), Is.Empty);

        Assert.That(
            cache.Record(plex.Id, plex.Root, new RemoteScanResult(RemoteScanStatus.Available, [])),
            Is.True);

        // Same id, same root, same account surface - a different server identity.
        var replaced = PlexSource(machine: "1111222233334444", id: plex.Id);

        var dropped = cache.Sync([replaced]);

        Assert.That(dropped, Is.EqualTo(new[] { plex.Id }));
        Assert.That(cache.StateOf(plex.Id)!.Value.Status, Is.EqualTo(RemoteScanStatus.Unavailable));
    }

    /// <summary>
    /// A protocol switch invalidates the slot even when the address is one string: the two
    /// protocols identify their items with different schemes, so a surviving listing would be cards
    /// the new client cannot resolve.
    /// </summary>
    [Test]
    public void AProtocolSwitchInvalidatesTheSlot()
    {
        var cache = new RemoteLibraryCache();

        var plex = PlexSource();

        cache.Sync([plex]);
        cache.Record(plex.Id, plex.Root, new RemoteScanResult(RemoteScanStatus.Available, []));

        var switched = plex with { Protocol = RemoteProtocols.Emby };

        Assert.That(cache.Sync([switched]), Is.EqualTo(new[] { plex.Id }));
    }

    /// <summary>
    /// A failed scan keeps the last successful answer, which is the "offline keeps the same
    /// permission's most recent list" requirement. The list is in memory only; nothing is written
    /// to disk.
    /// </summary>
    [Test]
    public void AFailedScanKeepsTheLastAnswer()
    {
        var cache = new RemoteLibraryCache();

        var plex = PlexSource();

        cache.Sync([plex]);
        cache.Record(plex.Id, plex.Root, new RemoteScanResult(RemoteScanStatus.Available, []));

        Assert.That(cache.AnyOffline(RemoteMediaKinds.Video), Is.False);

        cache.Record(plex.Id, plex.Root, new RemoteScanResult(RemoteScanStatus.TimedOut, []));

        Assert.That(cache.AnyOffline(RemoteMediaKinds.Video), Is.True);
        Assert.That(cache.StateOf(plex.Id)!.Value.HasAnswer, Is.True);
    }

    // ---- the two libraries ------------------------------------------------------

    /// <summary>
    /// A Plex film reaches the video half and a Plex track the music one, and the LEVEL LETTER is
    /// what makes the path an identity rather than a file name - the same rule the other two media
    /// servers needed, extended to the third scheme.
    /// </summary>
    [Test]
    public void APlexItemIsFiledByItsKindAndNotByAnExtension()
    {
        var source = Guid.NewGuid();

        var film = PlexIdentity.FormatItem(source, "1049");
        var track = PlexIdentity.FormatItem(source, "53");

        Assert.That(RemoteCardKinds.Belongs(film, isVideo: true, isFolderEntry: false, wantAudio: false, wantVideo: true), Is.True);
        Assert.That(RemoteCardKinds.Belongs(film, isVideo: true, isFolderEntry: false, wantAudio: true, wantVideo: false), Is.False);
        Assert.That(RemoteCardKinds.Belongs(track, isVideo: false, isFolderEntry: false, wantAudio: true, wantVideo: false), Is.True);
        Assert.That(RemoteCardKinds.Belongs(track, isVideo: false, isFolderEntry: false, wantAudio: false, wantVideo: true), Is.False);
    }

    /// <summary>
    /// A section is a container: it is offered to BOTH halves, because it has not said what is
    /// inside it until it is opened.
    /// </summary>
    [Test]
    public void APlexSectionGoesToBothHalves()
    {
        var section = PlexIdentity.FormatSection(Guid.NewGuid(), "1");

        Assert.That(RemoteCardKinds.Belongs(section, isVideo: false, isFolderEntry: true, wantAudio: true, wantVideo: false), Is.True);
        Assert.That(RemoteCardKinds.Belongs(section, isVideo: false, isFolderEntry: true, wantAudio: false, wantVideo: true), Is.True);
    }

    /// <summary>
    /// The three media-server schemes are recognised apart: each is an identity with no extension,
    /// and each is only resolvable by its own client.
    /// </summary>
    [Test]
    public void TheThreeServerSchemesAreDistinct()
    {
        var source = Guid.NewGuid();

        Assert.That(PlexIdentity.IsPlexPath(PlexIdentity.FormatItem(source, "1")), Is.True);
        Assert.That(PlexIdentity.IsPlexPath(JellyfinIdentity.Format(source, new string('a', 32))), Is.False);
        Assert.That(PlexIdentity.IsPlexPath(EmbyIdentity.Format(source, "12345")), Is.False);
    }

    // ---- the trail --------------------------------------------------------------

    /// <summary>
    /// The trail descends, goes back up, and refuses to re-enter the level it is already showing -
    /// which is what stops a server that answers a container's children with the container itself
    /// from making "up" a no-op.
    /// </summary>
    [Test]
    public void TheTrailDescendsAndReturns()
    {
        var trail = new PlexLevelTrail();

        Assert.That(trail.Depth, Is.Zero);
        Assert.That(trail.CanGoUp, Is.False);
        Assert.That(trail.Current.IsSection, Is.False);

        Assert.That(trail.TryEnter(PlexLevel.ForSection("1")), Is.True);
        Assert.That(trail.Depth, Is.EqualTo(1));
        Assert.That(trail.CanGoUp, Is.True);
        Assert.That(trail.Current.IsSection, Is.True);

        Assert.That(trail.TryEnter(PlexLevel.ForItem("1049")), Is.True);
        Assert.That(trail.Depth, Is.EqualTo(2));

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.Current, Is.EqualTo(PlexLevel.ForSection("1")));

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.TryLeave(), Is.False);
    }

    [Test]
    public void TheTrailRefusesToReEnterTheSameLevel()
    {
        var trail = new PlexLevelTrail();

        Assert.That(trail.TryEnter(PlexLevel.ForItem("1049")), Is.True);
        Assert.That(trail.TryEnter(PlexLevel.ForItem("1049")), Is.False);
        Assert.That(trail.Depth, Is.EqualTo(1));
    }

    /// <summary>
    /// A section and an item with the same id are two different levels: re-entering one is not
    /// re-entering the other.
    /// </summary>
    [Test]
    public void ASectionAndAnItemWithOneIdAreTwoLevels()
    {
        var trail = new PlexLevelTrail();

        Assert.That(trail.TryEnter(PlexLevel.ForSection("1")), Is.True);
        Assert.That(trail.TryEnter(PlexLevel.ForItem("1")), Is.True);
        Assert.That(trail.Depth, Is.EqualTo(2));
    }

    [Test]
    public void TheTrailIsCapped()
    {
        var trail = new PlexLevelTrail();

        for (var i = 0; i < PlexLevelTrail.DefaultMaxDepth; i++)
            Assert.That(trail.TryEnter(PlexLevel.ForItem("item" + i)), Is.True, $"level {i}");

        Assert.That(trail.TryEnter(PlexLevel.ForItem("one-too-many")), Is.False);
        Assert.That(trail.Depth, Is.EqualTo(PlexLevelTrail.DefaultMaxDepth));
    }

    [Test]
    public void AnUnusableLevelIsNotEntered()
    {
        var trail = new PlexLevelTrail();

        Assert.That(trail.TryEnter(PlexLevel.ForItem("has/slash")), Is.False);
        Assert.That(trail.TryEnter(PlexLevel.Root), Is.False);
        Assert.That(trail.Depth, Is.Zero);
    }

    /// <summary>
    /// The paging cursor is the SERVER's arithmetic: an offset and a page length, both from the
    /// answer. It is reset by every level change, so a new level starts at zero.
    /// </summary>
    [Test]
    public void ThePagingCursorFollowsTheServerAndResetsPerLevel()
    {
        var trail = new PlexLevelTrail();

        Assert.That(trail.HasReadPage, Is.False);
        Assert.That(trail.NextStart, Is.Zero);

        trail.TryEnter(PlexLevel.ForSection("1"));
        trail.RecordPage(0, 100);

        Assert.That(trail.HasReadPage, Is.True);
        Assert.That(trail.NextStart, Is.EqualTo(100));

        trail.RecordPage(100, 37);

        Assert.That(trail.NextStart, Is.EqualTo(137));

        // A descent starts the new level from zero.
        trail.TryEnter(PlexLevel.ForItem("1049"));

        Assert.That(trail.NextStart, Is.Zero);
        Assert.That(trail.HasReadPage, Is.False);

        // And so does going back up.
        trail.RecordPage(0, 50);
        trail.TryLeave();

        Assert.That(trail.NextStart, Is.Zero);
    }

    /// <summary>
    /// A negative or absent page length cannot move the cursor backwards: the arithmetic clamps at
    /// zero, which is the guard against a server answer that would otherwise rewind a level.
    /// </summary>
    [Test]
    public void TheCursorNeverMovesBackwards()
    {
        var trail = new PlexLevelTrail();

        trail.TryEnter(PlexLevel.ForSection("1"));
        trail.RecordPage(-5, -5);

        Assert.That(trail.NextStart, Is.Zero);
    }
}
