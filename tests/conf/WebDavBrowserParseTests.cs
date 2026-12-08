using System;
using System.Linq;
using System.Text;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The PROPFIND reader, against response shapes a server actually sends.
///
/// <para>The bodies here are not invented: each one is a shape the test server in
/// <c>evidence/2026-12-05-stage3b2-webdav/server/</c> produces under one of its flags,
/// reduced to the entries the case is about. A parser tested only against its own
/// writer's output is a parser tested against nothing.</para>
/// </summary>
[TestFixture]
public class WebDavBrowserParseTests
{
    private static WebDavRoot Root(string text = "http://host:8099/dav/")
    {
        Assert.That(WebDavUri.TryNormalize(text, out var root, out var reason), Is.True,
            $"root refused as {reason}");

        return root!;
    }

    private static WebDavListing Parse(string body, string collection = "http://host:8099/dav/")
    {
        var root = Root();

        Assert.That(WebDavUri.TryNormalize(collection, out var target, out _), Is.True);

        Assert.That(
            WebDavBrowser.Parse(root, target!.Uri, Encoding.UTF8.GetBytes(body), out var listing),
            Is.True, "the document should have been readable");

        return listing;
    }

    private const string Head =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><D:multistatus xmlns:D=\"DAV:\">";

    private const string OwnEntry =
        "<D:response><D:href>/dav/</D:href><D:propstat><D:prop>"
        + "<D:displayname>dav</D:displayname><D:resourcetype><D:collection/></D:resourcetype>"
        + "</D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>";

    private static string FileEntry(string href, string? name = null) =>
        $"<D:response><D:href>{href}</D:href><D:propstat><D:prop>"
        + $"<D:displayname>{name ?? "file"}</D:displayname><D:resourcetype/>"
        + "<D:getcontentlength>1024</D:getcontentlength>"
        + "</D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>";

    private static string FolderEntry(string href) =>
        $"<D:response><D:href>{href}</D:href><D:propstat><D:prop>"
        + "<D:resourcetype><D:collection/></D:resourcetype>"
        + "</D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>";

    [Test]
    public void ReadsFilesAndFoldersAndDropsTheCollectionItself()
    {
        var listing = Parse(
            Head + OwnEntry + FolderEntry("/dav/Music/") + FileEntry("/dav/a.mp4")
            + "</D:multistatus>");

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(2), "the collection's own entry is not a child");

        // Folders first, then files, each by name - what the grid draws first.
        Assert.That(listing.Entries[0].IsCollection, Is.True);
        Assert.That(listing.Entries[0].Name, Is.EqualTo("Music"));
        Assert.That(listing.Entries[1].IsCollection, Is.False);
        Assert.That(listing.Entries[1].Name, Is.EqualTo("a.mp4"));
    }

    [Test]
    public void DropsACollectionEchoedWithoutItsTrailingSlash()
    {
        var listing = Parse(
            Head + OwnEntry.Replace("/dav/", "/dav") + FileEntry("/dav/a.mp4") + "</D:multistatus>");

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "a.mp4" }));
    }

    [TestCase("http://host:8099/dav/a.mp4")]
    [TestCase("/dav/a.mp4")]
    [TestCase("a.mp4")]
    public void AcceptsAbsolutePathAndRelativeHrefsAlike(string href)
    {
        var listing = Parse(Head + OwnEntry + FileEntry(href) + "</D:multistatus>");

        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Url.AbsoluteUri, Is.EqualTo("http://host:8099/dav/a.mp4"));
    }

    [Test]
    public void DecodesHrefsButKeepsTheUrlEscaped()
    {
        var listing = Parse(Head + OwnEntry + FileEntry("/dav/%E4%B8%AD%E6%96%87%20track.flac") + "</D:multistatus>");

        Assert.That(listing.Entries[0].Name, Is.EqualTo("中文 track.flac"));
        Assert.That(listing.Entries[0].Url.AbsolutePath, Is.EqualTo("/dav/%E4%B8%AD%E6%96%87%20track.flac"));
    }

    [Test]
    public void RefusesAndCountsHrefsOutsideTheRoot()
    {
        var listing = Parse(
            Head + OwnEntry
            + FileEntry("/dav/inside.mp4")
            + FileEntry("http://elsewhere/dav/outside.mp4")
            + FileEntry("/other/outside2.mp4")
            + FileEntry("/dav/../escape.mp4")
            + "</D:multistatus>");

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "inside.mp4" }));
        Assert.That(listing.RefusedOutsideRoot, Is.EqualTo(3), "three hrefs left the collection");
    }

    [Test]
    public void RefusesACrossOriginHrefEvenWhenThePathLooksRight()
    {
        var listing = Parse(
            Head + OwnEntry + FileEntry("http://host:9999/dav/a.mp4") + "</D:multistatus>");

        Assert.That(listing.Entries, Is.Empty);
        Assert.That(listing.RefusedOutsideRoot, Is.EqualTo(1));
    }

    [Test]
    public void CountsDuplicatesRatherThanDrawingAKnockOffTwice()
    {
        var listing = Parse(
            Head + OwnEntry + FileEntry("/dav/a.mp4") + FileEntry("/dav/a.mp4") + "</D:multistatus>");

        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Duplicates, Is.EqualTo(1));
    }

    [Test]
    public void ADuplicateThatDiffersOnlyInCaseIsASecondFile()
    {
        var listing = Parse(
            Head + OwnEntry + FileEntry("/dav/a.mp4") + FileEntry("/dav/A.mp4") + "</D:multistatus>");

        Assert.That(listing.Entries, Has.Count.EqualTo(2), "HTTP paths are case-sensitive");
        Assert.That(listing.Duplicates, Is.Zero);
    }

    [Test]
    public void ASingleStatusResponseIsReadWhenItSucceeded()
    {
        // No propstat at all: some servers answer this way for an entry that has no
        // properties beyond the ones the request asked for.
        var body = Head + OwnEntry
            + "<D:response><D:href>/dav/bare.mp4</D:href><D:status>HTTP/1.1 200 OK</D:status></D:response>"
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "bare.mp4" }));
    }

    [Test]
    public void AFailedSingleStatusIsCountedAndSkippedNotFatal()
    {
        var body = Head + OwnEntry
            + "<D:response><D:href>/dav/gone.mp4</D:href><D:status>HTTP/1.1 404 Not Found</D:status></D:response>"
            + FileEntry("/dav/there.mp4")
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "there.mp4" }));
        Assert.That(listing.PartiallyFailed, Is.EqualTo(1),
            "one child failed and the rest of the listing still arrived");
    }

    [Test]
    public void AResponseWhoseEveryPropstatFailedIsSkipped()
    {
        var body = Head + OwnEntry
            + "<D:response><D:href>/dav/x.mp4</D:href>"
            + "<D:propstat><D:prop><D:resourcetype/></D:prop>"
            + "<D:status>HTTP/1.1 403 Forbidden</D:status></D:propstat></D:response>"
            + FileEntry("/dav/ok.mp4")
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "ok.mp4" }));
        Assert.That(listing.PartiallyFailed, Is.EqualTo(1));
    }

    [Test]
    public void AResponseWithOneFailedAndOneSuccessfulPropstatIsUsable()
    {
        // Servers routinely answer 404 for the properties a resource does not have.
        var body = Head + OwnEntry
            + "<D:response><D:href>/dav/partial.mp4</D:href>"
            + "<D:propstat><D:prop><D:getcontentlength/></D:prop>"
            + "<D:status>HTTP/1.1 404 Not Found</D:status></D:propstat>"
            + "<D:propstat><D:prop><D:resourcetype/></D:prop>"
            + "<D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>"
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "partial.mp4" }));
        Assert.That(listing.PartiallyFailed, Is.Zero, "a partial propstat is not a failed entry");
    }

    [Test]
    public void AnEmptyCollectionHasTheCollectionsOwnEntryOnly()
    {
        var listing = Parse(Head + OwnEntry + "</D:multistatus>");

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Available));
        Assert.That(listing.Entries, Is.Empty);
    }

    /// <summary>
    /// A document with no <c>response</c> element is not an empty collection: it is an
    /// answer this client cannot read, and saying "empty" would show an empty library
    /// for a broken server.
    /// </summary>
    [Test]
    public void AMultistatusWithNoResponsesIsRefusedRatherThanReadAsEmpty()
    {
        var root = Root();

        Assert.That(
            WebDavBrowser.Parse(root, root.Uri, Encoding.UTF8.GetBytes(Head + "</D:multistatus>"), out _),
            Is.False);
    }

    [Test]
    public void SomethingThatIsNotMultistatusIsRefused()
    {
        var root = Root();

        Assert.That(WebDavBrowser.Parse(
            root, root.Uri, Encoding.UTF8.GetBytes("<D:error xmlns:D=\"DAV:\"/>"), out _), Is.False);

        Assert.That(WebDavBrowser.Parse(
            root, root.Uri, Encoding.UTF8.GetBytes("<html><body>nope</body></html>"), out _), Is.False);

        Assert.That(WebDavBrowser.Parse(root, root.Uri, Encoding.UTF8.GetBytes("not xml at all"), out _), Is.False);
    }

    /// <summary>
    /// The one parser rule that is a security rule: a document that declares a DOCTYPE
    /// with an external entity must not be processed at all.
    /// </summary>
    [Test]
    public void ADocumentWithAnExternalEntityIsRefusedOutright()
    {
        var hostile =
            "<?xml version=\"1.0\"?><!DOCTYPE D:multistatus ["
            + "<!ENTITY xxe SYSTEM \"file:///C:/Windows/win.ini\">]>"
            + "<D:multistatus xmlns:D=\"DAV:\">"
            + "<D:response><D:href>/dav/&xxe;</D:href></D:response></D:multistatus>";

        var root = Root();

        Assert.That(WebDavBrowser.Parse(root, root.Uri, Encoding.UTF8.GetBytes(hostile), out var listing),
            Is.False, "DTD processing is prohibited, so this document cannot be read at all");
        Assert.That(listing.Entries, Is.Empty);
    }

    /// <summary>
    /// An internal entity expansion is bounded, so a billion-laughs document cannot
    /// grow the parse without limit. The refusal is the point, not the message.
    /// </summary>
    [Test]
    public void AnEntityExpansionIsBounded()
    {
        var laughs =
            "<?xml version=\"1.0\"?><!DOCTYPE D:multistatus ["
            + "<!ENTITY a \"aaaaaaaaaa\">"
            + "<!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">"
            + "<!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">"
            + "<!ENTITY d \"&c;&c;&c;&c;&c;&c;&c;&c;&c;&c;\">]>"
            + "<D:multistatus xmlns:D=\"DAV:\">"
            + "<D:response><D:href>/dav/&d;</D:href></D:response></D:multistatus>";

        var root = Root();

        Assert.That(WebDavBrowser.Parse(root, root.Uri, Encoding.UTF8.GetBytes(laughs), out _), Is.False);
    }

    [Test]
    public void NamesAreSortedFoldersFirstThenByName()
    {
        var body = Head + OwnEntry
            + FileEntry("/dav/zeta.mp4")
            + FileEntry("/dav/alpha.mp4")
            + FolderEntry("/dav/Zulu/")
            + FolderEntry("/dav/Alpha/")
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name),
            Is.EqualTo(new[] { "Alpha", "Zulu", "alpha.mp4", "zeta.mp4" }));
    }

    [Test]
    public void AResponseWithoutAnHrefIsCountedAsPartial()
    {
        var body = Head + OwnEntry
            + "<D:response><D:propstat><D:prop><D:resourcetype/></D:prop>"
            + "<D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>"
            + FileEntry("/dav/ok.mp4")
            + "</D:multistatus>";

        var listing = Parse(body);

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "ok.mp4" }));
        Assert.That(listing.PartiallyFailed, Is.EqualTo(1));
    }
}
