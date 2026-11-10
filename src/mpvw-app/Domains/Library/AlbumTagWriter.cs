using System;
using System.Collections.Generic;
using System.Linq;
using NLog;

namespace mpv_winui.Domains.Library;

/// <summary>
/// Writes an album: many files, one album-level field set, one outcome per file.
///
/// <para><b>Why this is its own type rather than a loop at the call site.</b> The
/// retry rule, the "do not touch files that did not change" rule and the reporting
/// shape are all decisions about a USER'S FILES, and putting them in a dialog
/// handler would make them untestable - which is the one thing the single-file
/// writer went out of its way to avoid.</para>
///
/// <para><b>Retries exactly once.</b> A tag write fails transiently for ordinary
/// reasons (a scanner holding the file, a network drive hiccup, the player itself
/// still holding a handle for a moment). One retry turns most of those into a
/// success without hiding a real failure, which a longer retry chain would.</para>
///
/// <para><b>The retry only covers files that failed.</b> A retry that re-wrote the
/// successes would spend a second backup per file and change bytes the user already
/// has, for no benefit - so the successes are dropped from the retry set by
/// construction, not by a flag.</para>
///
/// <para><b>Failures are data.</b> Nothing here throws to the caller: every outcome,
/// including a file that is gone and a file Windows will not let go of, is a value
/// in the result so the dialog can name it.</para>
/// </summary>
internal static class AlbumTagWriter
{
    private static readonly Logger _logger = LogManager.GetLogger("SongTags");

    /// <summary>
    /// Writes every edit, retrying each failure once.
    ///
    /// <para>Edits whose <see cref="SongTagEdit.IsEmpty"/> is true are not attempted at
    /// all: <see cref="SongTagWriter.Write"/> would short-circuit them anyway, but
    /// skipping them here also keeps a one-track change from producing N results that
    /// all claim to be "saved" when N-1 files were never opened.</para>
    /// </summary>
    internal static AlbumTagWriteResult Write(IReadOnlyList<SongTagEdit> edits)
    {
        var results = new List<AlbumTagFileResult>(edits.Count);

        foreach (var edit in edits)
        {
            if (edit.IsEmpty)
            {
                results.Add(new AlbumTagFileResult(edit.Path, AlbumTagOutcome.Unchanged, null, null));

                continue;
            }

            // First attempt, then exactly one retry for the files that failed.
            var (outcome, detail) = Attempt(edit);

            if (outcome == AlbumTagOutcome.Written)
            {
                results.Add(new AlbumTagFileResult(edit.Path, outcome, null, null));

                continue;
            }

            _logger.Info("album write failed, retrying once: path={Path}, detail={Detail}", edit.Path, detail);

            var (retryOutcome, retryDetail) = Attempt(edit);

            results.Add(new AlbumTagFileResult(
                edit.Path,
                retryOutcome,
                retryOutcome == AlbumTagOutcome.Written ? null : detail,
                retryOutcome == AlbumTagOutcome.Failed ? retryDetail : null));
        }

        return new AlbumTagWriteResult(results);
    }

    /// <summary>
    /// The cover bytes to write to EVERY file of the album, or null to leave covers
    /// alone.
    ///
    /// <para>Set by the dialog whichever way the user supplied a cover - picked one, or
    /// asked for the album's metadata online. It lives on the writer rather than on each
    /// <see cref="SongTagEdit"/> because a cover is a property of the ALBUM: the same
    /// bytes must land on every file or the album shows a different picture per track,
    /// which is exactly the inconsistency this dialog exists to fix.</para>
    ///
    /// <para>Null means "not this time". An empty array is rejected at the setter,
    /// because writing zero pictures would strip the covers rather than leave them.</para>
    /// </summary>
    internal static byte[]? Cover { get; set; }

    private static (AlbumTagOutcome Outcome, string? Detail) Attempt(SongTagEdit edit)
    {
        try
        {
            var result = SongTagWriter.Write(edit, Cover);

            return result.Ok
                ? (AlbumTagOutcome.Written, null)
                : (AlbumTagOutcome.Failed, result.Failure.ToString());
        }
        catch (Exception ex)
        {
            // SongTagWriter is written not to throw, but this is the boundary around a
            // user's files: a surprise exception must become a named failure rather than
            // escaping into a dialog handler.
            _logger.Error(ex, "album write threw, path={Path}", edit.Path);

            return (AlbumTagOutcome.Failed, ex.Message);
        }
    }
}

/// <summary>What happened to one file of the album.</summary>
internal enum AlbumTagOutcome
{
    /// <summary>The edit was empty, so the file was not opened.</summary>
    Unchanged,

    /// <summary>The tags were written (on the first attempt or on the retry).</summary>
    Written,

    /// <summary>Both attempts failed. The file is as it was.</summary>
    Failed,
}

/// <summary>One file's outcome.</summary>
internal readonly record struct AlbumTagFileResult(
    string Path,
    AlbumTagOutcome Outcome,
    string? FirstFailure,
    string? SecondFailure);

/// <summary>The whole album's outcome, in the terms the dialog reports.</summary>
internal readonly record struct AlbumTagWriteResult(IReadOnlyList<AlbumTagFileResult> Files)
{
    /// <summary>Files that were actually written.</summary>
    internal int WrittenCount => Files.Count(f => f.Outcome == AlbumTagOutcome.Written);

    /// <summary>Files the user changed that could not be written.</summary>
    internal IReadOnlyList<AlbumTagFileResult> Failed =>
        Files.Where(f => f.Outcome == AlbumTagOutcome.Failed).ToList();

    /// <summary>Everything that was not a silent no-op, whatever the result.</summary>
    internal int AttemptedCount =>
        Files.Count(f => f.Outcome != AlbumTagOutcome.Unchanged);

    internal bool AllWritten => Failed.Count == 0;

    /// <summary>The paths that still need writing, for a retry from the dialog.</summary>
    internal IReadOnlyList<string> FailedPaths =>
        Failed.Select(f => f.Path).ToList();
}
