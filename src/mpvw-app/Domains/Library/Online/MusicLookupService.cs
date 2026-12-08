using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Online;

internal sealed class MusicLookupService(HttpClient client, string cacheDirectory, Func<string?>? lastFmKey = null)
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan MaxCoverTimeout = TimeSpan.FromSeconds(12);
    private const string UserAgent = "mpv-winui-player/1.0 (https://github.com/saillill/mpv-winui-player)";

    private readonly MusicLookupCache _cache = new(cacheDirectory);
    private readonly SourceQueue _lyrics = new(TimeSpan.FromMilliseconds(300));
    private readonly SourceQueue _musicBrainz = new(TimeSpan.FromMilliseconds(1100));
    private readonly SourceQueue _lastFm = new(TimeSpan.FromMilliseconds(350));

    internal long CacheSizeBytes => _cache.CacheSizeBytes;

    internal Task ClearCacheAsync(CancellationToken cancellationToken = default) => _cache.ClearAsync(cancellationToken);

    internal Task<MusicMatch?> ReadSelectionAsync(MusicQuery query, MusicLookupKind kind, CancellationToken cancellationToken = default) =>
        _cache.ReadSelectionAsync(query, kind, cancellationToken);

    internal Task SaveSelectionAsync(MusicQuery query, MusicLookupKind kind, MusicMatch? match, CancellationToken cancellationToken = default) =>
        _cache.SaveSelectionAsync(query, kind, match, cancellationToken);

    internal async Task<MusicLookupResult> SearchAsync(MusicQuery query, MusicLookupKind kind, IReadOnlyList<string> sources,
        bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!MusicLookupProviders.HasValidQuery(query)) return new([], []);
        var matches = new List<MusicMatch>();
        var results = new List<MusicSourceResult>();
        foreach (var source in sources.Select(item => item.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (!MusicLookupProviders.Supports(source, kind)) continue;
            var (result, candidates) = await QuerySourceAsync(source, query, kind, forceRefresh, cancellationToken)
                .ConfigureAwait(false);
            results.Add(result);
            matches.AddRange(candidates);
        }
        return new(matches, results);
    }

    private async Task<(MusicSourceResult Result, MusicMatch[] Candidates)> QuerySourceAsync(string source, MusicQuery query,
        MusicLookupKind kind, bool forceRefresh, CancellationToken token)
    {
        string? apiKey = null;
        if (source == MusicLookupProviders.LastFm)
        {
            if (string.IsNullOrWhiteSpace(query.Artist)) return (new(source, MusicSourceStatus.NoMatch), []);
            try { apiKey = lastFmKey?.Invoke(); }
            catch (Win32Exception) { return (new(source, MusicSourceStatus.Offline), []); }
            catch (UnauthorizedAccessException) { return (new(source, MusicSourceStatus.Offline), []); }
            if (string.IsNullOrWhiteSpace(apiKey)) return (new(source, MusicSourceStatus.KeyRequired), []);
        }

        var key = MusicLookupCache.SearchKey(query, source, kind);
        var generation = _cache.Generation;
        var gate = source switch
        {
            MusicLookupProviders.Lrclib => _lyrics,
            MusicLookupProviders.MusicBrainz => _musicBrainz,
            _ => _lastFm,
        };

        await gate.Lock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && await _cache.ReadSearchAsync(key, token).ConfigureAwait(false) is { } cached)
            {
                var cachedStatus = cached.Candidates.Length > 0 ? MusicSourceStatus.Found : MusicSourceStatus.NoMatch;
                return (new(source, cachedStatus, FromCache: true), cached.Candidates);
            }

            var now = DateTimeOffset.UtcNow;
            if (gate.RetryAfter > now) return (new(source, MusicSourceStatus.RateLimited), []);
            if (gate.Next > now) await Task.Delay(gate.Next - now, token).ConfigureAwait(false);
            gate.Next = DateTimeOffset.UtcNow + gate.Interval;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(RequestTimeout);
            using var request = NewRequest(MusicLookupProviders.SearchUri(source, query, apiKey), "application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                SetRetryAfter(gate, response);
                return (new(source, MusicSourceStatus.RateLimited), []);
            }

            // Last.fm can return a structured provider error with HTTP 400/403.
            bool lastFmError = source == MusicLookupProviders.LastFm
                && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized;
            if (!response.IsSuccessStatusCode && !lastFmError)
                return (new(source, MusicSourceStatus.Offline), []);

            var body = await ReadBoundedAsync(response.Content, MusicLookupCache.JsonLimitBytes, timeout.Token).ConfigureAwait(false);
            if (body is null) return (new(source, MusicSourceStatus.Offline), []);
            var (status, candidates) = MusicLookupProviders.Parse(source, body, query);
            if (status == MusicSourceStatus.RateLimited) SetRetryAfter(gate, response);

            if (status is MusicSourceStatus.Found or MusicSourceStatus.NoMatch)
            {
                var validFor = status == MusicSourceStatus.NoMatch ? TimeSpan.FromMinutes(15)
                    : source == MusicLookupProviders.LastFm ? TimeSpan.FromHours(24) : TimeSpan.FromDays(7);
                await _cache.StoreSearchAsync(key, new(DateTimeOffset.UtcNow + validFor, candidates), generation, token)
                    .ConfigureAwait(false);
            }

            return (new(source, status), candidates);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return (new(source, MusicSourceStatus.Offline), []); }
        catch (HttpRequestException) { return (new(source, MusicSourceStatus.Offline), []); }
        catch (IOException) { return (new(source, MusicSourceStatus.Offline), []); }
        catch (JsonException) { return (new(source, MusicSourceStatus.Offline), []); }
        finally { gate.Lock.Release(); }
    }

    internal async Task<byte[]?> GetCachedCoverAsync(MusicMatch match, CancellationToken cancellationToken = default)
    {
        if (!MusicLookupProviders.TryArtworkUri(match.Source, match.CoverUrl, out var uri)) return null;
        var bytes = await _cache.ReadArtworkAsync(MusicLookupCache.ArtworkKey(uri!.AbsoluteUri), cancellationToken)
            .ConfigureAwait(false);
        return IsImage(bytes) ? bytes : null;
    }

    internal async Task<byte[]?> GetCoverAsync(MusicMatch match, CancellationToken cancellationToken = default)
    {
        if (!MusicLookupProviders.TryArtworkUri(match.Source, match.CoverUrl, out var original)) return null;
        var cached = await GetCachedCoverAsync(match, cancellationToken).ConfigureAwait(false);
        if (cached is not null) return cached;

        var generation = _cache.Generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MaxCoverTimeout);
        var uri = original!;
        try
        {
            for (var redirect = 0; redirect <= 4; redirect++)
            {
                using var request = NewRequest(uri, "image/jpeg, image/png");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                    .ConfigureAwait(false);
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
                {
                    var location = response.Headers.Location;
                    if (location is null || !Uri.TryCreate(uri, location, out var candidate)
                        || !MusicLookupProviders.TryArtworkUri(match.Source, candidate.AbsoluteUri, out var next)) return null;
                    uri = next!;
                    continue;
                }

                if (!response.IsSuccessStatusCode) return null;
                var bytes = await ReadBoundedAsync(response.Content, MusicLookupCache.ArtworkLimitBytes, timeout.Token)
                    .ConfigureAwait(false);
                if (!IsImage(bytes)) return null;

                await _cache.StoreArtworkAsync(MusicLookupCache.ArtworkKey(original!.AbsoluteUri), bytes!, generation, cancellationToken)
                    .ConfigureAwait(false);
                return bytes;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        catch (HttpRequestException) { }
        catch (IOException) { }
        return null;
    }

    private static bool IsImage(byte[]? bytes) => bytes is { Length: >= 8 }
        && (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })
            || bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));

    private static HttpRequestMessage NewRequest(Uri uri, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.Accept.ParseAdd(accept);
        return request;
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpContent content, int byteLimit, CancellationToken token)
    {
        if (content.Headers.ContentLength > byteLimit) return null;
        await using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            while (true)
            {
                var count = await stream.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
                if (count == 0) return output.ToArray();
                if (output.Length + count > byteLimit) return null;
                output.Write(buffer, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static void SetRetryAfter(SourceQueue gate, HttpResponseMessage response)
    {
        var now = DateTimeOffset.UtcNow;
        var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
        gate.RetryAfter = response.Headers.RetryAfter?.Date ?? now + delay;
    }

    private sealed class SourceQueue(TimeSpan interval)
    {
        public TimeSpan Interval { get; } = interval;
        public SemaphoreSlim Lock { get; } = new(1, 1);
        public DateTimeOffset Next { get; set; }
        public DateTimeOffset RetryAfter { get; set; }
    }
}
