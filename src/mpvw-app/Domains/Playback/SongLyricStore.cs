using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

internal sealed record SongLyricTrack(string Path, string Key)
{
    public string Sidecar => System.IO.Path.ChangeExtension(Path, ".lrc");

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
            return new SongLyricTrack(file.FullName, key);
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

    private string SelectionFile(SongLyricTrack song) => StateFile(song, ".source");

    public string? PreferredFile(SongLyricTrack song)
    {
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
    }

    public async Task TransferAfterTagEditAsync(SongLyricTrack previous, SongLyricTrack current)
    {
        if (previous.Key == current.Key || !string.Equals(previous.Path, current.Path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var extension in new[] { ".offset", ".lrc", ".source" })
        {
            var oldPath = StateFile(previous, extension);
            var newPath = StateFile(current, extension);
            if (File.Exists(oldPath) && !File.Exists(newPath))
            {
                await AtomicFile.CreateAllTextAsync(newPath, await File.ReadAllTextAsync(oldPath).ConfigureAwait(false))
                    .ConfigureAwait(false);
            }
        }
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
