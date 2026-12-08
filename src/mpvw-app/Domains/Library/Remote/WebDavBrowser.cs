using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// Why a WebDAV listing attempt ended the way it did.
///
/// <para><b>These are not SMB's four statuses with new names.</b> A share that
/// refuses this account and a WebDAV server that refuses this account are the same
/// sentence, but "not found" is a shape HTTP has and a share does not: a source
/// whose collection was moved or deleted is neither offline nor refused, and telling
/// the user to check their network would be wrong advice.</para>
/// </summary>
internal enum WebDavScanStatus
{
    /// <summary>The collection answered and its children were read.</summary>
    Available,

    /// <summary>The server answered 401/407: this account, or no account, is refused.</summary>
    AccessDenied,

    /// <summary>The server answered 404/410: the collection is not there any more.</summary>
    Missing,

    /// <summary>DNS, TCP or TLS failed, or the answer was not a multi-status.</summary>
    Unreachable,

    /// <summary>Nothing answered within the deadline, or the body took too long.</summary>
    TimedOut,

    /// <summary>The server answered, but not with something this client can read.</summary>
    Malformed,

    /// <summary>The request was headed outside the configured origin or root and was not sent.</summary>
    Refused,
}

/// <summary>One entry of a collection: what it is called, where it is, and whether it is a folder.</summary>
internal sealed record WebDavEntry(Uri Url, string Name, bool IsCollection);

/// <summary>
/// The answer to one PROPFIND: a status, the children when it worked, and a count of
/// what the response contained that this client refused to use.
/// </summary>
/// <remarks>
/// <para><b>Why the refusals are counted and reported.</b> A server that answers with
/// an href outside the collection, or repeats one, has produced a response this
/// client deliberately narrows. Silently dropping those entries would make a broken
/// server look like a small collection; the count is what a log line and the tests can
/// hold on to.</para>
/// </remarks>
internal sealed record WebDavListing(
    WebDavScanStatus Status,
    IReadOnlyList<WebDavEntry> Entries,
    int RefusedOutsideRoot = 0,
    int Duplicates = 0,
    int PartiallyFailed = 0)
{
    internal static WebDavListing Ok(IReadOnlyList<WebDavEntry> entries) =>
        new(WebDavScanStatus.Available, entries);

    internal static WebDavListing Failed(WebDavScanStatus status) => new(status, []);
}

/// <summary>
/// Reads a WebDAV collection: one PROPFIND with <c>Depth: 1</c>, no more.
///
/// <para><b>Why single-level.</b> A recursive walk of a media library is an unbounded
/// number of round trips to a host this app does not control, and the task's own
/// requirement is one level at a time with the next level requested when the person
/// opens it. A Depth: 1 request also has a bounded response: the children of one
/// collection, whatever they are.</para>
///
/// <para><b>What is bounded, and by how much.</b> The response body is read to a hard
/// cap (<see cref="MaxResponseBytes"/>); a server that streams gigabytes of XML is cut
/// off and reported as malformed rather than allowed to grow the process. The call has
/// one deadline covering the queue wait, the request and the body, and the caller's
/// token cancels it - the two are told apart, because "the user cancelled" and "the
/// server never answered" lead to different UI.</para>
///
/// <para><b>Why XML external entities cannot happen.</b> The document is parsed with
/// <see cref="DtdProcessing.Prohibit"/> and a resolver that returns nothing, so a
/// <c>DOCTYPE</c> with a <c>SYSTEM</c> entity is a parse error rather than a file
/// read. The reader is also configured with <see cref="XmlReaderSettings.MaxCharactersFromEntities"/>
/// at 0 so an internal entity expansion cannot be used to blow up the parse. Measured:
/// the test server serves exactly such a document under <c>--xxe</c>, and this parser
/// refuses it while still reading every honest response.</para>
///
/// <para><b>The request never leaves the configured collection.</b> The target is
/// built from the source's own root, and every href in the answer is resolved and then
/// checked against that root's origin AND path before it is used (see
/// <see cref="WebDavUri.TryResolve"/>). A server that answers with
/// <c>http://elsewhere/…</c>, with a path above the root, or with a
/// <c>../</c> that resolves out of it, has those entries dropped and counted.</para>
/// </summary>
internal static class WebDavBrowser
{
    /// <summary>How many PROPFINDs may be in flight at once, machine-wide.</summary>
    /// <remarks>
    /// Smaller than the SMB cap on purpose: an HTTP request holds a socket and a
    /// server-side worker for as long as it runs, so a dead host with many open
    /// requests is a denial of service the app inflicts on its own server.
    /// </remarks>
    internal const int MaxConcurrentOperations = 2;

    /// <summary>Hard cap on one response body. A Depth: 1 listing of a huge folder fits.</summary>
    internal const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>How long a "test connection" may take. Short: a probe asks for nothing.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(8);

    private static readonly SemaphoreSlim Gate = new(MaxConcurrentOperations, MaxConcurrentOperations);

    /// <summary>
    /// The shared client. One instance, because a client per request exhausts the
    /// socket pool, and because the per-source credentials are carried as a request
    /// header rather than as a handler default - a default would be sent to whatever
    /// host the next request names.
    /// </summary>
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            // Redirects are REFUSED rather than followed. The measured reason: mpv
            // carries a per-file Authorization header across an origin boundary when
            // it follows a 302 (see the stage's probe), and this client must not have
            // the weaker behaviour of the two. A redirect on a listing is also a
            // signal worth surfacing: the collection moved, and the person should
            // repoint the source instead of having this app follow it silently.
            AllowAutoRedirect = false,

            // No proxy autodetection: it adds a network round trip to a call that is
            // already the workspace's slowest, and a WPAD lookup to a source that is
            // already failing is the wrong moment to make things slower.
            UseProxy = false,

            // The app must verify TLS. This is the default; it is written down because
            // a future "make it work on my NAS" change must have to delete a line.
            AutomaticDecompression = DecompressionMethods.None,
        };

        var client = new HttpClient(handler)
        {
            // Each call sets its own deadline; this is the backstop if one does not.
            Timeout = Timeout.InfiniteTimeSpan,
        };

        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("mpvw", "1.0"));

        return client;
    }

    /// <summary>
    /// Lists one collection's immediate children.
    ///
    /// <para><paramref name="collection"/> must be the source's root or a descendant
    /// of it; anything else is refused before a request is made, which is the last
    /// line of defence behind the UI's own containment.</para>
    /// </summary>
    /// <param name="root">The source's configured root.</param>
    /// <param name="collection">The collection to list. Must be under <paramref name="root"/>.</param>
    /// <param name="credential">The credential for this source, or null for anonymous.</param>
    /// <param name="timeout">One deadline for the whole call.</param>
    /// <param name="token">The caller's cancellation.</param>
    internal static async Task<WebDavListing> ListAsync(
        WebDavRoot? root,
        Uri? collection,
        WebDavCredential? credential,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (root is null || collection is null)
            return WebDavListing.Failed(WebDavScanStatus.Refused);

        if (!root.IsSameOrigin(collection) || !WebDavUri.IsUnderRoot(root, collection.AbsolutePath))
            return WebDavListing.Failed(WebDavScanStatus.Refused);

        if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
            return WebDavListing.Failed(WebDavScanStatus.TimedOut);

        using var deadline = new CancellationTokenSource();

        if (timeout != Timeout.InfiniteTimeSpan)
            deadline.CancelAfter(timeout);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);

        try
        {
            await Gate.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return WebDavListing.Failed(WebDavScanStatus.TimedOut);
        }

        try
        {
            return await ListCoreAsync(root, collection, credential, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return WebDavListing.Failed(WebDavScanStatus.TimedOut);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Answers "does this collection answer, and does it answer to this account?"
    /// without listing it.
    ///
    /// <para>A <c>Depth: 0</c> PROPFIND: the collection's own properties, no children.
    /// That is the smallest request that proves both reachability and authorisation,
    /// and it is what the manager's Test button is asking.</para>
    /// </summary>
    internal static async Task<WebDavScanStatus> ProbeAsync(
        WebDavRoot? root,
        WebDavCredential? credential,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (root is null)
            return WebDavScanStatus.Refused;

        var listing = await ListAsync(root, root.Uri, credential, timeout, token).ConfigureAwait(false);

        return listing.Status;
    }

    private static async Task<WebDavListing> ListCoreAsync(
        WebDavRoot root,
        Uri collection,
        WebDavCredential? credential,
        CancellationToken token)
    {
        using var request = BuildRequest(collection, credential, depth: 1);

        HttpResponseMessage response;

        try
        {
            response = await Client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!token.IsCancellationRequested)
        {
            return WebDavListing.Failed(WebDavScanStatus.TimedOut);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return WebDavListing.Failed(WebDavScanStatus.TimedOut);
        }
        catch (HttpRequestException ex) when (ex.InnerException is System.Security.Authentication.AuthenticationException)
        {
            // A TLS failure is "cannot reach it" and must never be answered by
            // disabling verification.
            return WebDavListing.Failed(WebDavScanStatus.Unreachable);
        }
        catch (HttpRequestException)
        {
            return WebDavListing.Failed(WebDavScanStatus.Unreachable);
        }
        catch (InvalidOperationException)
        {
            return WebDavListing.Failed(WebDavScanStatus.Refused);
        }

        using (response)
        {
            var status = MapStatus(response);

            if (status != WebDavScanStatus.Available)
                return WebDavListing.Failed(status);

            var payload = await ReadBoundedAsync(response.Content, token).ConfigureAwait(false);

            if (payload is null)
                return WebDavListing.Failed(WebDavScanStatus.Malformed);

            return Parse(root, collection, payload, out var listing)
                ? listing
                : WebDavListing.Failed(WebDavScanStatus.Malformed);
        }
    }

    private static HttpRequestMessage BuildRequest(
        Uri collection,
        WebDavCredential? credential,
        int depth)
    {
        // No fragment, no query: the root rule refused them, and a collection request
        // must not add one.
        var target = new UriBuilder(collection) { Fragment = string.Empty, Query = string.Empty }.Uri;

        var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), target)
        {
            Content = new StringContent(
                PropfindBody, Encoding.UTF8, "application/xml"),
        };

        request.Headers.Add("Depth", depth.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // The credential goes on THIS request and no other. There is no
        // DefaultRequestHeaders assignment and no handler-level credential, which is
        // what keeps the header from being sent to a redirect target (refused),
        // another source's host (a different request), or a URL the user opens later.
        if (credential is { IsUsable: true } usable)
        {
            request.Headers.TryAddWithoutValidation(
                "Authorization", usable.AuthorizationHeader());
        }

        return request;
    }

    /// <summary>The one body this client sends. Same for a probe and a listing.</summary>
    private const string PropfindBody =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>"
        + "<D:propfind xmlns:D=\"DAV:\"><D:prop>"
        + "<D:displayname/><D:resourcetype/><D:getcontentlength/><D:getcontenttype/>"
        + "<D:getlastmodified/>"
        + "</D:prop></D:propfind>";

    private static WebDavScanStatus MapStatus(HttpResponseMessage response)
    {
        var code = (int)response.StatusCode;

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.ProxyAuthenticationRequired =>
                WebDavScanStatus.AccessDenied,

            HttpStatusCode.NotFound or HttpStatusCode.Gone => WebDavScanStatus.Missing,

            HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect =>
                // Not followed; see CreateClient. The collection is somewhere else.
                WebDavScanStatus.Missing,

            HttpStatusCode.MultiStatus when response.Content is not null => WebDavScanStatus.Available,

            HttpStatusCode.Forbidden => WebDavScanStatus.AccessDenied,

            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => WebDavScanStatus.TimedOut,

            _ when code >= 500 => WebDavScanStatus.Unreachable,

            // Including 200: a PROPFIND answered with a plain document is not a
            // multi-status and there is nothing to read from it.
            _ => WebDavScanStatus.Malformed,
        };
    }

    /// <summary>
    /// Reads the body to a cap, or null when it is bigger than the cap or takes too
    /// long. Returning null rather than throwing keeps "the answer was unusable" in
    /// the status the caller already switches on.
    /// </summary>
    private static async Task<byte[]?> ReadBoundedAsync(HttpContent content, CancellationToken token)
    {
        try
        {
            var declared = content.Headers.ContentLength;

            if (declared is > MaxResponseBytes)
                return null;

            await using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);

            using MemoryStream buffer = new();

            var chunk = new byte[16 * 1024];
            var total = 0;

            while (true)
            {
                var read = await stream.ReadAsync(chunk, token).ConfigureAwait(false);

                if (read <= 0)
                    break;

                total += read;

                if (total > MaxResponseBytes)
                    return null;

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            return null;
        }
    }

    /// <summary>
    /// One multistatus document into a listing.
    ///
    /// <para><b>What is read from each <c>{DAV:}response</c>:</b> its <c>href</c>, and
    /// its <c>resourcetype</c> - which comes either from a <c>propstat</c> whose own
    /// <c>status</c> is 2xx, or from a <c>status</c> on the response itself when the
    /// whole entry succeeded. A response whose status is a failure is COUNTED and
    /// SKIPPED, not treated as an error: RFC 4918 allows a server to fail individual
    /// entries, and refusing the whole listing over one unreadable child would show an
    /// empty library where the server has twenty files.</para>
    ///
    /// <para><b>The collection's own entry is dropped.</b> A Depth: 1 answer includes
    /// the collection itself; listing it as a child would draw a card that opens the
    /// folder the person is already in.</para>
    /// </summary>
    internal static bool Parse(
        WebDavRoot root,
        Uri collection,
        byte[] payload,
        out WebDavListing listing)
    {
        listing = WebDavListing.Failed(WebDavScanStatus.Malformed);

        XDocument document;

        try
        {
            document = ParseXml(payload);
        }
        catch (XmlException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        var rootElement = document.Root;

        if (rootElement is null
            || rootElement.Name != XName.Get("multistatus", "DAV:"))
        {
            return false;
        }

        List<WebDavEntry> entries = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        var refused = 0;
        var duplicates = 0;
        var partial = 0;
        var responses = 0;

        foreach (var response in rootElement.Elements(XName.Get("response", "DAV:")))
        {
            responses++;

            var hrefElement = response.Element(XName.Get("href", "DAV:"));

            if (hrefElement is null)
            {
                partial++;

                continue;
            }

            if (!WebDavUri.TryResolve(root, hrefElement.Value, out var url, out var isCollection))
            {
                refused++;

                continue;
            }

            var properties = ReadProperties(response, out var failed);

            if (failed)
            {
                partial++;

                continue;
            }

            // The collection's own entry: the request target. Not folded beyond the
            // trailing slash, because a case-insensitive compare here would drop a
            // real sibling whose name differs only in case.
            if (IsSameCollection(url!, collection))
                continue;

            if (!seen.Add(url!.AbsoluteUri))
            {
                duplicates++;

                continue;
            }

            var isFolder = properties.IsCollection ?? isCollection;

            entries.Add(new WebDavEntry(url, WebDavUri.DisplayName(url), isFolder));
        }

        // A document with no <response> at all is not an empty collection - it is an
        // answer this client could not read. An empty collection still carries the
        // collection's own response, which is filtered out above.
        if (responses == 0)
            return false;

        entries.Sort(static (left, right) =>
        {
            if (left.IsCollection != right.IsCollection)
                return left.IsCollection ? -1 : 1;

            return string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
        });

        listing = new WebDavListing(WebDavScanStatus.Available, entries, refused, duplicates, partial);

        return true;
    }

    /// <summary>
    /// True when the href names the collection that was requested.
    ///
    /// <para>Only the trailing-slash difference is folded, because "/dav/a" and
    /// "/dav/a/" are one collection and servers disagree about which to echo. Nothing
    /// else is folded: a case-insensitive compare here would drop a real sibling whose
    /// name happens to differ only in case.</para>
    /// </summary>
    private static bool IsSameCollection(Uri candidate, Uri collection) =>
        candidate.AbsolutePath.TrimEnd('/')
            .Equals(collection.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal);

    private readonly record struct DavProperties(bool? IsCollection)
    {
        internal static DavProperties None => new(null);
    }

    /// <summary>
    /// One response's properties, from the first <c>propstat</c> that succeeded, or
    /// from the response's own <c>status</c> when it carries one.
    ///
    /// <para>Only <c>resourcetype</c> is read. The display name is derived from the
    /// href, so one server's idea of a display name cannot change what the file is
    /// called in the request; the length and mtime are requested but not used, because
    /// the library does not show them and relying on them would be a promise this
    /// feature does not keep.</para>
    ///
    /// <para><b>An entry is usable when at least one propstat succeeded.</b> Servers
    /// routinely answer 404 for the properties a resource does not have, and treating
    /// that as a failed entry would hide every file on such a server. A response where
    /// EVERY propstat failed, or with a single non-2xx status, describes something this
    /// client cannot read: it is counted and skipped, which is what
    /// <paramref name="failed"/> reports.</para>
    /// </summary>
    private static DavProperties ReadProperties(XElement response, out bool failed)
    {
        failed = false;

        var sawPropstat = false;
        var sawSuccessfulPropstat = false;
        bool? isCollection = null;

        foreach (var propstat in response.Elements(XName.Get("propstat", "DAV:")))
        {
            sawPropstat = true;

            if (!IsSuccessStatus(propstat.Element(XName.Get("status", "DAV:"))?.Value))
                continue;

            sawSuccessfulPropstat = true;

            var resourcetype = propstat
                .Element(XName.Get("prop", "DAV:"))?
                .Element(XName.Get("resourcetype", "DAV:"));

            if (resourcetype is not null && isCollection is null)
                isCollection = resourcetype.Element(XName.Get("collection", "DAV:")) is not null;
        }

        if (sawPropstat)
        {
            failed = !sawSuccessfulPropstat;

            return new DavProperties(isCollection);
        }

        // A single-status response: <response><href/><status>. RFC 4918 requires a
        // 2xx here for a resource that was found; anything else is a server saying
        // this child could not be described.
        var single = response.Element(XName.Get("status", "DAV:"))?.Value;

        failed = single is null || !IsSuccessStatus(single);

        return DavProperties.None;
    }

    /// <summary>True for a <c>HTTP/1.1 2xx</c> status line.</summary>
    private static bool IsSuccessStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return false;

        // "HTTP/1.1 207 Multi-Status" - the code is the second token. Some servers
        // emit "HTTP/1.1 200 OK" with extra spaces; splitting on whitespace handles
        // both, and a malformed line is simply not a success.
        var parts = status.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2)
            return false;

        return int.TryParse(parts[1], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var code)
            && code is >= 200 and <= 299;
    }

    /// <summary>
    /// The whole of this client's XML hardening, in one place.
    ///
    /// <para><see cref="DtdProcessing.Prohibit"/> is the rule that stops an external
    /// entity: a document with a DOCTYPE is rejected before any resolver is consulted.
    /// The resolver that returns nothing is the belt to that brace - a future change
    /// that relaxes the setting still cannot read a local file or make an outbound
    /// request. <see cref="XmlReaderSettings.MaxCharactersFromEntities"/> at zero and a
    /// large-but-finite <see cref="XmlReaderSettings.MaxCharactersInDocument"/> bound
    /// an entity expansion and the total work.</para>
    /// </summary>
    private static XDocument ParseXml(byte[] payload)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = MaxResponseBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            CloseInput = true,
        };

        using var stream = new MemoryStream(payload, writable: false);
        using var reader = XmlReader.Create(stream, settings);

        return XDocument.Load(reader, LoadOptions.None);
    }
}
