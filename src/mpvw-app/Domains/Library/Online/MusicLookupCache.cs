using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Online;

internal sealed record MusicSearchCacheEntry(DateTimeOffset Expires, MusicMatch[] Candidates);

[JsonSerializable(typeof(MusicSearchCacheEntry))]
[JsonSerializable(typeof(MusicMatch))]
internal sealed partial class MusicLookupJsonContext : JsonSerializerContext;

internal sealed class MusicLookupCache(string directory)
{
    private const long CacheBudgetBytes = 96L * 1024 * 1024;
    private const int MaxRecords = 600;
    internal const int JsonLimitBytes = 2 * 1024 * 1024;
    internal const int ArtworkLimitBytes = 6 * 1024 * 1024;
    private readonly string _directory = Path.GetFullPath(directory);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _generation;

    internal int Generation => Volatile.Read(ref _generation);

    internal static string SearchKey(MusicQuery query, string source, MusicLookupKind kind) => MakeKey(
        "search", source, kind.ToString(), MusicMatcher.Normalize(query.Title), MusicMatcher.Normalize(query.Artist),
        MusicMatcher.Normalize(query.Album), query.DurationSeconds.ToString("R", CultureInfo.InvariantCulture));

    internal static string ArtworkKey(string url) => MakeKey("art", url);
    private static string SelectionKey(string identifier, MusicLookupKind kind) => MakeKey("selected", kind.ToString(), identifier);

    private static string MakeKey(string prefix, params string[] parts)
    {
        var data = new StringBuilder();
        foreach (var part in parts) data.Append(part.Length).Append(':').Append(part);
        return prefix + '-' + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.ToString())));
    }

    internal async Task<MusicSearchCacheEntry?> ReadSearchAsync(string key, CancellationToken token)
    {
        var bytes = await ReadAsync(key, JsonLimitBytes, token).ConfigureAwait(false);
        if (bytes is null) return null;
        try
        {
            var value = JsonSerializer.Deserialize(bytes, MusicLookupJsonContext.Default.MusicSearchCacheEntry);
            return value?.Candidates is not null && value.Expires > DateTimeOffset.UtcNow ? value : null;
        }
        catch (JsonException) { return null; }
    }

    internal Task StoreSearchAsync(string key, MusicSearchCacheEntry entry, int generation, CancellationToken token) =>
        TryStoreAsync(key, JsonSerializer.SerializeToUtf8Bytes(entry, MusicLookupJsonContext.Default.MusicSearchCacheEntry),
            JsonLimitBytes, generation, token);

    internal async Task<MusicMatch?> ReadSelectionAsync(MusicQuery query, MusicLookupKind kind, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(query.SelectionKey)) return null;
        var bytes = await ReadAsync(SelectionKey(query.SelectionKey, kind), JsonLimitBytes, token).ConfigureAwait(false);
        if (bytes is null) return null;
        try { return JsonSerializer.Deserialize(bytes, MusicLookupJsonContext.Default.MusicMatch); }
        catch (JsonException) { return null; }
    }

    internal async Task SaveSelectionAsync(MusicQuery query, MusicLookupKind kind, MusicMatch? match, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(query.SelectionKey)) throw new ArgumentException("A local track identity is required.", nameof(query));
        var key = SelectionKey(query.SelectionKey, kind);
        var bytes = match is null ? null : JsonSerializer.SerializeToUtf8Bytes(match, MusicLookupJsonContext.Default.MusicMatch);
        if (bytes?.Length > JsonLimitBytes) throw new IOException("The chosen result is too large for the music cache.");
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (bytes is null) File.Delete(PathFor(key));
            else await WriteAsync(key, bytes, token).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    internal Task<byte[]?> ReadArtworkAsync(string key, CancellationToken token) => ReadAsync(key, ArtworkLimitBytes, token);
    internal Task StoreArtworkAsync(string key, byte[] bytes, int generation, CancellationToken token) =>
        TryStoreAsync(key, bytes, ArtworkLimitBytes, generation, token);

    private async Task<byte[]?> ReadAsync(string key, int limit, CancellationToken token)
    {
        var path = PathFor(key);
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                bufferSize: 8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length is <= 0 || stream.Length > limit) return null;
            var bytes = new byte[(int)stream.Length];
            await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            return bytes;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private async Task TryStoreAsync(string key, byte[] bytes, int limit, int generation, CancellationToken token)
    {
        if (bytes.Length > limit) return;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (generation != Generation) return;
            await WriteAsync(key, bytes, token).ConfigureAwait(false);
            TrimCache();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally { _gate.Release(); }
    }

    private async Task WriteAsync(string key, byte[] bytes, CancellationToken token)
    {
        Directory.CreateDirectory(_directory);
        var target = PathFor(key);
        var temporary = target + $".{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: true);
        }
        finally { TryDelete(temporary); }
    }

    internal long CacheSizeBytes
    {
        get
        {
            try { return CacheFiles().Sum(file => file.Length); }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }
    }

    internal async Task ClearAsync(CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            Interlocked.Increment(ref _generation);
            foreach (var file in CacheFiles())
            {
                token.ThrowIfCancellationRequested();
                file.Delete();
            }
        }
        finally { _gate.Release(); }
    }

    private string PathFor(string key) => Path.Combine(_directory, key + ".cache");

    private FileInfo[] CacheFiles()
    {
        if (!Directory.Exists(_directory)) return [];
        // Explicit, per-file choices are settings, not transient search records.
        return new DirectoryInfo(_directory).EnumerateFiles("*.cache")
            .Where(file => IsTransientName(file.Name)).ToArray();
    }

    private static bool IsTransientName(string name)
    {
        var prefixLength = name.StartsWith("search-", StringComparison.Ordinal) ? 7
            : name.StartsWith("art-", StringComparison.Ordinal) ? 4 : 0;
        return prefixLength > 0 && name.Length == prefixLength + 64 + 6
            && name.Skip(prefixLength).Take(64).All(Uri.IsHexDigit);
    }

    private void TrimCache()
    {
        var files = CacheFiles().OrderByDescending(file => file.LastWriteTimeUtc);
        long bytes = 0;
        int count = 0;
        foreach (var file in files)
        {
            bytes += file.Length;
            count++;
            if (count > MaxRecords || bytes > CacheBudgetBytes) TryDelete(file.FullName);
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
