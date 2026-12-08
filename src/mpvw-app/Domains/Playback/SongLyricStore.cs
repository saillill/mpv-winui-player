using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

internal sealed record SongLyricTrack(string Path, string Key, DateTime LastWriteUtc)
{
    public string Sidecar => System.IO.Path.ChangeExtension(Path, ".lrc");

    public bool IsUnchanged() => Open(Path) is { } current
        && current.Key == Key && current.LastWriteUtc == LastWriteUtc;

    public static SongLyricTrack? Open(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path))
        {
            return null;
        }

        try
        {
            var file = new FileInfo(System.IO.Path.GetFullPath(path));
            if (!file.Exists)
            {
                return null;
            }

            var normalized = OperatingSystem.IsWindows() ? file.FullName.ToUpperInvariant() : file.FullName;
            var signature = $"{normalized}\0{file.Length.ToString(CultureInfo.InvariantCulture)}";
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature)));
            return new SongLyricTrack(file.FullName, key, file.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

internal static class SongLyricTiming
{
    public const double Minimum = -5;
    public const double Maximum = 5;
    public const double Step = 0.1;

    public static double Normalize(double offset) => double.IsFinite(offset)
        ? Math.Round(Math.Clamp(offset, Minimum, Maximum), 1, MidpointRounding.AwayFromZero)
        : 0;

    public static double LyricTime(double mediaTime, double offset) => mediaTime - offset;

    public static double MediaTime(double lyricTime, double offset) => Math.Max(0, lyricTime + offset);
}

internal sealed class SongLyricStore(string directory)
{
    private string StateFile(SongLyricTrack song, string extension) =>
        Path.Combine(directory, song.Key + extension);

    internal string ImportedFile(SongLyricTrack song) => StateFile(song, ".lrc");
    internal string TranscriptionFile(SongLyricTrack song) =>
        StateFile(song, $".{song.LastWriteUtc.Ticks:X16}.transcription.lrc");

    private string SelectionFile(SongLyricTrack song) => StateFile(song, ".source");

    public string? PreferredFile(SongLyricTrack song)
    {
        var transcription = TranscriptionFile(song);
        if (File.Exists(transcription))
            return transcription;

        var file = ReadOptional(SelectionFile(song)) switch
        {
            "import" => ImportedFile(song),
            "sidecar" => song.Sidecar,
            _ => null,
        };
        return File.Exists(file) ? file : null;
    }

    public double ReadOffset(SongLyricTrack song) =>
        double.TryParse(ReadOptional(StateFile(song, ".offset")), NumberStyles.Float, CultureInfo.InvariantCulture, out var offset)
            ? SongLyricTiming.Normalize(offset) : 0;

    public void SaveOffset(SongLyricTrack song, double offset)
    {
        CheckIdentity(song);
        AtomicFile.WriteAllText(StateFile(song, ".offset"), SongLyricTiming.Normalize(offset).ToString("0.0", CultureInfo.InvariantCulture));
    }

    public async Task ImportAsync(SongLyricTrack song, string text)
    {
        CheckIdentity(song);
        await AtomicFile.WriteAllTextAsync(ImportedFile(song), text).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(SelectionFile(song), "import").ConfigureAwait(false);
        RestorePreTranscriptionSource(song);
    }

    public async Task SaveSidecarAsync(SongLyricTrack song, string text, bool overwrite)
    {
        CheckIdentity(song);
        if (overwrite)
        {
            await AtomicFile.WriteAllTextAsync(song.Sidecar, text).ConfigureAwait(false);
        }
        else
        {
            await AtomicFile.CreateAllTextAsync(song.Sidecar, text).ConfigureAwait(false);
        }
        await AtomicFile.WriteAllTextAsync(SelectionFile(song), "sidecar").ConfigureAwait(false);
        RestorePreTranscriptionSource(song);
    }

    public void RestorePreTranscriptionSource(SongLyricTrack song)
    {
        var file = TranscriptionFile(song);
        if (File.Exists(file))
            File.Delete(file);
    }

    public Task UseTranscriptionAsync(SongLyricTrack song, string text, CancellationToken token)
    {
        var cachedFile = TranscriptionFile(song);
        return PublishTranscriptionAsync(song, cachedFile, text,
            staged => File.Move(staged, cachedFile, overwrite: true), token);
    }

    public async Task SaveTranscriptionSidecarAsync(
        SongLyricTrack song, string text, FileInfo? existingSidecar, CancellationToken token)
    {
        var sidecar = song.Sidecar;
        await PublishTranscriptionAsync(song, sidecar, text, staged =>
        {
            if (existingSidecar is null)
            {
                File.Move(staged, sidecar);
                return;
            }

            var current = new FileInfo(sidecar);
            if (!current.Exists || current.Length != existingSidecar.Length
                || current.LastWriteTimeUtc != existingSidecar.LastWriteTimeUtc)
                throw new IOException("The lyric file changed before replacement.");

            File.Replace(staged, sidecar, sidecar + "." + Guid.NewGuid().ToString("N") + ".bak");
        }, token).ConfigureAwait(false);
        await AtomicFile.WriteAllTextAsync(SelectionFile(song), "sidecar").ConfigureAwait(false);
        RestorePreTranscriptionSource(song);
    }

    private static async Task PublishTranscriptionAsync(
        SongLyricTrack song, string destination, string text, Action<string> publish, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var staged = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await AtomicFile.CreateAllTextAsync(staged, text).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!song.IsUnchanged())
                throw new IOException("The song changed during lyrics transcription.");
            publish(staged);
        }
        finally
        {
            if (File.Exists(staged))
                File.Delete(staged);
        }
    }

    public async Task TransferAfterTagEditAsync(SongLyricTrack previous, SongLyricTrack current)
    {
        if (!string.Equals(previous.Path, current.Path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (previous.Key != current.Key)
        {
            foreach (var extension in new[] { ".offset", ".lrc", ".source" })
                await CopyStateIfAbsentAsync(StateFile(previous, extension), StateFile(current, extension)).ConfigureAwait(false);
        }
        await CopyStateIfAbsentAsync(TranscriptionFile(previous), TranscriptionFile(current)).ConfigureAwait(false);
    }

    private static async Task CopyStateIfAbsentAsync(string oldPath, string newPath)
    {
        if (File.Exists(oldPath) && !File.Exists(newPath))
            await AtomicFile.CreateAllTextAsync(newPath, await File.ReadAllTextAsync(oldPath).ConfigureAwait(false))
                .ConfigureAwait(false);
    }

    private static void CheckIdentity(SongLyricTrack song)
    {
        if (SongLyricTrack.Open(song.Path)?.Key != song.Key)
        {
            throw new IOException("The song changed while its lyrics were being edited.");
        }
    }

    private static string? ReadOptional(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
