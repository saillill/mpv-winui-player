using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Playlist
{
    /// <summary>Why a typed playlist name cannot be submitted.</summary>
    internal enum PlaylistNameIssue
    {
        None,
        Missing,
        Illegal,
        Taken,
    }

    /// <summary>
    /// The naming rules the anchored playlist form applies before a write, kept
    /// free of WinUI so the exact choices can be checked by the configuration
    /// suite. The on-disk rules still come from <see cref="NamedPlaylistFile"/>.
    /// </summary>
    internal static class PlaylistNamePolicy
    {
        public static PlaylistNameIssue Classify(
            string? candidate,
            string? originalName,
            IEnumerable<string> existingNames)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return PlaylistNameIssue.Missing;
            }

            if (!NamedPlaylistFile.IsValidName(candidate, out _))
            {
                return PlaylistNameIssue.Illegal;
            }

            var taken = existingNames.Any(name =>
                !(originalName is not null
                  && string.Equals(name, originalName, StringComparison.Ordinal))
                && string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase));

            return taken ? PlaylistNameIssue.Taken : PlaylistNameIssue.None;
        }

        public static string NextAvailableName(
            string baseName,
            IEnumerable<string> existingNames)
        {
            var taken = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
            var candidate = baseName;
            for (var suffix = 2; taken.Contains(candidate); suffix++)
            {
                candidate = $"{baseName} ({suffix})";
            }

            return candidate;
        }
    }
}
