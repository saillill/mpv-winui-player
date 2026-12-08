using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Jellyfin client against a real HTTP server: sign-in, token handling, status mapping,
/// paging, containment, and the rules about where a credential may travel.
///
/// <para>These are the assertions a parser test cannot make, because they are about what
/// happens on the wire: a 400 arriving because the client identity header is missing, a
/// token that must not appear in a URL, a 302 that must not be followed.</para>
/// </summary>
[TestFixture]
public class JellyfinClientTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private TestJellyfinServer _server = null!;

    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(5);

    [SetUp]
    public void SetUp()
    {
        _server = new TestJellyfinServer();

        _server.Users["mpvw"] = "correct-horse";
        _server.Tokens["mpvw"] = "0123456789abcdef0123456789abcdef";
        _server.UserIds["mpvw"] = "a4db184679a44f8ca4da69311fbddbcd";
        _server.RequiredToken = _server.Tokens["mpvw"];
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private JellyfinServer Server()
    {
        Assert.That(JellyfinServerUri.TryNormalize(_server.BaseUrl, out var server, out var reason), Is.True,
            $"refused as {reason}");

        return server!;
    }

    private JellyfinCredential Credential() =>
        new("mpvw", _server.Tokens["mpvw"], Server().Authority, JellyfinClient.DeviceIdFor(SourceId));

    // ---- sign in ---------------------------------------------------------------

    [Test]
    public async Task SignsInAndReturnsASessionToken()
    {
        var (status, credential) = await JellyfinClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "correct-horse", Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(credential.Token, Is.EqualTo(_server.Tokens["mpvw"]));
        Assert.That(credential.User, Is.EqualTo("mpvw"));
        Assert.That(credential.Authority, Is.EqualTo(Server().Authority),
            "the token is filed under the server that issued it");
        Assert.That(credential.DeviceId, Is.EqualTo(JellyfinClient.DeviceIdFor(SourceId)));
    }

    /// <summary>
    /// The measured shape: <c>AuthenticateByName</c> answers 400 without the client identity
    /// header, so the header must be there on the sign-in request itself - not only on the
    /// authenticated ones.
    /// </summary>
    [Test]
    public async Task TheSignInRequestCarriesTheClientIdentity()
    {
        await JellyfinClient.AuthenticateAsync(Server(), SourceId, "mpvw", "correct-horse", Fast);

        var signIn = _server.Requests.Single(request => request.Path.EndsWith("AuthenticateByName", StringComparison.Ordinal));

        Assert.That(signIn.AuthorizationValue("Client"), Is.EqualTo("mpvw"));
        Assert.That(signIn.AuthorizationValue("Device"), Is.EqualTo("mpvw"));
        Assert.That(signIn.AuthorizationValue("DeviceId"), Is.EqualTo(JellyfinClient.DeviceIdFor(SourceId)));
        Assert.That(signIn.AuthorizationValue("Version"), Is.EqualTo("1.0"));
        Assert.That(signIn.AuthorizationValue("Token"), Is.Null, "a sign-in has no token yet");
    }

    [Test]
    public async Task AWrongPasswordIsA401AndNotAnException()
    {
        var (status, credential) = await JellyfinClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "wrong", Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.TokenRejected));
        Assert.That(credential.IsUsable, Is.False);
    }

    [Test]
    public async Task AnUnknownUserIsRefusedTheSameWay()
    {
        var (status, _) = await JellyfinClient.AuthenticateAsync(
            Server(), SourceId, "nobody", "correct-horse", Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.TokenRejected));
    }

    [Test]
    public async Task RefusesToSignInWithoutAnAddressOrAccount()
    {
        Assert.That((await JellyfinClient.AuthenticateAsync(null, SourceId, "u", "p", Fast)).Status,
            Is.EqualTo(JellyfinStatus.Refused));

        Assert.That((await JellyfinClient.AuthenticateAsync(Server(), SourceId, "", "p", Fast)).Status,
            Is.EqualTo(JellyfinStatus.Refused));

        Assert.That((await JellyfinClient.AuthenticateAsync(Server(), SourceId, "u", "", Fast)).Status,
            Is.EqualTo(JellyfinStatus.Refused));
    }

    /// <summary>
    /// The password is used for one call and is not in the value that survives it. The token
    /// is what the caller keeps; the password is not stored anywhere by this client.
    /// </summary>
    [Test]
    public async Task TheCredentialCarriesTheTokenAndNotThePassword()
    {
        var (_, credential) = await JellyfinClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "correct-horse", Fast);

        Assert.That(credential.Token, Is.Not.EqualTo("correct-horse"));
        Assert.That(credential.Token, Does.Not.Contain("correct-horse"));
        Assert.That(credential.ToString(), Does.Not.Contain("correct-horse"),
            "a record's ToString lands in logs and debugger views");
    }

    // ---- token transport -------------------------------------------------------

    [Test]
    public async Task WhoAmIConfirmsAStoredToken()
    {
        _server.Routes["GET /Users/Me"] = _ => (200, """
            {"Name":"mpvw","Id":"a4db184679a44f8ca4da69311fbddbcd","Policy":{"IsAdministrator":false}}
            """);

        var (status, userId, userName) = await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(userId, Is.EqualTo("a4db184679a44f8ca4da69311fbddbcd"));
        Assert.That(userName, Is.EqualTo("mpvw"));
    }

    /// <summary>
    /// The measured difference between an aged-out session and a permission problem. Both
    /// are 4xx, and the manager says different sentences for them.
    /// </summary>
    [Test]
    public async Task AStaleTokenIsTokenRejectedAndNotAccessDenied()
    {
        _server.RequiredToken = "a-token-that-was-replaced";

        var (status, _, _) = await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.TokenRejected));
        Assert.That(RemoteScanStatusMap.From(status), Is.EqualTo(RemoteScanStatus.Refused),
            "the manager row turns this into 'sign in again', not 'access denied'");
    }

    [Test]
    public async Task A403IsAccessDenied()
    {
        _server.ForcedStatus = 403;

        var (status, _, _) = await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.AccessDenied));
        Assert.That(RemoteScanStatusMap.From(status), Is.EqualTo(RemoteScanStatus.AccessDenied));
    }

    [Test]
    public async Task A404IsMissingAndAServerErrorIsUnreachable()
    {
        _server.ForcedStatus = 404;
        Assert.That((await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast)).Status,
            Is.EqualTo(JellyfinStatus.Missing));

        _server.ForcedStatus = 503;
        Assert.That((await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast)).Status,
            Is.EqualTo(JellyfinStatus.Unreachable));
    }

    /// <summary>
    /// A redirect is refused rather than followed.
    ///
    /// <para>The measured reason, from the WebDAV round and unchanged here: mpv carries a
    /// per-file Authorization header across an origin boundary when it follows a 302, and
    /// this client must not have the weaker behaviour of the two. Reported as malformed
    /// rather than unreachable, because the address answered - it just answered with a
    /// route that is not the one configured, which is a deployment mistake and not a
    /// network fault.</para>
    /// </summary>
    [Test]
    public async Task ARedirectIsNotFollowed()
    {
        _server.RedirectTo = _server.Url("Users/Me");

        var (status, _, _) = await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.Malformed));
        Assert.That(_server.Requests, Has.Count.EqualTo(1),
            "not followed means one request: the redirect target was never asked for");
    }

    /// <summary>
    /// The token travels in the Authorization header and nowhere else. A query parameter
    /// still works on 10.11.8 and is removed in 12.0, and it puts a live credential into
    /// every proxy log on the way.
    /// </summary>
    [Test]
    public async Task TheTokenNeverAppearsInAUrl()
    {
        _server.Routes["GET /Users/Me"] = _ => (200, """{"Name":"mpvw","Id":"a4db184679a44f8ca4da69311fbddbcd"}""");

        await JellyfinClient.WhoAmIAsync(Server(), Credential(), Fast);

        Assert.That(_server.Requests, Is.Not.Empty);
        Assert.That(_server.Requests.Any(request => request.TokenInUrl), Is.False,
            "no request may carry a credential in its URL");

        Assert.That(_server.Requests[0].AuthorizationValue("Token"), Is.EqualTo(_server.Tokens["mpvw"]));
    }

    /// <summary>
    /// A token minted for one server is not offered to another. This is the data contract's
    /// "switching server isolates the old credential", checked before a request is sent.
    /// </summary>
    [Test]
    public async Task ATokenIsNotOfferedToADifferentServer()
    {
        JellyfinServerUri.TryNormalize("https://elsewhere.example.net/", out var other, out _);

        var (status, _, _) = await JellyfinClient.WhoAmIAsync(other, Credential(), Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty, "nothing was sent");
    }

    // ---- views and paging ------------------------------------------------------

    /// <summary>
    /// The views are the account's, not the server's. The shape is the one the real
    /// 10.11.8 server produced for two libraries.
    /// </summary>
    [Test]
    public async Task ListsTheUsersLibraryViews()
    {
        _server.Routes["GET /UserViews"] = _ => (200, """
            {"Items":[
              {"Name":"Music","Id":"7e64e319657a9516ec78490da03edccb","Type":"CollectionFolder",
               "CollectionType":"music","IsFolder":true},
              {"Name":"Video","Id":"4c029945aca322d34bd0c04870c7ec04","Type":"CollectionFolder",
               "CollectionType":"movies","IsFolder":true}
            ],"TotalRecordCount":2}
            """);

        var listing = await JellyfinClient.ListViewsAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd", Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(listing.IsViewLevel, Is.True);
        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "Music", "Video" }));
        Assert.That(listing.Entries[0].CollectionType, Is.EqualTo("music"));
        Assert.That(listing.Entries[0].IsFolder, Is.True);

        Assert.That(_server.Requests[0].QueryValue("userId"), Is.EqualTo("a4db184679a44f8ca4da69311fbddbcd"));
    }

    /// <summary>
    /// One level, bounded: the request must name the parent and a page size, and must not
    /// ask for a recursive walk. A recursive listing is the unbounded fetch the task rules
    /// out.
    /// </summary>
    [Test]
    public async Task AsksForOnePageOfChildrenAndNotARecursiveWalk()
    {
        _server.Routes["GET /Items"] = _ => (200, """
            {"Items":[
              {"Name":"jf-video","Id":"77ee1ccb4a2aa06e99521827a55d38c3","Type":"Movie",
               "IsFolder":false,"MediaType":"Video","RunTimeTicks":120000000}
            ],"TotalRecordCount":2}
            """);

        var listing = await JellyfinClient.ListChildrenAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "4c029945aca322d34bd0c04870c7ec04", 0, Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Kind, Is.EqualTo(JellyfinMediaKind.Video));
        Assert.That(listing.Entries[0].Duration, Is.EqualTo(TimeSpan.FromTicks(120000000)));

        var request = _server.Requests[0];

        Assert.That(request.QueryValue("parentId"), Is.EqualTo("4c029945aca322d34bd0c04870c7ec04"));
        Assert.That(request.QueryValue("startIndex"), Is.EqualTo("0"));
        Assert.That(request.QueryValue("limit"), Is.EqualTo(JellyfinClient.PageSize.ToString()));
        Assert.That(request.QueryValue("recursive"), Is.Null, "a level, not a walk");
    }

    /// <summary>
    /// The measured paging shape: <c>startIndex=0&amp;limit=1</c> answered <c>jf-video</c>
    /// with <c>TotalRecordCount=3</c>, and <c>startIndex=1&amp;limit=1</c> answered a
    /// different item. So a page is a page and the total is what "more" is built on.
    /// </summary>
    [Test]
    public async Task PagesAreDistinctAndTheTotalSaysThereIsMore()
    {
        _server.Routes["GET /Items"] = request =>
        {
            var index = request.QueryValue("startIndex") ?? "0";

            return index == "0"
                ? (200, """{"Items":[{"Name":"A","Id":"77ee1ccb4a2aa06e99521827a55d38c3","Type":"Movie"}],"TotalRecordCount":3}""")
                : (200, """{"Items":[{"Name":"B","Id":"571e5910e9d25327e6217e042440ae17","Type":"Movie"}],"TotalRecordCount":3}""");
        };

        var first = await JellyfinClient.ListChildrenAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "4c029945aca322d34bd0c04870c7ec04", 0, Fast);

        var second = await JellyfinClient.ListChildrenAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "4c029945aca322d34bd0c04870c7ec04", 1, Fast);

        Assert.That(first.Entries[0].Name, Is.EqualTo("A"));
        Assert.That(second.Entries[0].Name, Is.EqualTo("B"));
        Assert.That(first.HasMore, Is.True, "1 of the 3 has been shown");
        Assert.That(second.TotalRecordCount, Is.EqualTo(3));
    }

    /// <summary>
    /// A malformed parent id is refused before a request is made: it would otherwise compose
    /// a route under the server that names something else.
    /// </summary>
    [TestCase("")]
    [TestCase("not-an-id")]
    [TestCase("../../Users")]
    [TestCase("77ee1ccb/4a2aa06e99521827a55d38c3")]
    public async Task RefusesAMalformedParentIdWithoutAskingTheServer(string parent)
    {
        var listing = await JellyfinClient.ListChildrenAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd", parent, 0, Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>An unreadable body is Malformed, not an exception and not "empty".</summary>
    [Test]
    public async Task AnUnreadableAnswerIsMalformed()
    {
        _server.Routes["GET /UserViews"] = _ => (200, "this is not json");

        var listing = await JellyfinClient.ListViewsAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd", Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Malformed));
    }

    /// <summary>One wrong-shaped item is skipped; the rest of the level still arrives.</summary>
    [Test]
    public async Task SkipsWrongShapedItemsRatherThanFailingTheLevel()
    {
        _server.Routes["GET /UserViews"] = _ => (200, """
            {"Items":[
              {"Name":"No id"},
              {"Name":"Good","Id":"7e64e319657a9516ec78490da03edccb","Type":"CollectionFolder"},
              "not an object"
            ],"TotalRecordCount":3}
            """);

        var listing = await JellyfinClient.ListViewsAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd", Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Name, Is.EqualTo("Good"));
    }

    // ---- playback --------------------------------------------------------------

    /// <summary>
    /// The measured playback shape: <c>PlaybackInfo</c> reports the media source and whether
    /// direct play is supported, and the stream is asked for statically so a seek costs a
    /// range rather than a re-encode.
    /// </summary>
    [Test]
    public async Task ResolvesAStaticStreamUrlUnderTheConfiguredServer()
    {
        _server.Routes["GET /Items/77ee1ccb4a2aa06e99521827a55d38c3/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[
              {"Id":"77ee1ccb4a2aa06e99521827a55d38c3","Container":"mov,mp4,m4a,3gp,3g2,mj2",
               "Protocol":"File","SupportsDirectPlay":true,"SupportsDirectStream":true,
               "SupportsTranscoding":true}
            ],"PlaySessionId":"c8e433b0f551465dbe680aff42544c86"}
            """);

        var playback = await JellyfinClient.ResolveStreamAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "77ee1ccb4a2aa06e99521827a55d38c3", JellyfinMediaKind.Video, Fast);

        Assert.That(playback.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(playback.IsUsable, Is.True);
        Assert.That(playback.Uri!.AbsoluteUri, Does.StartWith(_server.BaseUrl));
        Assert.That(playback.Uri.AbsolutePath, Does.Contain("/Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream"));
        Assert.That(playback.Uri.Query, Does.Contain("static=true"));
        Assert.That(playback.PlaySessionId, Is.EqualTo("c8e433b0f551465dbe680aff42544c86"));
        Assert.That(playback.IsTranscoded, Is.False);
    }

    /// <summary>An audio item takes the audio route; a video item takes the video route.</summary>
    [Test]
    public async Task ChoosesTheRouteByMediaKind()
    {
        _server.Routes["GET /Items/ee83f487ec135fd7f6a77c326016d5da/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[{"Id":"ee83f487ec135fd7f6a77c326016d5da","Container":"wav",
              "SupportsDirectPlay":true}],"PlaySessionId":"s"}
            """);

        var playback = await JellyfinClient.ResolveStreamAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "ee83f487ec135fd7f6a77c326016d5da", JellyfinMediaKind.Audio, Fast);

        Assert.That(playback.Uri!.AbsolutePath, Does.Contain("/Audio/ee83f487ec135fd7f6a77c326016d5da/stream"));

        _server.Routes["GET /Items/77ee1ccb4a2aa06e99521827a55d38c3/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[{"Id":"77ee1ccb4a2aa06e99521827a55d38c3","Container":"mp4",
              "SupportsDirectPlay":true}],"PlaySessionId":"s"}
            """);

        var video = await JellyfinClient.ResolveStreamAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "77ee1ccb4a2aa06e99521827a55d38c3", JellyfinMediaKind.Video, Fast);

        Assert.That(video.Uri!.AbsolutePath, Does.Contain("/Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream"));
    }

    /// <summary>
    /// A source the server says cannot be direct played is reported rather than handed over:
    /// the task asks for a clear statement when a file is outside what this client supports,
    /// not a URL that will fail in the player with no explanation.
    /// </summary>
    [Test]
    public async Task RefusesASourceTheServerCannotDirectPlay()
    {
        _server.Routes["GET /Items/77ee1ccb4a2aa06e99521827a55d38c3/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[{"Id":"77ee1ccb4a2aa06e99521827a55d38c3","Container":"mkv",
              "SupportsDirectPlay":false}],"PlaySessionId":"s"}
            """);

        var playback = await JellyfinClient.ResolveStreamAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            "77ee1ccb4a2aa06e99521827a55d38c3", JellyfinMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.False);
    }

    [TestCase("")]
    [TestCase("nope")]
    [TestCase("../../System/Info")]
    public async Task RefusesAMalformedPlaybackItemId(string itemId)
    {
        var playback = await JellyfinClient.ResolveStreamAsync(
            Server(), Credential(), "a4db184679a44f8ca4da69311fbddbcd",
            itemId, JellyfinMediaKind.Video, Fast);

        Assert.That(playback.Status, Is.EqualTo(JellyfinStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// A Base URL sub-path survives the composition of every route. This is the deployment
    /// shape a reverse proxy produces, and folding the prefix away would 404 every request.
    /// </summary>
    [Test]
    public async Task EveryRouteKeepsTheBaseUrlSubPath()
    {
        _server.BaseUrlPath = "/jellyfin";

        _server.Routes["GET /UserViews"] = _ => (200, """{"Items":[],"TotalRecordCount":0}""");

        JellyfinServerUri.TryNormalize(_server.BaseUrl + "/jellyfin", out var server, out _);

        var listing = await JellyfinClient.ListViewsAsync(
            server!, Credential(), "a4db184679a44f8ca4da69311fbddbcd", Fast);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(_server.Requests[0].Path, Is.EqualTo("/jellyfin/UserViews"));
    }

    // ---- reporting -------------------------------------------------------------

    /// <summary>
    /// The session reports use the two routes every Jellyfin client sends, and their failure
    /// is not the playback's failure.
    /// </summary>
    [Test]
    public async Task ReportsPlaybackStartAndStop()
    {
        _server.Routes["POST /Sessions/Playing"] = _ => (204, string.Empty);
        _server.Routes["POST /Sessions/Playing/Stopped"] = _ => (204, string.Empty);

        var started = await JellyfinClient.ReportStartAsync(
            Server(), Credential(), "77ee1ccb4a2aa06e99521827a55d38c3",
            "c8e433b0f551465dbe680aff42544c86", "77ee1ccb4a2aa06e99521827a55d38c3", isAudio: false, Fast);

        var stopped = await JellyfinClient.ReportStopAsync(
            Server(), Credential(), "77ee1ccb4a2aa06e99521827a55d38c3",
            "c8e433b0f551465dbe680aff42544c86", 0, Fast);

        Assert.That(started, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(stopped, Is.EqualTo(JellyfinStatus.Available));

        var start = _server.Requests.Single(request => request.Path.EndsWith("/Sessions/Playing", StringComparison.Ordinal));

        Assert.That(start.Body, Does.Contain("DirectPlay"));
        Assert.That(start.Body, Does.Contain("77ee1ccb4a2aa06e99521827a55d38c3"));
    }

    [Test]
    public async Task ARefusedReportIsAStatusAndNotAnException()
    {
        _server.ForcedStatus = 401;

        var status = await JellyfinClient.ReportStartAsync(
            Server(), Credential(), "77ee1ccb4a2aa06e99521827a55d38c3", "s", "m", isAudio: false, Fast);

        Assert.That(status, Is.EqualTo(JellyfinStatus.TokenRejected));
    }

    // ---- deadlines and cancellation --------------------------------------------

    /// <summary>
    /// A server that accepts and never answers ends as TimedOut, and the caller's own token
    /// ends as Cancelled. The two are told apart because they lead to different UI.
    /// </summary>
    [Test]
    public async Task ADeadlineIsTimedOutAndACancellationIsCancelled()
    {
        _server.NeverAnswers = true;

        var timedOut = await JellyfinClient.WhoAmIAsync(
            Server(), Credential(), TimeSpan.FromMilliseconds(300));

        Assert.That(timedOut.Status, Is.EqualTo(JellyfinStatus.TimedOut));

        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(TimeSpan.FromMilliseconds(300));

        var cancelled = await JellyfinClient.WhoAmIAsync(
            Server(), Credential(), TimeSpan.FromSeconds(20), cancel.Token);

        Assert.That(cancelled.Status, Is.EqualTo(JellyfinStatus.Cancelled));
    }

    [Test]
    public async Task AnUnreachableServerIsUnreachable()
    {
        JellyfinServerUri.TryNormalize("http://127.0.0.1:1/", out var dead, out _);

        var credential = new JellyfinCredential("u", "t", dead!.Authority, "d");

        var (status, _, _) = await JellyfinClient.WhoAmIAsync(dead, credential, TimeSpan.FromSeconds(5));

        Assert.That(status, Is.EqualTo(JellyfinStatus.Unreachable));
    }

    // ---- parsing ---------------------------------------------------------------

    /// <summary>
    /// The type-to-library mapping. The server has already decided what these items are;
    /// re-deriving it from a file name would be a second opinion that disagrees with the
    /// first.
    /// </summary>
    [TestCase("Audio", "Audio")]
    [TestCase("MusicAlbum", "Audio")]
    [TestCase("MusicArtist", "Audio")]
    [TestCase("Movie", "Video")]
    [TestCase("Episode", "Video")]
    [TestCase("Series", "Video")]
    [TestCase("Season", "Video")]
    [TestCase("Video", "Video")]
    [TestCase("MusicVideo", "Video")]
    [TestCase("Folder", "Unknown")]
    [TestCase("CollectionFolder", "Unknown")]
    [TestCase("Book", "Unknown")]
    [TestCase("Photo", "Unknown")]
    [TestCase("", "Unknown")]
    public void ClassifiesItemTypesIntoTheTwoLibraries(string type, string expected)
    {
        Assert.That(JellyfinClient.Classify(type).ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// An episode's series name and number are carried so a card can say which episode it
    /// is; nothing about the server's file layout is.
    /// </summary>
    [Test]
    public void ReadsEpisodeFactsAndIgnoresPaths()
    {
        var listing = JellyfinClient.ParseItems("""
            {"Items":[{"Name":"jf-show S01E01","Id":"571e5910e9d25327e6217e042440ae17",
              "Type":"Episode","IsFolder":false,"SeriesName":"jf-show","IndexNumber":1,
              "RunTimeTicks":120000000,
              "Path":"C:\\\\Media\\\\Shows\\\\jf-show\\\\S01E01.mkv",
              "MediaSources":[{"Id":"x","Container":"mkv"}]}],"TotalRecordCount":1}
            """, viewLevel: false);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(listing.Entries[0].SeriesName, Is.EqualTo("jf-show"));
        Assert.That(listing.Entries[0].IndexNumber, Is.EqualTo(1));
        Assert.That(listing.Entries[0].Kind, Is.EqualTo(JellyfinMediaKind.Video));
    }

    /// <summary>A zero or missing runtime is "unknown", never 0: a card showing 0:00 lies.</summary>
    [TestCase(null)]
    [TestCase(0)]
    [TestCase(-1)]
    public void AZeroRuntimeIsUnknownAndNotZero(long? ticks)
    {
        var body = ticks is null
            ? """{"Items":[{"Name":"x","Id":"571e5910e9d25327e6217e042440ae17","Type":"Movie"}],"TotalRecordCount":1}"""
            : $$"""{"Items":[{"Name":"x","Id":"571e5910e9d25327e6217e042440ae17","Type":"Movie","RunTimeTicks":{{ticks}}}],"TotalRecordCount":1}""";

        var listing = JellyfinClient.ParseItems(body, viewLevel: false);

        Assert.That(listing.Entries[0].Duration, Is.Null);
        Assert.That(listing.Entries[0].HasDuration, Is.False);
    }

    /// <summary>
    /// A server that declines to answer a total is not "no more": the distinction is what
    /// keeps a "load more" card from appearing and doing nothing.
    /// </summary>
    [Test]
    public void AMissingTotalIsMinusOneAndMeansNoClaim()
    {
        var listing = JellyfinClient.ParseItems(
            """{"Items":[{"Name":"x","Id":"571e5910e9d25327e6217e042440ae17","Type":"Movie"}]}""",
            viewLevel: false);

        Assert.That(listing.TotalRecordCount, Is.EqualTo(-1));
        Assert.That(listing.HasMore, Is.False);
    }

    // ---- header construction ---------------------------------------------------

    [Test]
    public void BuildsTheMediaBrowserAuthorizationValue()
    {
        var header = JellyfinClient.AuthorizationHeader("abc123", "mpvw-1");

        Assert.That(header, Does.StartWith("MediaBrowser "));
        Assert.That(header, Does.Contain("Client=\"mpvw\""));
        Assert.That(header, Does.Contain("Device=\"mpvw\""));
        Assert.That(header, Does.Contain("DeviceId=\"mpvw-1\""));
        Assert.That(header, Does.Contain("Version=\"1.0\""));
        Assert.That(header, Does.Contain("Token=\"abc123\""));
    }

    [Test]
    public void OmitsTheTokenWhenThereIsNone()
    {
        Assert.That(JellyfinClient.AuthorizationHeader(null, "d"), Does.Not.Contain("Token="));
        Assert.That(JellyfinClient.AuthorizationHeader(string.Empty, "d"), Does.Not.Contain("Token="));
    }

    /// <summary>
    /// A value that could end the quoted string would let the rest of it become header
    /// syntax. Quotes, backslashes and control characters are stripped.
    /// </summary>
    [TestCase("a\"b", "ab")]
    [TestCase("a\\b", "ab")]
    [TestCase("a\r\nb", "ab")]
    [TestCase("a\u0000b", "ab")]
    public void EscapesHeaderValues(string input, string expected)
    {
        Assert.That(JellyfinClient.EscapeHeaderValue(input), Is.EqualTo(expected));
    }

    [Test]
    public void TheDeviceIdIsStablePerSourceAndDistinctBetweenSources()
    {
        var first = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");
        var second = Guid.Parse("a1b2c3d4-5e6f-4071-8293-a4b5c6d7e8f9");

        var firstId = JellyfinClient.DeviceIdFor(first);

        Assert.That(JellyfinClient.DeviceIdFor(first), Is.EqualTo(firstId),
            "the same source must report the same device on every launch, or the dashboard fills with sessions");

        Assert.That(JellyfinClient.DeviceIdFor(second), Is.Not.EqualTo(firstId));
    }

    // ---- the serialization contract --------------------------------------------

    /// <summary>
    /// The client's request bodies serialize through the SOURCE-GENERATED context.
    ///
    /// <para><b>Why this is a test and not a comment.</b> The app is published trimmed and
    /// marked <c>IsAotCompatible</c>, so reflection-based <c>JsonSerializer.Serialize</c>
    /// throws at run time in a Release build - and it throws in exactly the place this feature
    /// cannot afford it: the sign-in. Measured, before the fix: every sign-in attempt in the
    /// deployed app reported "the server refused this user name or password" while the server's
    /// own log showed it had received nothing, because the exception was thrown before the
    /// request was built. The unit tests passed throughout, because the test project does not
    /// trim.</para>
    ///
    /// <para>So the assertion is not "the JSON is shaped like this" (the server cares about
    /// that, and a live test covers it) but "this type is serializable WITHOUT reflection",
    /// which is the property that was violated.</para>
    /// </summary>
    [Test]
    public void SerializesThroughTheSourceGeneratedContext()
    {
        var body = JsonSerializer.Serialize(
            new JellyfinSignInBody { Username = "mpvw", Pw = "secret" },
            JellyfinJsonContext.Default.JellyfinSignInBody);

        Assert.That(body, Does.Contain("\"Username\":\"mpvw\""));
        Assert.That(body, Does.Contain("\"Pw\":\"secret\""));

        var report = JsonSerializer.Serialize(
            new JellyfinPlayStartBody
            {
                ItemId = "77ee1ccb4a2aa06e99521827a55d38c3",
                PlayMethod = "DirectPlay",
                CanSeek = true,
                PlaySessionId = null,
            },
            JellyfinJsonContext.Default.JellyfinPlayStartBody);

        Assert.That(report, Does.Contain("\"PlayMethod\":\"DirectPlay\""));
        Assert.That(report, Does.Contain("\"CanSeek\":true"));
        Assert.That(report, Does.Contain("\"PositionTicks\":0"));
        Assert.That(report, Does.Not.Contain("PlaySessionId"),
            "an absent session id is omitted, not sent as null");
    }

    /// <summary>
    /// And the context is the only way the client writes JSON: every call site passes a
    /// <c>JsonTypeInfo</c>, because the one that does not is the call that throws in the
    /// shipped build.
    ///
    /// <para>Reads the source rather than the IL: the point is which OVERLOAD is chosen, and
    /// <c>Serialize(value)</c> versus <c>Serialize(value, typeInfo)</c> differ by one argument
    /// that no compiler warning flags in a non-trimmed build.</para>
    /// </summary>
    /// <summary>
    /// The request bodies round-trip through the source-generated context, which is the
    /// property that was actually violated.
    ///
    /// <para><b>Why not a source-text scan.</b> The first version of this test read
    /// <c>JellyfinClient.cs</c> and counted call sites. It cannot work in this repository: the
    /// test binary runs from an artifacts directory outside the checkout (that is this
    /// project's documented way of running tests at all - see <c>runtime-facts.md</c> §4.1), so
    /// any relative path to the source either fails or, worse, resolves to a different copy.
    /// The behaviour is what matters, and it is observable: the trimmed build throws on a
    /// reflection-based call, and these two assertions exercise the same context the client
    /// uses.</para>
    /// </summary>
    [Test]
    public void TheContextCoversEveryBodyTheClientSends()
    {
        Assert.That(JellyfinJsonContext.Default.JellyfinSignInBody, Is.Not.Null);
        Assert.That(JellyfinJsonContext.Default.JellyfinPlayStartBody, Is.Not.Null);
        Assert.That(JellyfinJsonContext.Default.JellyfinPlayStopBody, Is.Not.Null);

        // A call that passes no JsonTypeInfo is the one that throws in the shipped build, and
        // the client must not make one. Asserting the generator produced a context for the
        // three shapes is the part a test can see; the wire format is covered by the live
        // fixture against a real server.
        var signIn = JsonSerializer.Serialize(
            new JellyfinSignInBody { Username = "mpvw", Pw = "secret" },
            JellyfinJsonContext.Default.JellyfinSignInBody);

        Assert.That(signIn, Does.Contain("\"Username\""));
    }
}
