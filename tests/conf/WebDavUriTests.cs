using System;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The WebDAV root contract: what is accepted, what is refused, and what the
/// canonical form is.
///
/// <para>Every case here came from a hazard the task names - a credential in the
/// address, an ambiguous root, a fragment - or from a rule that had to differ from
/// the SMB one to be correct (case in a path).</para>
/// </summary>
[TestFixture]
public class WebDavUriTests
{
    [TestCase("http://127.0.0.1:8099/", "http://127.0.0.1:8099/")]
    [TestCase("http://127.0.0.1:8099", "http://127.0.0.1:8099/")]
    [TestCase("http://127.0.0.1:8099/dav", "http://127.0.0.1:8099/dav/")]
    [TestCase("http://127.0.0.1:8099/dav/", "http://127.0.0.1:8099/dav/")]
    [TestCase("HTTP://127.0.0.1:8099/dav/", "http://127.0.0.1:8099/dav/")]
    [TestCase("http://LOCALHOST:8099/dav/", "http://localhost:8099/dav/")]
    [TestCase("https://nas.example.net:5006/media/music/", "https://nas.example.net:5006/media/music/")]
    // The default port is folded away, so one collection has one spelling.
    [TestCase("https://nas.example.net:443/media/", "https://nas.example.net/media/")]
    [TestCase("http://nas.example.net:80/Media/", "http://nas.example.net/Media/")]
    public void AcceptsAndCanonicalisesCollectionRoots(string input, string expected)
    {
        Assert.That(WebDavUri.TryNormalize(input, out var root, out var reason), Is.True,
            $"{input} should be accepted (refused as {reason})");
        Assert.That(root!.Uri.AbsoluteUri, Is.EqualTo(expected));
    }

    /// <summary>
    /// The path keeps what identifies it: percent-escapes, and the case of every
    /// segment.
    /// </summary>
    [TestCase("http://host/dav/a%20b/", "http://host/dav/a%20b/")]
    [TestCase("http://host/dav/%E4%B8%AD%E6%96%87/", "http://host/dav/%E4%B8%AD%E6%96%87/")]
    [TestCase("http://host/dav/Media/", "http://host/dav/Media/")]
    [TestCase("http://host/dav/media/", "http://host/dav/media/")]
    [TestCase("http://host/dav/a%2Fb/", "http://host/dav/a%2Fb/")]
    public void PreservesEncodingAndCase(string input, string expected)
    {
        Assert.That(WebDavUri.TryNormalize(input, out var root, out _), Is.True);
        Assert.That(root!.Uri.AbsoluteUri, Is.EqualTo(expected));
    }

    [TestCase(null, "Empty")]
    [TestCase("", "Empty")]
    [TestCase("   ", "Empty")]
    [TestCase(@"\\nas\media", "NotHttp")]
    [TestCase("smb://nas/media", "NotHttp")]
    [TestCase("ftp://nas/media/", "NotHttp")]
    [TestCase("file:///C:/media/", "NotHttp")]
    [TestCase("http://user:secret@nas/dav/", "UserInfo")]
    [TestCase("https://user@nas/dav/", "UserInfo")]
    [TestCase("http://nas/dav/#top", "Fragment")]
    [TestCase("http://nas/dav/?list", "Query")]
    [TestCase("http://nas/dav/a/../b/", "AmbiguousPath")]
    [TestCase("http://nas/dav/./a/", "AmbiguousPath")]
    [TestCase("http://nas/dav//a/", "AmbiguousPath")]
    public void RefusesRootsItCannotHandleReliably(string? input, string expected)
    {
        // The reason is named by its member rather than taken as a parameter: the enum
        // is internal to the app assembly, and a public test method cannot take one as
        // an argument. Reading it back by name keeps a renamed member a failure here.
        Assert.That(WebDavUri.TryNormalize(input, out var root, out var reason), Is.False,
            $"{input} must be refused");
        Assert.That(root, Is.Null);
        Assert.That(reason.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// Every refusal above carries the reason the dialog needs, so the message can be
    /// about the field the person has to change.
    /// </summary>
    [Test]
    public void EveryRefusalNamesAReason()
    {
        Assert.That(WebDavUri.TryNormalize("http://user:p@host/dav/", out _, out var reason), Is.False);
        Assert.That(reason, Is.Not.EqualTo(RemoteRootParse.Empty));
        Assert.That(reason, Is.EqualTo(RemoteRootParse.UserInfo));
    }

    /// <summary>
    /// The four members the dialog switches on, asserted by value: a renumbering would
    /// silently change which message a refusal shows.
    /// </summary>
    [Test]
    public void TheRefusalReasonsHaveStableValues()
    {
        Assert.That((int)RemoteRootParse.Accepted, Is.EqualTo(0));
        Assert.That((int)RemoteRootParse.Empty, Is.EqualTo(1));
        Assert.That((int)RemoteRootParse.NotHttp, Is.EqualTo(2));
        Assert.That((int)RemoteRootParse.UserInfo, Is.EqualTo(3));
        Assert.That((int)RemoteRootParse.Query, Is.EqualTo(4));
        Assert.That((int)RemoteRootParse.Fragment, Is.EqualTo(5));
        Assert.That((int)RemoteRootParse.AmbiguousPath, Is.EqualTo(6));
        Assert.That((int)RemoteRootParse.BadHost, Is.EqualTo(7));
    }

    [Test]
    public void IsUnderRootComparesOnTheSegmentBoundaryAndCaseSensitively()
    {
        Assert.That(WebDavUri.TryNormalize("http://host/dav/media/", out var root, out _), Is.True);

        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/media/"), Is.True, "the root itself");
        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/media/a.mp4"), Is.True, "a child");
        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/media/sub/a.mp4"), Is.True, "a grandchild");

        // A slash boundary, not a string prefix: media2 is a sibling.
        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/media2/a.mp4"), Is.False);
        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/"), Is.False, "the parent");
        Assert.That(WebDavUri.IsUnderRoot(root!, "/other/media/a.mp4"), Is.False);

        // Case matters: an HTTP server may name both of these, and they are two
        // collections.
        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav/Media/a.mp4"), Is.False);
    }

    [Test]
    public void ACollectionWithoutItsTrailingSlashIsStillTheRoot()
    {
        Assert.That(WebDavUri.TryNormalize("http://host/dav/", out var root, out _), Is.True);

        Assert.That(WebDavUri.IsUnderRoot(root!, "/dav"), Is.True);
    }

    [Test]
    public void ResolveAcceptsAllThreeHrefShapes()
    {
        Assert.That(WebDavUri.TryNormalize("http://host:8099/dav/", out var root, out _), Is.True);

        Assert.That(WebDavUri.TryResolve(root!, "/dav/a.mp4", out var path, out var isCollection), Is.True);
        Assert.That(path!.AbsoluteUri, Is.EqualTo("http://host:8099/dav/a.mp4"));
        Assert.That(isCollection, Is.False);

        Assert.That(WebDavUri.TryResolve(root!, "http://host:8099/dav/a.mp4", out var absolute, out _), Is.True);
        Assert.That(absolute!.AbsoluteUri, Is.EqualTo("http://host:8099/dav/a.mp4"));

        Assert.That(WebDavUri.TryResolve(root!, "a.mp4", out var relative, out _), Is.True);
        Assert.That(relative!.AbsoluteUri, Is.EqualTo("http://host:8099/dav/a.mp4"));

        Assert.That(WebDavUri.TryResolve(root!, "/dav/sub/", out _, out var folder), Is.True);
        Assert.That(folder, Is.True);
    }

    [Test]
    public void ResolveRefusesAnotherOriginAnotherPortAnotherScheme()
    {
        Assert.That(WebDavUri.TryNormalize("http://host:8099/dav/", out var root, out _), Is.True);

        Assert.That(WebDavUri.TryResolve(root!, "http://elsewhere/dav/a.mp4", out _, out _), Is.False);
        Assert.That(WebDavUri.TryResolve(root!, "http://host:9999/dav/a.mp4", out _, out _), Is.False);
        Assert.That(WebDavUri.TryResolve(root!, "https://host:8099/dav/a.mp4", out _, out _), Is.False);
    }

    [Test]
    public void ResolveRefusesAPathAboveTheRoot()
    {
        Assert.That(WebDavUri.TryNormalize("http://host/dav/media/", out var root, out _), Is.True);

        Assert.That(WebDavUri.TryResolve(root!, "/dav/", out _, out _), Is.False);
        Assert.That(WebDavUri.TryResolve(root!, "/dav/media/../other/a.mp4", out _, out _), Is.False);
        Assert.That(WebDavUri.TryResolve(root!, "/dav/other/a.mp4", out _, out _), Is.False);
        Assert.That(WebDavUri.TryResolve(root!, "/../a.mp4", out _, out _), Is.False);
    }

    [Test]
    public void AnUnencodedTraversalIsResolvedByTheUriRulesAndThenRefused()
    {
        Assert.That(WebDavUri.TryNormalize("http://host/dav/media/", out var root, out _), Is.True);

        // Uri collapses this to "/dav/secret.mp4", which is outside the configured
        // collection - so the refusal comes from containment, not from string matching.
        Assert.That(WebDavUri.TryResolve(root!, "/dav/media/../secret.mp4", out var resolved, out _), Is.False);
        Assert.That(resolved, Is.Null);
    }

    /// <summary>
    /// An encoded separator is a name character, not a boundary. This is the case a
    /// naive decode-then-compare gets wrong.
    /// </summary>
    [Test]
    public void AnEncodedSlashIsANameCharacterAndNotABoundary()
    {
        Assert.That(WebDavUri.TryNormalize("http://host/dav/media/", out var root, out _), Is.True);

        Assert.That(WebDavUri.TryResolve(root!, "/dav/media/a%2F..%2Fb.mp4", out var resolved, out _), Is.True,
            "the escapes keep it a single name inside the collection");
        Assert.That(resolved!.AbsolutePath, Is.EqualTo("/dav/media/a%2F..%2Fb.mp4"));
        Assert.That(WebDavUri.IsUnderRoot(root!, resolved.AbsolutePath), Is.True);
    }

    [Test]
    public void DisplayNameIsDecodedOnceAndKeepsAHashANameMayCarry()
    {
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/a%20b.mp4", out var entry, out _), Is.True);
        Assert.That(WebDavUri.DisplayName(entry!), Is.EqualTo("a b.mp4"));

        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/%23hash.mp4", out var hashed, out _), Is.True);
        Assert.That(WebDavUri.DisplayName(hashed!), Is.EqualTo("#hash.mp4"));

        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/%E4%B8%AD%E6%96%87.flac", out var chinese, out _), Is.True);
        Assert.That(WebDavUri.DisplayName(chinese!), Is.EqualTo("中文.flac"));
    }

    [Test]
    public void ExtensionComesFromTheEscapedPath()
    {
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/a.FLAC", out var upper, out _), Is.True);
        Assert.That(WebDavUri.ExtensionOf(upper!), Is.EqualTo(".FLAC"),
            "the extension is passed through as written and matched case-insensitively by MediaKinds");

        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/noext", out var none, out _), Is.True);
        Assert.That(WebDavUri.ExtensionOf(none!), Is.EqualTo(""));

        // A dot that is the whole first character of the name is not an extension.
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/.hidden", out var hidden, out _), Is.True);
        Assert.That(WebDavUri.ExtensionOf(hidden!), Is.EqualTo(""));
    }

    /// <summary>
    /// Measured, not assumed: RFC 3986 makes the escape of an unreserved character
    /// equivalent to the character, and <see cref="Uri"/> canonicalises it. So
    /// <c>%2E</c> becomes <c>.</c> and <c>a%2Emp4</c> really is <c>a.mp4</c> - both here
    /// and on the server, which decodes the same way.
    /// </summary>
    [Test]
    public void AnEscapedUnreservedCharacterIsCanonicalised()
    {
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/a%2Emp4", out var encoded, out _), Is.True);

        Assert.That(encoded!.AbsolutePath, Is.EqualTo("/dav/a.mp4"));
        Assert.That(WebDavUri.ExtensionOf(encoded), Is.EqualTo(".mp4"));

        // What is NOT canonicalised: the escape of a RESERVED character. %2F is a name
        // character, and the path keeps it.
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/a%2Fb.mp4", out var slash, out _), Is.True);
        Assert.That(slash!.AbsolutePath, Is.EqualTo("/dav/a%2Fb.mp4"));
    }

    /// <summary>
    /// A trailing escaped space is part of the name, so the extension is not ".mp4" -
    /// a file called <c>a.mp4 </c> is not a file this app's kind rules should claim.
    /// </summary>
    [Test]
    public void ATrailingEscapedSpaceIsNotAnExtension()
    {
        Assert.That(WebDavUri.TryResolve(
            Normalize("http://host/dav/"), "/dav/a.mp4%20", out var spaced, out _), Is.True);

        Assert.That(WebDavUri.ExtensionOf(spaced!), Is.EqualTo(".mp4%20"));
    }

    [Test]
    public void OriginComparisonFoldsHostCaseButNotThePath()
    {
        Assert.That(WebDavUri.TryNormalize("http://NAS.example/dav/", out var root, out _), Is.True);
        Assert.That(root!.IsSameOrigin(new Uri("http://nas.example/dav/a.mp4")), Is.True);

        Assert.That(root.CollectionPath, Is.EqualTo("/dav/"));
        Assert.That(root.Authority, Is.EqualTo("nas.example:80"));
    }

    private static WebDavRoot Normalize(string text)
    {
        Assert.That(WebDavUri.TryNormalize(text, out var root, out var reason), Is.True,
            $"{text} was refused as {reason}");

        return root!;
    }
}
