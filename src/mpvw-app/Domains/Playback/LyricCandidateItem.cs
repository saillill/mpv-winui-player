using System;
using System.Globalization;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// One lyric search result, as the panel shows it.
    ///
    /// <para>A view model rather than <see cref="mpv_winui.Infrastructure.Common.Media.LyricCandidate"/>
    /// itself: the service's record is a DTO - what the wire said - and a row in a
    /// list needs two sentences that are about the reader, not about the payload.
    /// Formatting them here means the template binds two strings instead of a
    /// converter, and the "this one matches your recording" judgement has one place
    /// to live.</para>
    ///
    /// <para>Immutable and built once per search: the list is replaced wholesale on
    /// every new search, so there is no property to notify.</para>
    /// </summary>
    public sealed class LyricCandidateItem
    {
        internal LyricCandidateItem(
            mpv_winui.Infrastructure.Common.Media.LyricCandidate candidate,
            string timingWord,
            string matchWord,
            string noTimingWord,
            string differentWord,
            string unknownWord)
        {
            Candidate = candidate;

            var title = string.IsNullOrWhiteSpace(candidate.TrackName) ? "?" : candidate.TrackName;

            var artist = string.IsNullOrWhiteSpace(candidate.ArtistName) ? "?" : candidate.ArtistName;

            Summary = $"{title} - {artist}";

            var detail = new System.Text.StringBuilder();

            if (!string.IsNullOrWhiteSpace(candidate.AlbumName))
            {
                detail.Append(candidate.AlbumName);
            }

            if (candidate.DurationSeconds > 0)
            {
                if (detail.Length > 0)
                {
                    detail.Append("  ");
                }

                var span = TimeSpan.FromSeconds(candidate.DurationSeconds);

                detail.Append(
                    span.TotalHours >= 1
                        ? span.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                        : span.ToString(@"m\:ss", CultureInfo.InvariantCulture));
            }

            if (detail.Length > 0)
            {
                detail.Append("  ");
            }

            // The two facts the panel exists to convey, in the order they matter:
            // whether these are timings at all, then whether they are timings of
            // THIS recording. A sheet transcribed from a different edit drifts by
            // seconds, which is worse than a sheet with no times at all because it
            // looks right while being wrong.
            detail.Append(candidate.HasTimings ? timingWord : noTimingWord);

            detail.Append("  ");
            detail.Append(double.IsNaN(candidate.LengthGap) ? unknownWord
                : candidate.LengthGap <= 2.0 ? matchWord : differentWord);

            Detail = detail.ToString();
        }

        /// <summary>The payload, for the click handler.</summary>
        internal mpv_winui.Infrastructure.Common.Media.LyricCandidate Candidate { get; }

        /// <summary>"Title - Artist".</summary>
        public string Summary { get; }

        /// <summary>"Album  4:19  synced  matches this recording".</summary>
        public string Detail { get; }

        public override string ToString() => Summary;
    }
}
