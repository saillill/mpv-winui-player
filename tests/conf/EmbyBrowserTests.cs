using System;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Emby browse trail, and what the browser refuses before it asks.
///
/// <para><b>The hazards are all about a server that answers badly.</b> A folder whose children
/// include itself would push the same id twice and make "up" a no-op; a cycle would grow the
/// stack until the person gave up; a malformed id would compose a route that names something
/// other than a level; and a credential minted for another server, another Base URL path or
/// another account would be spent as somebody else.</para>
/// </summary>
[TestFixture]
public class EmbyTrailTests
{
    // Real Emby ids: decimal, which is what a live installation answers. A shared trail that
    // validated them with Jellyfin's "32 hex" rule refused every one of them.
    private const string View = TestEmbyServer.Ids.MoviesView;
    private const string Series = TestEmbyServer.Ids.Series;
    private const string Season = "42";

    [Test]
    public void StartsAtTheViewsWithNowhereToGo()
    {
        var trail = new EmbyTrail();

        Assert.That(trail.Depth, Is.Zero);
        Assert.That(trail.Current, Is.Empty);
        Assert.That(trail.CanGoUp, Is.False);
        Assert.That(trail.TryLeave(), Is.False);
    }

    [Test]
    public void WalksTheSeriesShapeAndBack()
    {
        var trail = new EmbyTrail();

        Assert.That(trail.TryEnter(View), Is.True);
        Assert.That(trail.TryEnter(Series), Is.True);
        Assert.That(trail.TryEnter(Season), Is.True);

        Assert.That(trail.Depth, Is.EqualTo(3));
        Assert.That(trail.Current, Is.EqualTo(Season));
        Assert.That(trail.Parent, Is.EqualTo(Series));

        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.TryLeave(), Is.True);
        Assert.That(trail.CanGoUp, Is.False);
    }

    [Test]
    public void RefusesToEnterTheLevelAlreadyShowing()
    {
        var trail = new EmbyTrail();

        Assert.That(trail.TryEnter(View), Is.True);
        Assert.That(trail.TryEnter(View), Is.False);
        Assert.That(trail.Depth, Is.EqualTo(1));
    }

    /// <summary>
    /// The cap is the same one the Jellyfin trail enforces, and it is checked against that
    /// constant so the two can never disagree about how deep a person can go.
    /// </summary>
    [Test]
    public void RefusesToGoDeeperThanTheCap()
    {
        var trail = new EmbyTrail();

        var entered = 0;

        for (var i = 0; i < EmbyClient.MaxBrowseDepth + 5; i++)
        {
            // Decimal ids, so the cap is the only thing being measured here.
            var id = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (trail.TryEnter(id))
                entered++;
        }

        Assert.That(entered, Is.EqualTo(EmbyClient.MaxBrowseDepth));
        Assert.That(entered, Is.EqualTo(JellyfinClient.MaxBrowseDepth), "one cap for both servers");
    }

    /// <summary>
    /// Every one of these would compose a request naming another route, so each must be refused
    /// before a request is made. The decimal and GUID shapes are what a server issues and are
    /// accepted; everything else here is what a damaged or hostile answer would send instead.
    /// </summary>
    [TestCase("")]
    [TestCase("nope")]
    [TestCase("../../System")]
    [TestCase("12/34")]
    [TestCase("-5")]
    [TestCase("0")]
    [TestCase("1.5")]
    [TestCase("1e6")]
    [TestCase(" 12")]
    [TestCase("12 ")]
    [TestCase("0x1f")]
    [TestCase("１２３")]
    public void RefusesAMalformedId(string id)
    {
        var trail = new EmbyTrail();

        Assert.That(trail.TryEnter(id), Is.False);
        Assert.That(trail.Depth, Is.Zero);
    }

    [Test]
    public void ResetForgetsEverything()
    {
        var trail = new EmbyTrail();

        trail.TryEnter(View);
        trail.TryEnter(Series);
        trail.Reset();

        Assert.That(trail.Depth, Is.Zero);
        Assert.That(trail.Current, Is.Empty);
    }

    /// <summary>
    /// The two trails share every rule except the SHAPE of an id, and the shape is where they
    /// must differ.
    ///
    /// <para><b>This is the regression for the defect the first round shipped.</b> The shared
    /// trail used to validate with Jellyfin's "32 hex" rule, so every real Emby level id - a
    /// decimal integer - was refused, and opening a library showed an empty grid. A GUID is the
    /// one shape both servers issue, which is why it is used for the shared assertions; the
    /// divergence is asserted on the decimal shape, which only Emby accepts.</para>
    /// </summary>
    [Test]
    public void BothServerTrailsShareTheRulesAndDifferOnlyInWhatAnIdIs()
    {
        var emby = new EmbyTrail();
        var jellyfin = new JellyfinTrail();

        var shared = new[] { TestEmbyServer.Ids.GuidShaped, "52a5f03e5a8547e1cfab9a4458b8f9ef" };

        foreach (var id in shared)
        {
            Assert.That(emby.TryEnter(id), Is.EqualTo(jellyfin.TryEnter(id)));
        }

        Assert.That(emby.Depth, Is.EqualTo(jellyfin.Depth));
        Assert.That(emby.Current, Is.EqualTo(jellyfin.Current));
        Assert.That(emby.Parent, Is.EqualTo(jellyfin.Parent));

        // The divergence, in both directions.
        var decimalEmby = new EmbyTrail();
        var decimalJellyfin = new JellyfinTrail();

        Assert.That(decimalEmby.TryEnter("12345"), Is.True, "a real Emby id");
        Assert.That(decimalJellyfin.TryEnter("12345"), Is.False,
            "Jellyfin ids really are 32 hex, and loosening that would accept a route it cannot serve");
    }

    /// <summary>
    /// The paging cursor: a fact about the level, advanced by what the server returned, reset by
    /// every move.
    /// </summary>
    [Test]
    public void ThePagingCursorAdvancesByTheServerPageAndResetsWithTheLevel()
    {
        var trail = new EmbyTrail();

        Assert.That(trail.HasReadPage, Is.False, "nothing has been read yet");
        Assert.That(trail.NextStartIndex, Is.Zero);

        trail.TryEnter(View);

        trail.RecordPage(0, 100);

        Assert.That(trail.HasReadPage, Is.True);
        Assert.That(trail.NextStartIndex, Is.EqualTo(100));

        trail.RecordPage(100, 25);

        Assert.That(trail.NextStartIndex, Is.EqualTo(125));

        // A new level starts at zero, and so does the level above.
        trail.TryEnter(Series);

        Assert.That(trail.NextStartIndex, Is.Zero);
        Assert.That(trail.HasReadPage, Is.False);

        trail.RecordPage(0, 3);
        trail.TryLeave();

        Assert.That(trail.NextStartIndex, Is.Zero, "the level above is re-read from its beginning");
    }
}

/// <summary>
/// The browser: what it refuses before it asks, and what it maps. Every refusal here is a
/// request that must not be sent, and the server's own record of what it received is what proves
/// it.
/// </summary>
[TestFixture]
public class EmbyBrowserTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private const string UserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";
    private const string Token = "0123456789abcdef0123456789abcdef";

    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(5);

    private TestEmbyServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _server = new TestEmbyServer();
        _server.RequiredToken = Token;

        _server.Routes[$"GET /Users/{UserId}/Views"] = _ => (200, """
            {"Items":[
              {"Name":"Music","Id":"9","Type":"CollectionFolder",
               "CollectionType":"music","IsFolder":true}
            ],"TotalRecordCount":1}
            """);
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private RemoteMediaSource Source(string? root = null, string userId = UserId) => new(
        SourceId,
        "Emby",
        root ?? _server.BaseUrl,
        RemoteMediaKinds.Music | RemoteMediaKinds.Video,
        RemoteProtocols.Emby)
    {
        EmbyUserId = userId,
    };

    private EmbyCredential Credential(RemoteMediaSource source) =>
        new(
            "mpvw",
            UserId,
            Token,
            _server.ServerId,
            EmbyCredential.IdentityOf(source.EmbyServer),
            EmbyClient.DeviceIdFor(source.Id));

    [Test]
    public async Task BrowsesTheViewsThenALevel()
    {
        var source = Source();

        var views = await EmbyBrowser.ListViewsAsync(source, Credential(source), Fast);

        Assert.That(views.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(views.IsViewLevel, Is.True);
        Assert.That(views.Entries[0].CollectionType, Is.EqualTo("music"));

        _server.Routes[$"GET /Users/{UserId}/Items"] = _ => (200, """
            {"Items":[{"Name":"emby-known","Id":"90001","Type":"Audio",
              "IsFolder":false,"RunTimeTicks":25000000}],"TotalRecordCount":1}
            """);

        var level = await EmbyBrowser.ListLevelAsync(
            source, Credential(source), TestEmbyServer.Ids.MusicView, 0, Fast);

        Assert.That(level.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(level.Entries[0].Kind, Is.EqualTo(EmbyMediaKind.Audio));
        Assert.That(level.Entries[0].Duration, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
    }

    [Test]
    public async Task AnEmptyParentAsksForTheViews()
    {
        var source = Source();

        var listing = await EmbyBrowser.ListLevelAsync(source, Credential(source), string.Empty, 0, Fast);

        Assert.That(listing.IsViewLevel, Is.True);
        Assert.That(_server.Requests.Single().Path, Does.EndWith($"/emby/Users/{UserId}/Views"));
    }

    [Test]
    public async Task RefusesWithoutARecordedAccount()
    {
        var source = Source(userId: string.Empty);

        var listing = await EmbyBrowser.ListViewsAsync(source, Credential(source), Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesACredentialFromAnotherServer()
    {
        var source = Source();

        var foreign = new EmbyCredential(
            "mpvw", UserId, Token, _server.ServerId, "https://elsewhere.example.net:443/", "d");

        var listing = await EmbyBrowser.ListViewsAsync(source, foreign, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesACredentialIssuedToAnotherAccount()
    {
        var source = Source(userId: "62efd974bbfb483dbaf934ec79eb4466");

        var listing = await EmbyBrowser.ListViewsAsync(source, Credential(source), Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesAMalformedParentWithoutAsking()
    {
        var source = Source();

        var listing = await EmbyBrowser.ListLevelAsync(
            source, Credential(source), "../../System/Info", 0, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesAnUnusableServerAddress()
    {
        var source = Source(root: @"\\nas\media");

        Assert.That(source.EmbyServer, Is.Null);

        var listing = await EmbyBrowser.ListViewsAsync(source, Credential(Source()), Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty, "a share path is not an HTTP route");
    }
}

/// <summary>
/// The response parser: what it keeps, what it drops, and what it refuses.
///
/// <para>A parser test cannot prove what a server sends; it proves what this client does with
/// shapes. The bodies here are the documented <c>QueryResult&lt;BaseItemDto&gt;</c> and the
/// answers the Emby reference lists for each member.</para>
/// </summary>
[TestFixture]
public class EmbyParseTests
{
    // A real Emby id: decimal, not a GUID.
    private const string ItemId = "12345";

    [Test]
    public void ReadsTheFieldsACardAndAClickNeed()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[
              {"Name":"Probe Movie","Id":"{{ItemId}}","Type":"Movie","IsFolder":false,
               "RunTimeTicks":120000000},
              {"Name":"Shows","Id":"41","Type":"Series",
               "IsFolder":true}
            ],"TotalRecordCount":2}
            """, viewLevel: false);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(2));

        Assert.That(listing.Entries[0].Name, Is.EqualTo("Probe Movie"));
        Assert.That(listing.Entries[0].IsFolder, Is.False);
        Assert.That(listing.Entries[0].Kind, Is.EqualTo(EmbyMediaKind.Video));
        Assert.That(listing.Entries[0].Duration, Is.EqualTo(TimeSpan.FromSeconds(12)));

        Assert.That(listing.Entries[1].IsFolder, Is.True);
        Assert.That(listing.Entries[1].Kind, Is.EqualTo(EmbyMediaKind.Video));
    }

    /// <summary>
    /// The classification is the SERVER's typing, and every value it can report is mapped: a
    /// type this app does not know is Unknown - offered to whichever library the source feeds,
    /// because a folder has not said what is inside it until it is opened - never silently
    /// dropped.
    /// </summary>
    [TestCase("Audio", "Audio")]
    [TestCase("MusicAlbum", "Audio")]
    [TestCase("MusicArtist", "Audio")]
    [TestCase("Movie", "Video")]
    [TestCase("Episode", "Video")]
    [TestCase("Video", "Video")]
    [TestCase("MusicVideo", "Video")]
    [TestCase("Series", "Video")]
    [TestCase("Season", "Video")]
    [TestCase("BoxSet", "Video")]
    [TestCase("Trailer", "Video")]
    [TestCase("Folder", "Unknown")]
    [TestCase("CollectionFolder", "Unknown")]
    [TestCase("Photo", "Unknown")]
    [TestCase("Book", "Unknown")]
    [TestCase("", "Unknown")]
    public void ClassifiesByTypeAndNotByExtension(string type, string expected)
    {
        Assert.That(EmbyClient.Classify(type).ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// An entry the routes cannot take is dropped, not fatal: one bad item must not turn a page
    /// of fifty into an error, and one that stayed would compose a route naming something else.
    ///
    /// <para><b>And the page length is the server's.</b> Six elements arrived and one became a
    /// card; the cursor that "load more" advances must still be six, or the next request re-reads
    /// the five skipped entries forever.</para>
    /// </summary>
    [Test]
    public void SkipsWrongShapedItemsAndKeepsTheRest()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[
              {"Name":"no id","Type":"Movie"},
              {"Name":"bad id","Id":"nope","Type":"Movie"},
              {"Name":"id with a slash","Id":"{{ItemId}}/x","Type":"Movie"},
              {"Name":"ok","Id":"{{ItemId}}","Type":"Movie"},
              "not an object",
              42
            ],"TotalRecordCount":6}
            """, viewLevel: false);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Name, Is.EqualTo("ok"));
        Assert.That(listing.TotalRecordCount, Is.EqualTo(6));
        Assert.That(listing.ServerPageLength, Is.EqualTo(6),
            "the paging cursor is what the server sent, not what survived parsing");
    }

    /// <summary>
    /// The two id shapes a real Emby server issues are both read: a decimal one as a string, and
    /// a GUID one. Everything else in the same page is skipped without costing the page.
    /// </summary>
    [Test]
    public void AcceptsBothIdShapesAServerIssues()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[
              {"Name":"decimal","Id":"12345","Type":"Movie"},
              {"Name":"guid","Id":"{{TestEmbyServer.Ids.GuidShaped}}","Type":"Movie"},
              {"Name":"dashed","Id":"77ee1ccb-4a2a-a06e-9952-1827a55d38c3","Type":"Movie"},
              {"Name":"zero","Id":"0","Type":"Movie"},
              {"Name":"negative","Id":"-3","Type":"Movie"}
            ],"TotalRecordCount":5}
            """, viewLevel: false);

        Assert.That(listing.Entries, Has.Count.EqualTo(3));
        Assert.That(
            listing.Entries.Select(entry => entry.ItemId),
            Is.EqualTo(new[] { "12345", TestEmbyServer.Ids.GuidShaped,
                "77ee1ccb-4a2a-a06e-9952-1827a55d38c3" }));
    }

    /// <summary>
    /// A number written as a JSON NUMBER keeps its digits: an id above 2^53 must not be rounded
    /// into a different item's id.
    /// </summary>
    [Test]
    public void ReadsANumericIdWithoutRoundingIt()
    {
        var listing = EmbyClient.ParseItems("""
            {"Items":[{"Name":"big","Id":9007199254740993,"Type":"Movie"}],"TotalRecordCount":1}
            """, viewLevel: false);

        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].ItemId, Is.EqualTo(TestEmbyServer.Ids.LargeMovie));
    }

    [TestCase("{}")]
    [TestCase("""{"Items":null}""")]
    [TestCase("""{"Items":{}}""")]
    [TestCase("[]")]
    [TestCase("not json")]
    [TestCase("")]
    public void RefusesAnAnswerThatIsNotAQueryResult(string body)
    {
        var listing = EmbyClient.ParseItems(body, viewLevel: false);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Malformed));
        Assert.That(listing.Entries, Is.Empty);
    }

    /// <summary>
    /// A total the server did not report is -1, which means "this is the whole level as far as I
    /// know" - not zero, which would claim a level of no length.
    /// </summary>
    [Test]
    public void ATotalTheServerDidNotReportIsNotZero()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[{"Name":"x","Id":"{{ItemId}}","Type":"Movie"}]}
            """, viewLevel: false);

        Assert.That(listing.TotalRecordCount, Is.EqualTo(-1));
        Assert.That(listing.HasMore, Is.False);
    }

    /// <summary>
    /// A duration of zero is "unknown", not zero: a card printing 0:00 would be a lie about a
    /// file that exists.
    /// </summary>
    [TestCase("0", false)]
    [TestCase("-5", false)]
    [TestCase("1000", true)]
    public void ADurationOfZeroIsUnknown(string ticks, bool expected)
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[{"Name":"x","Id":"{{ItemId}}","Type":"Movie","RunTimeTicks":{{ticks}}}]}
            """, viewLevel: false);

        Assert.That(listing.Entries[0].Duration.HasValue, Is.EqualTo(expected));
    }

    /// <summary>
    /// An episode's own subtitle line: the series name and the number ride beside the title,
    /// because a list of "Episode 1..10" from ten series is unreadable otherwise.
    /// </summary>
    [Test]
    public void ReadsAnEpisodesSeriesAndNumber()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[{"Name":"Pilot","Id":"{{ItemId}}","Type":"Episode","IsFolder":false,
              "SeriesName":"A Show","IndexNumber":1}]}
            """, viewLevel: false);

        Assert.That(listing.Entries[0].SeriesName, Is.EqualTo("A Show"));
        Assert.That(listing.Entries[0].IndexNumber, Is.EqualTo(1));
    }

    /// <summary>
    /// A numeric field the server spelled with another type costs a blank, not a page - and the
    /// id is re-validated, so a wrong type can never reach a route.
    /// </summary>
    [Test]
    public void ToleratesAFieldSpelledWithAnotherType()
    {
        var listing = EmbyClient.ParseItems($$"""
            {"Items":[{"Name":42,"Id":"{{ItemId}}","Type":"Movie","RunTimeTicks":"soon",
              "IndexNumber":"one","SeriesName":7}]}
            """, viewLevel: false);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Name, Is.Empty);
        Assert.That(listing.Entries[0].Duration, Is.Null);
        Assert.That(listing.Entries[0].IndexNumber, Is.Null);
        Assert.That(listing.Entries[0].SeriesName, Is.Empty);
    }
}
