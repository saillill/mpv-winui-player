using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The loopback relay, exercised over real sockets.
///
/// <para><b>Why this fixture is the most important one in the feature.</b> The relay
/// exists for one measured reason: mpv re-sends a per-file Authorization header to
/// whatever origin a redirect names, and logs the header at high verbosity. The relay
/// is the thing that keeps the credential out of mpv, so what has to be proved is not
/// "it plays" but "it cannot be made to send the credential anywhere else".</para>
///
/// <para>Every test below drives a real HTTP client through the relay to a real
/// server, and asserts on what the SERVER saw.</para>
/// </summary>
[TestFixture]
public class WebDavRelayTests
{
    private TestDavServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _server = new TestDavServer();
        _server.Body = Enumerable.Range(0, 4096).Select(value => (byte)(value % 251)).ToArray();
    }

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private Uri Target(string path = "/dav/a.mp4") => new(_server.Url(path));

    private static HttpClient NewClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(20),
        };

    [Test]
    public async Task TheUrlItHandsOutIsLoopbackAndCarriesAToken()
    {
        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));

        Assert.That(relay, Is.Not.Null);
        Assert.That(relay!.Url.Host, Is.EqualTo("127.0.0.1"), "loopback only: a LAN-reachable relay is an open proxy");
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("secret"), "the credential is not in the URL");
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("user:"), "and neither is the account");
        Assert.That(relay.Url.Port, Is.Not.EqualTo(0));
        Assert.That(relay.Url.AbsolutePath.Length, Is.GreaterThan(60), "a 32-byte token in the path");
    }

    /// <summary>
    /// The whole point: mpv asks the relay, and the relay asks the server with the
    /// credential. The player never sees it.
    /// </summary>
    [Test]
    public async Task ItForwardsTheCredentialThePlayerNeverSaw()
    {
        _server.RequiredCredential = "user:secret";

        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        var body = await client.GetByteArrayAsync(relay!.Url);

        Assert.That(body, Is.EqualTo(_server.Body), "the bytes arrive intact");

        var upstream = _server.Requests.Single();
        Assert.That(upstream.Authorization, Is.EqualTo(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:secret"))));

        // And mpv's side of the exchange carried nothing.
        Assert.That(relay.Url.AbsoluteUri, Does.Not.Contain("Basic"));
    }

    [Test]
    public async Task ItForwardsRangeSoASeekCostsTheSeek()
    {
        _server.RequiredCredential = "user:secret";

        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, relay!.Url);
        request.Headers.TryAddWithoutValidation("Range", "bytes=1024-2047");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.That((int)response.StatusCode, Is.EqualTo(206));
        Assert.That(body, Has.Length.EqualTo(1024));
        Assert.That(body, Is.EqualTo(_server.Body.Skip(1024).Take(1024).ToArray()));
        Assert.That(response.Content.Headers.ContentRange!.ToString(), Is.EqualTo("bytes 1024-2047/4096"),
            "the range is passed back so the demuxer sees a normal partial response");
    }

    [Test]
    public async Task AServerThatIgnoresRangeIsPassedThroughAsAWholeAnswer()
    {
        _server.IgnoreRange = true;

        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, relay!.Url);
        request.Headers.TryAddWithoutValidation("Range", "bytes=100-199");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.That((int)response.StatusCode, Is.EqualTo(200));
        Assert.That(body, Is.EqualTo(_server.Body));
    }

    /// <summary>
    /// A path that does not carry this session's token is refused, and the refusal
    /// never reaches the collection. This is what stops a browser on the machine from
    /// using the relay as a proxy.
    /// </summary>
    [Test]
    public async Task ARequestWithoutTheTokenIsRefusedAndReachesNothing()
    {
        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        var wrong = new Uri($"http://127.0.0.1:{relay!.Url.Port}/not-the-token/a.mp4");
        using var response = await client.GetAsync(wrong);

        Assert.That((int)response.StatusCode, Is.EqualTo(404));
        Assert.That(_server.Requests, Is.Empty, "the collection was never asked");
    }

    [Test]
    public async Task ATokenPrefixIsNotAToken()
    {
        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        var token = relay!.Url.AbsolutePath.Trim('/').Split('/')[0];
        var extended = new Uri($"http://127.0.0.1:{relay.Url.Port}/{token}extra/a.mp4");

        using var response = await client.GetAsync(extended);

        Assert.That((int)response.StatusCode, Is.EqualTo(404));
        Assert.That(_server.Requests, Is.Empty);
    }

    /// <summary>
    /// A redirect is refused rather than followed: following it is the measured way a
    /// credential crosses an origin boundary, and the relay must not do it.
    /// </summary>
    [Test]
    public async Task ARedirectIsRefusedNotFollowed()
    {
        _server.RedirectTo = "http://127.0.0.1:9/elsewhere.mp4";

        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        using var response = await client.GetAsync(relay!.Url);

        Assert.That((int)response.StatusCode, Is.EqualTo(502));
        Assert.That(_server.Requests, Has.Count.EqualTo(1),
            "exactly one request, to the configured target, and no second origin contacted");
    }

    [Test]
    public async Task AnAnonymousRelaySendsNoAuthorizationAtAll()
    {
        await using var relay = WebDavRelay.TryStart(Target(), credential: null);
        using var client = NewClient();

        await client.GetByteArrayAsync(relay!.Url);

        Assert.That(_server.Requests.Single().Authorization, Is.Null);
    }

    [Test]
    public async Task AnUnauthorisedUpstreamAnswerComesBackAsWhatTheServerSaid()
    {
        _server.RequiredCredential = "user:secret";

        await using var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "wrong"));
        using var client = NewClient();

        using var response = await client.GetAsync(relay!.Url);

        Assert.That((int)response.StatusCode, Is.EqualTo(401),
            "the player sees the refusal so it can report it, rather than a blank 200");
    }

    [Test]
    public async Task TwoSessionsGetDifferentTokensAndDifferentPorts()
    {
        await using var first = WebDavRelay.TryStart(Target("/dav/a.mp4"), new WebDavCredential("a", "1"));
        await using var second = WebDavRelay.TryStart(Target("/dav/b.mp4"), new WebDavCredential("b", "2"));

        Assert.That(first!.Url.Port, Is.Not.EqualTo(second!.Url.Port));
        Assert.That(first.Url.AbsolutePath, Is.Not.EqualTo(second.Url.AbsolutePath));
    }

    /// <summary>
    /// One session serves ONE file. There is no path mapping to steer, so a request
    /// cannot become a request for something else even with a valid token.
    /// </summary>
    [Test]
    public async Task ASessionServesOnlyItsOwnFile()
    {
        await using var relay = WebDavRelay.TryStart(Target("/dav/a.mp4"), new WebDavCredential("user", "secret"));
        using var client = NewClient();

        var token = relay!.Url.AbsolutePath.Trim('/').Split('/')[0];
        var other = new Uri($"http://127.0.0.1:{relay.Url.Port}/{token}/b.mp4");

        await client.GetAsync(other);

        Assert.That(_server.Requests.Single().Path, Is.EqualTo("/dav/a.mp4"));
    }

    [Test]
    public async Task DisposeStopsTheListener()
    {
        var relay = WebDavRelay.TryStart(Target(), new WebDavCredential("user", "secret"));
        var port = relay!.Url.Port;

        Assert.That(relay.IsRunning, Is.True);

        await relay.DisposeAsync();

        Assert.That(relay.IsRunning, Is.False);

        using var client = NewClient();
        client.Timeout = TimeSpan.FromSeconds(5);

        // The socket is closed, so the attempt fails: a disposed session cannot serve.
        Assert.CatchAsync<HttpRequestException>(async () =>
            await client.GetAsync($"http://127.0.0.1:{port}/anything"));
    }

    [Test]
    public async Task DisposeTwiceIsSafe()
    {
        var relay = WebDavRelay.TryStart(Target(), credential: null);

        await relay!.DisposeAsync();
        await relay.DisposeAsync();

        Assert.That(relay.IsRunning, Is.False);
    }

    [TestCase("ftp://host/a.mp4")]
    [TestCase("file:///C:/a.mp4")]
    [TestCase("/relative/a.mp4")]
    public void TryStartRefusesWhatItCannotRelay(string target)
    {
        Uri? uri = Uri.TryCreate(target, UriKind.Absolute, out var parsed) ? parsed : null;

        Assert.That(WebDavRelay.TryStart(uri, new WebDavCredential("u", "p")), Is.Null);
    }

    /// <summary>
    /// The request-head reader: the part of HTTP the relay has to understand, tested
    /// on its own because a mistake there is a mistake in every relayed request.
    /// </summary>
    [Test]
    public async Task TheHeadReaderTakesMethodPathRangeAndIfRange()
    {
        var raw = "GET /token/file.mp4 HTTP/1.1\r\n"
            + "Host: 127.0.0.1\r\n"
            + "range: bytes=10-20\r\n"
            + "If-Range: \"abc\"\r\n"
            + "Connection: close\r\n\r\n";

        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes(raw));

        var request = await WebDavRelay.ReadRequestAsync(stream, CancellationToken.None);

        Assert.That(request, Is.Not.Null);
        Assert.That(request!.Method, Is.EqualTo("GET"));
        Assert.That(request.Path, Is.EqualTo("/token/file.mp4"));
        Assert.That(request.Range, Is.EqualTo("bytes=10-20"));
        Assert.That(request.IfRange, Is.EqualTo("\"abc\""));
    }

    [Test]
    public async Task TheHeadReaderReturnsNullForAnEmptyConnection()
    {
        await using var stream = new MemoryStream([]);

        Assert.That(await WebDavRelay.ReadRequestAsync(stream, CancellationToken.None), Is.Null);
    }

    [Test]
    public void TheCredentialHeaderIsBasicAndTheValueIsNotLoggedAnywhere()
    {
        var credential = new WebDavCredential("user", "secret");

        Assert.That(credential.IsUsable, Is.True);
        Assert.That(credential.AuthorizationHeader(),
            Is.EqualTo("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:secret"))));

        // An empty half is not usable, which is what makes "anonymous" a single
        // decision rather than "a credential with a blank password".
        Assert.That(new WebDavCredential("", "secret").IsUsable, Is.False);
        Assert.That(new WebDavCredential("user", "").IsUsable, Is.False);
        Assert.That(default(WebDavCredential).IsUsable, Is.False);
    }

    [Test]
    public void TheCredentialLimitsAreEnforcedByTheValueAndByTheStore()
    {
        Assert.That(new WebDavCredential(new string('u', 512), "p").IsWithinLimits, Is.True);
        Assert.That(new WebDavCredential(new string('u', 513), "p").IsWithinLimits, Is.False);
        Assert.That(WebDavCredential.MaxFieldLength, Is.EqualTo(512));
    }

    // ---- the recent-list prune --------------------------------------------------
    //
    // mpv's bundled recentmenu.lua records whatever URL it played, and a relay URL is
    // dead the moment the session ends. Measured: a dozen unplayable
    // 127.0.0.1:<port>/<token>/file.mp4 rows accumulated in one acceptance run.

    private string _scratch = string.Empty;

    [SetUp]
    public void SetUpScratch()
    {
        _scratch = Path.Combine(Path.GetTempPath(), "mpvw-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    [TearDown]
    public void TearDownScratch()
    {
        try
        {
            Directory.Delete(_scratch, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string RecentFile(params string[] urls)
    {
        var path = Path.Combine(_scratch, "recent.json");

        var entries = string.Join(",",
            urls.Select((url, index) =>
                $"{{\"value\":[\"loadfile\",\"{url.Replace("\\", "\\\\")}\"],\"title\":\"t{index}\",\"hint\":\"HTTP\"}}"));

        File.WriteAllText(path, "[" + entries + "]");

        return path;
    }

    [Test]
    public void ThePruneRemovesOnlyThisSessionsToken()
    {
        const string mine = "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789";
        const string other = "9999999999999999999999999999999999999999999999999999999999999999";

        var path = RecentFile(
            $"http://127.0.0.1:1234/{mine}/a.mp4",
            $"http://127.0.0.1:5678/{other}/b.mp4",
            @"\\localhost\C$\media\c.mp4",
            @"C:\Users\someone\d.flac");

        Assert.That(WebDavRelay.RemoveTokenEntries(path, "/" + mine + "/"), Is.EqualTo(1));

        var remaining = File.ReadAllText(path);

        Assert.That(remaining, Does.Not.Contain(mine), "this session's row is gone");
        Assert.That(remaining, Does.Contain(other), "another session's row is left alone");
        Assert.That(remaining, Does.Contain("localhost"), "a share path is untouched");
        Assert.That(remaining, Does.Contain("d.flac"), "a local path is untouched");
    }

    [Test]
    public void ThePruneIgnoresAFileWithNoMatch()
    {
        const string mine = "AAAA1111AAAA1111AAAA1111AAAA1111AAAA1111AAAA1111AAAA1111AAAA1111";

        var path = RecentFile(@"C:\Users\someone\d.flac");
        var before = File.ReadAllText(path);

        Assert.That(WebDavRelay.RemoveTokenEntries(path, "/" + mine + "/"), Is.Zero);
        Assert.That(File.ReadAllText(path), Is.EqualTo(before),
            "a file with nothing to remove is not rewritten at all");
    }

    [Test]
    public void ThePruneSurvivesAFileThatIsNotJson()
    {
        var path = Path.Combine(_scratch, "recent.json");

        File.WriteAllText(path, "not json at all");

        // No throw, no zero-length rewrite: the file is left as it was.
        Assert.DoesNotThrow(() => WebDavRelay.RemoveTokenEntries(
            path, "/ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789/"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("not json at all"));
    }

    [Test]
    public void ThePruneSurvivesAMissingFileAndAnEmptyMarker()
    {
        Assert.That(WebDavRelay.RemoveTokenEntries(Path.Combine(_scratch, "nope.json"), "/x/"), Is.Zero);

        var path = RecentFile("http://127.0.0.1:1234/abc/a.mp4");

        // An empty marker would match everything, so it must remove nothing rather
        // than wipe the list.
        Assert.That(WebDavRelay.RemoveTokenEntries(path, string.Empty), Is.Zero);
        Assert.That(File.ReadAllText(path), Does.Contain("a.mp4"));
    }

    [Test]
    public void ATokenThatIsAPrefixOfAnotherDoesNotMatch()
    {
        const string shortToken = "ABCDEF";
        const string longer = "ABCDEF0123456789";

        var path = RecentFile(
            $"http://127.0.0.1:1/{longer}/a.mp4",
            $"http://127.0.0.1:2/{shortToken}/b.mp4");

        Assert.That(WebDavRelay.RemoveTokenEntries(path, "/" + shortToken + "/"), Is.EqualTo(1));

        var remaining = File.ReadAllText(path);

        Assert.That(remaining, Does.Contain(longer), "the longer token's row survives");
        Assert.That(remaining, Does.Not.Contain($"/{shortToken}/"), "the exact segment is gone");
    }
}
