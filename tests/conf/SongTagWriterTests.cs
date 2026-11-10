using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using mpv_winui.Domains.Library;

namespace mpv_conf_test;

/// <summary>
/// The tag writer is the only code in this app that modifies a user's files, so its
/// guarantees are tested against a real audio file rather than a mock.
///
/// <para><b>These tests exist to fail loudly when a safety property is lost.</b> Each
/// one names the property it protects, because "the write returned true" is not the
/// thing worth asserting - "the original bytes still exist somewhere" is.</para>
///
/// <para><b>A real file is required.</b> TagLib has no way to write a tag to a
/// synthetic stream in a form this asserts on, and a mock would only prove the mock
/// works. The fixture copies a source file once per test into a temp directory, so a
/// broken test cannot damage anything the user owns.</para>
/// </summary>
[TestFixture]
public sealed class SongTagWriterTests
{
    private string _dir = string.Empty;

    private string _file = string.Empty;

    /// <summary>
    /// The source audio file. Found from the environment so the suite is portable;
    /// the tests SKIP rather than fail when there is none, because CI has no music
    /// library and a red suite there would teach people to ignore it.
    /// </summary>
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

        _dir = Path.Combine(Path.GetTempPath(), "mpvw-tagtest-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_dir);

        _file = Path.Combine(_dir, "song" + Path.GetExtension(source));

        File.Copy(source, _file);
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

    /// <summary>
    /// The property everything else rests on: a backup of the ORIGINAL bytes exists
    /// after a successful write.
    ///
    /// <para>The check is byte-for-byte against a copy taken before the write, not
    /// "a file appeared in the backup directory" - a backup of the already-modified
    /// file would satisfy that and be worthless.</para>
    /// </summary>
    [Test]
    public void WriteKeepsTheOriginalBytesInABackup()
    {
        var before = File.ReadAllBytes(_file);

        var tags = SongTagWriter.Read(_file);

        Assert.That(tags, Is.Not.Null, "the fixture file must be readable");

        var edit = new SongTagEdit { Path = _file, Album = "Backup Probe Album" };

        var result = SongTagWriter.Write(edit);

        Assert.That(result.Ok, Is.True, "write should succeed; detail=" + result.Detail);

        Assert.That(result.BackupPath, Is.Not.Null.And.Not.Empty);

        Assert.That(File.Exists(result.BackupPath), Is.True, "the backup must be on disk");

        var backup = File.ReadAllBytes(result.BackupPath!);

        Assert.That(backup.Length, Is.EqualTo(before.Length));

        Assert.That(backup, Is.EqualTo(before), "the backup must be the ORIGINAL bytes");
    }

    /// <summary>The edit lands in the file, and reads back.</summary>
    [Test]
    public void WriteChangesTheFieldItWasGiven()
    {
        var result = SongTagWriter.Write(new SongTagEdit
        {
            Path = _file,
            Album = "Phase Three Album",
            Genre = "Test Genre",
        });

        Assert.That(result.Ok, Is.True, "detail=" + result.Detail);

        var after = SongTagWriter.Read(_file);

        Assert.That(after, Is.Not.Null);

        Assert.That(after!.Album, Is.EqualTo("Phase Three Album"));

        Assert.That(after.Genre, Is.EqualTo("Test Genre"));
    }

    /// <summary>
    /// A field left null is NOT touched.
    ///
    /// This is the property that keeps "save the dialog" from clobbering tags the user
    /// never looked at, and it is the one a naive implementation gets wrong by writing
    /// every field from the form.
    /// </summary>
    [Test]
    public void NullFieldsAreLeftAlone()
    {
        var first = SongTagWriter.Write(new SongTagEdit
        {
            Path = _file,
            Title = "Keep Me",
            Album = "Keep Album",
        });

        Assert.That(first.Ok, Is.True);

        // Title null: only the album is being changed.
        var second = SongTagWriter.Write(new SongTagEdit
        {
            Path = _file,
            Album = "Only The Album",
        });

        Assert.That(second.Ok, Is.True);

        var after = SongTagWriter.Read(_file);

        Assert.That(after!.Title, Is.EqualTo("Keep Me"), "an untouched title must survive");

        Assert.That(after.Album, Is.EqualTo("Only The Album"));
    }

    /// <summary>
    /// An empty edit does not touch the file at all - not even a backup.
    ///
    /// <para>Saving a dialog with nothing changed is an ordinary thing to do, and
    /// spending a copy of a 100 MB file on it would make the backup store useless
    /// within a week.</para>
    /// </summary>
    [Test]
    public void EmptyEditWritesNothing()
    {
        var before = File.ReadAllBytes(_file);

        var result = SongTagWriter.Write(new SongTagEdit { Path = _file });

        Assert.That(result.Ok, Is.True, "detail=" + result.Detail);

        Assert.That(result.BackupPath, Is.Null, "no backup for a no-op");

        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(before));
    }

    /// <summary>A missing file is reported as such, not as a generic failure.</summary>
    [Test]
    public void MissingFileIsReportedAsMissing()
    {
        var edit = new SongTagEdit { Path = Path.Combine(_dir, "nope.flac"), Album = "x" };

        var result = SongTagWriter.Write(edit);

        Assert.That(result.Ok, Is.False);

        Assert.That(result.Failure, Is.EqualTo(SongTagFailure.MissingFile));
    }

    /// <summary>
    /// The temp file the writer creates beside the original is gone afterwards.
    ///
    /// <para>A stranded .mpvw-*.tmp in the user's music folder would be scanned by the
    /// library on the next launch and shown as a broken card, so the cleanup is part of
    /// the contract rather than housekeeping.</para>
    /// </summary>
    [Test]
    public void NoTempFileIsLeftBehind()
    {
        var result = SongTagWriter.Write(new SongTagEdit { Path = _file, Album = "Temp Probe" });

        Assert.That(result.Ok, Is.True, "detail=" + result.Detail);

        var leftovers = Directory.GetFiles(_dir, ".mpvw-*");

        Assert.That(leftovers, Is.Empty, "the temporary file must be gone");
    }

    /// <summary>
    /// Reading a non-audio file returns null rather than throwing, which is what lets
    /// the dialog refuse to edit instead of crashing the page.
    /// </summary>
    [Test]
    public void ReadingJunkReturnsNull()
    {
        var junk = Path.Combine(_dir, "notaudio.flac");

        File.WriteAllText(junk, "this is not a flac file");

        Assert.That(SongTagWriter.Read(junk), Is.Null);
    }
}
