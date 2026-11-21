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

    private sealed class TestFolder : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "mpvw-lyrics-test-" + Guid.NewGuid().ToString("N"));

        public TestFolder() => Directory.CreateDirectory(_directory);

        public string StateDirectory => Path.Combine(_directory, "state");

        public SongLyricTrack AddSong()
        {
            var path = Path.Combine(_directory, "track.m4a");
            File.WriteAllText(path, "Audio fixture");
            return SongLyricTrack.Open(path)!;
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
