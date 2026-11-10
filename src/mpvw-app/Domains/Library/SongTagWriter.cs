using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NLog;
using TagLib;
using IoFile = System.IO.File;

namespace mpv_winui.Domains.Library;

/// <summary>
/// Reads and writes the tags of one audio file.
///
/// <para><b>This is the only code in the app that modifies a user's files.</b>
/// Everything about it is arranged around one rule: a failure must leave the file
/// exactly as it was. Two mechanisms do that, and both are load-bearing.</para>
///
/// <para><b>1. Back up first.</b> The original bytes are copied to
/// <c>%LOCALAPPDATA%\mpv-winui\tag-backup\</c> before anything is written, named
/// after the original file plus a timestamp. The backup is the recovery path for a
/// bug in the writer, and it is kept even when the write succeeds - a mis-tagged
/// album is discovered days later, and a rollback that only exists while the
/// process is alive is not a rollback.</para>
///
/// <para><b>2. Write beside, then swap.</b> TagLib writes to a temporary copy in
/// the same directory (same volume, so the swap is a real rename), and only a
/// completed write replaces the original. A crash or a full disk mid-write leaves
/// the original untouched and at most a stray .tmp file.</para>
///
/// <para><b>Why the same directory for the temp.</b> <see cref="IoFile.Replace(string, string, string)"/>
/// and <see cref="IoFile.Move(string, string, bool)"/> are both atomic only within one
/// volume. A temp under %TEMP% would be a copy back, which is the non-atomic
/// window this design exists to close.</para>
///
/// <para><b>Not async.</b> TagLib's API is synchronous and file-sized, and the caller
/// already runs this off the UI thread through the page's existing fire-and-forget
/// path. Making it async would only add a thread hop around blocking calls.</para>
/// </summary>
internal static class SongTagWriter
{
    private static readonly Logger _logger = LogManager.GetLogger("SongTags");

    /// <summary>How many backups of one file are kept. The oldest are pruned.</summary>
    private const int KeepBackupsPerFile = 5;

    /// <summary>
    /// Reads a file's current tags, for the dialog to fill itself from.
    ///
    /// Returns null when the file cannot be read as audio: the dialog then shows
    /// empty fields and refuses to save, which is honest - writing tags to something
    /// TagLib cannot parse would be a guess.
    /// </summary>
    internal static SongTagEdit? Read(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);

            var tag = file.Tag;

            return new SongTagEdit
            {
                Path = path,
                Title = tag.Title ?? string.Empty,
                Artist = JoinPerformers(tag),
                Album = tag.Album ?? string.Empty,
                AlbumArtist = tag.FirstAlbumArtist ?? string.Empty,
                Genre = tag.FirstGenre ?? string.Empty,
                Year = tag.Year > 0 ? (int)tag.Year : null,
                Track = tag.Track > 0 ? (int)tag.Track : null,
            };
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Cannot read tags, path={Path}", path);

            return null;
        }
    }

    /// <summary>
    /// Applies an edit to one file.
    ///
    /// <para>Only the fields the caller set are written (see <see cref="SongTagEdit"/>:
    /// null means "leave it"). Returns a result rather than throwing, because every
    /// failure here is something the dialog has to SHOW - "the file is gone" and
    /// "the write failed" need different sentences.</para>
    /// </summary>
    internal static SongTagWriteResult Write(SongTagEdit edit) => Write(edit, cover: null);

    /// <summary>
    /// Applies an edit and, when <paramref name="cover"/> is given, replaces the file's
    /// embedded picture with it.
    ///
    /// <para>The cover is a separate argument rather than a field on
    /// <see cref="SongTagEdit"/> because it is the ALBUM's property, not the track's:
    /// one set of bytes has to reach every file, and hanging it off a per-track edit
    /// would invite a caller to give different pictures to different tracks.</para>
    ///
    /// <para>A null cover leaves whatever picture is already there. That is deliberate:
    /// an ordinary title edit must not silently strip an album's artwork.</para>
    /// </summary>
    internal static SongTagWriteResult Write(SongTagEdit edit, byte[]? cover)
    {
        if (edit.IsEmpty && cover is null)
        {
            // Nothing changed: do not touch the file, and do not spend a backup on it.
            return SongTagWriteResult.Saved(backupPath: null);
        }

        if (!System.IO.File.Exists(edit.Path))
        {
            return SongTagWriteResult.Failed(SongTagFailure.MissingFile);
        }

        var backup = string.Empty;

        var temp = string.Empty;

        try
        {
            backup = CreateBackup(edit.Path);

            // Same directory as the original, so the swap below stays on one volume.
            // Same directory as the original, so the swap below stays on one volume -
            // and the ORIGINAL EXTENSION, because TagLib picks its container reader from
            // the extension and refuses anything it does not recognise. Measured: a temp
            // named ".mpvw-<guid>.tmp" made every write fail with "(taglib/tmp)" - correct
            // of TagLib, and invisible until a real file was actually written.
            temp = Path.Combine(
                Path.GetDirectoryName(edit.Path) ?? string.Empty,
                $".mpvw-{Guid.NewGuid():N}{Path.GetExtension(edit.Path)}");

            System.IO.File.Copy(edit.Path, temp, overwrite: true);

            ApplyTo(temp, edit, cover);

            ReplaceWith(temp, edit.Path);

            // The temp is gone once the swap succeeds; clearing the name keeps the
            // cleanup handler below from reporting a file that is not there.
            temp = string.Empty;

            PruneBackups(edit.Path);

            _logger.Info("Tags written, path={Path}, backup={Backup}", edit.Path, backup);

            return SongTagWriteResult.Saved(backup);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error(ex, "Tags not written (access denied), path={Path}", edit.Path);

            CleanupTemp(temp);

            return SongTagWriteResult.Failed(SongTagFailure.AccessDenied);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Tags not written, path={Path}", edit.Path);

            CleanupTemp(temp);

            return SongTagWriteResult.Failed(SongTagFailure.WriteFailed, ex.Message);
        }
    }

    /// <summary>The backup directory, created on demand.</summary>
    internal static string BackupDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "mpv-winui",
        "tag-backup");

    /// <summary>
    /// Copies the original beside the backup store.
    ///
    /// A failed BACKUP is a failed write: without it there is no recovery path, so
    /// the exception is left to propagate and the caller reports a failure instead of
    /// going on to modify a file it cannot restore.
    /// </summary>
    private static string CreateBackup(string path)
    {
        Directory.CreateDirectory(BackupDirectory);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        var name = $"{Path.GetFileName(path)}.{stamp}.bak";

        var target = Path.Combine(BackupDirectory, name);

        // Two edits inside one second must not overwrite each other.
        for (var n = 2; System.IO.File.Exists(target); n++)
        {
            target = Path.Combine(BackupDirectory, $"{Path.GetFileName(path)}.{stamp}-{n}.bak");
        }

        System.IO.File.Copy(path, target, overwrite: false);

        return target;
    }

    private static void ApplyTo(string filePath, SongTagEdit edit, byte[]? cover)
    {
        using var file = TagLib.File.Create(filePath);

        var tag = file.Tag;

        // Null is "leave it". Empty string is a real value: the user cleared the field.
        if (edit.Title is { } title)
        {
            tag.Title = title;
        }

        if (edit.Artist is { } artist)
        {
            tag.Performers = SplitPerformers(artist);
        }

        if (edit.Album is { } album)
        {
            tag.Album = album;
        }

        if (edit.AlbumArtist is { } albumArtist)
        {
            tag.AlbumArtists = string.IsNullOrWhiteSpace(albumArtist)
                ? Array.Empty<string>()
                : [albumArtist];
        }

        if (edit.Genre is { } genre)
        {
            tag.Genres = string.IsNullOrWhiteSpace(genre) ? Array.Empty<string>() : [genre];
        }

        if (edit.Year is { } year)
        {
            tag.Year = year > 0 ? (uint)year : 0;
        }

        if (edit.Track is { } track)
        {
            tag.Track = track is { } t && t > 0 ? (uint)t : 0u;
        }

        if (cover is { Length: > 0 })
        {
            // ONE picture, replacing any existing ones. TagLib would happily append, and
            // an album with two covers shows whichever the reader picks - so the old
            // pictures are cleared rather than added to.
            tag.Pictures =
            [
                new TagLib.Picture(new TagLib.ByteVector(cover))
                {
                    Type = TagLib.PictureType.FrontCover,
                    MimeType = SniffImageMime(cover),
                },
            ];
        }

        file.Save();
    }

    /// <summary>
    /// Puts the finished temp file in place of the original.
    ///
    /// <see cref="IoFile.Replace(string, string, string)"/> carries the original's ACLs
    /// and timestamps, which a delete-plus-move does not - so a file that was
    /// read-only for the user would come back writable. It also gives the backup-in-
    /// place file that IoFile.Move cannot, which is why it is preferred here and why the
    /// move is only the fallback for the one case it cannot handle: a destination on a
    /// different volume, which cannot happen with a same-directory temp but is cheap
    /// to guard.
    /// </summary>
    private static void ReplaceWith(string temp, string path)
    {
        try
        {
            IoFile.Replace(temp, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        catch (IOException)
        {
            IoFile.Move(temp, path, overwrite: true);
        }
    }

    private static void CleanupTemp(string temp)
    {
        if (string.IsNullOrEmpty(temp))
        {
            return;
        }

        try
        {
            if (System.IO.File.Exists(temp))
            {
                System.IO.File.Delete(temp);
            }
        }
        catch (Exception ex)
        {
            // Leaving a .tmp behind is untidy, not dangerous - and it must never turn
            // a reported write failure into a crash.
            _logger.Warn(ex, "Could not remove temp file {Temp}", temp);
        }
    }

    /// <summary>Keeps the newest <see cref="KeepBackupsPerFile"/> backups of one file.</summary>
    private static void PruneBackups(string path)
    {
        try
        {
            var stem = Path.GetFileName(path) + ".";

            var stale = Directory
                .EnumerateFiles(BackupDirectory, stem + "*.bak")
                .OrderByDescending(static f => f, StringComparer.Ordinal)
                .Skip(KeepBackupsPerFile)
                .ToList();

            foreach (var file in stale)
            {
                System.IO.File.Delete(file);
            }
        }
        catch (Exception ex)
        {
            // Pruning is housekeeping. A full backup directory is a nuisance; failing
            // the save over it would be a lie about whether the tags were written.
            _logger.Warn(ex, "Could not prune backups for {Path}", path);
        }
    }

    /// <summary>
    /// The first embedded picture found in the given files, as raw bytes, or null.
    ///
    /// <para>Read from the FIRST file that has one rather than from track 1: a rip whose
    /// first file lost its artwork but whose others did not is common, and refusing the
    /// album's cover over it would be wrong.</para>
    /// </summary>
    internal static byte[]? ReadCover(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                using var file = TagLib.File.Create(path);

                var picture = file.Tag.Pictures.FirstOrDefault();

                if (picture is { Data.Count: > 0 })
                {
                    return picture.Data.Data;
                }
            }
            catch (Exception ex)
            {
                // One unreadable file must not deny the album its cover; the next one may
                // have the same picture anyway.
                _logger.Warn(ex, "Cannot read cover, path={Path}", path);
            }
        }

        return null;
    }

    /// <summary>
    /// The MIME type for a picture, decided from its first bytes.
    ///
    /// <para>Not from the file's extension: the user picked the image, and a PNG saved
    /// with a .jpg name would then be labelled as a JPEG - which some players trust over
    /// the bytes and fail to render.</para>
    /// </summary>
    private static string SniffImageMime(byte[] bytes) =>
        bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            ? "image/png"
            : bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF
                ? "image/jpeg"
                : "image/jpeg";

    private static string JoinPerformers(Tag tag) =>
        string.Join(" / ", tag.Performers.Where(static p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>
    /// Splits the dialog's one field back into TagLib's per-performer list.
    ///
    /// The same " / " the reader joins with, so a value round-trips unchanged. A
    /// comma is deliberately NOT a separator: "Earth, Wind & Fire" is one artist.
    /// </summary>
    private static string[] SplitPerformers(string value) =>
        value.Contains(" / ", StringComparison.Ordinal)
            ? value.Split(" / ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : string.IsNullOrWhiteSpace(value) ? [] : [value.Trim()];
}

/// <summary>Why a write did not happen, in the terms the dialog reports.</summary>
internal enum SongTagFailure
{
    /// <summary>The file is no longer where the library said it was.</summary>
    MissingFile,

    /// <summary>The file exists but the process may not write it.</summary>
    AccessDenied,

    /// <summary>Anything else - tag parsing, a full disk, a locked file.</summary>
    WriteFailed,
}

/// <summary>The outcome of one write, with the backup path when there is one.</summary>
internal readonly record struct SongTagWriteResult(
    bool Ok,
    SongTagFailure Failure,
    string? BackupPath,
    string? Detail)
{
    internal static SongTagWriteResult Saved(string? backupPath) =>
        new(true, default, backupPath, null);

    internal static SongTagWriteResult Failed(SongTagFailure failure, string? detail = null) =>
        new(false, failure, null, detail);
}
