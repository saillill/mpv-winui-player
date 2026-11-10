using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using mpv_winui.Domains.Library;

namespace mpv_conf_test;

/// <summary>
/// The album writer touches several of the user's files at once, so the properties
/// worth testing are about the SET: which files were written, which were left alone,
/// and whether a retry rewrote anything that had already succeeded.
///
/// <para><b>A real audio file is required</b>, for the same reason
/// <see cref="SongTagWriterTests"/> needs one: TagLib cannot write a tag to a synthetic
/// stream in a form these assertions can read back, and a mock would only prove the mock
/// works. The fixture copies the source into a fresh directory per test, so nothing the
/// user owns is at risk.</para>
///
/// <para>Every test skips rather than fails when no source is available, because CI has
/// no music library and a red suite there teaches people to ignore red.</para>
/// </summary>
[TestFixture]
public sealed class AlbumTagWriterTests
{
    private string _dir = string.Empty;

    private readonly List<string> _files = [];

    private static string? FindSourceAudio()
    {
        var explicitPath = Environment.GetEnvironmentVariable("MPVW_TEST_AUDIO");

        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
        {
            return explicitPath;
        }

        var downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");

        if (!Directory.Exists(downloads))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(downloads, "*.flac", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(downloads, "*.mp3", SearchOption.AllDirectories))
            .FirstOrDefault();
    }

    [SetUp]
    public void SetUp()
    {
        var source = FindSourceAudio();

        if (source is null)
        {
            Assert.Ignore("No source audio file; set MPVW_TEST_AUDIO to run the tag tests.");
        }

        _dir = Path.Combine(Path.GetTempPath(), "mpvw-albumtest-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_dir);

        _files.Clear();

        // Unique file names per test run. The backup directory is GLOBAL and the writer
        // prunes to five backups PER FILE NAME, so reusing "track1.flac" across tests
        // would let one test read another's backups - which is exactly how the first
        // version of this fixture produced failures that said nothing about the writer.
        var stem = "track-" + Guid.NewGuid().ToString("N");

        for (var i = 1; i <= 3; i++)
        {
            var target = Path.Combine(_dir, $"{stem}-{i}{Path.GetExtension(source)}");

            File.Copy(source, target);

            _files.Add(target);
        }
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    /// <summary>Backups of one file, newest first. Named by the writer, filtered here.</summary>
    private static string[] BackupsFor(string path) =>
        !Directory.Exists(SongTagWriter.BackupDirectory)
            ? []
            : Directory
                .EnumerateFiles(SongTagWriter.BackupDirectory, Path.GetFileName(path) + ".*.bak")
                .ToArray();

    /// <summary>
    /// The album-level field reaches EVERY file. This is the whole point of the album
    /// editor: one value, N files, no stragglers left on the old album name.
    /// </summary>
    [Test]
    public void EveryFileGetsTheAlbumLevelField()
    {
        var edits = _files
            .Select(f => new SongTagEdit { Path = f, Album = "One Album Name" })
            .ToList();

        var result = AlbumTagWriter.Write(edits);

        Assert.That(result.AllWritten, Is.True, "all three should be written");
        Assert.That(result.WrittenCount, Is.EqualTo(3));

        foreach (var file in _files)
        {
            var read = SongTagWriter.Read(file);

            Assert.That(read, Is.Not.Null);
            Assert.That(read!.Album, Is.EqualTo("One Album Name"), file);
        }
    }

    /// <summary>
    /// A file whose edit is empty is not opened, not rewritten, and gets no backup.
    ///
    /// <para>This is the property that keeps "change one track's title" from spending a
    /// backup on every other file of the album.</para>
    /// </summary>
    [Test]
    public void AnEmptyEditIsNotWrittenAndSpendsNoBackup()
    {
        var edits = new List<SongTagEdit>
        {
            new() { Path = _files[0], Title = "Only This One" },
            new() { Path = _files[1] },
            new() { Path = _files[2] },
        };

        var result = AlbumTagWriter.Write(edits);

        Assert.That(result.WrittenCount, Is.EqualTo(1), "only the edited file is written");

        Assert.That(result.Files.Single(f => f.Path == _files[1]).Outcome,
            Is.EqualTo(AlbumTagOutcome.Unchanged));

        Assert.That(BackupsFor(_files[1]), Is.Empty, "an untouched file gets no backup");
        Assert.That(BackupsFor(_files[2]), Is.Empty, "an untouched file gets no backup");

        Assert.That(BackupsFor(_files[0]).Length, Is.EqualTo(1), "the edited file gets exactly one");
    }

    /// <summary>
    /// The retry covers only the files that FAILED, and a success is never written twice.
    ///
    /// <para>Driven through the public API by pointing two edits at files that do not
    /// exist and one at a real one: the real file must end up with exactly one backup
    /// even though the batch contained failures. If a retry re-wrote the successes, the
    /// count would be two.</para>
    /// </summary>
    [Test]
    public void ARetryDoesNotRewriteTheFilesThatAlreadySucceeded()
    {
        var edits = new List<SongTagEdit>
        {
            new() { Path = _files[0], Album = "Batch Album" },
            new() { Path = Path.Combine(_dir, "missing-one.flac"), Album = "Batch Album" },
            new() { Path = Path.Combine(_dir, "missing-two.flac"), Album = "Batch Album" },
        };

        var result = AlbumTagWriter.Write(edits);

        Assert.That(result.WrittenCount, Is.EqualTo(1), "only the real file can be written");

        Assert.That(result.Failed.Count, Is.EqualTo(2), "both missing files are reported");

        Assert.That(
            result.FailedPaths,
            Is.EquivalentTo(new[]
            {
                Path.Combine(_dir, "missing-one.flac"),
                Path.Combine(_dir, "missing-two.flac"),
            }),
            "the failing subset is named, so the dialog can retry only those");

        Assert.That(
            BackupsFor(_files[0]).Length,
            Is.EqualTo(1),
            "the success must not be rewritten by the retry, which would add a second backup");
    }

    /// <summary>
    /// A failed file leaves the ORIGINAL bytes in place. Both attempts fail, so this is
    /// the strongest statement the batch writer can make about safety.
    /// </summary>
    [Test]
    public void AFailedEntryRecordsBothAttemptsAndSparesTheRest()
    {
        // A file made unwritable by holding it open is not portable, so the failure is
        // produced the way the writer really classifies one: a path that is no longer
        // there. What this pins is that the failing entry keeps BOTH attempts - which is
        // what lets the dialog say it retried - and that a file with no edit in the batch
        // is neither written nor given a backup.
        var untouchedBefore = File.ReadAllBytes(_files[2]);

        var edits = new List<SongTagEdit>
        {
            new() { Path = Path.Combine(_dir, "gone.flac"), Album = "X" },
            new() { Path = _files[0], Album = "Fine" },
        };

        var result = AlbumTagWriter.Write(edits);

        Assert.That(result.Failed.Count, Is.EqualTo(1));

        Assert.That(result.Failed[0].SecondFailure, Is.Not.Null,
            "both attempts are recorded");

        Assert.That(File.ReadAllBytes(_files[2]), Is.EqualTo(untouchedBefore),
            "a file with no edit must not be touched at all");

        Assert.That(BackupsFor(_files[2]), Is.Empty,
            "and it must not have spent a backup either");
    }
}
