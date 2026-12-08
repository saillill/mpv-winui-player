using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Online;

internal enum MusicRecognitionStatus
{
    Found, NoMatch, ToolMissing, ToolFailed, InputUnavailable, KeyRequired, KeyRejected,
    UserKeyRequired, RateLimited, Offline, InvalidResponse,
}

internal sealed record MusicRecognitionCandidate(MusicMatch Match, double Score);

internal sealed record MusicRecognitionResult(MusicRecognitionStatus Status, IReadOnlyList<MusicRecognitionCandidate> Candidates)
{
    internal MusicRecognitionResult(MusicRecognitionStatus status) : this(status, Array.Empty<MusicRecognitionCandidate>()) { }
}

/// <summary>Manual song identification by Chromaprint fingerprint and AcoustID lookup.</summary>
internal sealed class MusicRecognitionService(HttpClient client)
{
    private const string Endpoint = "https://api.acoustid.org/v2/lookup";
    private const int ResponseLimit = 1024 * 1024;
    private const int CandidateLimit = 20;
    private readonly SemaphoreSlim _networkGate = new(1, 1);
    private DateTimeOffset _nextRequest;
    private DateTimeOffset _retryAfter;

    internal static bool IsToolAvailable(string? path) => MusicRecognitionTool.IsAvailable(path);

    internal async Task<MusicRecognitionResult> RecognizeAsync(string? fpcalcPath, string mediaPath,
        string? applicationKey, string? userKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsToolAvailable(fpcalcPath)) return new(MusicRecognitionStatus.ToolMissing);
        if (MusicRecognitionTool.InputFormat(mediaPath) is not { } format) return new(MusicRecognitionStatus.InputUnavailable);
        if (CheckCredentials(applicationKey, userKey) is { } failure) return new(failure);

        var fingerprint = await MusicRecognitionTool.ReadAsync(fpcalcPath!, mediaPath, format, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return fingerprint is { } value
            ? await LookupAsync(value, applicationKey, userKey, cancellationToken).ConfigureAwait(false)
            : new(MusicRecognitionStatus.ToolFailed);
    }

    private static MusicRecognitionStatus? CheckCredentials(string? applicationKey, string? userKey)
    {
        if (string.IsNullOrWhiteSpace(applicationKey)) return MusicRecognitionStatus.KeyRequired;
        if (!IsKey(applicationKey.Trim())) return MusicRecognitionStatus.KeyRejected;
        return !string.IsNullOrWhiteSpace(userKey) && !IsKey(userKey.Trim()) ? MusicRecognitionStatus.KeyRejected : null;
    }

    private static bool IsKey(string value) =>
        value.Length is > 0 and <= 128 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // Production supplies a dedicated HttpClient with redirects disabled. Keys
    // stay in per-request headers and are never added to the query string.
    internal async Task<MusicRecognitionResult> LookupAsync(MusicFingerprint fingerprint, string? applicationKey,
        string? userKey, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (CheckCredentials(applicationKey, userKey) is { } failure) return new(failure);

        await _networkGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (now < _retryAfter) return new(MusicRecognitionStatus.RateLimited);
            if (now < _nextRequest) await Task.Delay(_nextRequest - now, token).ConfigureAwait(false);
            _nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(400);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["format"] = "json",
                    ["meta"] = "recordings releasegroups",
                    ["duration"] = fingerprint.Duration.ToString(CultureInfo.InvariantCulture),
                    ["fingerprint"] = fingerprint.Value,
                }),
            };
            request.Headers.Add("Acoustid-App-Key", applicationKey!.Trim());
            if (!string.IsNullOrWhiteSpace(userKey)) request.Headers.Add("Acoustid-User-Key", userKey.Trim());
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.UserAgent.ParseAdd("mpv-winui-player/1.0 (https://github.com/saillill/mpv-winui-player)");

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                BackOff(response);
                return new(MusicRecognitionStatus.RateLimited);
            }
            if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest
                or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
                return new(MusicRecognitionStatus.Offline);
            if (response.Content.Headers.ContentLength > ResponseLimit)
                return new(MusicRecognitionStatus.InvalidResponse);

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var body = await ReadBoundedAsync(stream, ResponseLimit, timeout.Token).ConfigureAwait(false);
            var result = ParseResponse(body);
            if (result.Status == MusicRecognitionStatus.RateLimited) BackOff(response);
            if (response.IsSuccessStatusCode) return result;

            if (result.Status is MusicRecognitionStatus.KeyRejected or MusicRecognitionStatus.UserKeyRequired
                or MusicRecognitionStatus.RateLimited or MusicRecognitionStatus.Offline) return result;
            return new(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? MusicRecognitionStatus.KeyRejected : MusicRecognitionStatus.InvalidResponse);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(MusicRecognitionStatus.Offline); }
        catch (InvalidDataException) { return new(MusicRecognitionStatus.InvalidResponse); }
        catch (HttpRequestException) { return new(MusicRecognitionStatus.Offline); }
        catch (IOException) { return new(MusicRecognitionStatus.Offline); }
        finally { _networkGate.Release(); }
    }

    private void BackOff(HttpResponseMessage response)
    {
        var now = DateTimeOffset.UtcNow;
        var header = response.Headers.RetryAfter;
        var until = header?.Date ?? now + (header?.Delta ?? TimeSpan.FromSeconds(5));
        _retryAfter = until > now ? until : now.AddSeconds(5);
    }

    internal static async Task<byte[]> ReadBoundedAsync(Stream stream, int limit, CancellationToken token)
    {
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (count == 0) return output.ToArray();
            if (output.Length + count > limit) throw new InvalidDataException("The response exceeded its size limit.");
            output.Write(buffer, 0, count);
        }
    }

    internal static MusicRecognitionResult ParseResponse(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (Text(root, "status") == "error")
            {
                var code = Number(Child(root, "error"), "code");
                return new(code switch
                {
                    4 or 6 => MusicRecognitionStatus.KeyRejected,
                    5 or 13 => MusicRecognitionStatus.Offline,
                    14 => MusicRecognitionStatus.RateLimited,
                    21 => MusicRecognitionStatus.UserKeyRequired,
                    _ => MusicRecognitionStatus.InvalidResponse,
                });
            }

            if (Text(root, "status") != "ok" || !Property(root, "results", out var results)
                || results.ValueKind != JsonValueKind.Array)
                return new(MusicRecognitionStatus.InvalidResponse);

            var matches = new Dictionary<string, MusicRecognitionCandidate>(StringComparer.OrdinalIgnoreCase);
            foreach (var hit in results.EnumerateArray())
            {
                var score = Number(hit, "score");
                if (score is < 0 or > 1 || !double.IsFinite(score)) continue;
                foreach (var recording in Items(hit, "recordings"))
                {
                    if (ParseRecording(recording) is not { } match) continue;
                    if (!matches.TryGetValue(match.Id, out var previous) || score > previous.Score)
                        matches[match.Id] = new(match, score);
                }
            }
            var candidates = matches.Values.OrderByDescending(candidate => candidate.Score).Take(CandidateLimit).ToArray();
            return new(candidates.Length == 0 ? MusicRecognitionStatus.NoMatch : MusicRecognitionStatus.Found, candidates);
        }
        catch (JsonException) { return new(MusicRecognitionStatus.InvalidResponse); }
    }

    private static MusicMatch? ParseRecording(JsonElement recording)
    {
        var id = Id(recording);
        var title = Text(recording, "title");
        if (id is null || title is null) return null;

        var artist = string.Join(", ", Items(recording, "artists").Select(element => Text(element, "name"))
            .Where(name => !string.IsNullOrEmpty(name)));
        // If there is more than one album edition, keep the album unset rather
        // than choosing one and suggesting it as an identified tag.
        var groups = Items(recording, "releasegroups").Where(group => Id(group) is not null).Take(2).ToArray();
        var groupId = groups.Length == 1 ? Id(groups[0]) : null;
        var album = groupId is null ? "" : Text(groups[0], "title") ?? "";
        var cover = groupId is null ? null : $"https://coverartarchive.org/release-group/{groupId}/front-500";
        var duration = Number(recording, "duration");
        return new MusicMatch(id, "musicbrainz", title, artist, album, MusicMatcher.DurationKnown(duration) ? duration : 0,
            CoverUrl: cover, PageUrl: $"https://musicbrainz.org/recording/{id}")
        {
            RecordingId = id,
            VersionNote = Text(recording, "disambiguation"),
        };
    }

    internal static bool Property(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object) return element.TryGetProperty(name, out value);
        value = default;
        return false;
    }

    internal static string? Text(JsonElement element, string name, int limit = 500)
    {
        if (!Property(element, name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()?.Trim();
        return text is { Length: > 0 } && text.Length <= limit && !text.Any(char.IsControl) ? text : null;
    }

    private static JsonElement Child(JsonElement element, string name) => Property(element, name, out var child) ? child : default;

    private static double Number(JsonElement element, string name) =>
        Property(element, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? number : double.NaN;

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        Property(element, name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : Array.Empty<JsonElement>();

    private static string? Id(JsonElement element) =>
        Guid.TryParseExact(Text(element, "id"), "D", out var id) ? id.ToString("D") : null;
}
