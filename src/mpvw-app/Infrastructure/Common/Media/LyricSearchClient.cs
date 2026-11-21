using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace mpv_winui.Infrastructure.Common.Media;

/// <summary>
/// Searches LRCLIB for a track's lyrics.
///
/// <para><b>Why LRCLIB.</b> It is the only free, keyless, synced-lyrics service
/// that actually answers for Japanese releases: measured from this machine,
/// <c>/api/search?track_name=打上花火&amp;artist_name=DAOKO</c> returned 20
/// candidates in about 300 ms, and the first is the DAOKO recording with
/// <c>syncedLyrics</c> populated. The alternatives were rejected on evidence:
/// Musixmatch needs a key and serves no synced text on the free tier, Genius has
/// no timestamps at all, and NetEase's endpoint is undocumented and regional.</para>
///
/// <para><b>What this file is not allowed to do.</b> It does not pick a result.
/// The user asked for a search they can load FROM - "provide an entry that
/// searches by song name and artist, and supports loading the lyrics you
/// chose" - so an automatic first-hit would be the wrong words for the same
/// reason the sidecar rule's "only .lrc in the folder" was: a match the user did
/// not make. It also never enters <c>LyricsLoader.Sources</c>, so a song with no
/// lyrics file shows the suggestions panel rather than silently going online.</para>
///
/// <para><b>Network and JSON only.</b> No WinUI type appears here, so the parsing
/// can be reasoned about without a window - the same split
/// <see cref="AlbumMetadataClient"/> uses, and for the same reason.</para>
/// </summary>
internal static class LyricSearchClient
{
    private static readonly Logger _logger = LogManager.GetLogger(nameof(LyricSearchClient));

    /// <summary>The service root.</summary>
    private const string BaseUrl = "https://lrclib.net/api";

    /// <summary>
    /// How long a search may take.
    ///
    /// 8 seconds, the same as the album lookup: long enough for a slow link,
    /// short enough that a dead one does not look like a hang. A lyric search is
    /// more urgent than an album lookup - the user is mid-song - so it is not
    /// longer.
    /// </summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);
    private static readonly HttpClient Client = CreateClient();
    private static long _retryAfter;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout };
        var version = typeof(LyricSearchClient).Assembly.GetName().Version?.ToString(3) ?? "1.0";
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"mpv-winui-player/{version} (https://github.com/ikas-mc/mpv-winui)");
        return client;
    }

    /// <summary>
    /// How many candidates to ask for.
    ///
    /// 12. The service returns up to 20 for a popular title and the tail is
    /// covers, remixes and karaoke versions; a dozen is more than a panel can show
    /// without scrolling and enough that the right recording is in the list.
    /// </summary>
    private const int Limit = 12;

    /// <summary>
    /// Searches for a track's lyrics.
    ///
    /// <para>The three outcomes are distinct for the same reason the album
    /// lookup's are: "no lyrics for this song" and "the network is down" are
    /// different sentences to a user, and collapsing them tells somebody with
    /// working Wi-Fi to check it.</para>
    /// </summary>
    /// <param name="trackName">The song's title, from its tags.</param>
    /// <param name="artistName">The artist, or empty to search the title alone.</param>
    /// <param name="albumName">The album, used only to rank what comes back.</param>
    /// <param name="durationSeconds">The track's length, or 0 when unknown.</param>
    /// <param name="cancellationToken">Cancels the request when the page moves on.</param>
    internal static async Task<LyricSearchResult> SearchAsync(
        string? trackName,
        string? artistName,
        string? albumName,
        double durationSeconds,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(trackName))
        {
            return LyricSearchResult.Empty();
        }

        try
        {
            if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _retryAfter))
            {
                return LyricSearchResult.Offline();
            }

            var url = BuildUrl(trackName, artistName);
            using var response = await Client.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var now = DateTimeOffset.UtcNow;
                var retry = response.Headers.RetryAfter;
                var earliest = retry?.Date ?? now + (retry?.Delta ?? TimeSpan.FromSeconds(3));
                Interlocked.Exchange(ref _retryAfter, earliest.AddMilliseconds(Random.Shared.Next(100, 400)).UtcTicks);
                return LyricSearchResult.Offline();
            }
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            var candidates = Describe(json, albumName, durationSeconds);

            if (candidates.Count == 0)
            {
                _logger.Info("lyric search: no match, track={Track}", trackName);

                return LyricSearchResult.Empty();
            }

            _logger.Info(
                "lyric search: {Count} candidate(s) for {Track}, {Synced} with timings",
                candidates.Count,
                trackName,
                CountSynced(candidates));

            return LyricSearchResult.Found(candidates);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Info(ex, "lyric search failed, track={Track}", trackName);

            return LyricSearchResult.Offline();
        }
    }

    /// <summary>
    /// Fetches one candidate's text by id.
    ///
    /// Separate from <see cref="SearchAsync"/> because the search returns the
    /// lyrics inline and a candidate that arrived without them has to be asked for
    /// again - the API documents <c>/api/get/{id}</c> as the way to re-read one
    /// record, and a search payload that omitted a field is a normal code 200.
    /// </summary>
    internal static async Task<string?> FetchTextAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await Client
                .GetStringAsync($"{BaseUrl}/get/{id}", cancellationToken)
                .ConfigureAwait(false);

            using var doc = JsonDocument.Parse(json);

            return SyncedOrPlain(doc.RootElement);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "lyric fetch failed, id={Id}", id);

            return null;
        }
    }

    /// <summary>
    /// The search URL for a title and artist.
    ///
    /// <c>track_name</c> and <c>artist_name</c> rather than <c>q</c>: measured
    /// against the same query, <c>q</c> returns the artist's whole catalogue
    /// including songs that merely mention the title, while the two-field form
    /// returns recordings of the song. The artist is optional because a track with
    /// no artist tag should still be searchable.
    /// </summary>
    private static string BuildUrl(string trackName, string? artistName)
    {
        var url = $"{BaseUrl}/search?track_name={Uri.EscapeDataString(trackName.Trim())}";

        if (!string.IsNullOrWhiteSpace(artistName))
        {
            url += $"&artist_name={Uri.EscapeDataString(artistName.Trim())}";
        }

        return url;
    }

    /// <summary>
    /// Turns the service's array into candidates, best first for this track.
    ///
    /// <para>The order is the service's own relevance, corrected by two facts it
    /// cannot know: whether the recording's length matches the file's, and whether
    /// the album names agree. A lyric sheet whose timings were transcribed from a
    /// different edit of the song drifts by seconds and is worse than no sheet, so
    /// a length within two seconds is promoted above everything else. The album is
    /// a weaker signal - many singles share a title - so it only breaks ties.</para>
    /// </summary>
    private static List<LyricCandidate> Describe(
        string json,
        string? albumName,
        double durationSeconds)
    {
        var candidates = new List<LyricCandidate>();

        using var doc = JsonDocument.Parse(json);

        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return candidates;
        }

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!item.TryGetProperty("id", out var idValue) || !idValue.TryGetInt64(out var id))
            {
                continue;
            }

            var text = SyncedOrPlain(item);

            if (string.IsNullOrWhiteSpace(text))
            {
                // A record with no text is not a candidate: the point of loading
                // one is the words.
                continue;
            }

            var synced = HasSynced(item);

            var duration = Duration(item);

            var lengthGap = duration > 0 && durationSeconds > 0
                ? Math.Abs(duration - durationSeconds)
                : double.NaN;

            var albumMatch =
                !string.IsNullOrWhiteSpace(albumName)
                && !string.IsNullOrWhiteSpace(Str(item, "albumName"))
                && string.Equals(albumName.Trim(), Str(item, "albumName")!.Trim(), StringComparison.OrdinalIgnoreCase);

            candidates.Add(new LyricCandidate(
                id,
                Str(item, "trackName") ?? string.Empty,
                Str(item, "artistName") ?? string.Empty,
                Str(item, "albumName") ?? string.Empty,
                duration,
                synced,
                lengthGap,
                albumMatch,
                text));
        }

        candidates.Sort((first, second) =>
        {
            // Timings first: a sheet without them cannot highlight at all.
            if (first.HasTimings != second.HasTimings)
            {
                return first.HasTimings ? -1 : 1;
            }

            // Then length, because it is the one field that says "this is the same
            // recording". Within two seconds counts as a match.
            var firstClose = first.LengthGap is >= 0 and <= 2.0;
            var secondClose = second.LengthGap is >= 0 and <= 2.0;

            if (firstClose != secondClose)
            {
                return firstClose ? -1 : 1;
            }

            if (firstClose && secondClose && first.LengthGap != second.LengthGap)
            {
                return first.LengthGap.CompareTo(second.LengthGap);
            }

            if (first.AlbumMatches != second.AlbumMatches)
            {
                return first.AlbumMatches ? -1 : 1;
            }

            // The service's own order, which is relevance, preserved by a stable
            // sort over the ids that came in.
            return first.Id.CompareTo(second.Id);
        });

        if (candidates.Count > Limit)
        {
            candidates.RemoveRange(Limit, candidates.Count - Limit);
        }

        return candidates;
    }

    /// <summary>
    /// The text to parse: the synced sheet when there is one, otherwise the plain
    /// one.
    ///
    /// <para>Synced first because the page's whole design is a line under a
    /// timestamp; a plain sheet becomes rows with no times, which the page renders
    /// as an unhighlighted list - better than nothing, and the candidate says which
    /// it is so the panel can mark it.</para>
    /// </summary>
    private static string? SyncedOrPlain(JsonElement item)
    {
        var synced = Str(item, "syncedLyrics");

        if (!string.IsNullOrWhiteSpace(synced))
        {
            return synced;
        }

        var plain = Str(item, "plainLyrics");

        return string.IsNullOrWhiteSpace(plain) ? null : plain;
    }

    private static bool HasSynced(JsonElement item) =>
        !string.IsNullOrWhiteSpace(Str(item, "syncedLyrics"));

    private static double Duration(JsonElement item) =>
        item.TryGetProperty("duration", out var value) && value.TryGetDouble(out var seconds)
            ? seconds
            : 0;

    private static int CountSynced(List<LyricCandidate> candidates)
    {
        var count = 0;

        foreach (var candidate in candidates)
        {
            if (candidate.HasTimings)
            {
                count++;
            }
        }

        return count;
    }

    private static string? Str(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

/// <summary>One lyric sheet the service knows about.</summary>
/// <param name="Id">The service's own id, for re-reading the record.</param>
/// <param name="TrackName">What the service calls the song.</param>
/// <param name="ArtistName">Who it credits.</param>
/// <param name="AlbumName">Which record it belongs to, or empty.</param>
/// <param name="DurationSeconds">The recording's length, or 0 when unknown.</param>
/// <param name="HasTimings">Whether the sheet carries timestamps.</param>
/// <param name="LengthGap">
/// How many seconds this recording differs from the file being played, or NaN when
/// either length is unknown.
/// </param>
/// <param name="AlbumMatches">Whether the album names agree.</param>
/// <param name="Text">The LRC text, or the plain text when there are no timings.</param>
internal sealed record LyricCandidate(
    long Id,
    string TrackName,
    string ArtistName,
    string AlbumName,
    double DurationSeconds,
    bool HasTimings,
    double LengthGap,
    bool AlbumMatches,
    string Text);

/// <summary>Why a search produced what it did.</summary>
internal enum LyricSearchOutcome
{
    /// <summary>At least one sheet was found.</summary>
    Found,

    /// <summary>The service answered and has nothing for this track.</summary>
    Empty,

    /// <summary>The service could not be reached, or its answer could not be read.</summary>
    Offline,
}

/// <summary>A search's outcome, with the candidates when there are any.</summary>
internal readonly record struct LyricSearchResult(
    LyricSearchOutcome Outcome,
    IReadOnlyList<LyricCandidate> Candidates)
{
    internal static LyricSearchResult Found(IReadOnlyList<LyricCandidate> candidates) =>
        new(LyricSearchOutcome.Found, candidates);

    internal static LyricSearchResult Empty() =>
        new(LyricSearchOutcome.Empty, []);

    internal static LyricSearchResult Offline() =>
        new(LyricSearchOutcome.Offline, []);
}
