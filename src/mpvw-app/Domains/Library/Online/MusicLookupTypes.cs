using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Library.Online;

internal sealed record MusicQuery(string Title, string Artist, string Album, double DurationSeconds)
{
    public string? SelectionKey { get; init; }
}

internal enum MusicLookupKind { Lyrics, Metadata }

internal enum MusicSourceStatus { Found, NoMatch, Offline, KeyRequired, RateLimited }

internal sealed record MusicMatch(
    string Id, string Source, string Title, string Artist, string Album, double DurationSeconds,
    string? PlainLyrics = null, string? SyncedLyrics = null, string? CoverUrl = null, string? PageUrl = null,
    int? Year = null, string? Genre = null, int? TrackNumber = null)
{
    [JsonIgnore]
    public string? LyricsText => string.IsNullOrWhiteSpace(SyncedLyrics) ? PlainLyrics : SyncedLyrics;

    // An authority can describe a different mix without reflecting it in the title.
    public string? VersionNote { get; init; }
    public string? RecordingId { get; init; }
}

internal sealed record MusicSourceResult(string Source, MusicSourceStatus Status, bool FromCache = false);

internal sealed record MusicLookupResult(IReadOnlyList<MusicMatch> Candidates, IReadOnlyList<MusicSourceResult> Sources);

internal static class MusicMatcher
{
    internal static bool IsAutomaticMatch(MusicQuery query, MusicMatch candidate)
    {
        if (!MatchesTrackIdentity(query, candidate)) return false;
        if (string.IsNullOrWhiteSpace(candidate.VersionNote)) return true;
        var version = Normalize(candidate.VersionNote);
        return Normalize(query.Title).Contains(version, StringComparison.Ordinal)
            || Normalize(query.Album).Contains(version, StringComparison.Ordinal);
    }

    // The candidate list preserves provider priority. Never choose between competing
    // recordings at the same priority merely because one happens to appear first.
    internal static MusicMatch? SelectAutomatic(MusicQuery query, IEnumerable<MusicMatch> candidates)
    {
        foreach (var source in candidates.GroupBy(candidate => candidate.Source, StringComparer.OrdinalIgnoreCase))
        {
            var eligible = source.Where(candidate => IsAutomaticMatch(query, candidate)).ToArray();
            if (eligible.Length == 0) continue;

            var first = eligible[0];
            return eligible.All(candidate => Equivalent(first, candidate)) ? first : null;
        }

        return null;
    }

    internal static MusicMatch? SelectAutomaticCover(MusicQuery query, IEnumerable<MusicMatch> candidates)
    {
        // Cover art identifies a release group, not a recording. Using it is safe
        // across mix variants only when every matching release points to the same art.
        if (string.IsNullOrWhiteSpace(query.Album)) return null;
        foreach (var source in candidates.GroupBy(candidate => candidate.Source, StringComparer.OrdinalIgnoreCase))
        {
            var eligible = source.Where(candidate => MatchesTrackIdentity(query, candidate)).ToArray();
            if (eligible.Length == 0 || eligible.All(candidate => candidate.CoverUrl is null)) continue;
            var first = eligible[0];
            return first.CoverUrl is not null && eligible.All(candidate => candidate.CoverUrl == first.CoverUrl) ? first : null;
        }
        return null;
    }

    private static bool MatchesTrackIdentity(MusicQuery query, MusicMatch candidate) =>
        DurationKnown(query.DurationSeconds) && DurationKnown(candidate.DurationSeconds)
        && Math.Abs(query.DurationSeconds - candidate.DurationSeconds) <= 2
        && EqualsTag(query.Title, candidate.Title) && EqualsTag(query.Artist, candidate.Artist)
        && (string.IsNullOrWhiteSpace(query.Album) || EqualsTag(query.Album, candidate.Album));

    private static bool Equivalent(MusicMatch first, MusicMatch second)
    {
        if (string.Equals(first.Id, second.Id, StringComparison.Ordinal)) return true;
        // Other release editions can identify the same recording and artwork. Lyrics
        // duplicates only collapse if the actual text and length agree exactly.
        if (first.RecordingId is { Length: > 0 } recording)
        {
            return recording == second.RecordingId && first.CoverUrl == second.CoverUrl
                && first.DurationSeconds == second.DurationSeconds && EqualsTag(first.Album, second.Album);
        }

        return first.LyricsText is { Length: > 0 } text && text == second.LyricsText
            && first.DurationSeconds == second.DurationSeconds;
    }

    internal static bool DurationKnown(double duration) => double.IsFinite(duration) && duration is > 0 and <= 86400;

    internal static bool EqualsTag(string? left, string? right)
    {
        var normalized = Normalize(left);
        return normalized.Length > 0 && normalized == Normalize(right);
    }

    internal static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        // Keep punctuation and version qualifiers. Removing them risks comparing two
        // distinct recordings as if they were the same song.
        try { text = text.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { return string.Empty; }
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }
}
