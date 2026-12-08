using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Online;

internal readonly record struct MusicFingerprint(int Duration, string Value);

internal static class MusicRecognitionTool
{
    private const int OutputLimit = 64 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);

    internal static bool IsAvailable(string? path) =>
        IsLocalPath(path) && string.Equals(Path.GetFileName(path), "fpcalc.exe", StringComparison.OrdinalIgnoreCase)
        && File.Exists(path);

    internal static string? InputFormat(string? path)
    {
        if (!IsLocalPath(path) || !File.Exists(path)) return null;

        // Selecting a demuxer by extension prevents the general file probe
        // from treating a text playlist or a similar reference as audio.
        return Path.GetExtension(path)!.ToLowerInvariant() switch
        {
            ".mp3" or ".mp2" => "mp3",
            ".flac" => "flac",
            ".ogg" or ".oga" or ".opus" => "ogg",
            ".m4a" or ".m4b" => "mov",
            ".wav" => "wav",
            ".aac" => "aac",
            ".wma" => "asf",
            ".aif" or ".aiff" or ".aifc" => "aiff",
            ".ape" => "ape",
            ".wv" => "wv",
            ".tta" => "tta",
            ".tak" => "tak",
            ".ac3" => "ac3",
            ".dts" => "dts",
            ".mka" => "matroska",
            _ => null,
        };
    }

    private static bool IsLocalPath(string? path) =>
        path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':'
        && (path[2] is '\\' or '/') && path.AsSpan(2).IndexOf(':') < 0 && Path.IsPathFullyQualified(path);

    internal static async Task<MusicFingerprint?> ReadAsync(
        string toolPath, string mediaPath, string format, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = toolPath,
            WorkingDirectory = Path.GetDirectoryName(toolPath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-json", "-length", "120", "-format", format, "--", mediaPath })
            start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        var started = false;
        try
        {
            started = process.Start();
            if (!started) return null;
            process.StandardInput.Close();

            var stdout = ReadOutputAsync(process.StandardOutput.BaseStream, timeout);
            var stderr = ReadOutputAsync(process.StandardError.BaseStream, timeout);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
            if (process.ExitCode != 0) return null;
            return Parse(await stdout.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        catch (Win32Exception) { return null; }
        catch (InvalidDataException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (InvalidOperationException) { return null; }
        finally
        {
            if (started) TerminateIfRunning(process);
        }
    }

    private static async Task<byte[]> ReadOutputAsync(Stream stream, CancellationTokenSource timeout)
    {
        try { return await MusicRecognitionService.ReadBoundedAsync(stream, OutputLimit, timeout.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // A failed pipe or cap breach must unblock the concurrently awaited process.
            timeout.Cancel();
            throw;
        }
    }

    private static void TerminateIfRunning(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (Win32Exception)
        {
            // A restricted token can deny process-tree enumeration even when
            // it owns the child process handle.
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }
    }

    internal static MusicFingerprint? Parse(ReadOnlyMemory<byte> json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!MusicRecognitionService.Property(root, "duration", out var d)
                || d.ValueKind != JsonValueKind.Number || !d.TryGetDouble(out var duration)
                || duration is < 1 or > 86_400 || !double.IsFinite(duration))
                return null;

            var fingerprint = MusicRecognitionService.Text(root, "fingerprint", 24_000);
            if (fingerprint is null || fingerprint.Length < 8) return null;
            foreach (var c in fingerprint)
                if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) return null;

            // fpcalc reports full stream duration even with the decode window
            // capped by -length. AcoustID requires that uncropped duration.
            return new MusicFingerprint((int)Math.Round(duration, MidpointRounding.AwayFromZero), fingerprint);
        }
        catch (JsonException) { return null; }
    }
}
