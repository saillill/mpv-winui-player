using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The rules for a Plex Media Server address, and the one thing that makes them Plex's own: the
/// API sits at the server's Base URL rather than under a product segment.
/// </summary>
[TestFixture]
public sealed class PlexServerUriTests
{
    [Test]
    public void APlainServerAddressIsAccepted()
    {
        Assert.That(
            PlexServerUri.TryNormalize("http://192.168.1.10:32400", out var server, out var reason),
            Is.True);

        Assert.That(reason, Is.EqualTo(RemoteRootParse.Accepted));
        Assert.That(server!.Authority, Is.EqualTo("http://192.168.1.10:32400"));
        Assert.That(server.BaseUrlPath, Is.EqualTo("/"));
    }

    /// <summary>
    /// A default port is folded, so one server has one canonical spelling. This is what keeps a
    /// credential filed under one string from being offered against another.
    /// </summary>
    [TestCase("https://host:443/plex", "https://host/plex/")]
    [TestCase("https://host/plex", "https://host/plex/")]
    [TestCase("https://host/plex/", "https://host/plex/")]
    [TestCase("HTTPS://Host/Plex/", "https://host/Plex/")]
    public void TheCanonicalFormIsOneSpellingPerServer(string typed, string canonical)
    {
        Assert.That(PlexServerUri.TryNormalize(typed, out var server, out _), Is.True);
        Assert.That(server!.CanonicalPath, Is.EqualTo(canonical));
    }

    /// <summary>
    /// The shared normaliser's refusals apply unchanged, and each one is a real hazard rather than
    /// a strictness preference.
    /// </summary>
    /// <remarks>
    /// The query case is Plex's sharpest: the support article's own examples put
    /// <c>X-Plex-Token</c> in the URL, so this is the shape a person actually pastes - and it is a
    /// live credential that must not land in the configuration file.
    ///
    /// <para>The reason is asserted by NAME rather than as the enum value because
    /// <c>RemoteRootParse</c> is internal to the app assembly and a public test method cannot take
    /// it as a parameter (NUnit's analyzer refuses a non-public test). Naming the member keeps the
    /// assertion exact: a different refusal fails the test.</para>
    /// </remarks>
    [TestCase("http://host:32400/?X-Plex-Token=abc", "Query")]
    [TestCase("http://user:pass@host:32400/", "UserInfo")]
    [TestCase("http://host:32400/#frag", "Fragment")]
    [TestCase("ftp://host:32400/", "NotHttp")]
    [TestCase("http://host:32400/a/../b/", "AmbiguousPath")]
    [TestCase("", "Empty")]
    public void UnusableAddressesAreRefusedForTheirOwnReason(string typed, string expected)
    {
        Assert.That(PlexServerUri.TryNormalize(typed, out var server, out var reason), Is.False);
        Assert.That(server, Is.Null);
        Assert.That(reason.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// A route is composed onto the Base URL, and PMS adds no product segment of its own.
    /// </summary>
    [Test]
    public void ARouteIsTheBaseUrlPlusThePath()
    {
        Assert.That(PlexServerUri.TryNormalize("http://host:32400", out var atRoot, out _), Is.True);
        Assert.That(
            atRoot!.Route("library/sections").AbsoluteUri,
            Is.EqualTo("http://host:32400/library/sections"));

        Assert.That(PlexServerUri.TryNormalize("https://host/plex", out var underPath, out _), Is.True);
        Assert.That(
            underPath!.Route("library/sections").AbsoluteUri,
            Is.EqualTo("https://host/plex/library/sections"));
    }

    /// <summary>
    /// A route that would leave the server is refused rather than repaired: a leading slash, a
    /// scheme, or a dot segment all name something this source did not configure.
    /// </summary>
    [TestCase("/library/sections")]
    [TestCase("http://other/library/sections")]
    [TestCase("./library")]
    [TestCase("../library")]
    [TestCase("library/../sections")]
    public void ARouteThatLeavesTheServerIsRefused(string route)
    {
        Assert.That(PlexServerUri.TryNormalize("http://host:32400", out var server, out _), Is.True);

        Assert.Throws<ArgumentException>(() => server!.Route(route));
    }

    /// <summary>
    /// The path comparison is case-SENSITIVE and on the segment boundary: two Base URLs that
    /// differ only in case are two deployments behind a case-sensitive proxy, and <c>/plex/</c>
    /// must not claim <c>/plexextra/</c>.
    /// </summary>
    [Test]
    public void TheBaseUrlPrefixIsCaseSensitiveAndBoundaryAware()
    {
        Assert.That(PlexServerUri.TryNormalize("https://host/plex", out var server, out _), Is.True);

        Assert.That(server!.Contains(new Uri("https://host/plex/library/sections")), Is.True);
        Assert.That(server.Contains(new Uri("https://host/plexextra/library")), Is.False);
        Assert.That(server.Contains(new Uri("https://host/Plex/library/sections")), Is.False);
        Assert.That(server.Contains(new Uri("https://other/plex/library/sections")), Is.False);
        Assert.That(server.Contains(new Uri("http://host/plex/library/sections")), Is.False);
    }

    /// <summary>
    /// <b>An IPv6 literal keeps its brackets.</b> Measured on this runtime: <c>[uri]</c> of
    /// <c>http://[::1]:32400/</c> reports <c>IdnHost</c> = <c>::1</c> and <c>Host</c> =
    /// <c>[::1]</c>, so an authority assembled from <c>IdnHost</c> and a port produced
    /// <c>http://::1:32400</c> - which is not an address at all. It is what would have been
    /// written to the source file, filed as the credential's identity and printed in the window.
    /// </summary>
    [TestCase("http://[::1]:32400", "http://[::1]:32400", "/")]
    [TestCase("https://[::1]:32400/plex", "https://[::1]:32400", "/plex/")]
    [TestCase("http://[2001:db8::1]", "http://[2001:db8::1]", "/")]
    [TestCase("https://[2001:DB8::1]/plex/", "https://[2001:db8::1]", "/plex/")]
    public void AnIpv6AddressKeepsItsBrackets(string typed, string authority, string baseUrlPath)
    {
        Assert.That(PlexServerUri.TryNormalize(typed, out var server, out var reason), Is.True);
        Assert.That(reason, Is.EqualTo(RemoteRootParse.Accepted));

        Assert.That(server!.Authority, Is.EqualTo(authority));
        Assert.That(server.Authority, Does.StartWith(server.Uri.Scheme + "://["));

        // The canonical spelling and the parsed round trip agree: what is stored parses back to
        // the same origin, which is what keeps the credential identity and the stored root from
        // being two different servers.
        Assert.That(Uri.TryCreate(server.CanonicalPath, UriKind.Absolute, out var round), Is.True);
        Assert.That(round!.HostNameType, Is.EqualTo(UriHostNameType.IPv6));
        Assert.That(server.IsSameOrigin(round), Is.True);
        Assert.That(round.IdnHost, Is.EqualTo(server.Uri.IdnHost));
        Assert.That(server.BaseUrlPath, Is.EqualTo(baseUrlPath));
    }

    /// <summary>
    /// A link-local address carrying a zone is spelled exactly as the person typed it, and the
    /// canonical form is STABLE under a round trip through the normaliser - which is the property
    /// that matters, because the stored root is what the credential identity is composed from.
    /// </summary>
    [Test]
    public void AnAddressWithAZoneIdRoundTripsStably()
    {
        Assert.That(PlexServerUri.TryNormalize("http://[fe80::1%25eth0]:32400/", out var first, out _), Is.True);
        Assert.That(first!.Authority, Does.StartWith("http://[fe80::1"));

        Assert.That(PlexServerUri.TryNormalize(first.CanonicalPath, out var again, out _), Is.True);
        Assert.That(again!.CanonicalPath, Is.EqualTo(first.CanonicalPath));
        Assert.That(again.Authority, Is.EqualTo(first.Authority));
    }

    /// <summary>
    /// An IPv6 server composes routes, contains its own parts and refuses another origin - the
    /// same three questions an IPv4 or named server answers, so the bracketed spelling is not a
    /// second code path.
    /// </summary>
    [Test]
    public void AnIpv6ServerComposesAndContainsItsOwnRoutes()
    {
        Assert.That(PlexServerUri.TryNormalize("http://[::1]:32400", out var server, out _), Is.True);

        Assert.That(
            server!.Route("library/sections").AbsoluteUri,
            Is.EqualTo("http://[::1]:32400/library/sections"));

        Assert.That(server.Contains(new Uri("http://[::1]:32400/library/parts/1/a.mkv")), Is.True);
        Assert.That(server.Contains(new Uri("http://[::2]:32400/library/parts/1/a.mkv")), Is.False);
        Assert.That(server.Contains(new Uri("http://127.0.0.1:32400/library/parts/1/a.mkv")), Is.False);
        Assert.That(server.Contains(new Uri("https://[::1]:32400/library/parts/1/a.mkv")), Is.False);
    }

    /// <summary>
    /// <b>The IDN rule survives the change.</b> A unicode name still folds to one punycode
    /// spelling, so <c>bücher.example</c> and <c>xn--bcher-kva.example</c> are one server rather
    /// than two - and the brackets are added for IPv6 only.
    /// </summary>
    [Test]
    public void AUnicodeNameStillFoldsToItsIdnSpelling()
    {
        Assert.That(PlexServerUri.TryNormalize("https://Bücher.example/plex", out var unicode, out _), Is.True);
        Assert.That(PlexServerUri.TryNormalize("https://xn--bcher-kva.example/plex", out var punycode, out _), Is.True);

        Assert.That(unicode!.Authority, Is.EqualTo("https://xn--bcher-kva.example"));
        Assert.That(unicode.CanonicalPath, Is.EqualTo(punycode!.CanonicalPath));
        Assert.That(unicode.Authority, Does.Not.StartWith("https://["));

        // And a default port is still folded, so one server keeps one spelling.
        Assert.That(PlexServerUri.TryNormalize("https://[::1]/plex", out var noPort, out _), Is.True);
        Assert.That(PlexServerUri.TryNormalize("https://[::1]:443/plex", out var withPort, out _), Is.True);
        Assert.That(noPort!.CanonicalPath, Is.EqualTo(withPort!.CanonicalPath));
    }

    /// <summary>
    /// A PMS address is not an Emby address and not a Jellyfin one: the three compose different
    /// routes from the same string, which is why each has its own type.
    /// </summary>
    [Test]
    public void PlexDoesNotInheritEmbysApiSegment()
    {
        Assert.That(EmbyServerUri.TryNormalize("http://host:8096", out var emby, out _), Is.True);
        Assert.That(PlexServerUri.TryNormalize("http://host:8096", out var plex, out _), Is.True);

        Assert.That(emby!.Route("library/sections").AbsolutePath, Is.EqualTo("/emby/library/sections"));
        Assert.That(plex!.Route("library/sections").AbsolutePath, Is.EqualTo("/library/sections"));
    }
}
