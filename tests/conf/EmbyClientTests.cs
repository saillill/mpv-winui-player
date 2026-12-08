using System;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Emby client against a real HTTP server on loopback: sign-in, the two token transports,
/// status mapping, the API-root prefix, paging, containment, and the rules about where a
/// credential may travel.
///
/// <para><b>What these prove and what they do not.</b> The server is <see cref="TestEmbyServer"/>,
/// written from Emby's published REST documentation rather than measured against a real
/// installation - no Emby instance was reachable this round. So a green run here proves the
/// client follows the documentation, including the <c>/emby/</c> prefix and the two headers; it
/// does not prove that a particular Emby build answers the way the documentation says. That gap
/// is tracked as the round-2 checklist item, not as a passing test.</para>
/// </summary>
[TestFixture]
public class EmbyClientTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private const string UserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";
    private const string Token = "0123456789abcdef0123456789abcdef";

    // A REAL Emby id: a small decimal integer, which is what a live installation answers. The
    // first round used GUIDs here, which is how "Emby ids are opaque, not Jellyfin GUIDs" stayed
    // invisible.
    private const string ViewId = TestEmbyServer.Ids.MoviesView;

    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(5);

    private TestEmbyServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _server = new TestEmbyServer();

        _server.Users["mpvw"] = "correct-horse";
        _server.Tokens["mpvw"] = Token;
        _server.UserIds["mpvw"] = UserId;
        _server.RequiredToken = Token;
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private EmbyServer Server(string? address = null)
    {
        Assert.That(
            EmbyServerUri.TryNormalize(address ?? _server.BaseUrl, out var server, out var reason),
            Is.True,
            $"refused as {reason}");

        return server!;
    }

    private EmbyCredential Credential(string? address = null) =>
        new(
            "mpvw",
            UserId,
            Token,
            _server.ServerId,
            EmbyCredential.IdentityOf(Server(address)),
            EmbyClient.DeviceIdFor(SourceId));

    // ---- sign in ---------------------------------------------------------------

    [Test]
    public async Task SignsInAndReturnsTheTokenTheAccountAndTheServerId()
    {
        var (status, credential) = await EmbyClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "correct-horse", Fast);

        Assert.That(status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(credential.Token, Is.EqualTo(Token));
        Assert.That(credential.User, Is.EqualTo("mpvw"));
        Assert.That(credential.UserId, Is.EqualTo(UserId), "the answer's user id is what routes name");
        Assert.That(credential.ServerId, Is.EqualTo(_server.ServerId));
        Assert.That(credential.ServerPath, Is.EqualTo(EmbyCredential.IdentityOf(Server())));
        Assert.That(credential.DeviceId, Is.EqualTo(EmbyClient.DeviceIdFor(SourceId)));
    }

    /// <summary>
    /// The measured shape of the route: Emby serves its API under <c>/emby/</c>, and a client
    /// that composed the Jellyfin shape would get a 404 from a server that is up. The server
    /// enforces the prefix, so this test fails if the client ever forgets it.
    /// </summary>
    [Test]
    public async Task TheSignInRouteCarriesTheEmbyApiPrefix()
    {
        await EmbyClient.AuthenticateAsync(Server(), SourceId, "mpvw", "correct-horse", Fast);

        var signIn = _server.Requests[^1];

        Assert.That(signIn.Path, Does.EndWith("/emby/Users/AuthenticateByName"));
        Assert.That(signIn.Method, Is.EqualTo("POST"));
    }

    /// <summary>
    /// The sign-in carries the client identity even though there is no token yet: Emby's
    /// reference documents the header as required, and the three values it names are what the
    /// dashboard files the session under.
    /// </summary>
    [Test]
    public async Task TheSignInRequestCarriesTheClientIdentity()
    {
        await EmbyClient.AuthenticateAsync(Server(), SourceId, "mpvw", "correct-horse", Fast);

        var signIn = _server.Requests[0];

        Assert.That(signIn.Authorization, Does.StartWith("Emby "), "the scheme Emby documents");
        Assert.That(signIn.AuthorizationValue("Client"), Is.EqualTo("mpvw"));
        Assert.That(signIn.AuthorizationValue("Device"), Is.EqualTo("mpvw"));
        Assert.That(signIn.AuthorizationValue("DeviceId"), Is.EqualTo(EmbyClient.DeviceIdFor(SourceId)));
        Assert.That(signIn.AuthorizationValue("Version"), Is.EqualTo("1.0"));
        Assert.That(signIn.AuthorizationValue("Token"), Is.Null, "a sign-in has no token yet");
        Assert.That(signIn.AuthorizationValue("UserId"), Is.Null, "and no user id either");
    }

    [Test]
    public async Task AWrongPasswordIsA401AndNotAnException()
    {
        var (status, credential) = await EmbyClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "wrong", Fast);

        Assert.That(status, Is.EqualTo(EmbyStatus.TokenRejected));
        Assert.That(credential.IsUsable, Is.False);
    }

    [Test]
    public async Task AnUnknownUserIsRefusedTheSameWay()
    {
        var (status, _) = await EmbyClient.AuthenticateAsync(
            Server(), SourceId, "nobody", "correct-horse", Fast);

        Assert.That(status, Is.EqualTo(EmbyStatus.TokenRejected));
    }

    [Test]
    public async Task RefusesToSignInWithoutAnAddressOrAccount()
    {
        Assert.That((await EmbyClient.AuthenticateAsync(null, SourceId, "u", "p", Fast)).Status,
            Is.EqualTo(EmbyStatus.Refused));

        Assert.That((await EmbyClient.AuthenticateAsync(Server(), SourceId, "", "p", Fast)).Status,
            Is.EqualTo(EmbyStatus.Refused));

        Assert.That((await EmbyClient.AuthenticateAsync(Server(), SourceId, "u", "", Fast)).Status,
            Is.EqualTo(EmbyStatus.Refused));
    }

    /// <summary>
    /// The password is used for one call and is not in the value that survives it.
    /// </summary>
    [Test]
    public async Task TheCredentialCarriesTheTokenAndNotThePassword()
    {
        var (_, credential) = await EmbyClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "correct-horse", Fast);

        Assert.That(credential.Token, Is.Not.EqualTo("correct-horse"));
        Assert.That(credential.Token, Does.Not.Contain("correct-horse"));
    }

    /// <summary>
    /// A 200 whose body is not the documented <c>AuthenticationResult</c> is Malformed, not a
    /// half-signed-in state: an answer without a token or without a user id would leave the
    /// caller holding a session it cannot spend or name.
    /// </summary>
    [TestCase("""{"ServerId":"3e19fa0c5b7d4c62a8d1e7f4025b9c8a"}""")]
    [TestCase("""{"AccessToken":"t","ServerId":"s"}""")]
    [TestCase("""{"AccessToken":"t","User":{"Name":"mpvw"}}""")]
    [TestCase("""{"AccessToken":"t","User":{"Name":"mpvw","Id":"nope"}}""")]
    [TestCase("""{"AccessToken":"","User":{"Name":"mpvw","Id":"8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32"}}""")]
    [TestCase("""[]""")]
    [TestCase("not json")]
    public async Task AMalformedSignInAnswerIsMalformedAndNotASession(string body)
    {
        _server.Routes["POST /Users/AuthenticateByName"] = _ => (200, body);

        var (status, credential) = await EmbyClient.AuthenticateAsync(
            Server(), SourceId, "mpvw", "correct-horse", Fast);

        Assert.That(status, Is.EqualTo(EmbyStatus.Malformed));
        Assert.That(credential.IsUsable, Is.False);
    }

    // ---- token transport -------------------------------------------------------

    /// <summary>
    /// <b>Both</b> documented transports carry the token, and neither is a query parameter.
    ///
    /// <para>Emby's login documentation says to send the access token in <c>X-Emby-Token</c>,
    /// and its authorization documentation defines the <c>Emby</c> scheme with <c>Token="…"</c>.
    /// Sending both is what makes the client correct for a server that honours either, and the
    /// query is the one transport that would put a live credential into every proxy log between
    /// here and the server - so it is asserted absent.</para>
    /// </summary>
    [Test]
    public async Task EveryAuthenticatedRequestCarriesBothDocumentedHeadersAndNoQueryToken()
    {
        _server.Routes["GET /Users/8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32/Views"] = _ => (200, """
            {"Items":[],"TotalRecordCount":0}
            """);

        await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        var request = _server.Requests[^1];

        Assert.That(request.EmbyToken, Is.EqualTo(Token), "X-Emby-Token is documented and sent");
        Assert.That(request.Authorization, Does.StartWith("Emby "));
        Assert.That(request.AuthorizationValue("Token"), Is.EqualTo(Token));
        Assert.That(request.AuthorizationValue("UserId"), Is.EqualTo(UserId),
            "the authorization header names the user when there is one");
        Assert.That(request.TokenInUrl, Is.False, "a token never travels in a query");
    }

    [Test]
    public async Task AStaleTokenIsTokenRejectedAndNotAccessDenied()
    {
        _server.RequiredToken = "a-token-that-was-revoked";

        var listing = await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.TokenRejected));
        Assert.That(RemoteScanStatusMap.From(listing.Status), Is.EqualTo(RemoteScanStatus.Refused),
            "the manager row turns this into 'sign in again', not 'access denied'");
    }

    [Test]
    public async Task A403IsAccessDenied()
    {
        _server.ForcedStatus = 403;

        var listing = await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.AccessDenied));
        Assert.That(RemoteScanStatusMap.From(listing.Status), Is.EqualTo(RemoteScanStatus.AccessDenied));
    }

    [Test]
    public async Task A404IsMissingAndAServerErrorIsUnreachable()
    {
        _server.ForcedStatus = 404;
        Assert.That((await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast)).Status,
            Is.EqualTo(EmbyStatus.Missing));

        _server.ForcedStatus = 503;
        Assert.That((await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast)).Status,
            Is.EqualTo(EmbyStatus.Unreachable));
    }

    /// <summary>
    /// A redirect is refused rather than followed: it is how a credential changes origin, and a
    /// 3xx on an API route is a deployment telling us the address is not the one that answers.
    /// </summary>
    [Test]
    public async Task ARedirectIsRefusedRatherThanFollowed()
    {
        _server.RedirectTo = _server.BaseUrl + "/elsewhere";

        var listing = await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Malformed));
        Assert.That(_server.Requests, Has.Count.EqualTo(1), "the redirect was not followed");
    }

    [Test]
    public async Task ADeadlineEndsTheCallAsTimedOut()
    {
        _server.NeverAnswers = true;

        var listing = await EmbyClient.ListViewsAsync(
            Server(), Credential(), UserId, TimeSpan.FromMilliseconds(250));

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.TimedOut));
    }

    /// <summary>
    /// Cancellation and a deadline are told apart, because "the user cancelled" and "the server
    /// never answered" lead to different UI.
    /// </summary>
    [Test]
    public async Task CancellationIsReportedAsCancelledAndNotAsATimeout()
    {
        _server.NeverAnswers = true;

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        var listing = await EmbyClient.ListViewsAsync(
            Server(), Credential(), UserId, TimeSpan.FromSeconds(20), cts.Token);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Cancelled));
    }

    // ---- libraries and levels --------------------------------------------------

    [Test]
    public async Task ListsTheViewsThisAccountMaySee()
    {
        _server.Routes["GET /Users/8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32/Views"] = _ => (200, """
            {"Items":[
              {"Name":"Films","Id":"7","Type":"CollectionFolder",
               "CollectionType":"movies","IsFolder":true},
              {"Name":"Music","Id":"9","Type":"CollectionFolder",
               "CollectionType":"music","IsFolder":true}
            ],"TotalRecordCount":2}
            """);

        var views = await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(views.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(views.IsViewLevel, Is.True);
        Assert.That(views.Entries, Has.Count.EqualTo(2));
        Assert.That(views.Entries[0].Name, Is.EqualTo("Films"));
        Assert.That(views.Entries[0].ItemId, Is.EqualTo("7"),
            "a real Emby id is a decimal string, so it must survive parsing verbatim");

        // A view is a CollectionFolder, which is neither audio nor video: what kind of library it
        // is lives in CollectionType, and that is what the page files it by. Reporting a kind here
        // would be a second opinion that disagrees with the server's own typing.
        Assert.That(views.Entries[0].Kind, Is.EqualTo(EmbyMediaKind.Unknown));
        Assert.That(views.Entries[0].CollectionType, Is.EqualTo("movies"));
        Assert.That(views.Entries[1].CollectionType, Is.EqualTo("music"));
        Assert.That(views.Entries[0].IsFolder, Is.True);
    }

    /// <summary>
    /// An id the server wrote as a JSON NUMBER is read losslessly.
    ///
    /// <para>Emby's DTO declares the id as a string, but the value is an integer in its database
    /// and some versions and proxy layers serialize it bare. Reading it through a double would
    /// round an id above 2^53 into a DIFFERENT item, so the raw digits are what is kept.</para>
    /// </summary>
    [Test]
    public async Task ReadsAnIdTheServerWroteAsANumberWithoutRounding()
    {
        _server.Routes["GET /Users/8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32/Views"] = _ => (200, """
            {"Items":[{"Name":"Films","Id":9007199254740993,"Type":"CollectionFolder",
              "CollectionType":"movies","IsFolder":true}],"TotalRecordCount":1}
            """);

        var views = await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(views.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(views.Entries[0].ItemId, Is.EqualTo(TestEmbyServer.Ids.LargeMovie),
            "the digits the server sent, not a double's idea of them");
    }

    /// <summary>
    /// The view list is the token probe as well, so the userId must be in the PATH - which is
    /// what keeps one account's token from asking another account's question.
    /// </summary>
    [Test]
    public async Task TheViewsRouteNamesTheUserInItsPathAndAsksForNoExternalContent()
    {
        _server.Routes[$"GET /Users/{UserId}/Views"] = _ => (200, """
            {"Items":[],"TotalRecordCount":0}
            """);

        await EmbyClient.ListViewsAsync(Server(), Credential(), UserId, Fast);

        Assert.That(_server.Requests[^1].Path, Does.EndWith($"/emby/Users/{UserId}/Views"));
        Assert.That(_server.Requests[^1].QueryValue("IncludeExternalContent"), Is.EqualTo("false"),
            "channels and live TV are not libraries this app can browse");
    }

    /// <summary>
    /// One level: bounded, sorted, not recursive, and asking for the total. <b>No
    /// <c>Fields</c></b> parameter - the additional-field list Emby documents does not include
    /// <c>RunTimeTicks</c>, and an unknown value there is a request a server may refuse, which
    /// would turn every browse into a 400.
    /// </summary>
    [Test]
    public async Task OneLevelIsPagedSortedAndNotRecursive()
    {
        _server.Routes[$"GET /Users/{UserId}/Items"] = _ => (200, """
            {"Items":[
              {"Name":"Probe Movie","Id":"12345","Type":"Movie",
               "IsFolder":false,"RunTimeTicks":120000000}
            ],"TotalRecordCount":1}
            """);

        var level = await EmbyClient.ListChildrenAsync(
            Server(), Credential(), UserId, ViewId, startIndex: 0, Fast);

        Assert.That(level.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(level.Entries[0].Kind, Is.EqualTo(EmbyMediaKind.Video));
        Assert.That(level.Entries[0].Duration, Is.EqualTo(TimeSpan.FromSeconds(12)));

        var request = _server.Requests[^1];

        Assert.That(request.Path, Does.EndWith($"/emby/Users/{UserId}/Items"));
        Assert.That(request.QueryValue("ParentId"), Is.EqualTo(ViewId));
        Assert.That(request.QueryValue("StartIndex"), Is.EqualTo("0"));
        Assert.That(request.QueryValue("Limit"), Is.EqualTo(EmbyClient.PageSize.ToString()));
        Assert.That(request.QueryValue("SortBy"), Is.EqualTo("SortName"));
        Assert.That(request.QueryValue("SortOrder"), Is.EqualTo("Ascending"));
        Assert.That(request.QueryValue("EnableTotalRecordCount"), Is.EqualTo("true"));
        Assert.That(request.QueryValue("Recursive"), Is.Null, "a level, not a walk");
        Assert.That(request.QueryValue("Fields"), Is.Null,
            "the documented field list has no RunTimeTicks, and an unknown value is a 400");
        Assert.That(request.QueryValue("EnableImages"), Is.EqualTo("false"));
        Assert.That(request.QueryValue("EnableUserData"), Is.EqualTo("false"));
    }

    /// <summary>
    /// Paging is arithmetic on what the server said, and it never claims more than the total
    /// supports.
    /// </summary>
    [TestCase(0, 100, 250, 100, true)]
    [TestCase(200, 100, 250, 50, false)]
    [TestCase(0, 100, -1, 100, false)]
    [TestCase(0, 3, 3, 3, false)]
    public void PagingClaimsMoreOnlyWhenTheArithmeticSaysSo(
        int startIndex, int count, int total, int expectedCount, bool hasMore)
    {
        var entries = new System.Collections.Generic.List<EmbyEntry>();
        var actual = Math.Min(count, Math.Max(0, total - startIndex));

        if (total < 0)
            actual = count;

        for (var i = 0; i < actual; i++)
            entries.Add(new EmbyEntry(new string('a', 32), "x", false, EmbyMediaKind.Unknown, null, string.Empty, string.Empty, null));

        var listing = new EmbyListing(EmbyStatus.Available, entries, total, startIndex);

        Assert.That(listing.Entries, Has.Count.EqualTo(expectedCount));
        Assert.That(listing.HasMore, Is.EqualTo(hasMore));
    }

    /// <summary>
    /// Every refusal here is a request that must not be sent, and the server's own record of
    /// what it received is what proves it.
    /// </summary>
    [Test]
    public async Task RefusesAMalformedParentWithoutAsking()
    {
        var listing = await EmbyClient.ListChildrenAsync(
            Server(), Credential(), UserId, "../../System/Info", 0, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesAMalformedUserWithoutAsking()
    {
        var listing = await EmbyClient.ListViewsAsync(Server(), Credential(), "../../Users", Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    [Test]
    public async Task RefusesACredentialFromAnotherServerWithoutAsking()
    {
        var foreign = new EmbyCredential(
            "mpvw", UserId, Token, _server.ServerId,
            EmbyCredential.IdentityOf(Server("https://elsewhere.example.net")),
            "d");

        var listing = await EmbyClient.ListViewsAsync(Server(), foreign, UserId, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// And the check the Jellyfin client does not make: a token minted for one Base URL path is
    /// not offered to another on the same host.
    /// </summary>
    [Test]
    public async Task RefusesATokenFromAnotherBaseUrlPathOnTheSameHostWithoutAsking()
    {
        _server.BaseUrlPath = "/media/";

        var mine = Credential(_server.ServerAddress);

        _server.BaseUrlPath = "/other/";

        var listing = await EmbyClient.ListViewsAsync(
            Server(_server.ServerAddress), mine, UserId, Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// A credential issued to one account is not spent as another: Emby's routes name the user,
    /// so a record that says account B and a token that is account A is a request that would act
    /// as A while the library believes it is B.
    /// </summary>
    [Test]
    public async Task RefusesToAskForAnotherAccountWithThisToken()
    {
        var listing = await EmbyClient.ListViewsAsync(
            Server(), Credential(), "62efd974bbfb483dbaf934ec79eb4466", Fast);

        Assert.That(listing.Status, Is.EqualTo(EmbyStatus.Refused));
        Assert.That(_server.Requests, Is.Empty);
    }

    // ---- playback --------------------------------------------------------------

    /// <summary>
    /// The playback URL is the ORIGINAL bytes: <c>?static=true</c> on the controller that matches
    /// the item's kind, under <c>/emby/</c>, carrying the ids the server reported. Emby calls
    /// this Direct Stream; its "Direct Play" is the server's own file path, which this client
    /// never asks for.
    ///
    /// <para><b>The item id here is a decimal one</b> (<c>12345</c>), which is what a real
    /// installation answers. The first round used a GUID, which is why "Emby ids are not
    /// Jellyfin GUIDs" stayed invisible for a whole round: the client and the fixture agreed with
    /// each other and neither agreed with a server.</para>
    ///
    /// <para>The kind is a bool because <see cref="EmbyMediaKind"/> is internal and a public test
    /// method cannot take an internal type as a parameter.</para>
    /// </summary>
    [TestCase(false, "Videos")]
    [TestCase(true, "Audio")]
    public async Task ResolvesAStaticStreamOnTheKindController(bool isAudio, string controller)
    {
        var itemId = TestEmbyServer.Ids.Movie;

        var kind = isAudio ? EmbyMediaKind.Audio : EmbyMediaKind.Video;

        _server.Routes[$"GET /Items/{itemId}/PlaybackInfo"] =
            _ => (200, TestEmbyServer.PlaybackInfoBody(itemId));

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, itemId, kind, Fast);

        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(playback.IsUsable, Is.True);
        Assert.That(playback.IsTranscoded, Is.False);
        Assert.That(playback.Container, Is.EqualTo("mkv"));
        Assert.That(playback.PlaySessionId, Is.EqualTo("ps-" + itemId));
        Assert.That(playback.MediaSourceId, Is.EqualTo("ms-" + itemId));
        Assert.That(playback.Uri, Is.Not.Null);

        var url = playback.Uri!;

        Assert.That(url.AbsolutePath, Is.EqualTo($"/emby/{controller}/{itemId}/stream"));
        Assert.That(url.Query, Does.Contain("static=true"), "the original bytes, seekable by range");
        Assert.That(url.Query, Does.Contain("MediaSourceId=ms-" + itemId));
        Assert.That(url.Query, Does.Contain("PlaySessionId=ps-" + itemId));
        Assert.That(url.AbsoluteUri, Does.Not.Contain(Token), "the token never rides in the URL");
        Assert.That(Server().Contains(url), Is.True);
    }

    /// <summary>
    /// <b>PlaybackInfo names the account, because Emby documents <c>UserId</c> as required.</b>
    /// The answer is per-user - which source may be used and what the play session is - so the
    /// same request without it is refused by a conforming server. This asserts the parameter
    /// carries the VALIDATED id the record holds.
    /// </summary>
    [Test]
    public async Task ThePlaybackInfoRequestNamesTheAccount()
    {
        var itemId = TestEmbyServer.Ids.Movie;

        _server.Routes[$"GET /Items/{itemId}/PlaybackInfo"] =
            _ => (200, TestEmbyServer.PlaybackInfoBody(itemId));

        await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, itemId, EmbyMediaKind.Video, Fast);

        var request = _server.Requests[^1];

        Assert.That(request.Path, Does.EndWith($"/emby/Items/{itemId}/PlaybackInfo"));
        Assert.That(request.QueryValue("UserId"), Is.EqualTo(UserId),
            "the documented required parameter, named with the account the token was issued to");
    }

    /// <summary>
    /// A source that does not declare the ability to send the ORIGINAL bytes is reported rather
    /// than played: building a transcode would be a feature this app does not have, and playing
    /// the static route anyway is the wrong file.
    ///
    /// <para><c>SupportsDirectPlay</c> is false here on purpose. It is a different capability -
    /// the server letting a client read its file system on ITS OWN machine - and requiring it
    /// refused sources a server was perfectly willing to stream.</para>
    /// </summary>
    [Test]
    public async Task RefusesASourceWithNoOriginalBytesCapability()
    {
        var itemId = TestEmbyServer.Ids.Movie;

        _server.Routes[$"GET /Items/{itemId}/PlaybackInfo"] = _ => (200, """
            {"PlaySessionId":"ps-1","MediaSources":[
              {"Id":"ms-1","Container":"mkv","SupportsDirectPlay":false}
            ]}
            """);

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, itemId, EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.False);
        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Unsupported),
            "the server is fine and this FILE is the problem, which is a different sentence");
    }

    /// <summary>
    /// A server that accepts file-system direct play but not streaming is still refused: the
    /// client asks for <c>static=true</c>, so the capability that matters is the stream one.
    /// </summary>
    [Test]
    public async Task DirectPlayAloneIsNotEnoughBecauseTheClientAsksForAStream()
    {
        var itemId = TestEmbyServer.Ids.Movie;

        _server.Routes[$"GET /Items/{itemId}/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[{"Id":"ms-1","SupportsDirectPlay":true,"SupportsDirectStream":false}]}
            """);

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, itemId, EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.False);
        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Unsupported));
    }

    /// <summary>
    /// Every shape of "the server will not send these bytes" is a refusal, and each one is
    /// asserted separately because they arrive from different server conditions. The last three
    /// are "fail closed": a source that names another protocol, or is remote, or is endless, is
    /// not something this client may hand to the player.
    /// </summary>
    [TestCase("""{"MediaSources":[]}""", "no source at all")]
    [TestCase("""{"PlaySessionId":"ps-1"}""", "no MediaSources member")]
    [TestCase("""{"ErrorCode":"NoCompatibleStream","MediaSources":[{"Id":"ms-1","SupportsDirectStream":true}]}""", "an error code")]
    [TestCase("""{"MediaSources":[{"Id":"ms-1","SupportsDirectStream":true,"IsRemote":true}]}""", "a remote source")]
    [TestCase("""{"MediaSources":[{"Id":"ms-1","SupportsDirectStream":true,"IsInfiniteStream":true}]}""", "a live source")]
    [TestCase("""{"MediaSources":[{"Id":"ms-1","SupportsDirectStream":true,"Protocol":"Http"}]}""", "a third-party protocol")]
    [TestCase("""{"MediaSources":[{"Id":"ms-1","SupportsDirectStream":false}]}""", "no stream capability")]
    public async Task RefusesAnAnswerThatDoesNotProveOriginalBytes(string body, string because)
    {
        _server.Routes["GET /Items/12345/PlaybackInfo"] = _ => (200, body);

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, "12345", EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.False, because);
        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Unsupported), because);
        Assert.That(playback.Uri, Is.Null, "no URL is composed for a source that was refused");
    }

    /// <summary>
    /// An answer that is not a <c>PlaybackInfo</c> at all is MALFORMED - a different sentence about
    /// a different problem (the server, not the file) - and it is never a fallback to a stream.
    /// </summary>
    [TestCase("not json")]
    [TestCase("[]")]
    [TestCase("")]
    public async Task AMalformedPlaybackInfoIsMalformedAndNotAPlayback(string body)
    {
        _server.Routes["GET /Items/12345/PlaybackInfo"] = _ => (200, body);

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, "12345", EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.False);
        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Malformed));
    }

    /// <summary>
    /// A source among several that names no id is skipped rather than used: with more than one
    /// source, an anonymous one would be a guess about which file to stream.
    /// </summary>
    [Test]
    public async Task SkipsASourceWithNoIdWhenThereIsMoreThanOne()
    {
        _server.Routes["GET /Items/12345/PlaybackInfo"] = _ => (200, """
            {"MediaSources":[
              {"SupportsDirectStream":true},
              {"Id":"ms-2","Container":"mp4","SupportsDirectStream":true}
            ]}
            """);

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, "12345", EmbyMediaKind.Video, Fast);

        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(playback.MediaSourceId, Is.EqualTo("ms-2"));
        Assert.That(playback.Container, Is.EqualTo("mp4"));
    }

    [Test]
    public async Task RefusesAMalformedItemOrAnUnknownKindWithoutAsking()
    {
        Assert.That((await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, "../x", EmbyMediaKind.Video, Fast)).Status,
            Is.EqualTo(EmbyStatus.Refused));

        Assert.That((await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ViewId, EmbyMediaKind.Unknown, Fast)).Status,
            Is.EqualTo(EmbyStatus.Refused));

        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// The stream URL the client composes must still be under the configured server. Composition
    /// is a concatenation, and <see cref="EmbyServer.Route"/> refuses anything that does not land
    /// under the API root, so this is the assertion that a Base URL sub-path survives end to end.
    /// </summary>
    [Test]
    public async Task TheComposedStreamUrlStaysUnderTheConfiguredServer()
    {
        var itemId = TestEmbyServer.Ids.Movie;

        _server.BaseUrlPath = "/media/";
        _server.Routes[$"GET /Items/{itemId}/PlaybackInfo"] =
            _ => (200, TestEmbyServer.PlaybackInfoBody(itemId, "mp4"));

        var playback = await EmbyClient.ResolveStreamAsync(
            Server(_server.ServerAddress),
            Credential(_server.ServerAddress),
            UserId,
            itemId,
            EmbyMediaKind.Video,
            Fast);

        Assert.That(playback.Status, Is.EqualTo(EmbyStatus.Available));
        Assert.That(playback.Uri!.AbsolutePath,
            Is.EqualTo($"/media/emby/Videos/{itemId}/stream"),
            "the Base URL path and the API segment both survive");
    }
}
