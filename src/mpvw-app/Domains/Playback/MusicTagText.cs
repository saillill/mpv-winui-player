namespace mpv_winui.Domains.Playback
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// Turns a raw tag value into something a card can show.
    ///
    /// <para><b>Why this is separate from the reader.</b> <c>LibraryTagsReader</c> talks
    /// to WinRT, so the test project - plain net10.0, no WinUI - cannot compile it. The
    /// rules below are the part that can be wrong in a way nobody notices, so they live
    /// here, in a file with no dependencies at all, and are tested directly.</para>
    ///
    /// <para><b>The bug this exists for.</b> The library showed every track as "unknown
    /// artist" while the same file's performer tags were perfectly readable: the album
    /// page's own editor read them through TagLib and displayed them, and Explorer showed
    /// them too. The library reads through the shell property store, and what that
    /// returns for a FLAC with several performer frames is not usable as-is.</para>
    /// </summary>
    internal static class MusicTagText
    {
        /// <summary>
        /// One artist out of a raw tag value, or empty when there is nothing usable.
        ///
        /// <para><b>Takes the first piece, not the whole string.</b> A file with many
        /// performer frames comes back as <c>"DAOKO×米津玄師; DAOKO×米津玄師; …"</c> - the
        /// same name repeated, semicolon-separated. That is far too long for a table cell
        /// and it is not what the row means: a row names its artist once.</para>
        ///
        /// <para>Both separators are honoured because the property store uses whichever
        /// suits the frame layout. A comma is only a separator when no semicolon is
        /// present AND the value does not look like a single name, so
        /// "Earth, Wind &amp; Fire" survives - the same rule the tag writer documents for
        /// its own field.</para>
        /// </summary>
        internal static string FirstArtist(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            // A value that looks like ONE band name is never split, whatever punctuation
            // it contains - checked first, because "Earth, Wind & Fire" contains a comma
            // and checking the semicolon branch first would look right and still fail it.
            char[] separators = LooksLikeOneName(raw)
                ? []
                : raw.Contains(';', StringComparison.Ordinal)
                    ? [';']
                    : raw.Contains(',', StringComparison.Ordinal)
                        ? [',']
                        : [];

            // No separator means no splitting AT ALL. Returning raw.Trim() instead of
            // calling Split is load-bearing: string.Split with an empty array falls back
            // to splitting on WHITESPACE, so "Earth, Wind & Fire" came back as
            // "Earth," - the branch was right and the call under it was not.
            if (separators.Length == 0)
            {
                return raw.Trim();
            }

            foreach (var piece in raw.Split(
                separators,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (piece.Length > 0)
                {
                    return piece;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// True when a comma-separated value is probably one name rather than a list.
        ///
        /// <para>"Earth, Wind &amp; Fire" is one band. The tell is the ampersand, or the
        /// word "and", on the other side of the comma - a real list would not need either
        /// to join its items.</para>
        /// </summary>
        private static bool LooksLikeOneName(string value) =>
            value.Contains("&", StringComparison.Ordinal)
            || value.Contains(" and ", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The album artist for a set of tracks: the value most of them carry.
        ///
        /// <para>Most, not first: one mistagged file should not rename the album, which is
        /// the rule the artist page already applies to genres. Ties break on the culture
        /// order so the same library reads the same way on every reload.</para>
        /// </summary>
        internal static string DominantAlbumArtist(IEnumerable<string?> values)
        {
            var counts = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);

            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                var trimmed = value.Trim();

                counts.TryGetValue(trimmed, out var seen);

                counts[trimmed] = ++seen;
            }

            return counts
                .OrderByDescending(p => p.Value)
                .ThenBy(p => p.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => p.Key)
                .FirstOrDefault() ?? string.Empty;
        }
    }
}
