using System;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The browse trail: which level a source is showing, and how it got there.
///
/// <para>The hazards are all about a server that answers badly. A folder whose children
/// include itself would push the same id twice and make "up" a no-op; a cycle would grow the
/// stack until the person gave up; and a malformed id would compose a route that names
/// something other than a level.</para>
/// </summary>
[TestFixture]
public class JellyfinTrailTests
{
    private const string View = "7e64e319657a9516ec78490da03edccb";
    private const string Series = "52a5f03e5a8547e1cfab9a4458b8f9ef";
    private const string Season = "ee8dc5e528ec8e11fe8ec79985bc144c";
    private const string Episode = "571e5910e9d25327e6217e042440ae17";

    [Test]
    public void StartsAtTheViewsWithNowhereToGo()
    {
        var trail = new JellyfinTrail();

        Assert.That(trail.Depth, Is.Zero);
        Assert.That(trail.Current, Is.Empty);
        Assert.That(trail.CanGoUp, Is.False);
        Assert.That(trail.TryLeave(), Is.False);
    }

    /// <summary>
    /// The measured TV shape: view → series → season → episodes. Three descents, and "up"
    /// walks back exactly as far as it went.
    /// </summary>
    [Test]
    public void WalksTheMeasuredSeriesShapeAndBack()
    {
        var trail = new JellyfinTrail();

        Assert.That(trail.TryEnter(View), Is.True);
        Assert.That(trail.TryEnter(Series), Is.True);
        Assert.That(trail.TryEnter(Season), Is.True);

        Assert.That(trail.Depth, Is.EqualTo(3));
        Assert.That(trail.Current, Is.EqualTo(Season));
        Assert.That(trail.Parent, Is.EqualTo(Series));
        Assert.That(trail.CanGoUp, Is.True);

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.Current, Is.EqualTo(Series));
        Assert.That(trail.Parent, Is.EqualTo(View));

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.Current, Is.EqualTo(View));

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.Current, Is.Empty, "back at the views");
        Assert.That(trail.CanGoUp, Is.False);
    }

    /// <summary>
    /// A server that answers a folder's children with the folder itself must not turn "up"
    /// into a no-op: re-entering the level already shown is refused rather than pushed.
    /// </summary>
    [Test]
    public void RefusesToEnterTheLevelAlreadyShowing()
    {
        var trail = new JellyfinTrail();

        Assert.That(trail.TryEnter(View), Is.True);
        Assert.That(trail.TryEnter(View), Is.False);

        Assert.That(trail.Depth, Is.EqualTo(1));
    }

    /// <summary>
    /// A cycle is capped: without the limit the stack grows until the person gives up, and
    /// pressing "up" many times to reach the top is indistinguishable from a hang.
    /// </summary>
    [Test]
    public void RefusesToGoDeeperThanTheCap()
    {
        var trail = new JellyfinTrail();

        var entered = 0;

        for (var i = 0; i < JellyfinClient.MaxBrowseDepth + 5; i++)
        {
            // A different id each time, so the "already showing" rule is not what stops it.
            var id = i.ToString("x32", System.Globalization.CultureInfo.InvariantCulture);

            if (trail.TryEnter(id))
                entered++;
        }

        Assert.That(entered, Is.EqualTo(JellyfinClient.MaxBrowseDepth));
        Assert.That(trail.Depth, Is.EqualTo(JellyfinClient.MaxBrowseDepth));
    }

    [TestCase("")]
    [TestCase("nope")]
    [TestCase("../../System")]
    [TestCase("7e64e319/657a9516ec78490da03edccb")]
    public void RefusesAMalformedId(string id)
    {
        var trail = new JellyfinTrail();

        Assert.That(trail.TryEnter(id), Is.False);
        Assert.That(trail.Depth, Is.Zero);
    }

    [Test]
    public void ResetForgetsEverything()
    {
        var trail = new JellyfinTrail();

        trail.TryEnter(View);
        trail.TryEnter(Series);

        trail.Reset();

        Assert.That(trail.Depth, Is.Zero);
        Assert.That(trail.Current, Is.Empty);
    }

    /// <summary>
    /// The ids on the trail are the server's spelling, unmodified: a round trip through the
    /// trail never changes which level is meant.
    /// </summary>
    [Test]
    public void KeepsTheServersSpelling()
    {
        var upper = Episode.ToUpperInvariant();

        var trail = new JellyfinTrail();
        trail.TryEnter(upper);

        Assert.That(trail.Current, Is.EqualTo(upper));
        Assert.That(trail.Ids.Single(), Is.EqualTo(upper));
    }
}

/// <summary>
/// The browser: what it refuses before it asks, and what it maps.
///
/// <para>Every refusal here is a request that must not be sent, and the server's own record
/// of what it received is what proves it.</para>
/// </summary>
[TestFixture]
public class JellyfinBrowserTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private TestJellyfinServer _server = null!;

    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(5);

    [SetUp]
    public void SetUp()
    {
        _server = new TestJellyfinServer();
        _server.RequiredToken = "0123456789abcdef0123456789abcdef";

        _server.Routes["GET /UserViews"] = _ => (200, """
            {"Items":[
              {"Name":"Music","Id":"7e64e319657a9516ec78490da03edccb","Type":"CollectionFolder",
               "CollectionType":"music","IsFolder":true}
            ],"TotalRecordCount":1}
            """);
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private RemoteMediaSource Source(string? root = null, string userId = "a4db184679a44f8ca4da69311fbddbcd") => new(
        SourceId,
        "Jellyfin",
        root ?? _server.BaseUrl,
        RemoteMediaKinds.Music | RemoteMediaKinds.Video,
        RemoteProtocols.Jellyfin)
    {
        JellyfinUserId = userId,
    };

    private JellyfinCredential Credential(RemoteMediaSource source) =>
        new("mpvw", _server.RequiredToken!, source.JellyfinServer!.Authority, JellyfinClient.DeviceIdFor(source.Id));

    [Test]
    public async Task BrowsesTheViewsThenALevel()
    {
        var source = Source();

        var views = await JellyfinBrowser.ListViewsAsync(source, Credential(source), Fast);

        Assert.That(views.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(views.IsViewLevel, Is.True);
        Assert.That(views.Entries[0].CollectionType, Is.EqualTo("music"));

        _server.Routes["GET /Items"] = _ => (200, """
            {"Items":[{"Name":"jf-known","Id":"ee83f487ec135fd7f6a77c326016d5da","Type":"Audio",
              "IsFolder":false,"RunTimeTicks":25000000}],"TotalRecordCount":1}
            """);

        var level = await JellyfinBrowser.ListLevelAsync(
            source, Credential(source), "7e64e319657a9516ec78490da03edccb", 0, Fast);

        Assert.That(level.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(level.Entries[0].Kind, Is.EqualTo(JellyfinMediaKind.Audio));
    }

    /// <summary>An empty parent means "the views", which is what the top of a trail is.</summary>
    [Test]
    public async Task AnEmptyParentAsksForTheViews()
    {
        var source = Source();

        var listing = await JellyfinBrowser.ListLevelAsync(source, Credential(source), string.Empty, 0, Fast);

        Assert.That(listing.IsViewLevel, Is.True);
        Assert.That(_server.Requests.Single().Path, Does.EndWith("UserViews"));
    }

    /// <summary>
    /// A source with no recorded account asks for nothing: the request would name a user id
    /// that is not a user id.
    /// </summary>
    [Test]
    public async Task RefusesWithoutARecordedAccount()
    {
        var source = Source(userId: string.Empty);

        var listing = await JellyfinBrowser.ListViewsAsync(source, Credential(source), Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// A credential minted for another server is refused before a request: this is the
    /// "switching server isolates the old credential" rule at the browser's own boundary.
    /// </summary>
    [Test]
    public async Task RefusesACredentialFromAnotherServer()
    {
        var source = Source();

        var foreign = new JellyfinCredential(
            "mpvw", _server.RequiredToken!, "https://elsewhere.example.net:443", "d");

        var listing = await JellyfinBrowser.ListViewsAsync(source, foreign, Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesAMalformedParentWithoutAsking()
    {
        var source = Source();

        var listing = await JellyfinBrowser.ListLevelAsync(
            source, Credential(source), "../../System/Info", 0, Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesAnUnusableServerAddress()
    {
        var source = Source(root: @"\\nas\media");

        // A credential still has to name its server; this one is built from the test server
        // because the SOURCE's address is the thing under test here.
        var credential = new JellyfinCredential(
            "mpvw", _server.RequiredToken!, $"http://127.0.0.1:{_server.Port}:0", "d");

        var listing = await JellyfinBrowser.ListViewsAsync(source, credential, Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(source.JellyfinServer, Is.Null);
        Assert.That(_server.Requests, Is.Empty, "a share path is not an HTTP route");
    }
}
