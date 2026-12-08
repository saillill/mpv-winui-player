using System;
using System.Collections.Generic;
using System.IO;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Work out whether a path the user picked denotes a Blu-ray disc, and if so
/// which directory the disc starts at.
///
/// <para>Why this exists at all: libmpv already recognises a disc root and a
/// <c>BDMV</c> subdirectory handed to it as an ordinary path, but it does NOT
/// recognise <c>BDMV\index.bdmv</c> — that one fails with "unrecognized file
/// format". A parent folder that merely contains a disc folder is worse: the
/// directory demuxer turns it into a playlist of the files inside, so each
/// <c>.m2ts</c> becomes its own playlist entry. Both are things a person can
/// reasonably pick, and both have to be routed to the disc opener instead.</para>
///
/// <para>The decision is made from the file system, not from the spelling of
/// the path: a directory is a disc root when <c>BDMV\index.bdmv</c> exists under
/// it, and <c>BDMV</c> is matched case-insensitively because a disc copied from
/// another OS can carry any casing. Nothing here guesses from extensions.</para>
/// </summary>
public static class BluRayDisc
{
    /// <summary>The file whose presence defines a Blu-ray disc root.</summary>
    public const string IndexFileName = "index.bdmv";

    /// <summary>The directory that holds it.</summary>
    public const string StreamDirectoryName = "BDMV";

    /// <summary>
    /// The URL the disc is opened with: the longest title.
    ///
    /// <para><c>bd://</c> alone resolves to the same title on the installed core,
    /// but saying "longest" states the intent instead of relying on a default.
    /// It is also what makes an explicit title selection expressible at all,
    /// because the title then rides on the per-file option list rather than on
    /// the URL.</para>
    /// </summary>
    public const string LongestTitleUrl = "bd://longest";

    /// <summary>
    /// The argv for <c>mpv_command</c> that opens one disc, main title by
    /// default.
    ///
    /// <para><b>Why the device is a per-file option and not a property write.</b>
    /// <c>bluray-device</c> set as a property belongs to the player, not to the
    /// disc: it survives the file ending, so the next file is loaded while the
    /// previous disc's device is still set. Measured on the installed core, a
    /// second disc opened that way fails with "unrecognized file format". As a
    /// per-file option it is restored when the file ends, which is exactly the
    /// lifetime wanted.</para>
    ///
    /// <para><b>Why the value is always quoted.</b> The option list is
    /// comma-separated, so a disc path containing a comma is cut at it —
    /// measured, and it is the difference between playing and "couldn't open
    /// Blu-ray device". mpv honours double quotes here for both a plain path and
    /// one with a comma.</para>
    ///
    /// <para><b>Why the title is an option and not <c>set edition</c>.</b>
    /// Writing that property was measured to select the title inside libbluray
    /// without reloading it - duration, chapters and picture all stayed on the
    /// old title - and to leave a sticky title number that makes the NEXT disc
    /// fail if it has fewer titles. A per-file option has neither problem.</para>
    /// </summary>
    /// <param name="device">A disc root directory, a <c>BDMV</c> directory, or an image file.</param>
    /// <param name="edition">0-based title index, or null/negative for "let mpv choose".</param>
    public static IReadOnlyList<string> LoadFileArguments(string device, int? edition = null)
    {
        var options = "bluray-device=\"" + (device ?? string.Empty) + "\"";

        if (edition is int index && index >= 0)
        {
            options += ",edition=" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // osd-auto: mpv's own on-screen message for a disc that cannot be read,
        // which is the only place the actual libbluray complaint surfaces.
        // replace+play with index -1 is the documented way to pass per-file
        // options (the index argument must be present since mpv 0.38).
        return ["osd-auto", "loadfile", LongestTitleUrl, "replace+play", "-1", options];
    }

    /// <summary>
    /// How a path turned out to denote (or not denote) a disc.
    /// </summary>
    public enum PathKind
    {
        /// <summary>Not a disc: a file, or a directory with no disc structure.</summary>
        NotDisc,

        /// <summary>A disc root or a directory inside one; <c>DiscRoot</c> is set.</summary>
        DiscRoot,

        /// <summary>The file <c>BDMV\index.bdmv</c> itself; <c>DiscRoot</c> is its disc root.</summary>
        IndexFile,
    }

    /// <summary>
    /// Classifies one path.
    ///
    /// <para>Accepted shapes, all resolving to the same root:</para>
    /// <list type="bullet">
    /// <item>the disc root itself — a directory containing <c>BDMV\index.bdmv</c></item>
    /// <item>the <c>BDMV</c> directory inside it</item>
    /// <item><c>BDMV\index.bdmv</c></item>
    /// <item>a directory that contains exactly this one disc folder, one level
    /// down — the "I picked the parent folder" case. A directory holding two or
    /// more discs is NOT guessed at; there is no correct answer and picking one
    /// would play the wrong film.</item>
    /// </list>
    /// </summary>
    /// <param name="path">A file or directory path, as the picker or the drop gave it.</param>
    /// <param name="discRoot">The disc root when the result is not <see cref="PathKind.NotDisc"/>.</param>
    public static PathKind Classify(string? path, out string? discRoot)
    {
        discRoot = null;
        if (string.IsNullOrWhiteSpace(path))
            return PathKind.NotDisc;

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return PathKind.NotDisc;
        }

        // A path with a trailing separator names a directory; Path.GetFullPath
        // keeps the separator, and Directory.Exists does not care, but
        // Path.GetDirectoryName does. Trimming it here keeps the shapes below
        // ("is this the BDMV directory", "is this the index file") unambiguous.
        full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Length == 0)
            return PathKind.NotDisc;

        if (File.Exists(full))
        {
            // Only the one file: index.bdmv. Its disc root is two levels up.
            if (!string.Equals(Path.GetFileName(full), IndexFileName, StringComparison.OrdinalIgnoreCase))
                return PathKind.NotDisc;

            var bdmv = Path.GetDirectoryName(full);
            if (bdmv is null || !string.Equals(Path.GetFileName(bdmv), StreamDirectoryName, StringComparison.OrdinalIgnoreCase))
                return PathKind.NotDisc;

            var root = Path.GetDirectoryName(bdmv);
            if (root is null || !HasDiscStructure(root))
                return PathKind.NotDisc;

            discRoot = root;
            return PathKind.IndexFile;
        }

        if (!Directory.Exists(full))
            return PathKind.NotDisc;

        // The disc root.
        if (HasDiscStructure(full))
        {
            // A directory that both holds a disc and is named BDMV belongs to the
            // disc one level up: the disc root is what has to be opened, because
            // opening the BDMV directory works too but then the folder name the
            // user picked is what history and the title bar would show.
            if (string.Equals(Path.GetFileName(full), StreamDirectoryName, StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(full);
                if (parent is not null && HasDiscStructure(parent))
                {
                    discRoot = parent;
                    return PathKind.DiscRoot;
                }
            }

            discRoot = full;
            return PathKind.DiscRoot;
        }

        // The BDMV directory of a disc.
        if (string.Equals(Path.GetFileName(full), StreamDirectoryName, StringComparison.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(full);
            if (parent is not null && HasDiscStructure(parent))
            {
                discRoot = parent;
                return PathKind.DiscRoot;
            }
        }

        // A folder that contains exactly one disc folder.
        var only = SingleDiscChild(full);
        if (only is not null)
        {
            discRoot = only;
            return PathKind.DiscRoot;
        }

        return PathKind.NotDisc;
    }

    /// <summary>
    /// True when <paramref name="directory"/> holds <c>BDMV\index.bdmv</c>,
    /// matched without regard to case.
    /// </summary>
    public static bool HasDiscStructure(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return false;

        var bdmv = FindChildDirectory(directory, StreamDirectoryName);
        if (bdmv is null)
            return false;

        var index = Path.Combine(bdmv, IndexFileName);
        return File.Exists(index) || FindChildFile(bdmv, IndexFileName) is not null;
    }

    /// <summary>
    /// The single disc folder that is the ONLY thing directly inside
    /// <paramref name="directory"/>, or null.
    ///
    /// <para>The "I picked the folder above the disc" case is accepted only when
    /// there is nothing else there. A folder holding one disc plus a pile of
    /// loose video files is a media folder that happens to contain a disc, and
    /// opening it as a disc would silently hide every other file in it - so that
    /// shape keeps the ordinary folder behaviour.</para>
    /// </summary>
    private static string? SingleDiscChild(string directory)
    {
        string? found = null;
        try
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(directory))
            {
                if (!Directory.Exists(child) || !HasDiscStructure(child))
                    return null;   // a file, or a non-disc folder: not a disc payload

                if (found is not null)
                    return null;   // two discs: refusing beats picking one

                found = child;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return found;
    }

    private static string? FindChildDirectory(string parent, string name)
    {
        try
        {
            foreach (var child in Directory.EnumerateDirectories(parent))
            {
                if (string.Equals(Path.GetFileName(child), name, StringComparison.OrdinalIgnoreCase))
                    return child;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    private static string? FindChildFile(string parent, string name)
    {
        try
        {
            foreach (var child in Directory.EnumerateFiles(parent))
            {
                if (string.Equals(Path.GetFileName(child), name, StringComparison.OrdinalIgnoreCase))
                    return child;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }
}
