using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Tests;

/// <summary>
/// A minimal WebDAV server for the tests that need a real socket.
///
/// <para><b>Why a server in the test assembly rather than a mock.</b> The browser and
/// the relay are code whose behaviour depends on HTTP: a status code that maps to a
/// failure, a Range header that must be forwarded, a redirect that must not be
/// followed. Faking <see cref="System.Net.Http.HttpMessageHandler"/> would test the
/// fake's idea of the protocol. This server speaks it, on loopback, on a port the
/// operating system picks.</para>
///
/// <para>It is deliberately small: PROPFIND (Depth 0/1), GET and HEAD with byte
/// ranges, Basic auth, and the failure modes each test asks for by setting a field.
/// </para>
/// </summary>
internal sealed class TestDavServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _loop;

    internal TestDavServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(backlog: 32);

        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The port the OS gave this server.</summary>
    internal int Port { get; }

    /// <summary>Children returned by a Depth 1 PROPFIND, as href values.</summary>
    internal List<string> Children { get; } = [];

    /// <summary>The collection's own href. Defaults to the request path.</summary>
    internal string? SelfHref { get; set; }

    /// <summary>Expected Basic credential, or null for anonymous.</summary>
    internal string? RequiredCredential { get; set; }

    /// <summary>When set, every request answers this status and nothing else.</summary>
    internal int? ForcedStatus { get; set; }

    /// <summary>When set, every request answers 302 to this URL.</summary>
    internal string? RedirectTo { get; set; }

    /// <summary>When set, a GET answers this body and honours Range against it.</summary>
    internal byte[]? Body { get; set; }

    /// <summary>True to ignore Range and always answer 200 with the whole body.</summary>
    internal bool IgnoreRange { get; set; }

    /// <summary>A raw response body for PROPFIND, when the default builder is not wanted.</summary>
    internal string? PropfindBody { get; set; }

    /// <summary>Requests seen, in order: method, path, range, authorization.</summary>
    internal List<(string Method, string Path, string? Range, string? Authorization)> Requests { get; } = [];

    private async Task AcceptLoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_stopping.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                break;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;

                await using var stream = client.GetStream();

                var head = await ReadHeadAsync(stream);

                if (head is null)
                    return;

                var lines = head.Split("\r\n");
                var requestLine = lines[0].Split(' ');

                if (requestLine.Length < 2)
                    return;

                var method = requestLine[0];
                var target = requestLine[1];

                string? range = null;
                string? authorization = null;
                var contentLength = 0;

                for (var i = 1; i < lines.Length; i++)
                {
                    var colon = lines[i].IndexOf(':');

                    if (colon <= 0)
                        continue;

                    var name = lines[i][..colon].Trim();
                    var value = lines[i][(colon + 1)..].Trim();

                    if (name.Equals("Range", StringComparison.OrdinalIgnoreCase))
                        range = value;
                    else if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                        authorization = value;
                    else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(value, out contentLength);
                }

                // The request BODY is drained before anything is answered, and this is
                // load-bearing rather than tidy: a PROPFIND carries a body, and closing
                // the connection with unread bytes still arriving makes the client see a
                // connection reset instead of the response. Measured here, and it looked
                // exactly like a client-side parse failure.
                if (contentLength > 0)
                {
                    var body = new byte[contentLength];
                    var read = 0;

                    while (read < contentLength)
                    {
                        var chunk = await stream.ReadAsync(body.AsMemory(read, contentLength - read));

                        if (chunk <= 0)
                            return;

                        read += chunk;
                    }
                }

                lock (Requests)
                    Requests.Add((method, target, range, authorization));

                if (RequiredCredential is not null)
                {
                    var expected = "Basic " + Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(RequiredCredential));

                    if (!string.Equals(authorization, expected, StringComparison.Ordinal))
                    {
                        await WriteAsync(stream, 401, "Unauthorized",
                            extra: "WWW-Authenticate: Basic realm=\"test\"\r\n");

                        return;
                    }
                }

                if (ForcedStatus is { } forced)
                {
                    await WriteAsync(stream, forced, "Forced");

                    return;
                }

                if (RedirectTo is { } location)
                {
                    await WriteAsync(stream, 302, "Found", extra: $"Location: {location}\r\n");

                    return;
                }

                if (method.Equals("PROPFIND", StringComparison.OrdinalIgnoreCase))
                {
                    var body = PropfindBody is not null
                        ? Encoding.UTF8.GetBytes(PropfindBody)
                        : Encoding.UTF8.GetBytes(BuildMultistatus(target));

                    await WriteAsync(stream, 207, "Multi-Status", body,
                        "Content-Type: text/xml; charset=\"utf-8\"\r\n");

                    return;
                }

                if (method is "GET" or "HEAD")
                {
                    await WriteFileAsync(stream, method == "HEAD", range);

                    return;
                }

                await WriteAsync(stream, 405, "Method Not Allowed");
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
                or ObjectDisposedException)
            {
            }
        }
    }

    private string BuildMultistatus(string requestPath)
    {
        var self = SelfHref ?? requestPath;
        var builder = new StringBuilder();

        builder.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?><D:multistatus xmlns:D=\"DAV:\">");

        builder.Append("<D:response><D:href>").Append(Escape(self)).Append("</D:href>")
            .Append("<D:propstat><D:prop><D:resourcetype><D:collection/></D:resourcetype></D:prop>")
            .Append("<D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>");

        foreach (var child in Children)
        {
            builder.Append("<D:response><D:href>").Append(Escape(child)).Append("</D:href>")
                .Append("<D:propstat><D:prop>")
                .Append(child.EndsWith('/') ? "<D:resourcetype><D:collection/></D:resourcetype>" : "<D:resourcetype/>")
                .Append("</D:prop>")
                .Append("<D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>");
        }

        builder.Append("</D:multistatus>");

        return builder.ToString();
    }

    private static string Escape(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private async Task WriteFileAsync(Stream stream, bool headOnly, string? range)
    {
        var body = Body ?? [];

        var start = 0;
        var end = body.Length - 1;
        var partial = false;

        if (!IgnoreRange && range is { Length: > 0 } && range.StartsWith("bytes=", StringComparison.Ordinal))
        {
            var spec = range[6..].Split(',')[0];
            var dash = spec.IndexOf('-');

            if (dash >= 0
                && int.TryParse(spec[..dash], out var first)
                && first >= 0 && first < body.Length)
            {
                start = first;
                end = dash == spec.Length - 1
                    ? body.Length - 1
                    : Math.Min(int.Parse(spec[(dash + 1)..]), body.Length - 1);

                partial = true;
            }
        }

        var length = body.Length == 0 ? 0 : end - start + 1;

        var head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(partial ? 206 : 200).Append(partial ? " Partial Content" : " OK").Append("\r\n");
        head.Append("Content-Type: application/octet-stream\r\n");
        head.Append("Accept-Ranges: ").Append(IgnoreRange ? "none" : "bytes").Append("\r\n");
        head.Append("Content-Length: ").Append(length).Append("\r\n");

        if (partial)
            head.Append("Content-Range: bytes ").Append(start).Append('-').Append(end)
                .Append('/').Append(body.Length).Append("\r\n");

        head.Append("Connection: close\r\n\r\n");

        var headerBytes = Encoding.ASCII.GetBytes(head.ToString());
        await stream.WriteAsync(headerBytes);

        if (!headOnly && length > 0)
            await stream.WriteAsync(body.AsMemory(start, length));
    }

    private static async Task WriteAsync(
        Stream stream,
        int status,
        string reason,
        byte[]? body = null,
        string extra = "")
    {
        body ??= Encoding.UTF8.GetBytes(reason);

        var head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/plain; charset=utf-8\r\n"
            + $"Content-Length: {body.Length}\r\n{extra}Connection: close\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(body);
    }

    private static async Task<string?> ReadHeadAsync(Stream stream)
    {
        var buffer = new StringBuilder();
        var one = new byte[1];

        for (var i = 0; i < 64 * 1024; i++)
        {
            if (await stream.ReadAsync(one) <= 0)
                return null;

            buffer.Append((char)one[0]);

            if (buffer.Length >= 4
                && buffer[^4] == '\r' && buffer[^3] == '\n' && buffer[^2] == '\r' && buffer[^1] == '\n')
            {
                return buffer.ToString();
            }
        }

        return null;
    }

    /// <summary>A URL on this server for one path.</summary>
    internal string Url(string path) => $"http://127.0.0.1:{Port}{path}";

    public async ValueTask DisposeAsync()
    {
        try
        {
            _stopping.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }

        try
        {
            await _loop.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
        }

        _stopping.Dispose();
    }
}
