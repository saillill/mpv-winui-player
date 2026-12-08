using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;

namespace mpv_winui.Tests;

/// <summary>
/// The Plex client against a real loopback HTTP server that speaks the documented API.
///
/// <para><b>What this fixture is and is not evidence for.</b> Every request here really goes out on
/// a socket and every answer really comes back as bytes, so route composition, header transport,
/// status mapping, paging and the part-path boundary are measured rather than assumed. What it does
/// NOT show is that a particular PMS answers this way: the mock's bodies come from the published
/// API reference (<see href="https://developer.plex.tv/pms/"/>), and no PMS was reachable,
/// authorised or installed for this round. The evidence directory records that distinction.</para>
///
/// <para><b>The rules the assertions are built around</b>, in the order they matter: the token goes
/// in <c>X-Plex-Token</c> and never in a query; <c>Accept: application/json</c> is always present;
/// both paging headers are sent and the cursor follows the SERVER's answer; a redirect is never
/// followed; the part key is the only thing that becomes a stream URL; and the token never leaves
/// this process.</para>
/// </summary>
[TestFixture]
public sealed class PlexClientTests
{
    private static readonly Guid Source = Guid.Parse("9c1f2a3b4d5e6f708192a3b4c5d6e7f8");

    private const string Token = "test-plex-token-value";

    private static PlexServer Server(TestPlexServer fixture)
    {
        Assert.That(
            PlexServerUri.TryNormalize(fixture.BaseUrl + fixture.BaseUrlPath, out var server, out _),
            Is.True);

        return server!;
    }

    private static PlexCredential Credential(TestPlexServer fixture, string token = Token) =>
        new(
            token,
            PlexCredential.IdentityOf(Server(fixture)),
            fixture.MachineIdentifier,
            PlexCredential.NewRevision());

    private static TestPlexServer Serving()
    {
        var server = new TestPlexServer { RequiredToken = Token };

        server.Routes["GET /"] = _ => (200, server.IdentityBody(), "application/json");
        server.Routes["GET /library/sections"] = _ => (200, TestPlexServer.SectionsBody(), "application/json");

        return server;
    }

    // ---- identity ---------------------------------------------------------------

    [Test]
    public async Task TheIdentityRouteReportsWhichServerThisIs()
    {
        await using var server = Serving();

        var identity = await PlexClient.ReadIdentityAsync(
            Server(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(identity.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(identity.IsUsable, Is.True);
        Assert.That(identity.MachineIdentifier, Is.EqualTo(server.MachineIdentifier));
        Assert.That(identity.Version, Is.EqualTo(server.Version));
    }

    /// <summary>
    /// The identity route is documented as requiring no authorisation, so an answer that arrives
    /// without a token still proves the address speaks PMS. The distinction matters because
    /// "this is not a Plex server" and "your token is wrong" are different problems.
    /// </summary>
    [Test]
    public async Task TheIdentityRouteAnswersWithoutAToken()
    {
        await using var server = Serving();

        var identity = await PlexClient.ReadIdentityAsync(
            Server(server), token: null, Source, PlexClient.ProbeTimeout);

        Assert.That(identity.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(identity.MachineIdentifier, Is.EqualTo(server.MachineIdentifier));
    }

    /// <summary>
    /// An answer with no <c>machineIdentifier</c> is not a PMS identity, and the record must not
    /// claim one it was not given.
    /// </summary>
    [Test]
    public async Task AnAnswerWithNoMachineIdentifierIsMalformed()
    {
        await using var server = Serving();

        server.Routes["GET /"] = _ => (200, """{"MediaContainer":{"size":1,"version":"1.0"}}""", "application/json");

        var identity = await PlexClient.ReadIdentityAsync(
            Server(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(identity.Status, Is.EqualTo(PlexStatus.Malformed));
        Assert.That(identity.IsUsable, Is.False);
        Assert.That(identity.MachineIdentifier, Is.Empty);
    }

    // ---- sections ---------------------------------------------------------------

    [Test]
    public async Task TheSectionListBecomesSectionsWithTheirKinds()
    {
        await using var server = Serving();

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.IsSectionLevel, Is.True);
        Assert.That(listing.Entries, Has.Count.EqualTo(3));

        Assert.That(listing.Entries[0].Id, Is.EqualTo("1"));
        Assert.That(listing.Entries[0].Name, Is.EqualTo("Movies"));
        Assert.That(listing.Entries[0].Kind, Is.EqualTo(PlexMediaKind.Video));
        Assert.That(listing.Entries[0].LibraryType, Is.EqualTo("movie"));
        Assert.That(listing.Entries[0].IsFolder, Is.True);

        Assert.That(listing.Entries[1].Kind, Is.EqualTo(PlexMediaKind.Video));
        Assert.That(listing.Entries[2].Kind, Is.EqualTo(PlexMediaKind.Audio));
        Assert.That(listing.Entries[2].LibraryType, Is.EqualTo("artist"));
    }

    /// <summary>
    /// Every request carries the documented <c>X-Plex-*</c> identity headers and
    /// <c>Accept: application/json</c>, and NO token in the URL. The last is the rule the support
    /// article's own examples break, and it is the one that would put a live credential into every
    /// proxy log between here and the server.
    /// </summary>
    [Test]
    public async Task TheTokenGoesInTheHeaderAndNeverInTheUrl()
    {
        await using var server = Serving();

        await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        var requests = server.Requests;

        Assert.That(requests, Is.Not.Empty);

        foreach (var request in requests)
        {
            Assert.That(request.TokenInUrl, Is.False, $"token in the URL of {request.Path}");
            Assert.That(request.Accept, Does.Contain("application/json"));
        }

        // The library request carries the token; the identity request may or may not, and either is
        // correct because the route is documented as needing none.
        var libraryRequest = requests.Single(request => request.Path.EndsWith("/library/sections", StringComparison.Ordinal));

        Assert.That(libraryRequest.Token, Is.EqualTo(Token));
    }

    /// <summary>
    /// A Base URL sub-path deployment reaches its own routes. This is the check that a client
    /// composing from the ORIGIN would fail: the fixture answers 404 for any path that does not
    /// start with its configured prefix.
    /// </summary>
    [Test]
    public async Task ASubPathDeploymentReachesItsOwnRoutes()
    {
        await using var server = Serving();

        server.BaseUrlPath = "/plex/";

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(
            server.Requests.Last().Path,
            Is.EqualTo("/plex/library/sections"));
    }

    /// <summary>
    /// An account with no shared sections answers an empty container. That is a real answer, not a
    /// failure, and the difference matters: reporting it as an error would make a working install
    /// look broken.
    /// </summary>
    [Test]
    public async Task AnEmptySectionListIsAnAnswerNotAFailure()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections"] = _ =>
            (200, """{"MediaContainer":{"size":0}}""", "application/json");

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.Entries, Is.Empty);
        Assert.That(listing.HasMore, Is.False);
    }

    // ---- status mapping ---------------------------------------------------------

    /// <summary>
    /// The seven answers that mean seven different things, each measured through a real socket.
    /// </summary>
    /// <remarks>
    /// The expected value is asserted by NAME because <c>PlexStatus</c> is internal to the app
    /// assembly and a public test method cannot take it as a parameter. Naming the member keeps the
    /// assertion exact: a different outcome fails the test.
    /// </remarks>
    [TestCase(401, "TokenRejected")]
    [TestCase(403, "AccessDenied")]
    [TestCase(404, "Missing")]
    [TestCase(410, "Missing")]
    [TestCase(408, "TimedOut")]
    [TestCase(500, "Unreachable")]
    [TestCase(400, "Malformed")]
    public async Task StatusCodesMapToTheirOwnOutcomes(int status, string expected)
    {
        await using var server = new TestPlexServer { ForcedStatus = status };

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// <para><b>503 is its own outcome.</b> PMS answers every route with it while its startup
    /// maintenance runs, and the documented behaviour is that it recovers by itself. Reporting it
    /// as unreachable would send a person to check a network that is working.</para>
    /// </summary>
    [Test]
    public async Task MaintenanceIsItsOwnOutcome()
    {
        await using var server = new TestPlexServer { InMaintenance = true };

        server.Routes["GET /library/sections"] = _ => (200, TestPlexServer.SectionsBody(), "application/json");

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Maintenance));
    }

    /// <summary>
    /// A redirect is refused rather than followed, and reported as "the address is not the one that
    /// answers" rather than as an outage - a redirect is how a credential changes origin.
    /// </summary>
    [Test]
    public async Task ARedirectIsRefusedRatherThanFollowed()
    {
        await using var target = Serving();
        await using var server = new TestPlexServer { RedirectTo = target.BaseUrl + "/library/sections" };

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Malformed));

        // The target was never contacted: the credential did not travel.
        Assert.That(target.Requests, Is.Empty);
    }

    /// <summary>
    /// A server that accepts and never answers ends as a deadline, and the caller's own
    /// cancellation is told apart from it - the two lead to different UI.
    /// </summary>
    [Test]
    public async Task AServerThatNeverAnswersTimesOut()
    {
        await using var server = new TestPlexServer { NeverAnswers = true };

        var listing = await PlexClient.ListSectionsAsync(
            Server(server),
            Credential(server),
            Token,
            Source,
            TimeSpan.FromMilliseconds(300));

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.TimedOut));
    }

    [Test]
    public async Task ACancelledCallIsCancelledRatherThanTimedOut()
    {
        await using var server = new TestPlexServer { NeverAnswers = true };

        using var cancel = new CancellationTokenSource();

        var call = PlexClient.ListSectionsAsync(
            Server(server), Credential(server), Token, Source, TimeSpan.FromSeconds(30), cancel.Token);

        cancel.CancelAfter(150);

        var listing = await call;

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Cancelled));
    }

    // ---- levels and paging ------------------------------------------------------

    /// <summary>
    /// A film section is flat, and its items are described by the fields a card needs. The
    /// duration is MILLISECONDS - the one place the three media servers disagree on a unit.
    /// </summary>
    [Test]
    public async Task AFilmSectionListsItsItemsWithMillisecondDurations()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(
                0,
                2,
                2,
                (TestPlexServer.Ids.FirstMovie, "Probe Movie"),
                (TestPlexServer.Ids.SecondMovie, "Zoolander")), "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 0, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(2));

        Assert.That(listing.Entries[0].Id, Is.EqualTo("1"));
        Assert.That(listing.Entries[0].Name, Is.EqualTo("Probe Movie"));
        Assert.That(listing.Entries[0].Kind, Is.EqualTo(PlexMediaKind.Video));
        Assert.That(listing.Entries[0].Duration, Is.EqualTo(TimeSpan.FromMilliseconds(5129000)));
        Assert.That(listing.Entries[1].Duration, Is.EqualTo(TimeSpan.FromMilliseconds(5129000)));
    }

    /// <summary>
    /// A season is a container and an episode is a leaf: the type decides, because PMS has no "is
    /// folder" member on a metadata item.
    /// </summary>
    [Test]
    public async Task ContainersAndLeavesAreDistinguishedByType()
    {
        await using var server = Serving();

        server.Routes["GET /library/metadata/41/children"] = _ =>
            (200, TestPlexServer.SeasonPageBody(("42", "Season 1")), "application/json");

        server.Routes["GET /library/metadata/42/children"] = _ =>
            (200, TestPlexServer.EpisodePageBody(("43", "Pilot")), "application/json");

        var seasons = await PlexClient.ListChildrenAsync(
            Server(server), Credential(server), Token, Source, "41", 0, PlexClient.ProbeTimeout);

        Assert.That(seasons.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(seasons.Entries[0].IsFolder, Is.True);
        Assert.That(seasons.Entries[0].Kind, Is.EqualTo(PlexMediaKind.Video));

        var episodes = await PlexClient.ListChildrenAsync(
            Server(server), Credential(server), Token, Source, "42", 0, PlexClient.ProbeTimeout);

        Assert.That(episodes.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(episodes.Entries[0].IsFolder, Is.False);
        Assert.That(episodes.Entries[0].Kind, Is.EqualTo(PlexMediaKind.Video));

        // An episode says which SERIES it belongs to, which is what makes a flat list readable.
        Assert.That(episodes.Entries[0].SeriesName, Is.EqualTo("Probe Series"));
        Assert.That(episodes.Entries[0].IndexNumber, Is.EqualTo(1));
    }

    /// <summary>
    /// A music library is artist &gt; albums &gt; tracks, and the three levels are classified into
    /// the music half.
    /// </summary>
    [Test]
    public async Task AMusicLibraryIsClassifiedIntoTheMusicHalf()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/3/all"] = _ =>
            (200, TestPlexServer.TrackPageBody(("53", "A Track")), "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "3", 0, PlexClient.ProbeTimeout);

        Assert.That(listing.Entries[0].Kind, Is.EqualTo(PlexMediaKind.Audio));
    }

    /// <summary>
    /// Both documented paging headers are sent, and the cursor follows the SERVER's answer rather
    /// than the request.
    /// </summary>
    [Test]
    public async Task ThePagingHeadersAreSent()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(
                2, 2, 5, (TestPlexServer.Ids.SecondMovie, "Third"), ("1050", "Fourth")), "application/json");

        await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 2, PlexClient.ProbeTimeout);

        var request = server.Requests.Single(seen => seen.Path.EndsWith("/library/sections/1/all", StringComparison.Ordinal));

        Assert.That(request.ContainerStart, Is.EqualTo("2"));
        Assert.That(request.ContainerSize, Is.EqualTo(PlexClient.PageSize.ToString()));
    }

    /// <summary>
    /// The answer's own <c>offset</c>/<c>size</c>/<c>totalSize</c> decide where the next page
    /// begins. The documentation warns a response "might include a different number of items than
    /// what was requested", so a cursor built from the request would skip or repeat items.
    /// </summary>
    [Test]
    public async Task TheNextOffsetFollowsTheServersAnswer()
    {
        await using var server = Serving();

        // Asked for offset 2 with a page size of 100; the server answered a page of 2 starting at
        // offset 2, in a collection of 5.
        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(
                2, 2, 5, ("1050", "A"), ("1051", "B")), "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 2, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.Offset, Is.EqualTo(2));
        Assert.That(listing.ServerPageLength, Is.EqualTo(2));
        Assert.That(listing.TotalSize, Is.EqualTo(5));
        Assert.That(listing.NextOffset, Is.EqualTo(4));
        Assert.That(listing.HasMore, Is.True);
    }

    /// <summary>
    /// The last page says there is nothing more, which is what stops "load more" from being
    /// offered forever.
    /// </summary>
    [Test]
    public async Task TheLastPageSaysThereIsNoMore()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(
                4, 1, 5, ("1052", "C")), "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 4, PlexClient.ProbeTimeout);

        Assert.That(listing.NextOffset, Is.EqualTo(5));
        Assert.That(listing.HasMore, Is.False);
    }

    /// <summary>
    /// A server that omits the paging fields entirely still produces a usable listing whose cursor
    /// is the requested offset plus what it actually sent.
    /// </summary>
    [Test]
    public async Task AnAnswerWithoutPagingFieldsStillAdvancesTheCursor()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ => (200, """
            {"MediaContainer":{"Metadata":[
              {"ratingKey":"1","type":"movie","title":"A","duration":1000},
              {"ratingKey":"2","type":"movie","title":"B","duration":1000}
            ]}}
            """, "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 7, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.Offset, Is.EqualTo(7));
        Assert.That(listing.ServerPageLength, Is.EqualTo(2));
        Assert.That(listing.NextOffset, Is.EqualTo(9));

        // No total reported means "this is the whole level as far as I know", so no "load more".
        Assert.That(listing.HasMore, Is.False);
    }

    /// <summary>
    /// Elements the routes cannot take are skipped rather than failing the page, and the paging
    /// cursor still advances by what the SERVER sent - which is what stops a level that is mostly
    /// filtered out from re-requesting the same page forever.
    /// </summary>
    [Test]
    public async Task UnusableElementsAreSkippedAndStillCountForPaging()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ => (200, """
            {"MediaContainer":{"offset":0,"size":4,"totalSize":4,"Metadata":[
              {"ratingKey":"1","type":"movie","title":"Good"},
              {"ratingKey":"has/slash","type":"movie","title":"Bad"},
              {"type":"movie","title":"No id"},
              "not an object",
              {"ratingKey":"2","type":"movie","title":"Also good"}
            ]}}
            """, "application/json");

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 0, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(2));

        // server said four; five were in the array but the container's own size is the cursor.
        Assert.That(listing.ServerPageLength, Is.EqualTo(4));
        Assert.That(listing.NextOffset, Is.EqualTo(4));
    }

    /// <summary>
    /// A section id and a ratingKey reach different routes, which is what the level letter in a
    /// card's path exists to keep straight - and the fixture's section "1" and first film "1" are
    /// the same string.
    /// </summary>
    [Test]
    public async Task ASectionAndAnItemReachDifferentRoutes()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(0, 1, 1, ("1", "Probe Movie")), "application/json");

        server.Routes["GET /library/metadata/1/children"] = _ =>
            (200, TestPlexServer.SeasonPageBody(("42", "Season 1")), "application/json");

        var section = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, "1", 0, PlexClient.ProbeTimeout);

        var item = await PlexClient.ListChildrenAsync(
            Server(server), Credential(server), Token, Source, "1", 0, PlexClient.ProbeTimeout);

        Assert.That(section.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(item.Status, Is.EqualTo(PlexStatus.Available));

        Assert.That(
            server.Requests.Any(request => request.Path.EndsWith("/library/sections/1/all", StringComparison.Ordinal)),
            Is.True);

        Assert.That(
            server.Requests.Any(request => request.Path.EndsWith("/library/metadata/1/children", StringComparison.Ordinal)),
            Is.True);
    }

    // ---- playback resolution ----------------------------------------------------

    /// <summary>
    /// One playable item resolves to its <c>/library/parts/…</c> URL, and the part's own
    /// <c>file</c> attribute - a path on the SERVER's disk, in the documentation's own sample - is
    /// never used.
    /// </summary>
    [Test]
    public async Task APlayableItemResolvesToItsPartUrl()
    {
        await using var server = Serving();

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200, TestPlexServer.PlayableItemBody("1049", "/library/parts/827/file.mkv"), "application/json");

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), Credential(server), Token, Source, "1049", PlexClient.ProbeTimeout);

        Assert.That(playback.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(playback.IsUsable, Is.True);
        Assert.That(playback.NeedsCredential, Is.True);
        Assert.That(playback.Container, Is.EqualTo("mkv"));

        Assert.That(playback.Uri!.AbsoluteUri, Is.EqualTo(server.Url("library/parts/827/file.mkv")));

        // The server-side file path must not appear anywhere in what will be played.
        Assert.That(playback.Uri.AbsoluteUri, Does.Not.Contain("O:"));
        Assert.That(playback.Uri.AbsoluteUri, Does.Not.Contain("Media"));
    }

    /// <summary>
    /// Under a Base URL sub-path the part URL is composed onto it, which is what makes a
    /// reverse-proxied deployment work.
    /// </summary>
    [Test]
    public async Task APartUrlFollowsTheBaseUrlSubPath()
    {
        await using var server = Serving();

        server.BaseUrlPath = "/plex/";

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200, TestPlexServer.PlayableItemBody("1049", "/library/parts/827/file.mkv"), "application/json");

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), Credential(server), Token, Source, "1049", PlexClient.ProbeTimeout);

        Assert.That(playback.IsUsable, Is.True);
        Assert.That(
            playback.Uri!.AbsoluteUri,
            Is.EqualTo(server.BaseUrl + "/plex/library/parts/827/file.mkv"));
    }

    /// <summary>
    /// An item with no media, no part, or a part that is not a library-part path is a refusal about
    /// the ITEM rather than an unreadable answer about the server.
    /// </summary>
    /// <remarks>
    /// The transcode case is the one that matters most: PMS CAN serve <c>/video/:/transcode/…</c>,
    /// and playing it would be a stream this app does not implement and the person does not own.
    /// </remarks>
    [TestCase("""{"MediaContainer":{"size":1,"Metadata":[{"ratingKey":"1049","type":"movie","title":"X"}]}}""")]
    [TestCase("""{"MediaContainer":{"size":1,"Metadata":[{"ratingKey":"1049","type":"movie","title":"X","Media":[]}]}}""")]
    [TestCase("""{"MediaContainer":{"size":1,"Metadata":[{"ratingKey":"1049","type":"movie","title":"X","Media":[{"Part":[]}]}]}}""")]
    [TestCase("""{"MediaContainer":{"size":1,"Metadata":[{"ratingKey":"1049","type":"movie","title":"X","Media":[{"Part":[{"key":"/video/:/transcode/universal/start.m3u8"}]}]}]}}""")]
    [TestCase("""{"MediaContainer":{"size":1,"Metadata":[{"ratingKey":"1049","type":"movie","title":"X","Media":[{"Part":[{"key":"http://other/library/parts/1/a.mkv"}]}]}]}}""")]
    public void AnItemWithNoUsablePartIsRefused(string body)
    {
        var source = PlexClient.SelectPlaybackSource(body);

        Assert.That(source.IsUsable, Is.False);
        Assert.That(source.Status, Is.EqualTo(PlexStatus.Unsupported));
    }

    /// <summary>A body that is not JSON at all is a statement about the SERVER, not about the item.</summary>
    [TestCase("<html>not json</html>")]
    [TestCase("")]
    [TestCase("[]")]
    public void AnUnreadableAnswerIsMalformed(string body)
    {
        Assert.That(
            PlexClient.SelectPlaybackSource(body).Status,
            Is.EqualTo(PlexStatus.Malformed));
    }

    // ---- which VERSION of an item may be played ---------------------------------

    /// <summary>
    /// <b>A version is one file or it is not playable.</b> An item split across several parts is a
    /// real thing, and playing its first segment plays half a film and then ends - which the
    /// person sees as a broken file. The refusal is about the ITEM, so it is
    /// <see cref="PlexStatus.Unsupported"/>.
    /// </summary>
    [Test]
    public void AnItemWhoseOnlyVersionIsSplitIsRefused()
    {
        var body = TestPlexServer.ItemBodyWith(
            "movie",
            """
            [
              {
                "id": 827,
                "container": "mkv",
                "Part": [
                  { "id": "827", "key": "/library/parts/827/part1.mkv", "container": "mkv" },
                  { "id": "828", "key": "/library/parts/828/part2.mkv", "container": "mkv" }
                ]
              }
            ]
            """);

        var source = PlexClient.SelectPlaybackSource(body);

        Assert.That(source.IsUsable, Is.False);
        Assert.That(source.Status, Is.EqualTo(PlexStatus.Unsupported));
    }

    /// <summary>
    /// A split version does not hide a single-file one: the item is still playable, and the file
    /// chosen is the server's FIRST single-file version rather than the first part of the split one.
    /// </summary>
    [Test]
    public void ASingleFileVersionIsPlayedEvenWhenASplitOneIsListedFirst()
    {
        var body = TestPlexServer.ItemBodyWith(
            "movie",
            """
            [
              {
                "id": 827,
                "container": "mkv",
                "Part": [
                  { "id": "827", "key": "/library/parts/827/part1.mkv", "container": "mkv" },
                  { "id": "828", "key": "/library/parts/828/part2.mkv", "container": "mkv" }
                ]
              },
              {
                "id": 900,
                "container": "mp4",
                "Part": [
                  { "id": "900", "key": "/library/parts/900/whole.mp4", "container": "mp4" }
                ]
              }
            ]
            """);

        var source = PlexClient.SelectPlaybackSource(body);

        Assert.That(source.IsUsable, Is.True);
        Assert.That(source.PartKey, Is.EqualTo("/library/parts/900/whole.mp4"));
        Assert.That(source.Container, Is.EqualTo("mp4"));
    }

    /// <summary>
    /// Several single-file versions resolve to the SAME one every time - the first in the server's
    /// order - so a film with a 4K and a 1080p copy does not alternate between them.
    /// </summary>
    [Test]
    public void SeveralSingleFileVersionsResolveStablyToTheFirst()
    {
        var body = TestPlexServer.ItemBodyWith(
            "movie",
            """
            [
              {
                "id": 827,
                "container": "mkv",
                "Part": [ { "id": "827", "key": "/library/parts/827/first.mkv", "container": "mkv" } ]
              },
              {
                "id": 828,
                "container": "mp4",
                "Part": [ { "id": "828", "key": "/library/parts/828/second.mp4", "container": "mp4" } ]
              }
            ]
            """);

        var first = PlexClient.SelectPlaybackSource(body);
        var again = PlexClient.SelectPlaybackSource(body);

        Assert.That(first.IsUsable, Is.True);
        Assert.That(first.PartKey, Is.EqualTo("/library/parts/827/first.mkv"));
        Assert.That(first.Container, Is.EqualTo("mkv"));
        Assert.That(again.PartKey, Is.EqualTo(first.PartKey));
    }

    /// <summary>
    /// A picture is not a film, and its part key has the same shape as one. Both the ITEM's type
    /// and a VERSION's own type are read: a photo library answers <c>Media</c> whose part carries
    /// the image, and handing that to mpv plays a JPEG.
    /// </summary>
    [TestCase("photo", "video")]
    [TestCase("photoalbum", "video")]
    [TestCase("movie", "photo")]
    public void APictureIsNotOfferedAsAStream(string itemType, string mediaType)
    {
        var body = TestPlexServer.ItemBodyWith(
            itemType,
            $$"""
            [
              {
                "id": 827,
                "type": "{{mediaType}}",
                "Part": [ { "id": "827", "key": "/library/parts/827/image.jpg", "container": "jpg" } ]
              }
            ]
            """);

        var source = PlexClient.SelectPlaybackSource(body);

        Assert.That(source.IsUsable, Is.False);
        Assert.That(source.Status, Is.EqualTo(PlexStatus.Unsupported));
    }

    /// <summary>
    /// A version that declares no type is not a picture: the documentation's own samples omit it,
    /// and "the server did not say" must not withhold a film.
    /// </summary>
    [Test]
    public void AVersionWithNoDeclaredTypeIsStillPlayable()
    {
        var body = TestPlexServer.ItemBodyWith(
            "movie",
            """
            [
              {
                "id": 827,
                "Part": [ { "id": "827", "key": "/library/parts/827/film.mkv", "container": "mkv" } ]
              }
            ]
            """);

        var source = PlexClient.SelectPlaybackSource(body);

        Assert.That(source.IsUsable, Is.True);
        Assert.That(source.PartKey, Is.EqualTo("/library/parts/827/film.mkv"));
    }

    /// <summary>
    /// <b>The changestamp shape plays end to end.</b> The documented
    /// <c>/library/parts/{partId}/{changestamp}/{filename}</c> key resolves to a URL on the
    /// configured server, and the part request that follows carries the token in a header.
    /// </summary>
    [Test]
    public async Task AChangestampPartKeyResolvesAndStreams()
    {
        await using var server = Serving();

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200, TestPlexServer.PlayableItemBody("1049", "/library/parts/872/1348327790/file.mkv"), "application/json");

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), Credential(server), Token, Source, "1049", PlexClient.ProbeTimeout);

        Assert.That(playback.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(playback.IsUsable, Is.True);
        Assert.That(
            playback.Uri!.AbsoluteUri,
            Is.EqualTo(server.Url("library/parts/872/1348327790/file.mkv")));
    }

    /// <summary>
    /// And a split item answers the caller with a sentence rather than a stream, end to end.
    /// </summary>
    [Test]
    public async Task ASplitItemResolvesToARefusal()
    {
        await using var server = Serving();

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200,
             TestPlexServer.ItemBodyWith(
                 "movie",
                 """
                 [
                   {
                     "id": 827,
                     "container": "mkv",
                     "Part": [
                       { "id": "827", "key": "/library/parts/827/part1.mkv", "container": "mkv" },
                       { "id": "828", "key": "/library/parts/828/part2.mkv", "container": "mkv" }
                     ]
                   }
                 ]
                 """),
             "application/json");

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), Credential(server), Token, Source, "1049", PlexClient.ProbeTimeout);

        Assert.That(playback.IsUsable, Is.False);
        Assert.That(playback.Status, Is.EqualTo(PlexStatus.Unsupported));
        Assert.That(playback.Uri, Is.Null);
    }

    /// <summary>
    /// The part-path boundary, stated exhaustively: this value becomes a URL this app fetches with
    /// a live credential attached by the relay, so every way it could name something else is
    /// refused rather than sanitised.
    /// </summary>
    /// <remarks>
    /// <para>The query case is Plex's own hazard: <c>?X-Plex-Token=…</c> is a documented
    /// transport, so a part key carrying one would be a second place the credential
    /// lives.</para>
    ///
    /// <para><b>Both published shapes are accepted.</b> "Get a media part" documents
    /// <c>/library/parts/{partId}/{changestamp}/{filename}</c> - its own example is
    /// <c>/library/parts/872/1348327790/file.mkv</c> - while the older
    /// <c>/library/parts/827/file.mkv</c> still appears in the same reference's responses. The
    /// changestamp is the documented INTEGER; a non-numeric one is not that parameter.</para>
    ///
    /// <para><b>The escaped cases are the ones a raw-segment check cannot see.</b>
    /// <c>%2F</c>, <c>%5C</c>, <c>%00</c>, <c>%2E</c> and <c>%2E%2E</c> all decode to something
    /// that is not a file name, and <c>%2E%2E</c> was measured to fold the whole key back to
    /// <c>/library/parts/</c> once <see cref="Uri"/> resolved it.</para>
    /// </remarks>
    [TestCase("/library/parts/827/file.mkv", true)]
    [TestCase("/library/parts/1/a", true)]
    [TestCase("/library/parts/1/file%20name.mkv", true)]
    [TestCase("/library/parts/1/file-name_x.mkv", true)]
    [TestCase("/library/parts/872/1348327790/file.mkv", true)]
    [TestCase("/library/parts/1/0/x.mkv", true)]
    [TestCase("/library/parts/1/1348327790/file%20name.mkv", true)]
    [TestCase("/library/parts/1/1348327790/fi%23le.mkv", true)]
    // Ambiguous on its face, and resolved the older shape's way: a FILE may be named with digits,
    // so /library/parts/827/1348327790 is the part 827 whose file is called "1348327790". The
    // changestamp shape needs its file segment to be a key at all.
    [TestCase("/library/parts/827/1348327790", true)]
    [TestCase("", false)]
    [TestCase("/library/parts/827", false)]
    [TestCase("/library/parts/827/", false)]
    [TestCase("/library/parts/x827/file.mkv", false)]
    [TestCase("/library/parts/827/file.mkv?X-Plex-Token=abc", false)]
    [TestCase("/library/parts/827/file.mkv#frag", false)]
    [TestCase("//library/parts/827/file.mkv", false)]
    [TestCase("http://host/library/parts/827/file.mkv", false)]
    [TestCase("/library/parts/../../etc/passwd", false)]
    [TestCase("/library/parts/827/../other", false)]
    [TestCase("/library/parts/827/..", false)]
    [TestCase("/library/parts/827/a/b", false)]
    [TestCase("/library/parts/872/1348327790/file.mkv/extra", false)]
    [TestCase("/library/parts/827/abc/file.mkv", false)]
    [TestCase("/library/parts/827/-1/file.mkv", false)]
    [TestCase("/library/parts/827/1.5/file.mkv", false)]
    [TestCase("/library/parts/827/1348327790/", false)]
    [TestCase("/library/parts/827/%2E%2E", false)]
    [TestCase("/library/parts/827/%2e%2e", false)]
    [TestCase("/library/parts/827/%2E", false)]
    [TestCase("/library/parts/827/..%2Fother", false)]
    [TestCase("/library/parts/827/a%2Fb.mkv", false)]
    [TestCase("/library/parts/827/a%2fb.mkv", false)]
    [TestCase("/library/parts/827/a%5Cb.mkv", false)]
    [TestCase("/library/parts/827/a%00b.mkv", false)]
    [TestCase("/library/parts/827/a%0Ab.mkv", false)]
    [TestCase("/library/parts/827/a%zzb.mkv", false)]
    [TestCase("/library/parts/827/a%2.mkv", false)]
    [TestCase("/library/parts/827/a%.mkv", false)]
    [TestCase("/library/parts/827/a b.mkv", false)]
    [TestCase("/video/:/transcode/universal/start.m3u8", false)]
    [TestCase("/library/metadata/1049", false)]
    [TestCase("O:\\Media\\Movies\\file.mkv", false)]
    public void PartPathsAreWhitelisted(string key, bool expected) =>
        Assert.That(PlexClient.IsPartPath(key), Is.EqualTo(expected));

    /// <summary>
    /// The changestamp is read out of the key, and being the documented INTEGER is the whole rule:
    /// the older two-segment shape reports none.
    /// </summary>
    [Test]
    public void ThePartKeyReportsWhichShapeTheServerUsed()
    {
        Assert.That(
            PlexClient.TrySplitPartPath("/library/parts/827/file.mkv", out var oldId, out var noStamp, out var oldFile),
            Is.True);

        Assert.That(oldId, Is.EqualTo("827"));
        Assert.That(noStamp, Is.Empty);
        Assert.That(oldFile, Is.EqualTo("file.mkv"));

        Assert.That(
            PlexClient.TrySplitPartPath(
                "/library/parts/872/1348327790/file.mkv", out var id, out var stamp, out var file),
            Is.True);

        Assert.That(id, Is.EqualTo("872"));
        Assert.That(stamp, Is.EqualTo("1348327790"));
        Assert.That(file, Is.EqualTo("file.mkv"));
    }

    /// <summary>
    /// A part URL is composed only from a validated key, and it lands on the configured server.
    /// </summary>
    [Test]
    public void APartUrlIsComposedFromTheBaseUrlAndTheKey()
    {
        Assert.That(PlexServerUri.TryNormalize("https://host/plex", out var server, out _), Is.True);

        Assert.That(
            PlexClient.TryComposePartUrl(server, "/library/parts/827/file.mkv", out var url),
            Is.True);

        Assert.That(url.AbsoluteUri, Is.EqualTo("https://host/plex/library/parts/827/file.mkv"));
        Assert.That(server!.Contains(url), Is.True);
    }

    /// <summary>
    /// <b>The round-2 contract.</b> Both published part shapes compose, they keep the exact bytes
    /// the server published, and the result stays inside
    /// <c>&lt;Base URL&gt;/library/parts/</c> with no query, no fragment and no origin move.
    /// </summary>
    [TestCase("https://host", "/library/parts/827/file.mkv", "https://host/library/parts/827/file.mkv")]
    [TestCase("https://host/plex", "/library/parts/827/file.mkv", "https://host/plex/library/parts/827/file.mkv")]
    [TestCase(
        "https://host",
        "/library/parts/872/1348327790/file.mkv",
        "https://host/library/parts/872/1348327790/file.mkv")]
    [TestCase(
        "https://host/plex",
        "/library/parts/872/1348327790/file.mkv",
        "https://host/plex/library/parts/872/1348327790/file.mkv")]
    [TestCase("http://192.168.1.10:32400", "/library/parts/1/0/a.mkv", "http://192.168.1.10:32400/library/parts/1/0/a.mkv")]
    [TestCase("https://host/plex", "/library/parts/1/file%20name.mkv", "https://host/plex/library/parts/1/file%20name.mkv")]
    [TestCase("https://host/plex", "/library/parts/1/2/fi%23le.mkv", "https://host/plex/library/parts/1/2/fi%23le.mkv")]
    public void BothPublishedPartShapesComposeInsideThePartsRoot(string address, string key, string expected)
    {
        Assert.That(PlexServerUri.TryNormalize(address, out var server, out _), Is.True);
        Assert.That(PlexClient.TryComposePartUrl(server, key, out var url), Is.True);

        Assert.That(url.AbsoluteUri, Is.EqualTo(expected));
        Assert.That(url.Query, Is.Empty);
        Assert.That(url.Fragment, Is.Empty);
        Assert.That(url.Scheme, Is.EqualTo(server!.Uri.Scheme));
        Assert.That(url.Host, Is.EqualTo(server.Uri.Host));
        Assert.That(url.Port, Is.EqualTo(server.Uri.Port));
        Assert.That(url.AbsolutePath, Does.StartWith(server.BaseUrlPath + "library/parts/"));
        Assert.That(server.Contains(url), Is.True);
    }

    [TestCase("/library/parts/827/file.mkv?X-Plex-Token=abc")]
    [TestCase("http://other/library/parts/1/a")]
    [TestCase("/library/parts/../x/y")]
    [TestCase("")]
    [TestCase("/library/parts/827/%2E%2E")]
    [TestCase("/library/parts/827/a%2Fb.mkv")]
    [TestCase("/library/parts/827/%2E%2E/x")]
    [TestCase("/library/parts/872/1348327790/..%2F..%2Fetc%2Fpasswd")]
    public void AHostilePartKeyComposesNothing(string key)
    {
        Assert.That(PlexServerUri.TryNormalize("https://host/plex", out var server, out _), Is.True);

        Assert.That(PlexClient.TryComposePartUrl(server, key, out _), Is.False);
    }

    /// <summary>
    /// <b>The final candidate is checked, not just the key.</b> A key that passes the segment rules
    /// must still compose to a URL under the Base URL <i>plus</i> <c>library/parts/</c>, on the same
    /// origin, with no query and no fragment - so a composition that <see cref="Uri"/> rewrote is
    /// refused rather than sent.
    /// </summary>
    [Test]
    public void TheComposedUrlIsCheckedAsAUrl()
    {
        // A proxy under a sub-path: the parts root includes it, and the key stays root-relative
        // to the PMS rather than to the proxy.
        Assert.That(PlexServerUri.TryNormalize("https://host/plex/media", out var under, out _), Is.True);
        Assert.That(PlexClient.TryComposePartUrl(under, "/library/parts/1/a.mkv", out var url), Is.True);

        Assert.That(url.AbsoluteUri, Is.EqualTo("https://host/plex/media/library/parts/1/a.mkv"));
        Assert.That(url.AbsolutePath, Does.StartWith(under!.BaseUrlPath + "library/parts/"));

        // And the containment helper agrees, which is the same comparison the relay uses.
        Assert.That(under.Contains(url), Is.True);
    }

    // ---- the credential boundary -------------------------------------------------

    /// <summary>
    /// The client refuses to send anything with a credential that does not belong to the server, or
    /// with another credential's token. Each of these is a crossover that would put one server's
    /// secret on another's wire.
    /// </summary>
    [Test]
    public async Task ACredentialForAnotherServerSendsNothing()
    {
        await using var server = Serving();

        var wrong = new PlexCredential(
            Token,
            PlexCredential.IdentityOf(new PlexServer(new Uri("https://elsewhere/"), "/")),
            "m",
            PlexCredential.NewRevision());

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), wrong, Token, Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Refused));
        Assert.That(server.Requests, Is.Empty);
    }

    [Test]
    public async Task ATokenThatIsNotTheCredentialsSendsNothing()
    {
        await using var server = Serving();

        var listing = await PlexClient.ListSectionsAsync(
            Server(server), Credential(server, "one-token"), "another-token", Source, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Refused));
        Assert.That(server.Requests, Is.Empty);
    }

    /// <summary>
    /// A wrong-shaped section id or ratingKey is refused before a request is made, which is what
    /// keeps a hand-edited value from composing a route that names something else.
    /// </summary>
    [TestCase("1/2")]
    [TestCase("../1")]
    [TestCase("")]
    public async Task AWrongShapedSectionIdSendsNothing(string sectionId)
    {
        await using var server = Serving();

        var listing = await PlexClient.ListSectionItemsAsync(
            Server(server), Credential(server), Token, Source, sectionId, 0, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Refused));
        Assert.That(server.Requests, Is.Empty);
    }

    [TestCase("1/2")]
    [TestCase("../1")]
    [TestCase("")]
    public async Task AWrongShapedRatingKeySendsNothing(string ratingKey)
    {
        await using var server = Serving();

        var listing = await PlexClient.ListChildrenAsync(
            Server(server), Credential(server), Token, Source, ratingKey, 0, PlexClient.ProbeTimeout);

        Assert.That(listing.Status, Is.EqualTo(PlexStatus.Refused));
        Assert.That(server.Requests, Is.Empty);
    }

    // ---- the wire ---------------------------------------------------------------

    /// <summary>
    /// The browser's own request path, driven end to end, so the layers above the client are
    /// measured against a real answer rather than a synthesized one.
    /// </summary>
    [Test]
    public async Task TheBrowserListsSectionsAndOneLevel()
    {
        await using var server = Serving();

        server.Routes["GET /library/sections/1/all"] = _ =>
            (200, TestPlexServer.MoviePageBody(0, 1, 1, ("1049", "Zoolander")), "application/json");

        var source = new RemoteMediaSource(
            Source, "Plex", server.BaseUrl + server.BaseUrlPath, RemoteMediaKinds.Video, RemoteProtocols.Plex);

        var sections = await PlexBrowser.ListSectionsAsync(
            source, Credential(server), Token, PlexClient.ProbeTimeout);

        Assert.That(sections.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(sections.Entries, Has.Count.EqualTo(3));

        var items = await PlexBrowser.ListLevelAsync(
            source, Credential(server), Token, PlexLevel.ForSection("1"), 0, PlexClient.ProbeTimeout);

        Assert.That(items.Status, Is.EqualTo(PlexStatus.Available));
        Assert.That(items.Entries, Has.Count.EqualTo(1));
        Assert.That(items.Entries[0].Name, Is.EqualTo("Zoolander"));
    }

    /// <summary>
    /// The browser refuses a source whose configured address is not the one the credential was
    /// minted for, before a socket is opened.
    /// </summary>
    [Test]
    public async Task TheBrowserRefusesAMismatchedSource()
    {
        await using var server = Serving();

        var source = new RemoteMediaSource(
            Source, "elsewhere", "https://other:32400/", RemoteMediaKinds.Video, RemoteProtocols.Plex);

        var sections = await PlexBrowser.ListSectionsAsync(
            source, Credential(server), Token, PlexClient.ProbeTimeout);

        Assert.That(sections.Status, Is.EqualTo(PlexStatus.Refused));
        Assert.That(server.Requests, Is.Empty);
    }

    /// <summary>
    /// The whole playback chain, measured: resolve the part URL from the server, hand it to the
    /// existing relay, and read the bytes back with a Range request answered <c>206</c> and an
    /// exact <c>Content-Range</c>. This is the property seeking depends on, and it is the one
    /// assertion that ties the Plex part route to the relay engine the other protocols use.
    /// </summary>
    [Test]
    public async Task TheRelayServesThePartWithRangeSupport()
    {
        await using var server = Serving();

        var bytes = new byte[64 * 1024];

        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)(i % 251);

        server.StreamBody = bytes;

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200, TestPlexServer.PlayableItemBody("1049", "/library/parts/827/file.mkv"), "application/json");

        var credential = Credential(server);

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), credential, Token, Source, "1049", PlexClient.ProbeTimeout);

        Assert.That(playback.IsUsable, Is.True);

        // The relay is the engine every credentialed protocol already uses; the Plex-specific part
        // is the one header below.
        await using var relay = RemoteRelay.TryStart(
            playback.Uri,
            new RemoteRelayHeaders(request =>
                request.Headers.TryAddWithoutValidation("X-Plex-Token", PlexClient.Sanitize(Token))));

        Assert.That(relay, Is.Not.Null);

        using var client = new System.Net.Http.HttpClient();

        var request = new System.Net.Http.HttpRequestMessage(
            System.Net.Http.HttpMethod.Get, relay!.Url);

        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(8192, 12287);

        using var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(response.Content.Headers.ContentRange!.From, Is.EqualTo(8192));
        Assert.That(response.Content.Headers.ContentRange.To, Is.EqualTo(12287));
        Assert.That(response.Content.Headers.ContentRange.Length, Is.EqualTo(bytes.Length));

        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.That(body, Has.Length.EqualTo(4096));
        Assert.That(body, Is.EqualTo(bytes[8192..12288]));

        // The player was given a loopback URL, and the server's own request carried the token in
        // the header - never in the part URL the relay forwards.
        Assert.That(relay.Url.Host, Is.EqualTo("127.0.0.1"));

        var partRequest = server.Requests.Last();
        Assert.That(partRequest.Path, Does.EndWith("/library/parts/827/file.mkv"));
        Assert.That(partRequest.Token, Is.EqualTo(Token));
        Assert.That(partRequest.TokenInUrl, Is.False);
    }

    /// <summary>
    /// A relay whose owner has changed stops forwarding, which is the property that keeps a token
    /// from travelling after the source it belongs to was edited.
    /// </summary>
    [Test]
    public async Task ARelayWhoseOwnerChangedStopsForwarding()
    {
        await using var server = Serving();

        server.StreamBody = new byte[1024];

        server.Routes["GET /library/metadata/1049"] = _ =>
            (200, TestPlexServer.PlayableItemBody("1049", "/library/parts/827/file.mkv"), "application/json");

        var credential = Credential(server);
        var source = new RemoteMediaSource(
            Source, "Plex", server.BaseUrl + server.BaseUrlPath, RemoteMediaKinds.Video, RemoteProtocols.Plex);

        var playback = await PlexClient.ResolveStreamAsync(
            Server(server), credential, Token, Source, "1049", PlexClient.ProbeTimeout);

        var authority = PlexRelayAuthority.For(source, credential);

        Assert.That(authority, Is.Not.Null);

        // Every forward asks whether the grant still holds. A source that was repointed answers no.
        var repointed = false;

        await using var relay = RemoteRelay.TryStart(
            playback.Uri,
            new RemoteRelayHeaders(request =>
                request.Headers.TryAddWithoutValidation("X-Plex-Token", Token)),
            authority!.Value,
            _ => !repointed && authority.Value.StillHolds(source, credential));

        Assert.That(relay, Is.Not.Null);

        using var client = new System.Net.Http.HttpClient();

        // While the grant holds, the request is served.
        using (var first = await client.SendAsync(
            new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, relay!.Url)))
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        // After the source is repointed the same relay must not forward.
        repointed = true;

        var seen = server.Requests.Count;

        using (var second = await client.SendAsync(
            new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, relay.Url)))
        {
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Gone));
        }

        Assert.That(server.Requests, Has.Count.EqualTo(seen), "the relay contacted the server after its grant ended");
    }
}
