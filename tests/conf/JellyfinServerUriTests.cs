using System;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Jellyfin server address contract: what is accepted, what is refused, and what the
/// canonical form is.
///
/// <para>Every case here came from a hazard the data contract names - a credential in the
/// address, an ambiguous Base URL, a fragment, a query that carries a copied token - or
/// from a rule that had to differ from the WebDAV one to be correct (a Base URL sub-path
/// is part of the server, not a collection inside it).</para>
/// </summary>
[TestFixture]
public class JellyfinServerUriTests
{
    [TestCase("http://127.0.0.1:8096/", "http://127.0.0.1:8096/")]
    [TestCase("http://127.0.0.1:8096", "http://127.0.0.1:8096/")]
    // A Base URL sub-path is preserved exactly: it is part of the address, and folding it
    // away would send every request to a 404 and call the server unreachable.
    [TestCase("https://host/jellyfin", "https://host/jellyfin/")]
    [TestCase("https://host/jellyfin/", "https://host/jellyfin/")]
    [TestCase("https://host/a/b/c", "https://host/a/b/c/")]
    // Case and scheme are folded by Uri, which is the one place that knows the rules.
    [TestCase("HTTP://127.0.0.1:8096/", "http://127.0.0.1:8096/")]
    [TestCase("http://LOCALHOST:8096/", "http://localhost:8096/")]
    // A default port is folded away, so one server has one spelling.
    [TestCase("https://nas.example.net:443/", "https://nas.example.net/")]
    [TestCase("http://nas.example.net:80/", "http://nas.example.net/")]
    public void AcceptsAndCanonicalisesServerAddresses(string input, string expected)
    {
        Assert.That(JellyfinServerUri.TryNormalize(input, out var server, out var reason), Is.True,
            $"{input} should be accepted (refused as {reason})");
        Assert.That(server!.Uri.AbsoluteUri, Is.EqualTo(expected));
    }

    /// <summary>Percent-escapes survive, because a reverse proxy path may carry them.</summary>
    [TestCase("https://host/jelly%20fin/", "https://host/jelly%20fin/")]
    [TestCase("https://host/%E4%B8%AD%E6%96%87/", "https://host/%E4%B8%AD%E6%96%87/")]
    public void PreservesEscapesInTheBaseUrl(string input, string expected)
    {
        Assert.That(JellyfinServerUri.TryNormalize(input, out var server, out _), Is.True);
        Assert.That(server!.Uri.AbsoluteUri, Is.EqualTo(expected));
    }

    /// <summary>
    /// Each refusal reason is a different sentence in the manager, so each is asserted by
    /// name rather than by "it failed": a person told to check their network for a routing
    /// mistake has been sent to the wrong place.
    /// </summary>
    [TestCase(null, "Empty")]
    [TestCase("", "Empty")]
    [TestCase("   ", "Empty")]
    // A share path is not a server address, and accepting it would try to open a UNC path
    // as an HTTP route.
    [TestCase(@"\\nas\media", "NotHttp")]
    [TestCase(@"C:\media", "NotHttp")]
    [TestCase("ftp://host/", "NotHttp")]
    [TestCase("file:///c:/media", "NotHttp")]
    // A credential in the address would be a credential in the JSON file, the log and the
    // window title. The session lives in the credential store; the address must not be a
    // second, worse copy.
    [TestCase("https://user:pass@host/", "UserInfo")]
    [TestCase("https://user@host/", "UserInfo")]
    // Never sent, so a fragment silently names a different server than the one typed.
    [TestCase("https://host/jellyfin#frag", "Fragment")]
    // A query on a server address is usually a copied API URL with a token still in it.
    [TestCase("https://host/?api_key=abc", "Query")]
    [TestCase("https://host/jellyfin?api_key=abc", "Query")]
    // Two layers may resolve these differently, and a Base URL that two layers resolve
    // differently reaches the wrong route.
    [TestCase("https://host/a/../b/", "AmbiguousPath")]
    [TestCase("https://host/./b/", "AmbiguousPath")]
    [TestCase("https://host/a//b/", "AmbiguousPath")]
    public void RefusesUnusableAddresses(string? input, string expected)
    {
        Assert.That(JellyfinServerUri.TryNormalize(input, out var server, out var reason), Is.False);
        Assert.That(reason.ToString(), Is.EqualTo(expected));
        Assert.That(server, Is.Null);
    }

    /// <summary>
    /// A route is composed by concatenation under the Base URL, never by resolving an
    /// absolute path - that is the shape that silently escapes a sub-path deployment.
    /// </summary>
    [Test]
    public void ComposesRoutesUnderTheBaseUrl()
    {
        Assert.That(JellyfinServerUri.TryNormalize("https://host/jellyfin", out var server, out _), Is.True);

        Assert.That(
            server!.Route("Users/AuthenticateByName").AbsoluteUri,
            Is.EqualTo("https://host/jellyfin/Users/AuthenticateByName"));

        Assert.That(
            server.Route("Items?parentId=abc").AbsoluteUri,
            Is.EqualTo("https://host/jellyfin/Items?parentId=abc"));
    }

    /// <summary>A route that begins with a slash would replace the Base URL. Refused.</summary>
    [TestCase("/Users/Me")]
    [TestCase("https://elsewhere/Users/Me")]
    public void RefusesRoutesThatWouldLeaveTheBaseUrl(string route)
    {
        Assert.That(JellyfinServerUri.TryNormalize("https://host/jellyfin", out var server, out _), Is.True);

        Assert.Throws<ArgumentException>(() => server!.Route(route));
    }

    /// <summary>
    /// Containment: same origin, and the path must start with the Base URL on a segment
    /// boundary. This is what stops a composed URL from leaving the configured server.
    /// </summary>
    [Test]
    public void ContainsOnlyUrlsUnderItsOwnBaseUrl()
    {
        Assert.That(JellyfinServerUri.TryNormalize("https://host/jellyfin", out var server, out _), Is.True);

        Assert.That(server!.Contains(new Uri("https://host/jellyfin/Videos/abc/stream")), Is.True,
            "a route under the Base URL is inside");

        Assert.That(server.Contains(new Uri("https://host/jellyfinx/Videos/abc/stream")), Is.False,
            "a sibling path that merely starts with the same letters is not inside");

        Assert.That(server.Contains(new Uri("https://host/other/jellyfin/")), Is.False,
            "the Base URL is a prefix of the path, not a substring");

        Assert.That(server.Contains(new Uri("https://elsewhere/jellyfin/")), Is.False,
            "another host is another server");

        Assert.That(server.Contains(new Uri("http://host/jellyfin/")), Is.False,
            "another scheme is another origin");

        Assert.That(server.Contains(new Uri("https://host:8443/jellyfin/")), Is.False,
            "another port is another origin");
    }

    /// <summary>
    /// The path comparison is case-SENSITIVE: a case-sensitive proxy would serve
    /// <c>/Jellyfin</c> and <c>/jellyfin</c> as two deployments, and folding them would
    /// send one source's request to the other's routes.
    /// </summary>
    [Test]
    public void PathCaseMattersButHostCaseDoesNot()
    {
        Assert.That(JellyfinServerUri.TryNormalize("https://host/jellyfin/", out var server, out _), Is.True);

        Assert.That(server!.Contains(new Uri("https://host/Jellyfin/Items")), Is.False,
            "a different case in the Base URL is a different path");

        Assert.That(server.Contains(new Uri("https://HOST/jellyfin/Items")), Is.True,
            "DNS is case-insensitive, so the host is folded");
    }

    /// <summary>An address with no path is the server's root, and that is a valid Base URL.</summary>
    [Test]
    public void TheServerRootIsAPathOfOneSlash()
    {
        Assert.That(JellyfinServerUri.TryNormalize("https://host", out var server, out _), Is.True);

        Assert.That(server!.BaseUrlPath, Is.EqualTo("/"));
        Assert.That(server.Contains(new Uri("https://host/Items")), Is.True);
    }

    /// <summary>
    /// A long but legal address is accepted; a longer one is refused rather than carried
    /// into a request line.
    /// </summary>
    [Test]
    public void RefusesAnAddressLongerThanTheLimit()
    {
        var segment = new string('a', 200);

        var longButLegal = "https://host/" + segment;
        var tooLong = "https://host/" + new string('b', JellyfinServerUri.MaxLength);

        Assert.That(JellyfinServerUri.TryNormalize(longButLegal, out _, out _), Is.True);
        Assert.That(JellyfinServerUri.TryNormalize(tooLong, out _, out _), Is.False);
    }
}
