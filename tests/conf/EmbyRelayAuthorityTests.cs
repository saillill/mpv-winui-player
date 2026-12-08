using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The lifetime of one Emby playback grant: the value that says which source and which session
/// a relay was opened for, and the relay's use of it before every forward.
///
/// <para><b>Why this is a fixture of its own.</b> <see cref="EmbyRelayTests"/> proves that the
/// credential stays out of mpv; this one proves that it stops being spent when the thing that
/// authorized it is edited away. Those are two different failures: the first is a disclosure, the
/// second is authority crossing from one account (or one server, or one address) to another,
/// which is the requirement the round asked for by name. The first half needs no server at all -
/// the comparison is a pure function over two records - and the second half needs one, because
/// "it did not forward" is a statement about what reached the wire.</para>
/// </summary>
[TestFixture]
public class EmbyRelayAuthorityTests
{
    private static readonly Guid SourceId = Guid.Parse("0b0d7c4e-2e59-4b3a-9a1f-6c1f4c8d7e21");

    private const string Token = "0123456789abcdef0123456789abcdef";
    private const string OtherToken = "fedcba9876543210fedcba9876543210";
    private const string UserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";
    private const string OtherUserId = "62efd974bbfb483dbaf934ec79eb4466";
    private const string ServerId = "3e19fa0c5b7d4c62a8d1e7f4025b9c8a";

    private const string Root = "http://127.0.0.1:8096";
    private const string BasePath = "http://127.0.0.1:8096/";

    private static RemoteMediaSource Source(
        string? root = null,
        string? userId = null,
        string? serverId = null,
        string? protocol = null,
        Guid? id = null) =>
        new(
            id ?? SourceId,
            "Emby",
            root ?? Root,
            RemoteMediaKinds.Video | RemoteMediaKinds.Music,
            protocol ?? RemoteProtocols.Emby)
        {
            EmbyUserId = userId ?? UserId,
            EmbyServerId = serverId ?? ServerId,
        };

    private static EmbyCredential Session(string? token = null, string? userId = null) =>
        new(
            "mpvw",
            userId ?? UserId,
            token ?? Token,
            ServerId,
            BasePath,
            EmbyClient.DeviceIdFor(SourceId));

    private static EmbyRelayAuthority Authority() =>
        EmbyRelayAuthority.For(Source(), Session())!.Value;

    [Test]
    public void AGrantIsBuiltFromASourceAndItsSession()
    {
        var authority = Authority();

        Assert.That(authority.SourceId, Is.EqualTo(SourceId));
        Assert.That(authority.Token, Is.EqualTo(Token));
    }

    [Test]
    public void AGrantNeedsBothHalves()
    {
        Assert.That(EmbyRelayAuthority.For(null, Session()), Is.Null, "no source, no grant");
        Assert.That(EmbyRelayAuthority.For(Source(), null), Is.Null, "no session, no grant");
        Assert.That(
            EmbyRelayAuthority.For(Source(protocol: RemoteProtocols.Jellyfin), Session()),
            Is.Null,
            "a Jellyfin record cannot hold an Emby grant");
        Assert.That(EmbyRelayAuthority.For(Source(), default(EmbyCredential)), Is.Null);
    }

    [Test]
    public void AnUnchangedSourceAndSessionKeepTheGrant()
    {
        Assert.That(Authority().StillHolds(Source(), Session()), Is.True);
    }

    /// <summary>
    /// The removal case: there is no record left, and a grant is not something a missing record
    /// can satisfy.
    /// </summary>
    [Test]
    public void ARemovedSourceEndsTheGrant()
    {
        Assert.That(Authority().StillHolds(null, Session()), Is.False);
        Assert.That(Authority().StillHolds(null, null), Is.False);
    }

    /// <summary>
    /// The same id under another account: this is the crossover the round named, and the one the
    /// id-only check could not see.
    /// </summary>
    [Test]
    public void TheSameIdUnderAnotherAccountEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(userId: OtherUserId), Session(userId: OtherUserId)),
            Is.False,
            "the id is unchanged, the account is not: the previous account's grant is over");
    }

    [Test]
    public void AReplacedTokenEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(), Session(token: OtherToken)),
            Is.False,
            "the closure holds the OLD token, so the socket must not keep presenting it");
    }

    [Test]
    public void ARepointedAddressOrBaseUrlPathEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(root: "http://127.0.0.1:8097"), Session()),
            Is.False,
            "another port is another deployment; the stream URL was composed from the old one");

        Assert.That(
            Authority().StillHolds(Source(root: "http://127.0.0.1:8096/media"), Session()),
            Is.False,
            "another Base URL path is another Emby API root");
    }

    [Test]
    public void ASchemeChangeEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(root: "https://127.0.0.1:8096"), Session()),
            Is.False);
    }

    [Test]
    public void AReplacedServerUnderOneAddressEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(serverId: "00000000000000000000000000000000"), Session()),
            Is.False,
            "a container rebuilt behind one hostname is another server with another token population");
    }

    [Test]
    public void AProtocolSwitchEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(protocol: RemoteProtocols.Jellyfin), Session()),
            Is.False);
    }

    /// <summary>
    /// The other direction: what does NOT end a grant. A rename and a change of the libraries it
    /// feeds are edits to one source that say nothing about whose stream this is, and stopping a
    /// running playback for either would be a worse answer than letting it finish.
    /// </summary>
    [Test]
    public void ARenameOrAKindChangeKeepsTheGrant()
    {
        var renamed = Source().Renamed("Living room");

        Assert.That(Authority().StillHolds(renamed, Session()), Is.True);

        var movedToMusicOnly = Source().WithKinds(RemoteMediaKinds.Music);

        Assert.That(Authority().StillHolds(movedToMusicOnly, Session()), Is.True);
    }

    /// <summary>
    /// Half the evidence is not enough. A caller that could only produce the record - say a
    /// background thread that must not read the credential store - gets false rather than a
    /// grant it cannot actually check.
    /// </summary>
    [Test]
    public void TheRecordAloneIsNotEnough()
    {
        Assert.That(Authority().StillHolds(Source(), null), Is.False);
        Assert.That(Authority().StillHolds(Source(), default(EmbyCredential)), Is.False);
    }

    [Test]
    public void AnEmptyTokenIsNeverAGrant()
    {
        var empty = new EmbyRelayAuthority(Source(), string.Empty);

        Assert.That(empty.StillHolds(Source(), Session()), Is.False);
    }
}
