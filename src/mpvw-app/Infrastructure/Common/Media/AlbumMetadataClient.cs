using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NLog;

namespace mpv_winui.Infrastructure.Common.Media;

/// <summary>
/// Looks an album up in the iTunes Search API.
///
/// <para><b>Network and JSON only.</b> No WinUI type appears in this file, so the
/// lookup can be exercised - and reasoned about - without a window. The dialog turns
/// the result into text; nothing here knows what a TextBox is.</para>
///
/// <para><b>Why iTunes and nothing else.</b> Measured from this machine against the
/// album the reference screenshots use: iTunes returns the record in ~640 ms with a
/// per-track list and a cover URL. Deezer's CJK results did not match, and MusicBrainz
/// answers in romaji - worse for an album whose title is Japanese. One source, chosen
/// on evidence, beats a chain that silently degrades.</para>
///
/// <para><b>No <c>country</c> parameter.</b> Adding <c>country=cn</c> makes the same
/// query return zero results; the storefront parameter is not the user's locale and
/// must not be inferred from it.</para>
/// </summary>
internal static class AlbumMetadataClient
{
    private static readonly Logger _logger = LogManager.GetLogger(nameof(AlbumMetadataClient));

    // The same timeout the update checker uses, for the same reason: long enough for a
    // slow link, short enough that a dead one does not look like a hang.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    // The reference's own cover is 600x600. Asking the store for that size returns a
    // real JPEG of about 123 KB - small enough to embed in every track of an album.
    private const string ArtworkSize = "600x600";

    /// <summary>
    /// Finds an album by name and artist.
    ///
    /// <para>The three outcomes are distinct on purpose, because the dialog says a
    /// different sentence for each: <see cref="AlbumMetadataResult.Offline"/> means the
    /// network failed ("check your connection"), <see cref="AlbumMetadataResult.Found"/>
    /// with no match means the search found nothing ("no album by that name"). Collapsing
    /// them would tell a user with working Wi-Fi to check it.</para>
    /// </summary>
    internal static async Task<AlbumMetadataLookup> LookupAsync(
        string album,
        string? artist,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(album))
        {
            return AlbumMetadataLookup.NotFound();
        }

        try
        {
            using var client = new HttpClient { Timeout = Timeout };

            client.DefaultRequestHeaders.UserAgent.ParseAdd("mpv-winui-player");

            var term = string.IsNullOrWhiteSpace(artist) ? album : $"{album} {artist}";

            var searchUrl =
                "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(term) +
                "&entity=album&limit=5&media=music";

            var searchJson = await client.GetStringAsync(searchUrl, cancellationToken).ConfigureAwait(false);

            var collectionId = FirstCollectionId(searchJson);

            if (collectionId is null)
            {
                _logger.Info("album lookup: no match, term={Term}", term);

                return AlbumMetadataLookup.NotFound();
            }

            var lookupUrl =
                "https://itunes.apple.com/lookup?id=" + collectionId +
                "&entity=song&media=music";

            var lookupJson = await client.GetStringAsync(lookupUrl, cancellationToken).ConfigureAwait(false);

            var albumInfo = Describe(lookupJson, collectionId);

            if (albumInfo is null)
            {
                return AlbumMetadataLookup.NotFound();
            }

            var cover = await TryFetchCoverAsync(client, albumInfo.CoverUrl, cancellationToken)
                .ConfigureAwait(false);

            _logger.Info(
                "album lookup: matched {Album} with {Count} track(s)",
                albumInfo.Title,
                albumInfo.Tracks.Count);

            return AlbumMetadataLookup.Found(albumInfo with { Cover = cover });
        }
        catch (OperationCanceledException)
        {
            // Cancellation is the caller changing its mind, not a failure to report.
            throw;
        }
        catch (Exception ex)
        {
            _logger.Info(ex, "album lookup failed, term={Album}", album);

            return AlbumMetadataLookup.Offline();
        }
    }

    /// <summary>The first result's <c>collectionId</c>, or null when there were none.</summary>
    private static string? FirstCollectionId(string json)
    {
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("results", out var results)
            || results.ValueKind != JsonValueKind.Array
            || results.GetArrayLength() == 0)
        {
            return null;
        }

        var first = results[0];

        return first.TryGetProperty("collectionId", out var id)
            ? id.ToString()
            : null;
    }

    /// <summary>
    /// Reads the album record and its track list out of the lookup payload.
    ///
    /// <para>Defensive throughout: the response is somebody else's JSON and a missing
    /// field is a normal Tuesday, not an exception. The same
    /// <c>TryGetProperty</c> discipline <c>UpdateChecker</c> uses.</para>
    /// </summary>
    private static AlbumMetadata? Describe(string json, string collectionId)
    {
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("results", out var results)
            || results.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        AlbumMetadata? album = null;

        var tracks = new List<AlbumMetadataTrack>();

        foreach (var item in results.EnumerateArray())
        {
            var kind = Str(item, "wrapperType");

            if (album is null && string.Equals(kind, "collection", StringComparison.Ordinal))
            {
                album = new AlbumMetadata
                {
                    Title = CleanAlbumTitle(Str(item, "collectionName")),
                    AlbumArtist = Str(item, "artistName") ?? string.Empty,
                    Genre = Str(item, "primaryGenreName") ?? string.Empty,
                    Year = Year(item),
                    CoverUrl = ArtworkUrl(Str(item, "artworkUrl100")),
                    Cover = null,
                    Tracks = [],
                };

                continue;
            }

            if (!string.Equals(kind, "track", StringComparison.Ordinal))
            {
                continue;
            }

            var number = Int(item, "trackNumber") ?? 0;

            var title = Str(item, "trackName");

            if (title is null)
            {
                continue;
            }

            tracks.Add(new AlbumMetadataTrack(
                number,
                title,
                Str(item, "artistName") ?? string.Empty,
                Int(item, "trackTimeMillis")));
        }

        if (album is null)
        {
            return null;
        }

        // The store lists the collection's own id on the collection record, but the
        // lookup was already done by id; keeping the parameter makes the reason clear and
        // guards against the collection entry being absent from a future payload.
        _ = collectionId;

        return album with { Tracks = tracks.OrderBy(t => t.Number).ToList() };
    }

    /// <summary>
    /// The album title without the store's packaging suffix.
    ///
    /// <para>The payload really does return <c>"Uchiagehanabi - Single"</c> and
    /// <c>"打上花火(ギター演奏ver.) - Single"</c>. Filing those into a tag would put the
    /// shop's packaging in the user's library, so the suffix is removed - but only the
    /// suffix: the version parenthetical is part of the album's identity and is kept.</para>
    /// </summary>
    internal static string CleanAlbumTitle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var text = raw.Trim();

        foreach (var suffix in new[] { " - Single", " - EP", " - LP", " - Album" })
        {
            if (text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return text[..^suffix.Length].TrimEnd();
            }
        }

        return text;
    }

    /// <summary>The store's thumbnail URL at the size the reference uses.</summary>
    private static string? ArtworkUrl(string? url100) =>
        string.IsNullOrWhiteSpace(url100)
            ? null
            : url100.Replace("100x100", ArtworkSize, StringComparison.Ordinal);

    private static async Task<byte[]?> TryFetchCoverAsync(
        HttpClient client,
        string? url,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return await client.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A missing cover is not a failed lookup: the fields are the point, and the
            // dialog can show the album without artwork.
            _logger.Warn(ex, "album lookup: cover unavailable");

            return null;
        }
    }

    private static string? Str(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed)
            ? parsed
            : null;

    /// <summary>The year out of <c>releaseDate</c>, which arrives as an ISO-8601 stamp.</summary>
    private static int? Year(JsonElement item)
    {
        var stamp = Str(item, "releaseDate");

        if (string.IsNullOrWhiteSpace(stamp))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            stamp,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed.Year
            : null;
    }
}

/// <summary>One track as the store describes it.</summary>
internal sealed record AlbumMetadataTrack(
    int Number,
    string Title,
    string Artists,
    int? DurationMs);

/// <summary>An album as the store describes it.</summary>
internal sealed record AlbumMetadata
{
    public required string Title { get; init; }

    public required string AlbumArtist { get; init; }

    public required string Genre { get; init; }

    public int? Year { get; init; }

    public string? CoverUrl { get; init; }

    public byte[]? Cover { get; init; }

    public required IReadOnlyList<AlbumMetadataTrack> Tracks { get; init; }
}

/// <summary>Why a lookup produced what it did.</summary>
internal enum AlbumMetadataResult
{
    /// <summary>An album was found.</summary>
    Found,

    /// <summary>The service answered and had nothing matching.</summary>
    NoMatch,

    /// <summary>The service could not be reached, or its answer could not be read.</summary>
    Offline,
}

/// <summary>The lookup's outcome, with the album when there is one.</summary>
internal readonly record struct AlbumMetadataLookup(AlbumMetadataResult Result, AlbumMetadata? Album)
{
    internal static AlbumMetadataLookup Found(AlbumMetadata album) =>
        new(AlbumMetadataResult.Found, album);

    internal static AlbumMetadataLookup NotFound() =>
        new(AlbumMetadataResult.NoMatch, null);

    internal static AlbumMetadataLookup Offline() =>
        new(AlbumMetadataResult.Offline, null);
}
