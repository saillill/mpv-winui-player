using System;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>
/// Which line of a sheet is on air at a given second.
/// </summary>
internal static class LyricIndex
{
    /// <summary>
    /// The index of the last entry at or before <paramref name="position"/>, or
    /// -1 before the first one.
    /// </summary>
    /// <remarks>
    /// Binary search rather than a scan. The scan was correct but it ran on
    /// every position tick, which is about ten times a second on this page,
    /// and it walked the whole sheet to do it. The sheet is sorted by
    /// construction - the parser emits timestamps in file order and
    /// translations share their parent's timestamp - so the answer is a
    /// boundary, and boundaries are what a search is for.
    ///
    /// Ties matter: a translated pair carries the same timestamp twice, and the
    /// second row is the one the page scrolls to, so this returns the LAST
    /// entry that is still at or before the position.
    /// </remarks>
    internal static int FindLastAtOrBefore(ReadOnlySpan<double> seconds, double position)
    {
        if (seconds.Length == 0)
        {
            return -1;
        }

        var low = 0;
        var high = seconds.Length - 1;
        var found = -1;

        while (low <= high)
        {
            var mid = low + ((high - low) / 2);

            if (seconds[mid] <= position)
            {
                found = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return found;
    }
}
