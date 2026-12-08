using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace mpv_winui.Domains.Library.Online;

internal static class MusicLookupProviders
{
    internal const string Lrclib = "lrclib";
    internal const string MusicBrainz = "musicbrainz";
    internal const string LastFm = "lastfm";
    private const int MaxTagLength = 500;
    private const int MaxLyricsLength = 50_000;
    private const int CandidateLimit = 20;

    internal static bool Supports(string source, MusicLookupKind kind) => kind switch
    {
        MusicLookupKind.Lyrics => source == Lrclib,
        MusicLookupKind.Metadata => source is MusicBrainz or LastFm,
        _ => false,
    };

    internal static bool HasValidQuery(MusicQuery query) => !string.IsNullOrWhiteSpace(query.Title)
        && query.Title.Length <= MaxTagLength && query.Artist.Length <= MaxTagLength && query.Album.Length <= MaxTagLength;

    internal static Uri SearchUri(string source, MusicQuery query, string? key) => source switch
    {
        Lrclib => new("https://lrclib.net/api/search?track_name=" + Enc(query.Title)
            + (string.IsNullOrWhiteSpace(query.Artist) ? "" : "&artist_name=" + Enc(query.Artist))),
        MusicBrainz => new("https://musicbrainz.org/ws/2/recording/?fmt=json&limit=20&query=" + MusicBrainzQuery(query)),
        LastFm => new("https://ws.audioscrobbler.com/2.0/?method=track.getInfo&format=json&autocorrect=0&track="
            + Enc(query.Title) + "&artist=" + Enc(query.Artist) + "&api_key=" + Enc(key ?? "")),
        _ => throw new ArgumentException("Unknown music source.", nameof(source)),
    };

    private static string MusicBrainzQuery(MusicQuery query)
    {
        // The query is encoded twice at different layers: quoting protects Lucene's
        // phrase parser, URI escaping protects the HTTP parameter.
        var expression = "recording:" + Phrase(query.Title);
        if (!string.IsNullOrWhiteSpace(query.Artist)) expression += " AND artist:" + Phrase(query.Artist);
        if (!string.IsNullOrWhiteSpace(query.Album)) expression += " AND release:" + Phrase(query.Album);
        return Enc(expression);
    }

    private static string Phrase(string text) => '"' + text.Trim().Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal) + '"';

    private static string Enc(string part) => Uri.EscapeDataString(part.Trim());

    internal static (MusicSourceStatus Status, MusicMatch[] Candidates) Parse(string source, byte[] bytes, MusicQuery query)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (source == LastFm && TryGet(root, "error", out var error))
        {
            var status = Number(error) switch
            {
                6 or 7 => MusicSourceStatus.NoMatch,
                4 or 9 or 10 or 26 => MusicSourceStatus.KeyRequired,
                29 => MusicSourceStatus.RateLimited,
                _ => MusicSourceStatus.Offline,
            };
            return (status, []);
        }

        var candidates = (source switch
        {
            Lrclib when root.ValueKind == JsonValueKind.Array => ParseLyrics(root),
            MusicBrainz when TryGet(root, "recordings", out var recordings) && recordings.ValueKind == JsonValueKind.Array
                => ParseRecordings(recordings, query),
            LastFm when TryGet(root, "track", out var track) && track.ValueKind == JsonValueKind.Object => ParseLastFm(track),
            _ => throw new JsonException("Unexpected music provider response."),
        })
        .DistinctBy(match => match.Id)
        .OrderByDescending(match => MusicMatcher.IsAutomaticMatch(query, match))
        .ThenByDescending(match => MusicMatcher.EqualsTag(query.Title, match.Title))
        .ThenByDescending(match => MusicMatcher.EqualsTag(query.Artist, match.Artist))
        .ThenByDescending(match => MusicMatcher.EqualsTag(query.Album, match.Album))
        .ThenBy(match => DurationGap(query, match))
        .ThenByDescending(match => match.SyncedLyrics is not null || match.CoverUrl is not null)
        .Take(CandidateLimit)
        .ToArray();

        return (candidates.Length == 0 ? MusicSourceStatus.NoMatch : MusicSourceStatus.Found, candidates);
    }

    private static double DurationGap(MusicQuery query, MusicMatch candidate) =>
        MusicMatcher.DurationKnown(query.DurationSeconds) && MusicMatcher.DurationKnown(candidate.DurationSeconds)
            ? Math.Abs(query.DurationSeconds - candidate.DurationSeconds) : double.MaxValue;

    private static IEnumerable<MusicMatch> ParseLyrics(JsonElement rows)
    {
        foreach (var row in rows.EnumerateArray())
        {
            var title = Text(row, "trackName") ?? Text(row, "name");
            var synced = Text(row, "syncedLyrics", MaxLyricsLength);
            var plain = Text(row, "plainLyrics", MaxLyricsLength);
            if (title is null || !TryGet(row, "id", out var idValue) || idValue.ValueKind != JsonValueKind.Number
                || !idValue.TryGetInt64(out var id) || id < 1 || (synced is null && plain is null)) continue;

            yield return new MusicMatch(id.ToString(CultureInfo.InvariantCulture), Lrclib, title,
                Text(row, "artistName") ?? "", Text(row, "albumName") ?? "", SafeDuration(Number(row, "duration")),
                PlainLyrics: plain, SyncedLyrics: synced);
        }
    }

    private static IEnumerable<MusicMatch> ParseRecordings(JsonElement rows, MusicQuery query)
    {
        foreach (var row in rows.EnumerateArray())
        {
            if (Id(row, "id") is not { } id || Text(row, "title") is not { } title) continue;
            var artist = string.Concat(Items(row, "artist-credit").Select(credit =>
                (Text(credit, "name") ?? Text(Property(credit, "artist"), "name") ?? "")
                + (RawText(credit, "joinphrase", 40) ?? ""))).Trim();
            var duration = SafeDuration(Number(row, "length") / 1000);
            var note = Text(row, "disambiguation");
            var page = "https://musicbrainz.org/recording/" + id;
            var foundRelease = false;
            foreach (var release in Items(row, "releases")
                .OrderByDescending(item => MusicMatcher.EqualsTag(query.Album, Text(item, "title"))))
            {
                if (Id(release, "id") is not { } releaseId || Text(release, "title") is not { } album) continue;
                foundRelease = true;

                var track = Items(release, "media").SelectMany(medium => Items(medium, "track")).FirstOrDefault();
                var trackDuration = SafeDuration(Number(track, "length") / 1000);
                var trackTitle = Text(track, "title") ?? title;
                var year = Year(Text(release, "date")) ?? Year(Text(row, "first-release-date"));
                var trackNumber = PositiveInteger(Number(track, "number"));
                var groupId = Id(Property(release, "release-group"), "id");
                var coverPath = groupId is null ? "release/" + releaseId : "release-group/" + groupId;
                yield return new MusicMatch(id + '/' + releaseId, MusicBrainz, trackTitle, artist, album,
                    trackDuration > 0 ? trackDuration : duration, CoverUrl: "https://coverartarchive.org/" + coverPath + "/front-500",
                    PageUrl: "https://musicbrainz.org/release/" + releaseId, Year: year, TrackNumber: trackNumber)
                { VersionNote = note, RecordingId = id };
            }

            if (!foundRelease)
            {
                yield return new MusicMatch(id, MusicBrainz, title, artist, "", duration, PageUrl: page,
                    Year: Year(Text(row, "first-release-date"))) { VersionNote = note, RecordingId = id };
            }
        }
    }

    private static IEnumerable<MusicMatch> ParseLastFm(JsonElement track)
    {
        if (Text(track, "name") is not { } title) yield break;
        var artist = Text(Property(track, "artist"), "name") ?? "";
        var album = Property(track, "album");
        var page = Text(track, "url");
        if (Uri.TryCreate(page, UriKind.Absolute, out var suppliedPage) && suppliedPage.Host == "www.last.fm")
        {
            var cleaned = new UriBuilder(suppliedPage) { Scheme = "https", Port = -1, Query = "", Fragment = "" }.Uri;
            page = cleaned.UserInfo.Length == 0 ? cleaned.AbsoluteUri : null;
        }
        else page = null;

        var artwork = Items(album, "image").Select(entry => Text(entry, "#text"))
            .LastOrDefault(url => TryArtworkUri(LastFm, url, out _) && !url!.Contains("2a96cbd8b46e442fc41c2b86b821562f", StringComparison.OrdinalIgnoreCase));
        var genre = Text(Items(Property(track, "toptags"), "tag").FirstOrDefault(), "name");
        var rank = PositiveInteger(Number(Property(album, "@attr"), "position"));
        yield return new MusicMatch(Id(track, "mbid") ?? page ?? title + ':' + artist, LastFm, title, artist,
            Text(album, "title") ?? "", SafeDuration(Number(track, "duration") / 1000),
            CoverUrl: artwork, PageUrl: page, Genre: genre, TrackNumber: rank);
    }

    internal static bool TryArtworkUri(string source, string? url, out Uri? uri)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;

        return source switch
        {
            MusicBrainz => uri.IdnHost == "coverartarchive.org" || uri.IdnHost == "archive.org"
                || uri.IdnHost.EndsWith(".archive.org", StringComparison.Ordinal),
            LastFm => uri.IdnHost is "lastfm.freetls.fastly.net" or "lastfm-img2.akamaized.net" or "img2-ak.lst.fm",
            _ => false,
        };
    }

    private static bool TryGet(JsonElement value, string name, out JsonElement property)
    {
        property = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out property);
    }

    private static JsonElement Property(JsonElement value, string name) => TryGet(value, name, out var property) ? property : default;

    private static IEnumerable<JsonElement> Items(JsonElement value, string name)
    {
        var property = Property(value, name);
        if (property.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in property.EnumerateArray()) yield return item;
    }

    private static string? RawText(JsonElement value, string name, int maxLength)
    {
        var property = Property(value, name);
        var text = property.ValueKind == JsonValueKind.String ? property.GetString() : null;
        return text?.Length <= maxLength ? text : null;
    }

    private static string? Text(JsonElement value, string name, int maxLength = MaxTagLength)
    {
        var text = RawText(value, name, maxLength);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string? Id(JsonElement value, string name) => Guid.TryParse(Text(value, name), out var id) ? id.ToString("D") : null;

    private static double Number(JsonElement value, string name) => Number(Property(value, name));
    private static double Number(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDouble(out var number) => number,
        JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        _ => 0,
    };

    private static double SafeDuration(double value) => MusicMatcher.DurationKnown(value) ? value : 0;

    private static int? PositiveInteger(double value) => value is > 0 and <= int.MaxValue && Math.Truncate(value) == value
        ? (int)value : null;

    private static int? Year(string? value) => value is { Length: >= 4 }
        && int.TryParse(value.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
        && year is > 0 and <= 9999 ? year : null;
}
