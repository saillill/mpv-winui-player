using System;
using NUnit.Framework;
using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The Emby item identity and the credential binding.
///
/// <para><b>What this guards.</b> An Emby card's path is <c>emby:&lt;sourceId&gt;/&lt;itemId&gt;</c>
/// and nothing else. If it parsed loosely, a hand-edited or server-supplied string could name
/// another source's item; if the scheme were shared with Jellyfin, an Emby item could be sent to
/// a Jellyfin client that would resolve it against the wrong server.</para>
///
/// <para><b>And the id SHAPE is its own rule.</b> Emby documents the id as an opaque string, and
/// a real installation answers a decimal integer. Reusing the Jellyfin "32 hex GUID" check - which
/// the first round did - refused every item a real server listed. The two shapes accepted here
/// are what Emby actually issues: a positive decimal integer, and a GUID in either of the two
/// spellings a .NET server writes.</para>
/// </summary>
[TestFixture]
public class EmbyIdentityTests
{
    private static readonly Guid Source = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    // A real Emby id: decimal. The GUID-shaped constant is what older/deployed deployments
    // answer, and both must work.
    private const string Item = "12345";

    private const string GuidItem = "77ee1ccb4a2aa06e99521827a55d38c3";

    [Test]
    public void FormatsTheSourceAndTheServersOwnId()
    {
        var path = EmbyIdentity.Format(Source, Item);

        Assert.That(path, Is.EqualTo("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/" + Item));
        Assert.That(EmbyIdentity.IsEmbyPath(path), Is.True);
    }

    [Test]
    public void ParsesBackToTheSameSourceAndItem()
    {
        var path = EmbyIdentity.Format(Source, Item);

        Assert.That(EmbyIdentity.TryParse(path, out var source, out var item), Is.True);
        Assert.That(source, Is.EqualTo(Source));
        Assert.That(item, Is.EqualTo(Item), "the server's spelling is kept verbatim");
    }

    /// <summary>
    /// A decimal id is the shape a real Emby server answers, and it must be accepted end to end -
    /// format, parse, and the "is this an id" question the routes ask.
    /// </summary>
    [TestCase("1", true)]
    [TestCase("12345", true)]
    [TestCase("9007199254740993", true)]
    [TestCase("9223372036854775807", true)]
    [TestCase("9223372036854775808", false)]
    [TestCase("0", false)]
    [TestCase("-1", false)]
    [TestCase("1.5", false)]
    [TestCase("1e5", false)]
    [TestCase("+1", false)]
    [TestCase(" 1", false)]
    [TestCase("0x10", false)]
    public void AcceptsAndRefusesDecimalIdShapes(string value, bool accepted)
    {
        Assert.That(EmbyIdentity.IsItemId(value), Is.EqualTo(accepted));
        Assert.That(EmbyIdentity.IsDecimalItemId(value), Is.EqualTo(accepted));

        if (accepted)
        {
            var path = EmbyIdentity.Format(Source, value);

            Assert.That(EmbyIdentity.TryParse(path, out _, out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(value));
        }
        else
        {
            Assert.Throws<ArgumentException>(() => EmbyIdentity.Format(Source, value));
        }
    }

    /// <summary>
    /// Both cases are accepted because the servers have issued both across versions, and the
    /// round trip must not change which item is meant.
    /// </summary>
    [Test]
    public void KeepsTheCaseTheServerUsed()
    {
        var upper = GuidItem.ToUpperInvariant();
        var path = EmbyIdentity.Format(Source, upper);

        Assert.That(EmbyIdentity.TryParse(path, out _, out var item), Is.True);
        Assert.That(item, Is.EqualTo(upper));
    }

    /// <summary>
    /// The account rule is deliberately NARROWER than the item rule: Emby issues user ids as
    /// GUIDs, a route names the user in its PATH, and a decimal account id is not something the
    /// server is known to answer.
    /// </summary>
    [Test]
    public void TheAccountShapeIsTheGuidShapeOnly()
    {
        Assert.That(EmbyIdentity.IsUserId(GuidItem), Is.True);
        Assert.That(EmbyIdentity.IsUserId("77ee1ccb-4a2a-a06e-9952-1827a55d38c3"), Is.True);

        Assert.That(EmbyIdentity.IsUserId("12345"), Is.False,
            "an item id is not an account id");

        Assert.That(EmbyIdentity.IsItemId("12345"), Is.True,
            "while the same value is a perfectly good item id");
    }

    /// <summary>
    /// Every one of these is a string that begins like an identity and is not one. Treating any
    /// of them as a file path would hand it to the player; treating one as an item id would
    /// compose a route naming something else.
    /// </summary>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("emby:")]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21")]
    [TestCase("emby:/" + Item)]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/")]
    [TestCase("emby:notaguid/" + Item)]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/not-an-id")]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/../../System/Info")]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/" + Item + "/extra")]
    [TestCase("emby:635c298e2b6a4b0e9c6e0e8a3f5a1d21/-1")]
    [TestCase("jellyfin:635c298e2b6a4b0e9c6e0e8a3f5a1d21/" + Item)]
    [TestCase("http://host/emby/Videos/x/stream")]
    public void RefusesAnythingThatIsNotAnIdentity(string? path)
    {
        Assert.That(EmbyIdentity.TryParse(path, out var source, out var item), Is.False);
        Assert.That(source, Is.EqualTo(Guid.Empty), "a refusal fills in nothing");
        Assert.That(item, Is.Empty);
    }

    [Test]
    public void FormatRefusesAnEmptySourceOrAMalformedId()
    {
        Assert.Throws<ArgumentException>(() => EmbyIdentity.Format(Guid.Empty, Item));
        Assert.Throws<ArgumentException>(() => EmbyIdentity.Format(Source, "nope"));
        Assert.Throws<ArgumentException>(() => EmbyIdentity.Format(Source, Item + "/x"));
    }

    /// <summary>
    /// The scheme is the protocol: a Jellyfin path is not an Emby path and vice versa, which is
    /// what keeps an item id from being resolved against a server that never issued it.
    /// </summary>
    [Test]
    public void TheTwoServerSchemesAreDistinct()
    {
        var emby = EmbyIdentity.Format(Source, GuidItem);
        var jellyfin = JellyfinIdentity.Format(Source, GuidItem);

        Assert.That(EmbyIdentity.IsEmbyPath(jellyfin), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath(emby), Is.False);
        Assert.That(EmbyIdentity.TryParse(jellyfin, out _, out _), Is.False);
    }
}

/// <summary>
/// The Emby credential's two binding checks: which server it may be offered to, and which
/// account it still names.
///
/// <para>These are the "an old account's session must not cross into a new account or a new
/// root" requirement, made a pure function so it can be pinned without a credential store.</para>
/// </summary>
[TestFixture]
public class EmbyCredentialTests
{
    private static EmbyServer Server(string address)
    {
        Assert.That(EmbyServerUri.TryNormalize(address, out var server, out _), Is.True);

        return server!;
    }

    private static EmbyCredential Credential(
        string address = "http://127.0.0.1:8096",
        string userId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32") =>
        new(
            "mpvw",
            userId,
            "0123456789abcdef0123456789abcdef",
            "3e19fa0c5b7d4c62a8d1e7f4025b9c8a",
            EmbyCredential.IdentityOf(Server(address)),
            "mpvw-emby-test");

    [Test]
    public void IsUsableOnlyWhenEverythingARequestNeedsIsPresent()
    {
        Assert.That(Credential().IsUsable, Is.True);

        Assert.That((Credential() with { UserId = string.Empty }).IsUsable, Is.False,
            "Emby's routes name the user, so an id is not optional");
        Assert.That((Credential() with { Token = string.Empty }).IsUsable, Is.False);
        Assert.That((Credential() with { ServerPath = string.Empty }).IsUsable, Is.False);
        Assert.That((Credential() with { User = string.Empty }).IsUsable, Is.False);
    }

    [Test]
    public void AppliesToItsOwnServerAndNotAnotherAddress()
    {
        var credential = Credential("http://127.0.0.1:8096");

        Assert.That(credential.AppliesTo(Server("http://127.0.0.1:8096")), Is.True);
        Assert.That(credential.AppliesTo(Server("http://127.0.0.1:8097")), Is.False,
            "another port is another server");
        Assert.That(credential.AppliesTo(Server("http://other:8096")), Is.False);
        Assert.That(credential.AppliesTo(null), Is.False);
    }

    /// <summary>
    /// The check the Jellyfin credential does not make: the same host and port under another
    /// Base URL path is another Emby deployment, and its API lives under its own
    /// <c>/emby/</c> - so a token minted for one was never valid for the other.
    /// </summary>
    [Test]
    public void AppliesToTheSameOriginOnlyUnderTheSameBaseUrlPath()
    {
        var credential = Credential("http://127.0.0.1:8096/media");

        Assert.That(credential.AppliesTo(Server("http://127.0.0.1:8096/media")), Is.True);
        Assert.That(credential.AppliesTo(Server("http://127.0.0.1:8096/other")), Is.False,
            "another Base URL on one host is another deployment");
        Assert.That(credential.AppliesTo(Server("http://127.0.0.1:8096")), Is.False,
            "and the root is a third");
    }

    /// <summary>
    /// <b>The path half of the identity is compared case-SENSITIVELY.</b>
    ///
    /// <para>An HTTP path is case-sensitive by the grammar, and two reverse-proxied deployments can
    /// differ only by its case. The first implementation compared the whole identity with
    /// <see cref="StringComparison.OrdinalIgnoreCase"/>, which handed one deployment's token to the
    /// other. The HOST is still folded - DNS is case-insensitive - and that is asserted on the same
    /// line so a future change cannot fix one by breaking the other.</para>
    /// </summary>
    [Test]
    public void DistinguishesBaseUrlPathsThatDifferOnlyInCase()
    {
        var lower = Credential("https://host/media");

        Assert.That(lower.AppliesTo(Server("https://host/media")), Is.True);
        Assert.That(lower.AppliesTo(Server("https://host/Media")), Is.False,
            "a path segment's case is part of which deployment this is");
        Assert.That(lower.AppliesTo(Server("https://HOST/media")), Is.True,
            "the host is folded, because DNS is");
    }

    /// <summary>
    /// A default port is written or not written depending on the scheme, and both spellings of one
    /// server must produce one identity - otherwise re-saving a source orphans its session.
    /// </summary>
    [Test]
    public void DefaultPortsDoNotSplitAnIdentity()
    {
        Assert.That(
            EmbyCredential.IdentityOf(Server("https://host:443/media")),
            Is.EqualTo(EmbyCredential.IdentityOf(Server("https://host/media"))));

        Assert.That(
            EmbyCredential.IdentityOf(Server("http://host:80/")),
            Is.EqualTo(EmbyCredential.IdentityOf(Server("http://host/"))));

        // A non-default port is part of the identity, in both.
        Assert.That(
            EmbyCredential.IdentityOf(Server("https://host:8920/media")),
            Is.EqualTo("https://host:8920/media/"));
    }

    /// <summary>
    /// The server the token was minted on is compared against the id the record remembers: a
    /// container rebuilt behind one hostname answers on the same address with a different
    /// <c>ServerId</c> and knows nothing about the old session.
    /// </summary>
    [Test]
    public void BindsToTheServerThatIssuedTheToken()
    {
        var credential = Credential();

        Assert.That(credential.MatchesServer(credential.ServerId), Is.True);
        Assert.That(credential.MatchesServer(credential.ServerId.ToUpperInvariant()), Is.True,
            "a hex id is case-insensitive");

        Assert.That(credential.MatchesServer("00000000000000000000000000000000"), Is.False,
            "the same address answering as another server is another server");

        Assert.That(credential.MatchesServer(string.Empty), Is.True,
            "a record that never recorded one is not turned into 'sign in again'");
        Assert.That(credential.MatchesServer(null), Is.True);
    }

    [Test]
    public void MatchesOnlyTheAccountItWasIssuedTo()
    {
        var credential = Credential(userId: "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32");

        Assert.That(credential.MatchesAccount("8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32"), Is.True);
        Assert.That(credential.MatchesAccount("8D5F1E0C7A3B4D2E9F6A1B8C4D7E0F32"), Is.True,
            "the servers have issued both cases");

        Assert.That(credential.MatchesAccount("62efd974bbfb483dbaf934ec79eb4466"), Is.False,
            "a record that names another account must not browse as this one");
        Assert.That(credential.MatchesAccount(string.Empty), Is.False);
        Assert.That(credential.MatchesAccount(null), Is.False);
    }

    /// <summary>
    /// A token is the only secret in the value, and a field longer than the store's limit is
    /// refused before it can be written.
    /// </summary>
    [Test]
    public void BoundsEveryField()
    {
        var credential = Credential();

        Assert.That(credential.IsWithinLimits, Is.True);

        Assert.That((credential with { Token = new string('a', EmbyCredential.MaxFieldLength + 1) })
            .IsWithinLimits, Is.False);
        Assert.That((credential with { ServerPath = new string('a', EmbyCredential.MaxFieldLength + 1) })
            .IsWithinLimits, Is.False);
    }

    [Test]
    public void ForSourceDerivesTheDeviceIdFromThatSourceOnly()
    {
        var id = Guid.Parse("0f989096-b3d9-4e07-b6b1-69a65919cf82");

        Assert.That(Credential().ForSource(id).DeviceId, Is.EqualTo(EmbyClient.DeviceIdFor(id)));
        Assert.That(EmbyClient.DeviceIdFor(id), Does.StartWith("mpvw-emby-"),
            "the prefix keeps the two protocols' devices apart on one host");
    }
}
