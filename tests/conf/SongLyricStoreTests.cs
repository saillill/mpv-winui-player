using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class SongLyricStoreTests
{
    [Test]
    public void PositiveOffsetDelaysHighlighterAndMapsLyricSeekBackToMediaTime()
    {
        Assert.That(SongLyricTiming.LyricTime(8, 1.5), Is.EqualTo(6.5));
        Assert.That(SongLyricTiming.MediaTime(6.5, 1.5), Is.EqualTo(8));
        Assert.That(SongLyricTiming.MediaTime(1, -3), Is.Zero);
    }

    [Test]
    public async Task ImportedTextAndOffsetSurviveReopenAndAreBoundToFileLength()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var store = new SongLyricStore(files.StateDirectory);

        await store.ImportAsync(song, "[00:00]Imported text");
        store.SaveOffset(song, 1.26);
        var reopened = new SongLyricStore(files.StateDirectory);

        Assert.That(await File.ReadAllTextAsync(reopened.PreferredFile(song)!), Is.EqualTo("[00:00]Imported text"));
        Assert.That(reopened.ReadOffset(song), Is.EqualTo(1.3));

        File.AppendAllText(song.Path, "longer");
        var replaced = SongLyricTrack.Open(song.Path)!;
        Assert.That(replaced.Key, Is.Not.EqualTo(song.Key));
        Assert.That(reopened.PreferredFile(replaced), Is.Null);
        Assert.That(reopened.ReadOffset(replaced), Is.Zero);
    }

    [Test]
    public async Task DownloadRequiresPermissionToReplaceAndSupersedesPriorImport()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var store = new SongLyricStore(files.StateDirectory);
        await store.ImportAsync(song, "[00:00]Imported");
        await File.WriteAllTextAsync(song.Sidecar, "[00:00]Before");

        Assert.ThrowsAsync<IOException>(() => store.SaveSidecarAsync(song, "[00:00]Download", overwrite: false));
        Assert.That(await File.ReadAllTextAsync(song.Sidecar), Is.EqualTo("[00:00]Before"));
        Assert.That(store.PreferredFile(song), Is.Not.EqualTo(song.Sidecar));

        await store.SaveSidecarAsync(song, "[00:00]Download", overwrite: true);
        Assert.That(store.PreferredFile(song), Is.EqualTo(song.Sidecar));
        Assert.That(await File.ReadAllTextAsync(song.Sidecar), Is.EqualTo("[00:00]Download"));
    }

    [Test]
    public async Task TranscriptionPersistsForItsTrackAndRestoresThePreviousImport()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var otherSong = files.AddSong("different.mp3");
        var store = new SongLyricStore(files.StateDirectory);
        await store.ImportAsync(song, "[00:00]Imported");
        await store.UseTranscriptionAsync(song, "[00:01.20]Generated", CancellationToken.None);

        var reopened = new SongLyricStore(files.StateDirectory);
        Assert.That(await File.ReadAllTextAsync(reopened.PreferredFile(song)!), Is.EqualTo("[00:01.20]Generated"));
        Assert.That(reopened.PreferredFile(otherSong), Is.Null);
        Assert.That(File.Exists(song.Sidecar), Is.False);
        Assert.That(await File.ReadAllTextAsync(song.Path), Is.EqualTo("Audio fixture"));

        reopened.RestorePreTranscriptionSource(song);
        Assert.That(await File.ReadAllTextAsync(reopened.PreferredFile(song)!), Is.EqualTo("[00:00]Imported"));
    }

    [Test]
    public async Task SameLengthReplacementInvalidatesTranscriptionAndLateUse()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var store = new SongLyricStore(files.StateDirectory);
        await store.UseTranscriptionAsync(song, "[00:01]Generated", CancellationToken.None);

        await File.WriteAllTextAsync(song.Path, "Other fixture");
        File.SetLastWriteTimeUtc(song.Path, song.LastWriteUtc.AddSeconds(3));
        var changed = SongLyricTrack.Open(song.Path)!;
        Assert.That(changed.Key, Is.EqualTo(song.Key));
        Assert.That(store.PreferredFile(changed), Is.Null);
        Assert.ThrowsAsync<IOException>(() => store.UseTranscriptionAsync(song, "[00:03]Stale", CancellationToken.None));
        Assert.That(Directory.GetFiles(files.StateDirectory, "*.tmp"), Is.Empty);
    }

    [Test]
    public async Task TranscriptionReplaceKeepsOriginalSidecarBytesAndChecksTheConfirmedVersion()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var store = new SongLyricStore(files.StateDirectory);
        byte[] oldBytes = [0xEF, 0xBB, 0xBF, (byte)'L', (byte)'R', (byte)'C'];
        await File.WriteAllBytesAsync(song.Sidecar, oldBytes);
        var before = new FileInfo(song.Sidecar);
        Assert.That(before.Exists, Is.True);
        await File.AppendAllTextAsync(song.Sidecar, "changed");
        Assert.ThrowsAsync<IOException>(() => store.SaveTranscriptionSidecarAsync(song,
            "[00:04]New", before, CancellationToken.None));

        await File.WriteAllBytesAsync(song.Sidecar, oldBytes);
        var confirmed = new FileInfo(song.Sidecar);
        Assert.That(confirmed.Exists, Is.True);
        await store.SaveTranscriptionSidecarAsync(song, "[00:04]New", confirmed, CancellationToken.None);
        Assert.That(store.PreferredFile(song), Is.EqualTo(song.Sidecar));
        Assert.That(await File.ReadAllTextAsync(song.Sidecar), Is.EqualTo("[00:04]New"));
        var backup = Directory.GetFiles(Path.GetDirectoryName(song.Sidecar)!, "*.bak").Single();
        Assert.That(await File.ReadAllBytesAsync(backup), Is.EqualTo(oldBytes));
    }

    [Test]
    public void CancelledTranscriptionDoesNotWriteSidecar()
    {
        using var files = new TestFolder();
        var song = files.AddSong();
        var store = new SongLyricStore(files.StateDirectory);
        Assert.CatchAsync<OperationCanceledException>(() => store.SaveTranscriptionSidecarAsync(song,
            "[00:04]Cancelled", existingSidecar: null, new CancellationToken(canceled: true)));
        Assert.That(File.Exists(song.Sidecar), Is.False);
    }

    private sealed class TestFolder : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "mpvw-lyrics-test-" + Guid.NewGuid().ToString("N"));

        public TestFolder() => Directory.CreateDirectory(_directory);

        public string StateDirectory => Path.Combine(_directory, "state");

        public SongLyricTrack AddSong(string name = "track.m4a")
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllText(path, "Audio fixture");
            return SongLyricTrack.Open(path)!;
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
