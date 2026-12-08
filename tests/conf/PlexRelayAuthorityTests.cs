using System;
using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The lifetime of one Plex playback grant: the value that says which source and which token
/// configuration a relay was opened for.
///
/// <para><b>Why this is a fixture of its own, and why it mirrors the Emby one.</b> The Emby round
/// established the transitions that end a grant; Plex has one more, and it is the ordinary case
/// rather than an edge: two accounts can present tokens for the SAME server, so the machine
/// identifier cannot see the change and the revision has to. Every assertion here is a pure
/// function over two records and two credentials - no socket, no window, no credential store.
/// </para>
///
/// <para><b>What the relay does with it.</b> The relay asks the page's predicate before every
/// forward, so a grant that ends also stops the previous token travelling. That is measured end to
/// end in <see cref="PlexClientTests.ARelayWhoseOwnerChangedStopsForwarding"/>; this fixture is the
/// comparison itself, stated once, for every way it can change its mind.</para>
/// </summary>
[TestFixture]
public sealed class PlexRelayAuthorityTests
{
    private static readonly Guid SourceId = Guid.Parse("9c1f2a3b4d5e6f708192a3b4c5d6e7f8");

    private const string Token = "0123456789abcdef0123456789abcdef";
    private const string OtherToken = "fedcba9876543210fedcba9876543210";
    private const string Machine = "abc";

    private const string Revision = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string OtherRevision = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private const string Root = "http://127.0.0.1:32400";

    private static RemoteMediaSource Source(
        string? root = null,
        string? machine = null,
        string? revision = null,
        string? protocol = null) =>
        new(
            SourceId,
            "Plex",
            root ?? Root,
            RemoteMediaKinds.Video | RemoteMediaKinds.Music,
            protocol ?? RemoteProtocols.Plex)
        {
            PlexMachineIdentifier = machine ?? Machine,
            PlexCredentialRevision = revision ?? Revision,
        };

    private static PlexCredential Session(
        string? token = null,
        string? machine = null,
        string? revision = null) =>
        new(
            token ?? Token,
            PlexCredential.IdentityOf(PlexServerOf()),
            machine ?? Machine,
            revision ?? Revision);

    private static PlexServer PlexServerOf()
    {
        Assert.That(PlexServerUri.TryNormalize(Root, out var server, out _), Is.True);

        return server!;
    }

    private static PlexRelayAuthority Authority() =>
        PlexRelayAuthority.For(Source(), Session())!.Value;

    [Test]
    public void AGrantIsBuiltFromASourceAndItsToken()
    {
        var authority = Authority();

        Assert.That(authority.SourceId, Is.EqualTo(SourceId));
        Assert.That(authority.Token, Is.EqualTo(Token));
        Assert.That(authority.Revision, Is.EqualTo(Revision));
    }

    [Test]
    public void AGrantNeedsBothHalves()
    {
        Assert.That(PlexRelayAuthority.For(null, Session()), Is.Null, "no source, no grant");
        Assert.That(PlexRelayAuthority.For(Source(), null), Is.Null, "no token, no grant");

        Assert.That(
            PlexRelayAuthority.For(Source(protocol: RemoteProtocols.Emby), Session()),
            Is.Null,
            "an Emby record cannot hold a Plex grant");

        Assert.That(PlexRelayAuthority.For(Source(), default(PlexCredential)), Is.Null);
    }

    [Test]
    public void AnUnchangedSourceAndTokenKeepTheGrant() =>
        Assert.That(Authority().StillHolds(Source(), Session()), Is.True);

    /// <summary>
    /// The removal case: a grant is not something a missing record can satisfy.
    /// </summary>
    [Test]
    public void ARemovedSourceEndsTheGrant()
    {
        Assert.That(Authority().StillHolds(null, Session()), Is.False);
        Assert.That(Authority().StillHolds(null, null), Is.False);
    }

    /// <summary>
    /// <b>The round-2 case, and the one the machine identifier could not see.</b> Same id, same
    /// address, same server - a different token and its revision. The relay's closure holds the
    /// previous token, so the socket must not keep presenting it.
    /// </summary>
    [Test]
    public void AnotherTokenForTheSameServerEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(
                Source(revision: OtherRevision),
                Session(token: OtherToken, revision: OtherRevision)),
            Is.False,
            "one machine, two accounts: the previous account's grant is over");
    }

    /// <summary>
    /// A token replaced for the SAME account: the secret is different, so the closure is holding a
    /// value the person has already rotated away.
    /// </summary>
    [Test]
    public void AReplacedTokenEndsTheGrant() =>
        Assert.That(Authority().StillHolds(Source(), Session(token: OtherToken)), Is.False);

    /// <summary>
    /// A record whose revision disagrees with the credential's - the state a failed credential
    /// write leaves behind - ends the grant rather than keeping a socket alive under a
    /// configuration nobody verified.
    /// </summary>
    [Test]
    public void ARecordWhoseRevisionDisagreesEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(revision: OtherRevision), Session()),
            Is.False);
    }

    [Test]
    public void ARepointedAddressOrBaseUrlPathEndsTheGrant()
    {
        Assert.That(
            Authority().StillHolds(Source(root: "http://127.0.0.1:32401"), Session()),
            Is.False,
            "another port is another deployment; the stream URL was composed from the old one");
    }

    [Test]
    public void ASchemeChangeEndsTheGrant() =>
        Assert.That(Authority().StillHolds(Source(root: "https://127.0.0.1:32400"), Session()), Is.False);

    [Test]
    public void AReplacedServerUnderOneAddressEndsTheGrant() =>
        Assert.That(
            Authority().StillHolds(Source(machine: "00000000000000000000000000000000"), Session()),
            Is.False,
            "a container rebuilt behind one hostname is another server with another ratingKey population");

    [Test]
    public void AProtocolSwitchEndsTheGrant() =>
        Assert.That(
            Authority().StillHolds(Source(protocol: RemoteProtocols.Emby), Session()),
            Is.False);

    /// <summary>
    /// The other direction: what does NOT end a grant. A rename and a change of the libraries it
    /// feeds say nothing about whose stream this is.
    /// </summary>
    [Test]
    public void ARenameOrAKindChangeKeepsTheGrant()
    {
        Assert.That(Authority().StillHolds(Source().Renamed("Living room"), Session()), Is.True);
        Assert.That(Authority().StillHolds(Source().WithKinds(RemoteMediaKinds.Music), Session()), Is.True);
    }

    /// <summary>
    /// Half the evidence is not enough: a caller that could only produce the record - a background
    /// thread that must not read the credential store - gets false rather than a grant it cannot
    /// actually check.
    /// </summary>
    [Test]
    public void TheRecordAloneIsNotEnough()
    {
        Assert.That(Authority().StillHolds(Source(), null), Is.False);
        Assert.That(Authority().StillHolds(Source(), default(PlexCredential)), Is.False);
    }

    [Test]
    public void AnEmptyTokenIsNeverAGrant()
    {
        var empty = new PlexRelayAuthority(Source(), string.Empty, Revision);

        Assert.That(empty.StillHolds(Source(), Session()), Is.False);
    }
}
