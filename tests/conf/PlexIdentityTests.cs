using System;
using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The two id shapes a Plex card's path carries, and the collision they exist to prevent.
/// </summary>
[TestFixture]
public sealed class PlexIdentityTests
{
    private static readonly Guid Source = Guid.Parse("2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e");

    [Test]
    public void ASectionPathRoundTrips()
    {
        var path = PlexIdentity.FormatSection(Source, "1");

        Assert.That(path, Is.EqualTo("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/s1"));

        Assert.That(PlexIdentity.TryParse(path, out var owner, out var id, out var isSection), Is.True);
        Assert.That(owner, Is.EqualTo(Source));
        Assert.That(id, Is.EqualTo("1"));
        Assert.That(isSection, Is.True);
    }

    [Test]
    public void AnItemPathRoundTrips()
    {
        var path = PlexIdentity.FormatItem(Source, "1049");

        Assert.That(path, Is.EqualTo("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/i1049"));

        Assert.That(PlexIdentity.TryParse(path, out var owner, out var id, out var isSection), Is.True);
        Assert.That(owner, Is.EqualTo(Source));
        Assert.That(id, Is.EqualTo("1049"));
        Assert.That(isSection, Is.False);
    }

    /// <summary>
    /// <para><b>The defect this rule prevents.</b> A real PMS answers section <c>1</c> and, in the
    /// same install, items whose ratingKeys are also short decimals - the fixture's own first film
    /// is <c>"1"</c>. A path carrying only the id would therefore be ambiguous, and the ambiguous
    /// resolution would compose a request for a level that does not exist.</para>
    /// </summary>
    [Test]
    public void ASectionAndAnItemWithTheSameIdAreDifferentPaths()
    {
        var section = PlexIdentity.FormatSection(Source, "1");
        var item = PlexIdentity.FormatItem(Source, "1");

        Assert.That(section, Is.Not.EqualTo(item));

        Assert.That(PlexIdentity.TryParse(section, out _, out _, out var sectionIsSection), Is.True);
        Assert.That(PlexIdentity.TryParse(item, out _, out _, out var itemIsSection), Is.True);
        Assert.That(sectionIsSection, Is.True);
        Assert.That(itemIsSection, Is.False);
    }

    /// <summary>
    /// A ratingKey is the documented character set, not Jellyfin's 32-hex and not Emby's decimal
    /// rule: a modern local library issues short decimals and a matched one issues 24-hex, and
    /// either protocol's rule would have refused every item of the other shape.
    /// </summary>
    [TestCase("1")]
    [TestCase("1049")]
    [TestCase("5d7768244de0ee001fcc7fed")]
    [TestCase("a-b_c")]
    [TestCase("A")]
    public void RatingKeyShapesTheServerIssuesAreAccepted(string id)
    {
        Assert.That(PlexIdentity.IsRatingKey(id), Is.True);

        var path = PlexIdentity.FormatItem(Source, id);

        Assert.That(PlexIdentity.TryParse(path, out _, out var parsed, out var isSection), Is.True);
        Assert.That(parsed, Is.EqualTo(id));
        Assert.That(isSection, Is.False);
    }

    /// <summary>
    /// Anything that could compose a different route is refused. This is the boundary: the id is
    /// concatenated into <c>/library/metadata/{ratingKey}/children</c>.
    /// </summary>
    [TestCase("")]
    [TestCase("1/2")]
    [TestCase("../1")]
    [TestCase("1]")]
    [TestCase("1 2")]
    [TestCase("1%2F2")]
    [TestCase("1?x")]
    public void WrongShapedRatingKeysAreRefused(string id)
    {
        Assert.That(PlexIdentity.IsRatingKey(id), Is.False);
        Assert.Throws<ArgumentException>(() => PlexIdentity.FormatItem(Source, id));
    }

    [Test]
    public void ARatingKeyLongerThanTheCapIsRefused()
    {
        Assert.That(PlexIdentity.IsRatingKey(new string('a', PlexIdentity.MaxIdLength + 1)), Is.False);
    }

    /// <summary>
    /// A section id is digits only: the documentation types it as a string and every published
    /// sample is a decimal.
    /// </summary>
    [TestCase("1", true)]
    [TestCase("26", true)]
    [TestCase("", false)]
    [TestCase("s1", false)]
    [TestCase("1/2", false)]
    [TestCase("-1", false)]
    public void SectionIdsAreDigitsOnly(string id, bool expected) =>
        Assert.That(PlexIdentity.IsSectionId(id), Is.EqualTo(expected));

    /// <summary>
    /// The parser is strict on the WHOLE shape: a string that begins with the scheme but does not
    /// parse must not be treated as anything else, because whatever treated it would hand it to
    /// the player.
    /// </summary>
    [TestCase("plex:")]
    [TestCase("plex:/s1")]
    [TestCase("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/")]
    [TestCase("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/s")]
    [TestCase("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/x1")]
    [TestCase("plex:NOTAGUID/s1")]
    [TestCase("plex:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/sabc")]
    [TestCase("jellyfin:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/0123456789abcdef0123456789abcdef")]
    [TestCase("emby:2b7d1c3e4f5a6b7c8d9e0f1a2b3c4d5e/12345")]
    [TestCase("")]
    [TestCase(null)]
    public void NonPlexPathsDoNotParse(string? path)
    {
        Assert.That(PlexIdentity.TryParse(path, out var owner, out var id, out var isSection), Is.False);
        Assert.That(owner, Is.EqualTo(Guid.Empty));
        Assert.That(id, Is.Empty);
        Assert.That(isSection, Is.False);
    }

    [Test]
    public void TheSchemeTestIsAPrefixTest()
    {
        Assert.That(PlexIdentity.IsPlexPath(PlexIdentity.FormatSection(Source, "1")), Is.True);
        Assert.That(PlexIdentity.IsPlexPath("plex:"), Is.True);
        Assert.That(PlexIdentity.IsPlexPath("PLEX:x"), Is.False);
        Assert.That(PlexIdentity.IsPlexPath(null), Is.False);
    }

    /// <summary>
    /// A level carries its own kind, and the two constructors cannot be confused.
    /// </summary>
    [Test]
    public void ALevelKnowsWhetherItIsASection()
    {
        var section = PlexLevel.ForSection("1");
        var item = PlexLevel.ForItem("1");

        Assert.That(section.IsSection, Is.True);
        Assert.That(item.IsSection, Is.False);
        Assert.That(section.IsUsable, Is.True);
        Assert.That(item.IsUsable, Is.True);

        Assert.That(section.ToPath(Source), Is.EqualTo(PlexIdentity.FormatSection(Source, "1")));
        Assert.That(item.ToPath(Source), Is.EqualTo(PlexIdentity.FormatItem(Source, "1")));
    }

    [Test]
    public void AnUnusableLevelProducesNoPath()
    {
        Assert.That(PlexLevel.ForSection("not-a-section").ToPath(Source), Is.Empty);
        Assert.That(PlexLevel.ForItem("has/slash").ToPath(Source), Is.Empty);
        Assert.That(PlexLevel.Root.IsUsable, Is.False);
    }

    [Test]
    public void ALevelParsesBackFromItsPath()
    {
        var path = PlexLevel.ForItem("5d7768244de0ee001fcc7fed").ToPath(Source);

        Assert.That(PlexLevel.TryFromPath(path, out var owner, out var level), Is.True);
        Assert.That(owner, Is.EqualTo(Source));
        Assert.That(level.Id, Is.EqualTo("5d7768244de0ee001fcc7fed"));
        Assert.That(level.IsSection, Is.False);
    }
}

/// <summary>
/// The token value: what it proves, what it refuses to prove, and why a revision exists.
/// </summary>
[TestFixture]
public sealed class PlexCredentialTests
{
    private static PlexServer Server(string address)
    {
        Assert.That(PlexServerUri.TryNormalize(address, out var server, out _), Is.True);

        return server!;
    }

    private static PlexCredential Token(string address, string token = "tok", string machine = "abc") =>
        new(token, PlexCredential.IdentityOf(Server(address)), machine, PlexCredential.NewRevision());

    [Test]
    public void ATokenAppliesToItsOwnServer()
    {
        var credential = Token("http://host:32400");

        Assert.That(credential.IsUsable, Is.True);
        Assert.That(credential.AppliesTo(Server("http://host:32400")), Is.True);
    }

    /// <summary>
    /// A token is not offered to another address, another Base URL path on the same host, or
    /// another scheme. Each of those is a different deployment, and the token was authorised for
    /// one.
    /// </summary>
    [Test]
    public void ATokenIsNotOfferedAnywhereElse()
    {
        var credential = Token("https://host/plex");

        Assert.That(credential.AppliesTo(Server("https://host/plex")), Is.True);
        Assert.That(credential.AppliesTo(Server("https://host/plex/")), Is.True);
        Assert.That(credential.AppliesTo(Server("https://host/other")), Is.False);
        Assert.That(credential.AppliesTo(Server("https://other/plex")), Is.False);
        Assert.That(credential.AppliesTo(Server("http://host/plex")), Is.False);
        Assert.That(credential.AppliesTo(Server("https://host:8443/plex")), Is.False);
        Assert.That(credential.AppliesTo(null), Is.False);
    }

    /// <summary>
    /// The Base URL path is compared case-SENSITIVELY, because an HTTP path is: two deployments
    /// behind a case-sensitive proxy are two servers.
    /// </summary>
    [Test]
    public void TheBaseUrlPathIsCaseSensitive()
    {
        var credential = Token("https://host/Plex");

        Assert.That(credential.AppliesTo(Server("https://host/Plex")), Is.True);
        Assert.That(credential.AppliesTo(Server("https://host/plex")), Is.False);
    }

    /// <summary>
    /// The recorded server identity is what tells a rebuilt container from the one the token
    /// belongs to: same address, different installation, no token.
    /// </summary>
    [Test]
    public void ADifferentServerIdentityDoesNotMatch()
    {
        var credential = Token("http://host:32400", machine: "aaaabbbbccccdddd");

        Assert.That(credential.MatchesServer("aaaabbbbccccdddd"), Is.True);
        Assert.That(credential.MatchesServer("AAAABBBBCCCCDDDD"), Is.True);
        Assert.That(credential.MatchesServer("1111222233334444"), Is.False);
    }

    /// <summary>
    /// A record that never recorded an identity must not be turned into "paste a token again" by a
    /// field that is informational.
    /// </summary>
    [Test]
    public void AnUnrecordedIdentityPasses()
    {
        var credential = Token("http://host:32400", machine: "aaaabbbbccccdddd");

        Assert.That(credential.MatchesServer(null), Is.True);
        Assert.That(credential.MatchesServer(string.Empty), Is.True);
    }

    /// <summary>
    /// <b>Two accounts on one server, told apart by the revision.</b> One machine, one address, one
    /// <c>machineIdentifier</c> - and two token configurations. A comparison that stopped at the
    /// machine identifier would call the second token "the same server" and keep the first
    /// account's listing, which is the defect this pair of fields exists to close.
    /// </summary>
    [Test]
    public void TwoTokensOnOneServerAreToldApartByRevision()
    {
        var first = new PlexCredential(
            "token-of-account-one", PlexCredential.IdentityOf(Server("http://host:32400")), "abc", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        var second = new PlexCredential(
            "token-of-account-two", PlexCredential.IdentityOf(Server("http://host:32400")), "abc", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");

        // The machine identifier cannot tell them apart, which is the whole point.
        Assert.That(first.MatchesServer("abc"), Is.True);
        Assert.That(second.MatchesServer("abc"), Is.True);

        // The record's own revision does.
        Assert.That(first.MatchesRecord("abc", first.Revision), Is.True);
        Assert.That(second.MatchesRecord("abc", second.Revision), Is.True);
        Assert.That(first.MatchesRecord("abc", second.Revision), Is.False);
        Assert.That(second.MatchesRecord("abc", first.Revision), Is.False);
    }

    /// <summary>
    /// <b>The state a failed credential write leaves behind, and what it must do.</b> The source
    /// file was saved with the NEW token configuration's revision; the credential store still holds
    /// the PREVIOUS one, because the write was refused. The record and the credential therefore
    /// disagree, and the only honest answer is "no session": continuing with the old token would
    /// browse as the account the person just replaced - silently, under the new account's name.
    /// </summary>
    [Test]
    public void ARecordWhoseCredentialWasNeverStoredRefusesTheOldToken()
    {
        var oldCredential = new PlexCredential(
            "token-of-account-one",
            PlexCredential.IdentityOf(Server("http://host:32400")),
            "abc",
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        // The record on disk names the configuration the person saved second.
        var savedRevision = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        Assert.That(oldCredential.MatchesRecord("abc", savedRevision), Is.False);

        // And re-checking the token produces a credential that agrees, which is the recovery.
        var reloaded = new PlexCredential(
            "token-of-account-two",
            PlexCredential.IdentityOf(Server("http://host:32400")),
            "abc",
            savedRevision);

        Assert.That(reloaded.MatchesRecord("abc", savedRevision), Is.True);
    }

    /// <summary>
    /// A record with no revision has not been verified by this build, and "unchanged" is not what
    /// that means - the caller turns it into "check the token again", once.
    /// </summary>
    [Test]
    public void ARecordWithNoRevisionDoesNotMatch()
    {
        var credential = Token("http://host:32400", machine: "abc");

        Assert.That(credential.MatchesRecord("abc", null), Is.False);
        Assert.That(credential.MatchesRecord("abc", string.Empty), Is.False);
        Assert.That(credential.MatchesRecord(null, null), Is.False);

        // And a record with no machine identifier does not match either, even with a revision:
        // half a binding is not a binding.
        Assert.That(credential.MatchesRecord(null, credential.Revision), Is.False);
    }

    /// <summary>
    /// The revision's shape rule: hex, bounded, no separator - it is written to a JSON file and
    /// compared ordinally, so a hand-edited value must not be able to carry either.
    /// </summary>
    [TestCase("0123456789abcdef0123456789abcdef", true)]
    [TestCase("ABCDEF0123456789ABCDEF0123456789", true)]
    [TestCase("", false)]
    [TestCase("not-a-revision", false)]
    [TestCase("has space", false)]
    [TestCase("0x1f", false)]
    public void RevisionsAreHexAndBounded(string value, bool expected) =>
        Assert.That(PlexCredential.IsRevision(value), Is.EqualTo(expected));

    [Test]
    public void NewRevisionsPassTheShapeRule()
    {
        var revision = PlexCredential.NewRevision();

        Assert.That(PlexCredential.IsRevision(revision), Is.True);
        Assert.That(PlexCredential.IsRevision(new string('a', PlexCredential.MaxMachineIdLength + 1)), Is.False);
    }

    /// <summary>
    /// <b>Re-checking an unchanged token keeps its revision.</b> The editor's Check is also the
    /// row's Test, so a press that changes nothing about the secret must not look like a
    /// replacement: a changed revision ends a running playback's grant and invalidates the listing
    /// cache, and cutting a film short for a re-check would be a defect the person cannot explain.
    /// </summary>
    [Test]
    public void RecheckingTheSameTokenKeepsItsRevision()
    {
        var server = Server("http://host:32400");
        var stored = new PlexCredential("tok", PlexCredential.IdentityOf(server), "abc", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        Assert.That(
            PlexCredential.RevisionForCheckedToken(stored, "tok", server, "abc"),
            Is.EqualTo(stored.Revision));
    }

    /// <summary>
    /// <b>And a different token for the same server gets a fresh one.</b> That is the two-accounts
    /// case: one machine identifier, one address, two tokens, so the token comparison is the only
    /// place the change is visible. A different machine, a different address, an absent stored
    /// credential and an unusable stored revision all mint one too.
    /// </summary>
    [Test]
    public void AChangedTokenOrAnotherServerMintsANewRevision()
    {
        var server = Server("http://host:32400");
        var stored = new PlexCredential("tok", PlexCredential.IdentityOf(server), "abc", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        Assert.That(
            PlexCredential.RevisionForCheckedToken(stored, "another-account-token", server, "abc"),
            Is.Not.EqualTo(stored.Revision),
            "a different secret on one server is a different token configuration");

        Assert.That(
            PlexCredential.RevisionForCheckedToken(stored, "tok", server, "def"),
            Is.Not.EqualTo(stored.Revision),
            "a rebuilt container is a different server");

        Assert.That(
            PlexCredential.RevisionForCheckedToken(stored, "tok", Server("http://other:32400"), "abc"),
            Is.Not.EqualTo(stored.Revision),
            "another address is a different deployment");

        Assert.That(
            PlexCredential.RevisionForCheckedToken(null, "tok", server, "abc"),
            Is.Not.EqualTo(stored.Revision),
            "a new source has nothing to keep");

        var unusable = stored with { Revision = string.Empty };

        Assert.That(
            PlexCredential.IsRevision(PlexCredential.RevisionForCheckedToken(unusable, "tok", server, "abc")),
            Is.True,
            "an unusable stored revision is replaced rather than kept");
    }

    /// <summary>
    /// Each configuration gets a fresh revision, and it is random rather than derived: a digest of
    /// a live token would be a second way to recognise the secret that survives revocation.
    /// </summary>
    [Test]
    public void EachRevisionIsFreshAndCarriesNothingOfTheToken()
    {
        var first = PlexCredential.NewRevision();
        var second = PlexCredential.NewRevision();

        Assert.That(first, Is.Not.EqualTo(second));
        Assert.That(first, Has.Length.EqualTo(32));
        Assert.That(Guid.TryParseExact(first, "N", out _), Is.True);
    }

    /// <summary>
    /// A revision survives a round trip through the credential store's own four-field shape, which
    /// is what lets an unchanged token keep its grant.
    /// </summary>
    [Test]
    public void AKeptConfigurationKeepsItsRevision()
    {
        var original = Token("http://host:32400");
        var kept = original with { };

        Assert.That(kept.Revision, Is.EqualTo(original.Revision));
    }

    [Test]
    public void AnIncompleteConfigurationIsNotUsable()
    {
        Assert.That(new PlexCredential(string.Empty, "http://h/", "m", "r").IsUsable, Is.False);
        Assert.That(new PlexCredential("t", string.Empty, "m", "r").IsUsable, Is.False);
        Assert.That(new PlexCredential("t", "http://h/", "m", string.Empty).IsUsable, Is.False);
    }

    /// <summary>
    /// The machine identifier is an opaque string, so the shape rule refuses only what could break
    /// the store - not what a server this app has never met might legitimately answer.
    /// </summary>
    [TestCase("c997cf82c4158cb986ccc0e8f829a6f5d5086a63", true)]
    [TestCase("0123456789abcdef0123456789abcdef", true)]
    [TestCase("some-opaque_value", true)]
    [TestCase("", false)]
    [TestCase("has space", false)]
    [TestCase("has/slash", false)]
    [TestCase("has\\backslash", false)]
    public void MachineIdentifiersArePrintableAndBounded(string value, bool expected) =>
        Assert.That(PlexCredential.IsMachineIdentifier(value), Is.EqualTo(expected));

    [Test]
    public void AnOverlongMachineIdentifierIsRefused() =>
        Assert.That(
            PlexCredential.IsMachineIdentifier(new string('a', PlexCredential.MaxMachineIdLength + 1)),
            Is.False);
}
