using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The Jellyfin client against a REAL Jellyfin server, when one is pointed at by an
/// environment variable.
///
/// <para><b>Why this fixture is skipped by default and why that is honest.</b> The unit
/// tests drive a loopback server this repository owns, which proves the protocol handling
/// but not the server's own behaviour. This fixture talks to an actual Jellyfin and skips
/// loudly when none is configured: a test that silently passes because it never connected
/// would be exactly the "mock counted as coverage" the task forbids.</para>
///
/// <para>To run it, set the four variables the acceptance run used:</para>
/// <code>
/// MPVW_JELLYFIN_URL      e.g. http://127.0.0.1:8097
/// MPVW_JELLYFIN_USER     the account name
/// MPVW_JELLYFIN_PASSWORD the account password
/// MPVW_JELLYFIN_USERID   that account's server-side id (optional; /Users/Me answers it)
/// </code>
///
/// <para>Both the URL and the account are read at run time and are never written into a
/// file: a repository that carried a live credential in a test constant would be the
/// disclosure this feature is built to avoid.</para>
/// </summary>
[TestFixture]
[Explicit("Talks to a real Jellyfin; run with MPVW_JELLYFIN_URL set and dotnet test --filter JellyfinLiveTests")]
public class JellyfinLiveTests
{
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(30);

    private string _url = string.Empty;
    private string _user = string.Empty;
    private string _password = string.Empty;

    private Guid _sourceId = Guid.Parse("0e5c1a2b-3d4e-4f50-9a6b-7c8d9e0f1a2b");

    [SetUp]
    public void SetUp()
    {
        _url = Environment.GetEnvironmentVariable("MPVW_JELLYFIN_URL") ?? string.Empty;
        _user = Environment.GetEnvironmentVariable("MPVW_JELLYFIN_USER") ?? string.Empty;
        _password = Environment.GetEnvironmentVariable("MPVW_JELLYFIN_PASSWORD") ?? string.Empty;

        if (string.IsNullOrEmpty(_url) || string.IsNullOrEmpty(_user) || string.IsNullOrEmpty(_password))
            Assert.Ignore("MPVW_JELLYFIN_URL / _USER / _PASSWORD are not set: no real server to test against.");

        _sourceId = Guid.NewGuid();
    }

    private Domains.Library.Remote.JellyfinServer Server()
    {
        Assert.That(
            Domains.Library.Remote.JellyfinServerUri.TryNormalize(_url, out var server, out var reason),
            Is.True, $"refused as {reason}");

        return server!;
    }

    /// <summary>
    /// Sign-in against the real server, then the account's own views. This is the one test
    /// that proves the token transport, the header shape and the view listing together.
    /// </summary>
    [Test]
    public async Task SignsInListsViewsAndBrowsesOneLevel()
    {
        var server = Server();

        var (status, credential) = await Domains.Library.Remote.JellyfinClient.AuthenticateAsync(
            server, _sourceId, _user, _password, Slow);

        Assert.That(status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available),
            "the real server refused the account");
        Assert.That(credential.IsUsable, Is.True);
        Assert.That(credential.Token.Length, Is.GreaterThan(16), "a session token, not a placeholder");

        var (meStatus, userId, userName) = await Domains.Library.Remote.JellyfinClient.WhoAmIAsync(
            server, credential, Slow);

        Assert.That(meStatus, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available));
        Assert.That(userName, Is.EqualTo(_user));
        Assert.That(Domains.Library.Remote.JellyfinIdentity.IsServerId(userId), Is.True);

        var views = await Domains.Library.Remote.JellyfinClient.ListViewsAsync(
            server, credential, userId, Slow);

        Assert.That(views.Status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available));

        TestContext.Out.WriteLine($"account {userName} ({userId}) may see {views.Entries.Count} view(s):");

        foreach (var view in views.Entries)
            TestContext.Out.WriteLine($"  {view.Name} [{view.CollectionType}] {view.ItemId}");

        Assert.That(views.Entries, Is.Not.Empty, "an account that may see nothing still reports a library");

        // One level under the first view: the children, with their ids, kinds and runtimes.
        var first = views.Entries[0];

        var level = await Domains.Library.Remote.JellyfinClient.ListChildrenAsync(
            server, credential, userId, first.ItemId, 0, Slow);

        Assert.That(level.Status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available));
        Assert.That(level.Entries.Count, Is.LessThanOrEqualTo(Domains.Library.Remote.JellyfinClient.PageSize),
            "a page, not the whole library");

        TestContext.Out.WriteLine(
            $"{first.Name}: {level.Entries.Count} child(ren), total {level.TotalRecordCount}");

        foreach (var entry in level.Entries.Take(10))
            TestContext.Out.WriteLine($"  {entry.Name} [{entry.Kind}] folder={entry.IsFolder} {entry.Duration}");
    }

    /// <summary>
    /// A wrong password is a refusal and not an exception, against the real server too.
    /// </summary>
    [Test]
    public async Task AWrongPasswordIsRefusedByTheRealServer()
    {
        var (status, credential) = await Domains.Library.Remote.JellyfinClient.AuthenticateAsync(
            Server(), _sourceId, _user, _password + "-definitely-wrong", Slow);

        Assert.That(status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.TokenRejected));
        Assert.That(credential.IsUsable, Is.False);
    }

    /// <summary>
    /// The stream route answers a real byte range, which is what makes seek work.
    ///
    /// <para>This is the assertion the loopback server can only imitate: the real controller
    /// decides between a static file, a remote stream and a transcode, and this proves which
    /// one a static request takes.</para>
    /// </summary>
    [Test]
    public async Task AStaticStreamAnswersARange()
    {
        var server = Server();

        var (status, credential) = await Domains.Library.Remote.JellyfinClient.AuthenticateAsync(
            server, _sourceId, _user, _password, Slow);

        Assert.That(status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available));

        var (meStatus, userId, _) = await Domains.Library.Remote.JellyfinClient.WhoAmIAsync(
            server, credential, Slow);

        Assert.That(meStatus, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available));

        // Find a playable item: audio or video, at most two levels down. Bounded on purpose.
        var views = await Domains.Library.Remote.JellyfinClient.ListViewsAsync(
            server, credential, userId, Slow);

        Domains.Library.Remote.JellyfinEntry? playable = null;

        foreach (var view in views.Entries)
        {
            var level = await Domains.Library.Remote.JellyfinClient.ListChildrenAsync(
                server, credential, userId, view.ItemId, 0, Slow);

            playable = level.Entries.FirstOrDefault(entry =>
                !entry.IsFolder
                && entry.Kind != Domains.Library.Remote.JellyfinMediaKind.Unknown);

            if (playable is not null)
                break;

            // One level deeper for an album or a season.
            var folder = level.Entries.FirstOrDefault(entry => entry.IsFolder);

            if (folder is null)
                continue;

            var inner = await Domains.Library.Remote.JellyfinClient.ListChildrenAsync(
                server, credential, userId, folder.ItemId, 0, Slow);

            playable = inner.Entries.FirstOrDefault(entry =>
                !entry.IsFolder
                && entry.Kind != Domains.Library.Remote.JellyfinMediaKind.Unknown);

            if (playable is not null)
                break;
        }

        if (playable is null)
            Assert.Ignore("the configured server has no playable item in the first two levels.");

        var playback = await Domains.Library.Remote.JellyfinClient.ResolveStreamAsync(
            server, credential, userId, playable!.ItemId, playable.Kind, Slow);

        Assert.That(playback.Status, Is.EqualTo(Domains.Library.Remote.JellyfinStatus.Available),
            $"the server would not serve {playable.Name} statically");
        Assert.That(playback.Uri, Is.Not.Null);

        using var client = new HttpClient { Timeout = Slow };

        using var request = new HttpRequestMessage(HttpMethod.Get, playback.Uri);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            Domains.Library.Remote.JellyfinClient.AuthorizationHeader(
                credential.Token, credential.DeviceId));
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 1023);

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        Assert.That((int)response.StatusCode, Is.EqualTo(206), "a range request must answer 206");
        Assert.That(response.Content.Headers.ContentRange, Is.Not.Null);
        Assert.That(response.Content.Headers.ContentRange!.Length, Is.GreaterThan(1024));

        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.That(bytes.Length, Is.EqualTo(1024));

        TestContext.Out.WriteLine(
            $"{playable.Name}: answered {response.Content.Headers.ContentRange} "
            + $"of {response.Content.Headers.ContentRange!.Length} bytes");
    }
}

/// <summary>
/// The relay, shared by both HTTP protocols, against a real socket.
///
/// <para>These are the rules the WebDAV round measured and this round must not lose: the
/// player only ever sees a loopback URL, a request without the token is refused, a range is
/// forwarded, and a redirect is not followed. The relay is now one engine serving both
/// protocols, so it is asserted once here rather than twice.</para>
/// </summary>
[TestFixture]
public class RemoteRelayTests
{
    private TestJellyfinServer _server = null!;

    [SetUp]
    public void SetUp() => _server = new TestJellyfinServer();

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    /// <summary>
    /// The credential reaches the real target and never the player: the URL handed out is on
    /// loopback, and the server receives the token on the forwarded request.
    /// </summary>
    [Test]
    public async Task ForwardsTheCredentialAndHandsOutOnlyALoopbackUrl()
    {
        _server.StreamBody = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();
        _server.RequiredToken = "the-real-token";

        var target = new Uri(_server.Url("Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream?static=true"));

        var headers = new Domains.Library.Remote.RemoteRelayHeaders(request =>
            request.Headers.TryAddWithoutValidation(
                "Authorization",
                Domains.Library.Remote.JellyfinClient.AuthorizationHeader("the-real-token", "d")));

        await using var relay = Domains.Library.Remote.RemoteRelay.TryStart(target, headers);

        Assert.That(relay, Is.Not.Null);
        Assert.That(relay!.Url.Host, Is.EqualTo("127.0.0.1"), "the player sees loopback and nothing else");
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("the-real-token"));

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        var body = await client.GetByteArrayAsync(relay.Url);

        Assert.That(body, Has.Length.EqualTo(4096));

        var forwarded = _server.Requests.Single();

        Assert.That(forwarded.AuthorizationValue("Token"), Is.EqualTo("the-real-token"),
            "the credential reached the server");
        Assert.That(forwarded.TokenInUrl, Is.False);
    }

    /// <summary>A request without the token is refused and never forwarded.</summary>
    [Test]
    public async Task RefusesAnyRequestWithoutTheToken()
    {
        _server.StreamBody = new byte[256];

        var target = new Uri(_server.Url("Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream"));

        await using var relay = Domains.Library.Remote.RemoteRelay.TryStart(target, headers: null);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        var answer = await client.GetAsync($"http://127.0.0.1:{relay!.Url.Port}/not-the-token/file.mp4");

        Assert.That((int)answer.StatusCode, Is.EqualTo(404));
        Assert.That(_server.Requests, Is.Empty, "nothing was forwarded");
    }

    /// <summary>
    /// A range is forwarded so a seek costs the seek, and the 206 comes back through.
    /// </summary>
    [Test]
    public async Task ForwardsARangeAndPassesThePartialAnswerBack()
    {
        _server.StreamBody = Enumerable.Range(0, 8192).Select(i => (byte)i).ToArray();

        var target = new Uri(_server.Url("Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream"));

        await using var relay = Domains.Library.Remote.RemoteRelay.TryStart(target, headers: null);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        using var request = new HttpRequestMessage(HttpMethod.Get, relay!.Url);
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(4096, 8191);

        using var response = await client.SendAsync(request);

        Assert.That((int)response.StatusCode, Is.EqualTo(206));

        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.That(body, Has.Length.EqualTo(4096));
        Assert.That(body[0], Is.EqualTo(0));
        Assert.That(_server.Requests.Single().Range, Is.Not.Null, "the range reached the server");
    }

    /// <summary>
    /// A redirect is answered as a failure rather than followed: following it is the measured
    /// way a credential changes origin.
    /// </summary>
    [Test]
    public async Task DoesNotFollowARedirect()
    {
        _server.RedirectTo = "http://127.0.0.1:1/elsewhere";

        var target = new Uri(_server.Url("Videos/77ee1ccb4a2aa06e99521827a55d38c3/stream"));

        await using var relay = Domains.Library.Remote.RemoteRelay.TryStart(target, headers: null);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        var answer = await client.GetAsync(relay!.Url);

        Assert.That((int)answer.StatusCode, Is.EqualTo(502), "a redirect on a playback URL is a failure");
    }
}
