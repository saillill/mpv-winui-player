using mpv_winui.Domains.Library.Online;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library;

internal static class LyricTranscriptionService
{
    private const string WaveName = "input.wav";
    private const string ResultName = "lyrics";
    private const int SampleRate = 16000;
    private const int JsonSizeLimit = 32 * 1024 * 1024;
    private const string ProgressPrefix = "whisper_print_progress_callback: progress =";

    internal static async Task<string?> TranscribeAsync(
        string ffmpegPath, string whisperPath, string modelPath, string mediaPath, string language,
        IProgress<int?>? progress, CancellationToken cancellationToken, string? scratchRoot = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (language != "auto" && (language.Length is < 2 or > 3 ||
            !Array.TrueForAll(language.ToCharArray(), c => c is >= 'a' and <= 'z')))
            throw new ArgumentException("Invalid transcription language.", nameof(language));

        var format = LocalAudioFormat(mediaPath);
        if (format is null)
            throw new InvalidDataException("Local audio file is missing or unsupported.");

        var scratch = scratchRoot is null
            ? Directory.CreateTempSubdirectory("mpvw-lyrics-")
            : Directory.CreateDirectory(Path.Combine(scratchRoot, $"mpvw-lyrics-{Guid.NewGuid():N}"));
        var wavePath = Path.Combine(scratch.FullName, WaveName);
        try
        {
            progress?.Report(null);
            await RunAsync(ffmpegPath, scratch.FullName,
                ["-nostdin", "-hide_banner", "-loglevel", "error", "-protocol_whitelist", "file",
                    "-f", format, "-i", mediaPath, "-map", "0:a:0", "-map_metadata", "-1",
                    "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", "-f", "wav", WaveName],
                onErrorLine: null, cancellationToken).ConfigureAwait(false);

            var duration = ReadWaveDurationWithSignal(wavePath, cancellationToken);
            if (duration == 0)
                return null;

            // The upstream Windows CLI opens narrow paths. Relative ASCII paths
            // work inside a Unicode user directory. Stage a copy only when necessary.
            var modelArgument = Path.GetRelativePath(scratch.FullName, modelPath);
            if (ContainsNonAscii(modelArgument))
            {
                modelArgument = "model.bin";
                await using var source = File.OpenRead(modelPath);
                await using var copy = File.Create(Path.Combine(scratch.FullName, modelArgument));
                await source.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            }

            progress?.Report(0);
            await RunAsync(whisperPath, scratch.FullName,
                ["-m", modelArgument, "-f", WaveName, "-l", language, "-ng",
                    "-t", Math.Clamp(Environment.ProcessorCount / 2, 1, 4).ToString(CultureInfo.InvariantCulture),
                    "-sow", "-ml", "65", "-pp", "-oj", "-of", ResultName],
                line =>
                {
                    if (ParseProgress(line) is { } value)
                        progress?.Report(value);
                }, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            var resultPath = Path.Combine(scratch.FullName, ResultName + ".json");
            var result = new FileInfo(resultPath);
            if (!result.Exists || result.Length == 0 || result.Length > JsonSizeLimit)
                throw new InvalidDataException("The local runtime did not produce a readable transcription.");

            await using var json = File.OpenRead(resultPath);
            using var document = await JsonDocument.ParseAsync(json, cancellationToken: cancellationToken).ConfigureAwait(false);
            var lyrics = ToLrc(document.RootElement, duration);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(100);
            return lyrics;
        }
        finally
        {
            try { scratch.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static string? LocalAudioFormat(string? path)
    {
        if (path is not { Length: >= 3 } || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).Contains(':') ||
            !File.Exists(path))
            return null;

        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            return null;

        // An explicit audio demuxer also keeps playlists and embedded network
        // protocols outside this local-only operation.
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".eac3" => "eac3",
            ".thd" => "truehd",
            _ => MusicRecognitionTool.InputFormat(path),
        };
    }

    private static bool ContainsNonAscii(string path)
    {
        foreach (var character in path)
            if (!char.IsAscii(character)) return true;
        return false;
    }

    // FFmpeg writes mono signed 16-bit PCM. Ignore a genuinely silent track
    // before inference, as speech models can still return tokens for silence.
    private static long ReadWaveDurationWithSignal(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x46464952)
            throw new InvalidDataException("The audio decoder did not produce a RIFF file.");
        stream.Position += 4;
        if (reader.ReadUInt32() != 0x45564157)
            throw new InvalidDataException("The audio decoder did not produce a WAVE file.");

        while (stream.Length - stream.Position >= 8)
        {
            var id = reader.ReadUInt32();
            var length = reader.ReadUInt32();
            if (length > stream.Length - stream.Position)
                throw new InvalidDataException("The decoded audio is incomplete.");

            if (id == 0x61746164)
            {
                var buffer = new byte[8192];
                var remaining = (long)length;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var count = (int)Math.Min(remaining, buffer.Length);
                    stream.ReadExactly(buffer.AsSpan(0, count));
                    if (buffer.AsSpan(0, count).ContainsAnyExcept((byte)0))
                        return length * 1000L / (2 * SampleRate);
                    remaining -= count;
                }
                return 0;
            }

            stream.Position += length + (long)(length & 1);
        }

        throw new InvalidDataException("The decoded file does not contain audio.");
    }

    internal static int? ParseProgress(string line)
    {
        if (!line.StartsWith(ProgressPrefix, StringComparison.Ordinal) || !line.EndsWith('%'))
            return null;
        return int.TryParse(line.AsSpan(ProgressPrefix.Length, line.Length - ProgressPrefix.Length - 1),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent) && percent is >= 0 and <= 100
                ? percent : null;
    }

    internal static string? ToLrc(JsonElement root, long durationMilliseconds)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("transcription", out var entries) || entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The local runtime returned an unexpected transcription.");

        var lines = new SortedDictionary<long, string>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("offsets", out var range) || range.ValueKind != JsonValueKind.Object ||
                !range.TryGetProperty("from", out var start) || start.ValueKind != JsonValueKind.Number ||
                !start.TryGetInt64(out var time) || time < 0 || time >= durationMilliseconds ||
                !range.TryGetProperty("to", out var end) || end.ValueKind != JsonValueKind.Number ||
                !end.TryGetInt64(out var until) || until <= time ||
                !entry.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String)
                continue;

            var text = value.GetString()!.Replace('\r', ' ').Replace('\n', ' ').Replace('\0', ' ').Trim();
            if (text.Length == 0 || (text[0] == '[' && text.IndexOf(']') == text.Length - 1) ||
                (text[0] == '(' && text.IndexOf(')') == text.Length - 1))
                continue;

            var hasWord = false;
            foreach (var rune in text.EnumerateRunes())
            {
                if (!Rune.IsLetterOrDigit(rune)) continue;
                hasWord = true;
                break;
            }
            if (!hasWord)
                continue;

            // The player reads multiple rows at the same time as translations.
            // Join split segments that share a centisecond into one lyric row.
            var centiseconds = time / 10;
            lines[centiseconds] = lines.TryGetValue(centiseconds, out var first) ? $"{first} {text}" : text;
        }

        if (lines.Count == 0)
            return null;

        var lrc = new StringBuilder();
        foreach (var (stamp, text) in lines)
        {
            lrc.Append(CultureInfo.InvariantCulture,
                $"[{stamp / 6000:00}:{stamp / 100 % 60:00}.{stamp % 100:00}]");
            // Keep a leading bracket in a sung line from being parsed as
            // another LRC tag by the existing lyric loader.
            if (text[0] == '[') lrc.Append(' ');
            lrc.AppendLine(text);
        }
        return lrc.ToString();
    }

    private static async Task RunAsync(string executable, string directory, IReadOnlyList<string> arguments,
        Action<string>? onErrorLine, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        if (!process.Start())
            throw new InvalidOperationException("Unable to start the local audio runtime.");

        var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var stderr = DrainDiagnosticsAsync(process.StandardError, onErrorLine);
        try
        {
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).WaitAsync(token).ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new InvalidDataException($"{Path.GetFileName(executable)} exited with code {process.ExitCode}. {await stderr.ConfigureAwait(false)}");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) when (process.HasExited) { }
                await process.WaitForExitAsync().ConfigureAwait(false);
            }

            // Let the redirected pipe readers finish before removing scratch files.
            try { await Task.WhenAll(stdout, stderr).ConfigureAwait(false); }
            catch (IOException) when (token.IsCancellationRequested) { }
        }
    }

    private static async Task<string> DrainDiagnosticsAsync(StreamReader reader, Action<string>? onErrorLine)
    {
        var last = new Queue<string>(4);
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            onErrorLine?.Invoke(line);
            if (line.Length == 0) continue;
            if (last.Count == 4) last.Dequeue();
            last.Enqueue(line.Length > 256 ? line[..256] : line);
        }
        return string.Join(" ", last);
    }
}
