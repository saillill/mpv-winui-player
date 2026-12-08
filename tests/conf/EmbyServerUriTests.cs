using System;
using NUnit.Framework;
using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The Emby server address: what is refused, and the one thing that makes it different from a
/// Jellyfin address.
///
/// <para><b>Why the address gets its own fixture.</b> Every route this client composes is
/// relative to the API root, and the API root is derived here. A mistake in this file is not a
/// wrong caption - it is a client that answers 404 for a server that is up, and 404 is the one
/// status a browser cannot tell from "this library is empty".</para>
/// </summary>
[TestFixture]
public class EmbyServerUriTests
{
    private static EmbyServer Normalize(string text)
    {
        Assert.That(EmbyServerUri.TryNormalize(text, out var server, out var reason), Is.True,
            $"refused as {reason}");

        return server!;
    }

    /// <summary>
    /// The one rule that makes Emby Emby: the API is not at the address, it is under
    /// <c>/emby/</c> beneath it.
    /// </summary>
    [Test]
    public void TheApiRootIsUnderTheEmbySegment()
    {
        var server = Normalize("http://192.168.1.10:8096");

        Assert.That(server.BaseUrlPath, Is.EqualTo("/"));
        Assert.That(server.ApiRootPath, Is.EqualTo("/emby/"));
        Assert.That(
            server.Route("Users/AuthenticateByName").AbsoluteUri,
            Is.EqualTo("http://192.168.1.10:8096/emby/Users/AuthenticateByName"));
    }

    /// <summary>
    /// A reverse proxy prefix is part of the address and is kept, so the API root is the prefix
    /// plus the segment. Folding it away would send every request to the wrong deployment.
    /// </summary>
    [Test]
    public void ABaseUrlSubPathIsKeptAndTheSegmentGoesAfterIt()
    {
        var server = Normalize("https://host/media");

        Assert.That(server.BaseUrlPath, Is.EqualTo("/media/"));
        Assert.That(server.ApiRootPath, Is.EqualTo("/media/emby/"));
        Assert.That(
            server.Route("Users/abc/Views").AbsoluteUri,
            Is.EqualTo("https://host/media/emby/Users/abc/Views"));
    }

    /// <summary>
    /// Emby's own documentation gives the API as <c>http://host:port/emby/{apipath}</c>, so a
    /// person copying from it arrives with the segment already in the field. Folding it is what
    /// makes the two spellings ONE source rather than two.
    /// </summary>
    [Test]
    public void APastedApiAddressIsFoldedToTheSameServer()
    {
        var bare = Normalize("http://host:8096");
        var pasted = Normalize("http://host:8096/emby");
        var pastedWithSlash = Normalize("http://host:8096/emby/");

        Assert.That(pasted.Uri.AbsoluteUri, Is.EqualTo(bare.Uri.AbsoluteUri));
        Assert.That(pastedWithSlash.Uri.AbsoluteUri, Is.EqualTo(bare.Uri.AbsoluteUri));
        Assert.That(pasted.ApiRootPath, Is.EqualTo("/emby/"));
    }

    [Test]
    public void APastedApiAddressUnderASubPathIsFoldedToo()
    {
        var server = Normalize("https://host/media/emby");

        Assert.That(server.BaseUrlPath, Is.EqualTo("/media/"));
        Assert.That(server.ApiRootPath, Is.EqualTo("/media/emby/"));
    }

    /// <summary>
    /// Only a WHOLE trailing segment is folded: a proxy prefix that merely starts with the
    /// letters is a prefix somebody configured, and folding it would break their deployment.
    /// </summary>
    [Test]
    public void APrefixThatMerelyResemblesTheSegmentIsNotFolded()
    {
        var server = Normalize("https://host/embyserver");

        Assert.That(server.BaseUrlPath, Is.EqualTo("/embyserver/"));
        Assert.That(server.ApiRootPath, Is.EqualTo("/embyserver/emby/"));
    }

    /// <summary>
    /// The refusals the Jellyfin address already states, and why each one is a real hazard
    /// rather than a strictness preference: a credential in the address is a credential in the
    /// config file, and a fragment is never sent.
    ///
    /// <para>The expected reason is compared by NAME rather than by value because
    /// <see cref="RemoteRootParse"/> is internal to the app assembly, and a public test method
    /// cannot take an internal type as a parameter.</para>
    /// </summary>
    [TestCase("", "Empty")]
    [TestCase("   ", "Empty")]
    [TestCase("not a url", "NotHttp")]
    [TestCase("ftp://host/", "NotHttp")]
    [TestCase(@"\\nas\media", "NotHttp")]
    [TestCase("http://user:pass@host:8096/", "UserInfo")]
    [TestCase("http://host:8096/emby?api_key=abc", "Query")]
    [TestCase("http://host:8096/emby#x", "Fragment")]
    [TestCase("http://host:8096/a/../b", "AmbiguousPath")]
    [TestCase("http://host:8096/a//b", "AmbiguousPath")]
    public void RefusesWhatTheSharedRulesRefuse(string text, string expected)
    {
        Assert.That(EmbyServerUri.TryNormalize(text, out var server, out var reason), Is.False);
        Assert.That(server, Is.Null);
        Assert.That(reason.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// <c>Contains</c> is what refuses a URL that a response talked this app into composing, so
    /// it has to be exact on the origin, exact-case on the path, and segment-bounded.
    /// </summary>
    [Test]
    public void ContainsIsExactOnTheOriginAndSegmentBoundedOnThePath()
    {
        var server = Normalize("https://host/media");

        Assert.That(server.Contains(new Uri("https://host/media/emby/Users/x/Views")), Is.True);

        Assert.That(server.Contains(new Uri("https://other/media/emby/Users/x/Views")), Is.False,
            "another host is another server");
        Assert.That(server.Contains(new Uri("https://host:8443/media/emby/x")), Is.False,
            "another port is another server");
        Assert.That(server.Contains(new Uri("http://host/media/emby/x")), Is.False,
            "another scheme is another server");
        Assert.That(server.Contains(new Uri("https://host/Media/emby/x")), Is.False,
            "an HTTP path is case-sensitive");
        Assert.That(server.Contains(new Uri("https://host/mediaX/emby/x")), Is.False,
            "the prefix is segment-bounded");
        Assert.That(server.Contains(new Uri("https://host/media/other/x")), Is.False,
            "a route outside the API root is not this server's");
        Assert.That(server.Contains(null), Is.False);
    }

    /// <summary>
    /// A route is concatenated onto the API root, never resolved against it: a route beginning
    /// with <c>/</c> would replace the whole prefix and reach somewhere the source never named.
    /// </summary>
    [TestCase("")]
    [TestCase("/Users/x")]
    [TestCase("https://elsewhere/Users/x")]
    public void RefusesARouteThatCouldEscapeTheApiRoot(string route)
    {
        var server = Normalize("https://host/media");

        Assert.Throws<ArgumentException>(() => server.Route(route));
    }

    /// <summary>
    /// <b>The site root, both with and without the pasted API segment, canonicalises to one
    /// address with a single slash.</b>
    ///
    /// <para>The first implementation composed <c>/</c> + <c>/</c> for <c>https://host/emby/</c>
    /// and produced a stored root of <c>http://host//</c>. Every route then began
    /// <c>http://host//emby/…</c>, which is not merely ugly: resolution against a doubled
    /// separator is where a client ends up on a different host or path. The assertion is on the
    /// WHOLE spelling - authority, path and all - because that string is what the source file
    /// stores, what a credential is filed under, and what is printed in the UI.</para>
    /// </summary>
    [TestCase("http://host:8096")]
    [TestCase("http://host:8096/")]
    [TestCase("http://host:8096/emby")]
    [TestCase("http://host:8096/emby/")]
    public void TheSiteRootHasExactlyOneSpelling(string text)
    {
        var server = Normalize(text);

        Assert.That(server.BaseUrlPath, Is.EqualTo("/"));
        Assert.That(server.ApiRootPath, Is.EqualTo("/emby/"));
        Assert.That(server.Uri.AbsoluteUri, Is.EqualTo("http://host:8096/"));
        Assert.That(server.CanonicalPath, Is.EqualTo("http://host:8096/"));
        Assert.That(server.ToString(), Is.EqualTo("http://host:8096/"),
            "ToString is what a persisted root and a printed address are");
        Assert.That(server.Uri.AbsoluteUri, Does.Not.Contain("//emby"), "no doubled separator");
    }

    /// <summary>
    /// The proxy sub-path, in the same four spellings. The canonical text is the ONE value the
    /// root, the credential identity and `ToString` all use.
    /// </summary>
    [TestCase("https://host/media", "/media/")]
    [TestCase("https://host/media/", "/media/")]
    [TestCase("https://host/media/emby", "/media/")]
    [TestCase("https://host/media/emby/", "/media/")]
    public void AProxySubPathHasOneSpellingToo(string text, string expectedPath)
    {
        var server = Normalize(text);

        Assert.That(server.BaseUrlPath, Is.EqualTo(expectedPath));
        Assert.That(server.ApiRootPath, Is.EqualTo(expectedPath + "emby/"));
        Assert.That(server.Uri.AbsoluteUri, Is.EqualTo("https://host" + expectedPath));
        Assert.That(server.CanonicalPath, Is.EqualTo("https://host" + expectedPath));
        Assert.That(server.ToString(), Is.EqualTo("https://host" + expectedPath));
    }

    /// <summary>
    /// The stored root, the credential identity and `ToString` are ONE expression, so they cannot
    /// drift apart. This is the invariant the fix exists for: a persisted root that disagrees with
    /// the identity a token is filed under is a session orphaned by every re-save.
    /// </summary>
    [TestCase("http://host:8096")]
    [TestCase("https://host/media")]
    [TestCase("https://host:8920/Media")]
    [TestCase("https://host:443/")]
    public void TheStoredRootIsTheCredentialIdentity(string text)
    {
        var server = Normalize(text);

        Assert.That(server.ToString(), Is.EqualTo(EmbyCredential.IdentityOf(server)));
        Assert.That(server.Uri.AbsoluteUri, Is.EqualTo(EmbyCredential.IdentityOf(server)));
    }

    /// <summary>
    /// A Base URL path keeps its case: two deployments behind a case-sensitive proxy are two
    /// servers, and the canonical form must not fold one into the other.
    /// </summary>
    [Test]
    public void APathKeepsItsCase()
    {
        Assert.That(Normalize("https://host/Media").CanonicalPath, Is.EqualTo("https://host/Media/"));
        Assert.That(Normalize("https://HOST/Media").CanonicalPath, Is.EqualTo("https://host/Media/"),
            "the host folds, the path does not");
        Assert.That(
            Normalize("https://host/Media").CanonicalPath,
            Is.Not.EqualTo(Normalize("https://host/media").CanonicalPath));
    }

    /// <summary>
    /// <b>A route can never leave the API root.</b> Composition is a concatenation, and the
    /// result is checked: this is the assertion that a route carrying an escape cannot be returned
    /// as a URL at all, rather than being noticed by the caller later.
    /// </summary>
    [TestCase("..")]
    [TestCase("../Users")]
    [TestCase("./Users")]
    [TestCase("Users/../../System/Info")]
    public void RefusesARouteThatWouldLeaveTheApiRoot(string route)
    {
        var server = Normalize("https://host/media");

        Assert.Throws<ArgumentException>(() => server.Route(route));
    }

    /// <summary>
    /// The identity a credential is filed under includes the Base URL path, which is the one
    /// thing the Jellyfin authority does not carry - and the reason an Emby token can never be
    /// offered to a second deployment on the same host.
    /// </summary>
    [Test]
    public void TheCredentialIdentityIncludesTheBaseUrlPath()
    {
        var atRoot = Normalize("https://host:8920");
        var underPath = Normalize("https://host:8920/media");

        Assert.That(EmbyCredential.IdentityOf(atRoot), Is.EqualTo("https://host:8920/"));
        Assert.That(EmbyCredential.IdentityOf(underPath), Is.EqualTo("https://host:8920/media/"));
        Assert.That(EmbyCredential.IdentityOf(atRoot), Is.Not.EqualTo(EmbyCredential.IdentityOf(underPath)));

        // The two spellings of one address produce one identity, so a re-save cannot orphan a
        // stored session.
        Assert.That(
            EmbyCredential.IdentityOf(Normalize("https://host:8920/emby/")),
            Is.EqualTo(EmbyCredential.IdentityOf(atRoot)));
    }
}
