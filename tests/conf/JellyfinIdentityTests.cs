using System;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Jellyfin item identity: the string a card carries, and why it is not a file path.
///
/// <para>The hazards are all silent. A server's own file path used as this app's path
/// would make a local scan stat it, the recent list offer a file that does not exist here,
/// and two servers with similar layouts collide. A nine-character item id would let a
/// response compose a route that names a different level. A permissive parser would hand a
/// malformed string to the player as if it were a file.</para>
/// </summary>
[TestFixture]
public class JellyfinIdentityTests
{
    private static readonly Guid SourceA = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");
    private static readonly Guid SourceB = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9");
    private const string ItemOne = "77ee1ccb4a2aa06e99521827a55d38c3";
    private const string ItemTwo = "571e5910e9d25327e6217e042440ae17";

    [Test]
    public void RoundTripsOneItem()
    {
        var path = JellyfinIdentity.Format(SourceA, ItemOne);

        Assert.That(JellyfinIdentity.TryParse(path, out var source, out var item), Is.True);
        Assert.That(source, Is.EqualTo(SourceA));
        Assert.That(item, Is.EqualTo(ItemOne));
    }

    /// <summary>
    /// The string carries the SOURCE, so two servers' items with the same id stay two
    /// items. That is the "different sources and duplicate ids must be isolated"
    /// requirement, made mechanical: the id alone is not the identity.
    /// </summary>
    [Test]
    public void TheSameItemIdOnTwoSourcesIsTwoIdentities()
    {
        var first = JellyfinIdentity.Format(SourceA, ItemOne);
        var second = JellyfinIdentity.Format(SourceB, ItemOne);

        Assert.That(first, Is.Not.EqualTo(second));

        Assert.That(JellyfinIdentity.TryParse(first, out var a, out _), Is.True);
        Assert.That(JellyfinIdentity.TryParse(second, out var b, out _), Is.True);
        Assert.That(a, Is.Not.EqualTo(b));
    }

    [Test]
    public void TwoItemsOfOneSourceAreTwoIdentities()
    {
        Assert.That(
            JellyfinIdentity.Format(SourceA, ItemOne),
            Is.Not.EqualTo(JellyfinIdentity.Format(SourceA, ItemTwo)));
    }

    /// <summary>
    /// Nothing about the server's own file layout may enter the string: it is a path on
    /// another machine, and using it here would make every path-shaped decision wrong.
    /// </summary>
    [Test]
    public void TheIdentityCarriesNoFilesystemPath()
    {
        var path = JellyfinIdentity.Format(SourceA, ItemOne);

        Assert.That(path, Does.Not.Contain("\\"));
        Assert.That(path, Does.Not.Contain(":C"));
        Assert.That(path, Does.Not.Contain(".mkv"));
        Assert.That(path, Does.Not.Contain(".mp4"));
    }

    [Test]
    public void RefusesAnEmptySource()
    {
        Assert.Throws<ArgumentException>(() => JellyfinIdentity.Format(Guid.Empty, ItemOne));
    }

    /// <summary>
    /// A malformed item id is refused rather than formatted: it would come from a response
    /// body or a hand-edited file, and a value carrying a slash would parse back as a
    /// different item.
    /// </summary>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("short")]
    [TestCase("77ee1ccb4a2aa06e99521827a55d38c")]     // 31 characters
    [TestCase("77ee1ccb4a2aa06e99521827a55d38c33")]   // 33 characters
    [TestCase("77ee1ccb4a2aa06e99521827a55d38cz")]    // not hex
    [TestCase("77ee1ccb/4a2aa06e99521827a55d38")]     // a separator
    [TestCase("77ee1ccb4a2aa06e99 21827a55d38c3")]    // whitespace
    public void RefusesMalformedItemIds(string? itemId)
    {
        Assert.Throws<ArgumentException>(() => JellyfinIdentity.Format(SourceA, itemId));
    }

    [Test]
    public void AcceptsBothHexCases()
    {
        Assert.That(JellyfinIdentity.IsServerId("77EE1CCB4A2AA06E99521827A55D38C3"), Is.True);
        Assert.That(JellyfinIdentity.IsServerId(ItemOne), Is.True);
    }

    /// <summary>
    /// Parsing is strict on the whole shape: anything that merely begins with the scheme
    /// must not come back as an identity, or a malformed value would be routed as one.
    /// </summary>
    [TestCase("")]
    [TestCase("jellyfin:")]
    [TestCase("jellyfin:/")]
    [TestCase("jellyfin:635c298e2b6a4b0e9c6e0e8a3f5a1d21")]
    [TestCase("jellyfin:635c298e2b6a4b0e9c6e0e8a3f5a1d21/")]
    [TestCase("jellyfin:notaguid/77ee1ccb4a2aa06e99521827a55d38c3")]
    [TestCase("jellyfin:635c298e2b6a4b0e9c6e0e8a3f5a1d21/notanid")]
    [TestCase("jellyfin:635c298e2b6a4b0e9c6e0e8a3f5a1d21/77ee1ccb4a2aa06e99521827a55d38c3/extra")]
    [TestCase("smb:635c298e2b6a4b0e9c6e0e8a3f5a1d21/77ee1ccb4a2aa06e99521827a55d38c3")]
    [TestCase(@"\\nas\media\file.mkv")]
    [TestCase("http://host/a.mp4")]
    public void RefusesAnythingElse(string path)
    {
        Assert.That(JellyfinIdentity.TryParse(path, out var source, out var item), Is.False);
        Assert.That(source, Is.EqualTo(Guid.Empty));
        Assert.That(item, Is.Empty);
    }

    [Test]
    public void RecognisesItsOwnSchemePrefix()
    {
        Assert.That(JellyfinIdentity.IsJellyfinPath(JellyfinIdentity.Format(SourceA, ItemOne)), Is.True);
        Assert.That(JellyfinIdentity.IsJellyfinPath(@"\\nas\media"), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath("http://host/dav/"), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath(null), Is.False);
        Assert.That(JellyfinIdentity.IsJellyfinPath(string.Empty), Is.False);
    }
}

/// <summary>
/// The Jellyfin credential: what it is allowed to be offered to.
///
/// <para>The hazard is the one the data contract calls out - "switching server or account
/// isolates the old credential". A token is only meaningful to the server that issued it,
/// so repointing a source must not carry it, and neither must an account change.</para>
/// </summary>
[TestFixture]
public class JellyfinCredentialTests
{
    private static JellyfinServer Server(string address)
    {
        Assert.That(JellyfinServerUri.TryNormalize(address, out var server, out _), Is.True, address);

        return server!;
    }

    [Test]
    public void IsUsableOnlyWithAllThreeFields()
    {
        Assert.That(new JellyfinCredential("u", "t", "https://host:443", "d").IsUsable, Is.True);
        Assert.That(new JellyfinCredential("", "t", "https://host:443", "d").IsUsable, Is.False);
        Assert.That(new JellyfinCredential("u", "", "https://host:443", "d").IsUsable, Is.False);
        Assert.That(new JellyfinCredential("u", "t", "", "d").IsUsable, Is.False);
    }

    [Test]
    public void AppliesToTheServerThatIssuedIt()
    {
        var credential = new JellyfinCredential("u", "t", "https://host:443", "d");

        Assert.That(credential.AppliesTo(Server("https://host/")), Is.True);
        Assert.That(credential.AppliesTo(Server("https://host/jellyfin/")), Is.True,
            "the same server under a different Base URL is the same account: a proxy routing change is not a re-sign-in");

        Assert.That(credential.AppliesTo(Server("https://other/")), Is.False, "another host is another server");
        Assert.That(credential.AppliesTo(Server("http://host/")), Is.False, "another scheme is another origin");
        Assert.That(credential.AppliesTo(Server("https://host:8443/")), Is.False, "another port is another origin");
        Assert.That(credential.AppliesTo(null), Is.False);
    }

    [Test]
    public void AnEmptyAuthorityAppliesToNothing()
    {
        var credential = new JellyfinCredential("u", "t", "", "d");

        Assert.That(credential.AppliesTo(Server("https://host/")), Is.False,
            "a token with no recorded server cannot be checked, so it is not offered");
    }

    /// <summary>
    /// The device id has to be the one this app reports to THAT server. The first version of
    /// the transport derived it with an empty source id, so every source reported the same
    /// device - accepted by the server, and therefore silent.
    /// </summary>
    [Test]
    public void CarriesTheDeviceIdOfItsOwnSource()
    {
        var first = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");
        var second = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9");

        var credential = new JellyfinCredential("u", "t", "https://host:443", "d");

        Assert.That(credential.ForSource(first).DeviceId, Is.EqualTo(JellyfinClient.DeviceIdFor(first)));
        Assert.That(credential.ForSource(second).DeviceId, Is.EqualTo(JellyfinClient.DeviceIdFor(second)));

        Assert.That(
            JellyfinClient.DeviceIdFor(first),
            Is.Not.EqualTo(JellyfinClient.DeviceIdFor(second)),
            "two sources on two servers must not report the same device");
    }
}
