using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// An Emby item played through the shared loopback relay, over real sockets.
///
/// <para><b>Why this is the important test in the Emby round.</b> Everything else this client
/// does is a request whose answer it can check. The playback path is the one place a secret
/// leaves the process, and the rules that keep it in this process live in
/// <see cref="RemoteRelay"/> - the same engine the WebDAV and Jellyfin paths use, so a regression
/// here is a regression in the one design decision the whole feature rests on: mpv is given a
/// <c>127.0.0.1</c> URL with a per-session token, and the server's token stays here.</para>
///
/// <para><b>What is asserted against what.</b> A real <see cref="HttpClient"/> asks the relay for
/// the URL Emby composed; the test server records what actually reached it. So "the credential
/// travelled on the upstream request" and "the credential never reached the player" are both
/// statements about the wire, not about this process's intentions.</para>
/// </summary>
[TestFixture]
public class EmbyRelayTests
{
    private static readonly Guid SourceId = Guid.Parse("635c298e-2b6a-4b0e-9c6e-0e8a3f5a1d21");

    private const string UserId = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";
    private const string Token = "0123456789abcdef0123456789abcdef";

    // A real installation's id shape: decimal, not a GUID.
    private const string ItemId = TestEmbyServer.Ids.Movie;

    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(5);

    private TestEmbyServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _server = new TestEmbyServer();
        _server.RequiredToken = Token;
        _server.Users["mpvw"] = "correct-horse";
        _server.Tokens["mpvw"] = Token;
        _server.UserIds["mpvw"] = UserId;

        // 2 MiB of recognisable bytes, so a range answer can be checked against the source.
        var body = new byte[2 * 1024 * 1024];

        for (var i = 0; i < body.Length; i++)
            body[i] = (byte)(i % 251);

        _server.StreamBody = body;

        _server.Routes[$"GET /Items/{ItemId}/PlaybackInfo"] =
            _ => (200, TestEmbyServer.PlaybackInfoBody(ItemId));
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private EmbyServer Server()
    {
        Assert.That(EmbyServerUri.TryNormalize(_server.BaseUrl, out var server, out _), Is.True);

        return server!;
    }

    private EmbyCredential Credential() =>
        new("mpvw", UserId, Token, _server.ServerId, EmbyCredential.IdentityOf(Server()),
            EmbyClient.DeviceIdFor(SourceId));

    /// <summary>The relay headers the page builds, with no page in the way.</summary>
    private static RemoteRelayHeaders Headers(EmbyCredential session) =>
        new(request =>
        {
            request.Headers.TryAddWithoutValidation(
                "Authorization",
                EmbyClient.AuthorizationHeader(session.Token, session.UserId, session.DeviceId));

            request.Headers.TryAddWithoutValidation(
                "X-Emby-Token", EmbyClient.EscapeHeaderValue(session.Token));
        });

    /// <summary>
    /// The URL the player is handed is loopback, carries a session token, and contains neither
    /// the account nor the credential.
    /// </summary>
    [Test]
    public async Task TheUrlHandedToThePlayerIsLoopbackAndCarriesNoCredential()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.True);

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        Assert.That(relay, Is.Not.Null);
        Assert.That(relay!.Url.Host, Is.EqualTo("127.0.0.1"),
            "loopback only: a LAN-reachable relay is an open proxy to the server");
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain(Token), "the token is not in the URL");
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("X-Emby-Token"));
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("api_key"));
    }

    /// <summary>
    /// Both documented headers travel on the upstream request, and the player's own request
    /// carried neither.
    /// </summary>
    [Test]
    public async Task ItForwardsTheCredentialThePlayerNeverSaw()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        using var client = new HttpClient { Timeout = Fast };
        var body = await client.GetByteArrayAsync(relay!.Url);

        Assert.That(body.Length, Is.EqualTo(_server.StreamBody!.Length));

        var upstream = _server.Requests[^1];

        Assert.That(upstream.Path, Does.Contain($"/emby/Videos/{ItemId}/stream"));
        Assert.That(upstream.EmbyToken, Is.EqualTo(Token));
        Assert.That(upstream.AuthorizationValue("Token"), Is.EqualTo(Token));
        Assert.That(upstream.QueryValue("static"), Is.EqualTo("true"),
            "the ORIGINAL bytes: Emby's Direct Stream, not a transcode");
    }

    /// <summary>
    /// A seek is a range request, and the range survives the relay in both directions: the server
    /// answers 206 with a Content-Range, and the player sees that status and that range. Without
    /// it the player would have to fetch the file from the beginning to move ten seconds in.
    /// </summary>
    [Test]
    public async Task ItForwardsRangeSoASeekCostsTheSeek()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        using var client = new HttpClient { Timeout = Fast };
        using var request = new HttpRequestMessage(HttpMethod.Get, relay!.Url);

        request.Headers.Range = new RangeHeaderValue(1024, 4095);

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(response.Content.Headers.ContentRange, Is.Not.Null);
        Assert.That(response.Content.Headers.ContentRange!.From, Is.EqualTo(1024));
        Assert.That(response.Content.Headers.ContentRange.To, Is.EqualTo(4095));
        Assert.That(response.Content.Headers.ContentRange.Length, Is.EqualTo(_server.StreamBody!.Length));

        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.That(bytes.Length, Is.EqualTo(3072));

        // The bytes are the file's own, not a re-encode: the relay is a pipe.
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] != (byte)((1024 + i) % 251))
            {
                Assert.Fail($"byte {i} of the range does not match the source file");

                return;
            }
        }

        Assert.That(_server.Requests[^1].Range, Is.EqualTo("bytes=1024-4095"),
            "the range reached the server, so seeking does not fetch the whole file again");
    }

    /// <summary>
    /// The relay has one target, and a path that does not carry this session's token is refused.
    /// A caller that guessed the port cannot use it as a proxy to the server.
    /// </summary>
    [Test]
    public async Task ARequestWithoutTheSessionTokenIsRefused()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        using var client = new HttpClient { Timeout = Fast };

        var guessed = new Uri($"http://127.0.0.1:{relay!.Url.Port}/not-this-sessions-token/x.mkv");

        using var response = await client.GetAsync(guessed);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(_server.Requests, Has.Count.EqualTo(1),
            "only the PlaybackInfo call reached the server; the relay forwarded nothing");
    }

    /// <summary>
    /// A redirect is not followed: it is answered as a failure, because following it is the
    /// measured way a credential changes origin.
    /// </summary>
    [Test]
    public async Task ARedirectOnThePlaybackUrlIsRefusedRatherThanFollowed()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        _server.RedirectTo = _server.BaseUrl + "/elsewhere";

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        using var client = new HttpClient { Timeout = Fast };
        using var response = await client.GetAsync(relay!.Url);

        Assert.That((int)response.StatusCode, Is.EqualTo(502),
            "the relay reports the redirect as a gateway failure instead of obeying it");
    }

    /// <summary>
    /// The token never appears in what the relay serves back, so a player log or a diagnostic
    /// capture of the player's traffic cannot carry it.
    /// </summary>
    [Test]
    public async Task TheCredentialNeverTravelsToThePlayer()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        await using var relay = RemoteRelay.TryStart(playback.Uri, Headers(Credential()));

        using var client = new HttpClient { Timeout = Fast };
        using var response = await client.GetAsync(relay!.Url);

        foreach (var header in response.Headers)
        {
            Assert.That(
                string.Join(",", header.Value),
                Does.Not.Contain(Token),
                $"header {header.Key} carried the token back to the player");
        }

        foreach (var header in response.Content.Headers)
        {
            Assert.That(
                string.Join(",", header.Value),
                Does.Not.Contain(Token),
                $"content header {header.Key} carried the token back to the player");
        }
    }

    // ---- the grant's lifetime ---------------------------------------------------------
    //
    // The tests below are about a different failure from the ones above: not that the
    // credential is disclosed, but that it keeps being spent after the thing which authorized
    // it was edited away. They drive the relay the way the page does - with an owner and a
    // predicate - and assert on what reached the server, because "it did not forward" is a
    // statement about the wire.

    private RemoteMediaSource Source() =>
        new(SourceId, "Emby", _server.BaseUrl, RemoteMediaKinds.Video | RemoteMediaKinds.Music,
            RemoteProtocols.Emby)
        {
            EmbyUserId = UserId,
            EmbyServerId = _server.ServerId,
        };

    /// <summary>
    /// Starts a relay bound to a grant, with live flags the test can flip, and returns the
    /// cancel that ends the grant.
    /// </summary>
    private async Task<(RemoteRelay Relay, Action Revoke)> RelayedGrantAsync()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        Assert.That(playback.IsUsable, Is.True);

        var authority = EmbyRelayAuthority.For(Source(), Credential());

        Assert.That(authority, Is.Not.Null);

        var authorised = true;

        var relay = RemoteRelay.TryStart(
            playback.Uri,
            Headers(Credential()),
            authority!.Value,
            _ => authorised);

        Assert.That(relay, Is.Not.Null);

        return (relay!, () => authorised = false);
    }

    /// <summary>
    /// While the grant holds, the relay serves exactly as before: the owner check must not be a
    /// behaviour change for a playback nobody edited.
    /// </summary>
    [Test]
    public async Task ARelayWhoseGrantHoldsForwardsNormally()
    {
        var (relay, _) = await RelayedGrantAsync();

        await using (relay)
        {
            using var client = new HttpClient { Timeout = Fast };
            var body = await client.GetByteArrayAsync(relay.Url);

            Assert.That(body.Length, Is.EqualTo(_server.StreamBody!.Length));
            Assert.That(_server.Requests[^1].EmbyToken, Is.EqualTo(Token));
        }
    }

    /// <summary>
    /// The core assertion: a grant that stopped holding stops the forward, and the request never
    /// reaches the server. 410 rather than 404 because the URL is this session's own - what ended
    /// is the authority behind it, not the path.
    /// </summary>
    [Test]
    public async Task ARelayWhoseGrantEndedForwardsNothing()
    {
        var (relay, revoke) = await RelayedGrantAsync();

        await using (relay)
        {
            using var client = new HttpClient { Timeout = Fast };

            // One good request, so the PlaybackInfo call is not the only thing in the log.
            await client.GetByteArrayAsync(relay.Url);

            var requestsBefore = _server.Requests.Count;

            revoke();

            using var response = await client.GetAsync(relay.Url);

            Assert.That((int)response.StatusCode, Is.EqualTo(410),
                "the socket answers that the grant is gone rather than serving it anyway");
            Assert.That(_server.Requests, Has.Count.EqualTo(requestsBefore),
                "nothing reached the server after the grant ended");
        }
    }

    /// <summary>
    /// A relay started with an owner but no predicate is refused rather than started unowned.
    /// Silently granting the longer lifetime is the failure this shape exists to prevent.
    /// </summary>
    [Test]
    public async Task AnOwnerWithoutAPredicateIsRefused()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        var relay = RemoteRelay.TryStart(
            playback.Uri, Headers(Credential()), new object(), ownerIsCurrent: null);

        Assert.That(relay, Is.Null);
    }

    /// <summary>
    /// A predicate that throws is a "no", not an unobserved exception on a socket thread: the
    /// player must see a closed answer rather than a connection that never answers.
    /// </summary>
    [Test]
    public async Task APredicateThatThrowsRefusesRatherThanHangs()
    {
        var playback = await EmbyClient.ResolveStreamAsync(
            Server(), Credential(), UserId, ItemId, EmbyMediaKind.Video, Fast);

        await using var relay = RemoteRelay.TryStart(
            playback.Uri,
            Headers(Credential()),
            new object(),
            _ => throw new InvalidOperationException("store locked"));

        Assert.That(relay, Is.Not.Null);

        using var client = new HttpClient { Timeout = Fast };
        using var response = await client.GetAsync(relay!.Url);

        Assert.That((int)response.StatusCode, Is.EqualTo(410));
        Assert.That(_server.Requests, Has.Count.EqualTo(1), "only PlaybackInfo reached the server");
    }

    /// <summary>
    /// Disposing the relay still ends it, whether or not an owner was named: the owner check
    /// adds a refusal, it does not replace the cleanup.
    /// </summary>
    [Test]
    public async Task DisposingStillStopsAnOwnedRelay()
    {
        var (relay, _) = await RelayedGrantAsync();
        var url = relay.Url;

        Assert.That(relay.IsRunning, Is.True);

        await relay.DisposeAsync();

        Assert.That(relay.IsRunning, Is.False);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        Assert.CatchAsync<HttpRequestException>(async () => await client.GetAsync(url));
    }
}
