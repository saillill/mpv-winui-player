using mpv_winui.Domains.Library.Online;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

internal sealed record WebMediaFormat(string Id, int? Width, int? Height, double? Fps, double? Bitrate,
    string? Language, string? Note, bool HasVideo, bool HasAudio);

internal sealed record WebMediaSubtitle(string Code, string Name, bool Automatic);

internal sealed record WebMediaInfo(string Title, IReadOnlyList<WebMediaFormat> Formats,
    IReadOnlyList<WebMediaSubtitle> Subtitles);

internal static class WebMediaResolver
{
    private const int OutputLimit = 32 * 1024 * 1024;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(50);

    internal static bool TryPageUrl(string? text, out Uri? url)
    {
        url = null;
        if (text is null || text.Length > 8192 || text.Any(char.IsControl) ||
            !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var parsed) ||
            parsed.Scheme is not ("https" or "http") || string.IsNullOrEmpty(parsed.Host) ||
            parsed.UserInfo.Length != 0)
            return false;

        url = parsed;
        return true;
    }

    internal static async Task<WebMediaInfo> ProbeAsync(string executable, Uri url, string workRoot,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryPageUrl(url.AbsoluteUri, out _))
            throw new ArgumentException("An HTTP or HTTPS webpage is required.", nameof(url));

        var scratch = Directory.CreateDirectory(Path.Combine(workRoot, Guid.NewGuid().ToString("N")));
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = scratch.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.Environment["TEMP"] = scratch.FullName;
            start.Environment["TMP"] = scratch.FullName;
            foreach (var argument in new[] { "--ignore-config", "--no-plugin-dirs", "--no-cache-dir",
                "--no-playlist", "--no-remote-components", "--no-warnings", "--no-progress", "--skip-download",
                "--socket-timeout", "12", "--extractor-retries", "0", "--retries", "0",
                "--js-runtimes", "node", "--dump-single-json", "--", url.AbsoluteUri })
                start.ArgumentList.Add(argument);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(ProbeTimeout);
            using var process = Process.Start(start)
                ?? throw new IOException("The webpage resolver did not start.");
            var output = ReadProbeOutputAsync(process.StandardOutput.BaseStream, deadline);
            var diagnostics = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try
            {
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                await Task.WhenAll(output, diagnostics).WaitAsync(deadline.Token).ConfigureAwait(false);
                if (process.ExitCode != 0)
                    throw new InvalidDataException("The resolver could not retrieve playable media for this page.");
                using var json = JsonDocument.Parse(await output.ConfigureAwait(false));
                return Parse(json.RootElement);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("The webpage resolver did not return within the time limit.");
            }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
                    await process.WaitForExitAsync().ConfigureAwait(false);
                }

                // Cancellation tears down the PyInstaller process tree before its scratch directory.
                await Task.WhenAny(Task.WhenAll(output, diagnostics), Task.Delay(TimeSpan.FromSeconds(1)))
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            try { scratch.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static async Task<bool> RunPlaybackAsync(string workRoot, Func<Task<bool>> play)
    {
        var directory = Directory.CreateDirectory(workRoot).FullName;
        var originalTemp = Environment.GetEnvironmentVariable("TEMP");
        var originalTmp = Environment.GetEnvironmentVariable("TMP");
        try
        {
            // libmpv spawns yt-dlp with the process environment. The component lease serializes
            // these calls, and PyInstaller needs a writable directory before it can read options.
            Environment.SetEnvironmentVariable("TEMP", directory);
            Environment.SetEnvironmentVariable("TMP", directory);
            return await play().ConfigureAwait(false);
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("TMP") == directory)
                Environment.SetEnvironmentVariable("TMP", originalTmp);
            if (Environment.GetEnvironmentVariable("TEMP") == directory)
                Environment.SetEnvironmentVariable("TEMP", originalTemp);
        }
    }

    private static async Task<byte[]> ReadProbeOutputAsync(Stream stream, CancellationTokenSource deadline)
    {
        try
        {
            return await MusicRecognitionService.ReadBoundedAsync(stream, OutputLimit, deadline.Token)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            deadline.Cancel();
            throw;
        }
    }

    internal static WebMediaInfo Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || Text(root, "_type") is "playlist" or "multi_video")
            return new("", [], []);

        var formats = new List<WebMediaFormat>();
        if (TryGet(root, "formats", JsonValueKind.Array, out var array))
        {
            foreach (var item in array.EnumerateArray())
            {
                if (ReadFormat(item) is { } format)
                    formats.Add(format);
            }
        }
        else if (ReadFormat(root) is { } only)
        {
            formats.Add(only);
        }

        var subtitles = new Dictionary<string, WebMediaSubtitle>(StringComparer.OrdinalIgnoreCase);
        AddSubtitles(root, "subtitles", false, subtitles);
        AddSubtitles(root, "automatic_captions", true, subtitles);
        return new(Text(root, "title") ?? "", formats.DistinctBy(format => format.Id)
            .OrderByDescending(format => format.Height).ThenByDescending(format => format.Bitrate).ToArray(),
            subtitles.Values.OrderBy(track => track.Automatic).ThenBy(track => track.Code, StringComparer.Ordinal).ToArray());
    }

    private static WebMediaFormat? ReadFormat(JsonElement item)
    {
        var id = Text(item, "format_id");
        if (!ValidSelector(id) || !TryPageUrl(Text(item, "url", 8192), out _) ||
            !AllowedProtocol(Text(item, "protocol")) ||
            (TryGet(item, "has_drm", JsonValueKind.True, out _)))
            return null;

        var width = Number(item, "width");
        var height = Number(item, "height");
        var videoCodec = Text(item, "vcodec");
        var audioCodec = Text(item, "acodec");
        var audioOnly = videoCodec == "none" || Text(item, "resolution") == "audio only";
        var hasVideo = !audioOnly && (videoCodec is not null || height is > 0 ||
            Text(item, "ext") is "mp4" or "mkv" or "webm" or "mov" or "m4v");
        var hasAudio = audioCodec != "none" && (audioOnly || audioCodec is not null || hasVideo ||
            Text(item, "ext") is "m4a" or "mp3" or "aac" or "ogg" or "opus" or "flac" or "wav");
        if (!hasVideo && !hasAudio)
            return null;

        return new(id!, width is > 0 and <= 65535 ? (int)width.Value : null,
            height is > 0 and <= 65535 ? (int)height.Value : null, Number(item, "fps"),
            Number(item, audioOnly ? "abr" : "tbr") ?? Number(item, "tbr"),
            Text(item, "language"), Text(item, "format_note"), hasVideo, hasAudio);
    }

    private static bool AllowedProtocol(string? value) =>
        value is "https" or "http" or "m3u8" or "m3u8_native" or "http_dash_segments";

    private static void AddSubtitles(JsonElement root, string key, bool automatic,
        Dictionary<string, WebMediaSubtitle> result)
    {
        if (!TryGet(root, key, JsonValueKind.Object, out var entries))
            return;

        foreach (var language in entries.EnumerateObject())
        {
            if (!ValidSelector(language.Name) || language.Name.Equals("live_chat", StringComparison.OrdinalIgnoreCase)
                || language.Value.ValueKind != JsonValueKind.Array || result.ContainsKey(language.Name))
                continue;

            foreach (var variant in language.Value.EnumerateArray())
            {
                if (!TryPageUrl(Text(variant, "url", 8192), out _))
                    continue;
                result.Add(language.Name, new(language.Name, Text(variant, "name") ?? language.Name, automatic));
                break;
            }
        }
    }

    internal static bool ValidSelector(string? value) =>
        value is { Length: > 0 and <= 120 } && char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static bool TryGet(JsonElement parent, string key, JsonValueKind type, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out value) && value.ValueKind == type;
    }

    private static string? Text(JsonElement parent, string key, int limit = 256)
    {
        if (!TryGet(parent, key, JsonValueKind.String, out var value) ||
            value.GetString() is not { } text || text.Length == 0 || text.Length > limit ||
            text.Any(char.IsControl))
            return null;
        return text;
    }

    private static double? Number(JsonElement parent, string key) =>
        TryGet(parent, key, JsonValueKind.Number, out var value) && value.TryGetDouble(out var number) &&
        double.IsFinite(number) && number >= 0 ? number : null;

    internal static string PlaybackOptions(string executable, WebMediaInfo info, WebMediaFormat? video,
        WebMediaFormat? audio, WebMediaSubtitle? subtitle, string? externalResolverPath)
    {
        if (video is not null && (!video.HasVideo || !info.Formats.Contains(video) || !ValidSelector(video.Id)) ||
            audio is not null && (!audio.HasAudio || audio.HasVideo || !info.Formats.Contains(audio) || !ValidSelector(audio.Id)) ||
            subtitle is not null && (!info.Subtitles.Contains(subtitle) || !ValidSelector(subtitle.Code)))
            throw new ArgumentException("The selected streams are not available for this page.");

        string format;
        if (video is { HasAudio: true })
            format = video.Id;
        else if (video is not null)
            format = info.Formats.Any(f => f.HasAudio && !f.HasVideo)
                ? $"{video.Id}+{audio?.Id ?? "bestaudio"}" : video.Id;
        else if (audio is not null)
            format = info.Formats.Any(f => f.HasVideo) ? $"bestvideo+{audio.Id}" : audio.Id;
        else
            format = "bestvideo*+bestaudio/bestvideo+bestaudio/best";

        var rawOptions = "ignore-config=,no-plugin-dirs=,no-cache-dir=,no-playlist=,no-remote-components=," +
            "socket-timeout=12,extractor-retries=0,retries=0,js-runtimes=node";
        if (subtitle is not null)
        {
            rawOptions += ",sub-langs=" + RegexSelector(subtitle.Code);
            if (subtitle.Automatic) rawOptions += ",write-auto-subs=";
        }
        else
        {
            rawOptions += ",sub-langs=-all";
        }

        // One append action leaves every other script option in the user's configuration intact.
        var path = executable.Replace('\\', '/');
        if (path.Contains(';'))
            throw new InvalidDataException("The component path contains the mpv resolver path separator.");
        var fallback = string.IsNullOrEmpty(externalResolverPath) ? "yt-dlp;yt-dlp_x86;youtube-dl" : externalResolverPath;
        var scriptOption = $"ytdl_hook-ytdl_path={path};{fallback}";
        var subtitleOptions = subtitle is null ? "sid=no" : $"sid=auto,slang={subtitle.Code}";
        return $"ytdl-format={format},ytdl-raw-options={QuoteValue(rawOptions)},{subtitleOptions},script-opts-append={QuoteValue(scriptOption)}";
    }

    private static string RegexSelector(string code) => "^" + code.Replace(".", "[.]") + "$";

    private static string QuoteValue(string value) =>
        $"%{Encoding.UTF8.GetByteCount(value).ToString(CultureInfo.InvariantCulture)}%{value}";
}
