using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The browser against a real HTTP server: status mapping, authentication, timeouts,
/// containment, and the redirect refusal.
///
/// <para>These are the assertions a parser test cannot make, because they are about
/// what happens on the wire: a 401 arriving, a body that never ends, a redirect that
/// must not be followed.</para>
/// </summary>
[TestFixture]
public class WebDavBrowserTests
{
    private TestDavServer _server = null!;

    [SetUp]
    public void SetUp() => _server = new TestDavServer();

    [TearDown]
    public async Task TearDown() => await _server.DisposeAsync();

    private WebDavRoot RootAt(string path = "/dav/")
    {
        Assert.That(WebDavUri.TryNormalize(_server.Url(path), out var root, out var reason), Is.True,
            $"root refused as {reason}");

        return root!;
    }

    [Test]
    public async Task ListsChildrenOfACollection()
    {
        _server.Children.AddRange(["/dav/Music/", "/dav/a.mp4", "/dav/b.flac"]);

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(
            root, root.Uri, credential: null, TimeSpan.FromSeconds(10));

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Available));
        Assert.That(listing.Entries.Select(entry => entry.Name),
            Is.EqualTo(new[] { "Music", "a.mp4", "b.flac" }));
        Assert.That(listing.Entries[0].IsCollection, Is.True);

        // Depth 1 and nothing else: one level, one request.
        Assert.That(_server.Requests, Has.Count.EqualTo(1));
        Assert.That(_server.Requests[0].Path, Is.EqualTo("/dav/"));
    }

    [Test]
    public async Task NoCredentialAgainstAGuardedCollectionIsAccessDenied()
    {
        _server.RequiredCredential = "user:secret";

        var root = RootAt();

        Assert.That((await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10))).Status,
            Is.EqualTo(WebDavScanStatus.AccessDenied));
    }

    [Test]
    public async Task AWrongPasswordIsAccessDenied()
    {
        _server.RequiredCredential = "user:secret";

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(
            root, root.Uri, new WebDavCredential("user", "wrong"), TimeSpan.FromSeconds(10));

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.AccessDenied));
    }

    [Test]
    public async Task TheRightPasswordLists()
    {
        _server.RequiredCredential = "user:secret";
        _server.Children.Add("/dav/a.mp4");

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(
            root, root.Uri, new WebDavCredential("user", "secret"), TimeSpan.FromSeconds(10));

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));

        var sent = _server.Requests.Single().Authorization;
        Assert.That(sent, Is.EqualTo(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:secret"))));
    }

    [Test]
    public async Task AProbeUsesDepthZeroAndSucceeds()
    {
        _server.RequiredCredential = "user:secret";

        var root = RootAt();

        Assert.That(await WebDavBrowser.ProbeAsync(root, new WebDavCredential("user", "secret"),
            TimeSpan.FromSeconds(10)), Is.EqualTo(WebDavScanStatus.Available));
    }

    [TestCase(403, "AccessDenied")]
    [TestCase(404, "Missing")]
    [TestCase(410, "Missing")]
    [TestCase(500, "Unreachable")]
    [TestCase(503, "Unreachable")]
    [TestCase(400, "Malformed")]
    [TestCase(200, "Malformed")]
    public async Task EveryHttpStatusMapsToTheSentenceAPersonCanActOn(int code, string expected)
    {
        _server.ForcedStatus = code;

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10));

        // By member name: the enum is internal, and a public test method cannot take one
        // as a parameter. A renamed member fails here, which is the point.
        Assert.That(listing.Status.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// A redirect is not followed, and is reported as "the collection is not here":
    /// following it is the measured way a credential changes origin.
    /// </summary>
    [Test]
    public async Task ARedirectIsNotFollowed()
    {
        _server.RedirectTo = "http://127.0.0.1:9/elsewhere/";

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10));

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Missing));
        Assert.That(_server.Requests, Has.Count.EqualTo(1), "only the request to this server");
    }

    [Test]
    public async Task AHostThatRefusesConnectionsIsUnreachable()
    {
        // A port that was just closed: nothing listens there.
        var probe = new TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        Assert.That(WebDavUri.TryNormalize($"http://127.0.0.1:{port}/dav/", out var root, out _), Is.True);

        Assert.That((await WebDavBrowser.ListAsync(root, root!.Uri, null, TimeSpan.FromSeconds(5))).Status,
            Is.EqualTo(WebDavScanStatus.Unreachable));
    }

    /// <summary>
    /// A server that never answers produces TimedOut - not Unreachable, and not a
    /// hang. The deadline is the caller's, so the caller keeps its library.
    /// </summary>
    [Test]
    public async Task AServerThatNeverAnswersTimesOut()
    {
        var silent = new TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        var port = ((System.Net.IPEndPoint)silent.LocalEndpoint).Port;

        // Accept the connection and then say nothing at all.
        var accepted = new List<TcpClient>();
        var acceptTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                    accepted.Add(await silent.AcceptTcpClientAsync());
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
            }
        });

        try
        {
            Assert.That(WebDavUri.TryNormalize($"http://127.0.0.1:{port}/dav/", out var root, out _), Is.True);

            var started = DateTimeOffset.UtcNow;
            var listing = await WebDavBrowser.ListAsync(root, root!.Uri, null, TimeSpan.FromMilliseconds(700));
            var elapsed = DateTimeOffset.UtcNow - started;

            Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.TimedOut));
            Assert.That(elapsed, Is.LessThan(TimeSpan.FromSeconds(10)),
                "the caller's deadline releases it; it does not wait for the server");
        }
        finally
        {
            silent.Stop();

            foreach (var client in accepted)
                client.Dispose();

            await acceptTask;
        }
    }

    [Test]
    public async Task CancellationIsDistinctFromATimeout()
    {
        var silent = new TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        var port = ((System.Net.IPEndPoint)silent.LocalEndpoint).Port;

        var accepted = new List<TcpClient>();
        var acceptTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                    accepted.Add(await silent.AcceptTcpClientAsync());
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
            }
        });

        try
        {
            Assert.That(WebDavUri.TryNormalize($"http://127.0.0.1:{port}/dav/", out var root, out _), Is.True);

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

            // CatchAsync, not ThrowsAsync: the exception the socket layer surfaces is a
            // TaskCanceledException, and what this asserts is that SOMETHING in the
            // cancellation family escapes rather than being turned into TimedOut. The
            // distinction is the whole point - "the user cancelled" and "the server did
            // not answer" get different words on screen.
            var caught = Assert.CatchAsync<OperationCanceledException>(async () =>
                await WebDavBrowser.ListAsync(root, root!.Uri, null, Timeout.InfiniteTimeSpan, cts.Token));

            Assert.That(caught, Is.Not.Null, "cancellation must not become a status");
        }
        finally
        {
            silent.Stop();

            foreach (var client in accepted)
                client.Dispose();

            await acceptTask;
        }
    }

    /// <summary>
    /// The containment rule enforced before a request exists: a collection outside the
    /// configured root (or on another origin) is refused without a socket being
    /// opened.
    /// </summary>
    [Test]
    public async Task ACollectionOutsideTheRootIsRefusedWithoutARequest()
    {
        var root = RootAt("/dav/media/");

        Assert.That((await WebDavBrowser.ListAsync(root, new Uri(_server.Url("/dav/other/")), null,
            TimeSpan.FromSeconds(5))).Status, Is.EqualTo(WebDavScanStatus.Refused));

        Assert.That((await WebDavBrowser.ListAsync(root, new Uri("http://127.0.0.1:9/dav/media/"), null,
            TimeSpan.FromSeconds(5))).Status, Is.EqualTo(WebDavScanStatus.Refused));

        Assert.That(_server.Requests, Is.Empty, "neither refusal reached the server");
    }

    [Test]
    public async Task HrefsFromAnotherOriginAreDroppedAndCounted()
    {
        _server.Children.AddRange([
            "/dav/inside.mp4",
            "http://elsewhere.example/dav/outside.mp4",
            "/other/outside2.mp4",
        ]);

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10));

        Assert.That(listing.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "inside.mp4" }));
        Assert.That(listing.RefusedOutsideRoot, Is.EqualTo(2));
    }

    [Test]
    public async Task AResponseThatIsNotMultistatusIsMalformed()
    {
        _server.PropfindBody = "<html><body>not a multistatus</body></html>";

        var root = RootAt();

        Assert.That((await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10))).Status,
            Is.EqualTo(WebDavScanStatus.Malformed));
    }

    [Test]
    public async Task AnEmptyCollectionIsAvailableWithNoEntries()
    {
        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10));

        Assert.That(listing.Status, Is.EqualTo(WebDavScanStatus.Available));
        Assert.That(listing.Entries, Is.Empty);
    }

    [Test]
    public async Task AnHttpServerServedCollectionIsListed()
    {
        _server.Children.Add("/dav/中文 %20 track.flac");

        var root = RootAt();
        var listing = await WebDavBrowser.ListAsync(root, root.Uri, null, TimeSpan.FromSeconds(10));

        // The href the server sent carries a space; the resolved URL must not, and the
        // display name must decode back to what a person would call the file.
        Assert.That(listing.Entries, Has.Count.EqualTo(1));
        Assert.That(listing.Entries[0].Name, Is.EqualTo("中文 %20 track.flac".Replace("%20", " ")));
        Assert.That(listing.Entries[0].Url.AbsoluteUri, Does.Not.Contain(" "));
    }
}
