using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The outcome of reading the source file: the records, plus the reason when the
/// file exists but could not be used.
///
/// <para><b>Why this is not just a list.</b> "The file is not there" and "the file
/// is there and unreadable" are different answers, and collapsing them loses the
/// one a person needs: an install with no sources has not been damaged, while an
/// install whose JSON no longer parses has. The second case must also keep the
/// bytes - see <see cref="RemoteMediaSourceStore"/> - rather than let the next
/// save overwrite them.</para>
/// </summary>
internal sealed record RemoteSourceLoad(
    IReadOnlyList<RemoteMediaSource> Sources,
    string? Problem,
    bool FileExisted)
{
    /// <summary>True when the file was found but could not be parsed or validated.</summary>
    internal bool IsDamaged => Problem is not null;
}

/// <summary>
/// The one and only place remote sources live: a JSON array under the app's local
/// data folder (<c>remote-media-sources.json</c>).
///
/// <para><b>Format.</b> A top-level array of <c>{ Id, Name, Root, Kinds }</c>
/// objects, optionally carrying <c>Protocol</c>. The array shape is what a previous
/// round shipped, so a file written by it is read here unchanged; the reader is
/// deliberately strict about the four required fields and tolerant about nothing
/// else, because a record that silently loses its id would come back as a new source
/// with a new cache.</para>
///
/// <para><b><c>Protocol</c> is optional and absent means SMB.</b> That is the whole
/// compatibility story: an install that never saw WebDAV keeps working without its
/// file being rewritten, and a record that gains the field is still read by the old
/// shape's rules. A WebDAV record is written WITH the field, and an SMB record is
/// written WITHOUT it, so saving an unchanged SMB list produces the same bytes it
/// read.</para>
///
/// <para><b>Whole-batch validation.</b> A save validates every record - id, name,
/// kinds, protocol, root under that protocol, no repeated id, no repeated root -
/// before a byte is written. Half a list is not a state this file can be in: either
/// the whole edited batch is acceptable and replaces the file, or nothing changes and
/// the caller is told why. That is also what makes "keep the old file when the save
/// fails" simple - the failure happens before the file is opened.</para>
///
/// <para><b>Atomic replace.</b> The bytes go to a hidden sibling temporary, are
/// flushed to disk, and are then moved over the real name. A reader sees the old
/// array or the new one; a crash leaves the old one and a temporary that the next
/// save deletes.</para>
///
/// <para><b>Damaged file.</b> When the file exists and cannot be parsed, the load
/// reports it and returns no sources. The next save first copies those bytes to
/// <c>remote-media-sources.invalid-&lt;timestamp&gt;.json</c>, so the only copy of
/// a hand-edited file survives the repair. The copy is best effort: failing to
/// make it aborts the save rather than destroying what it was made for.</para>
/// </summary>
internal sealed class RemoteMediaSourceStore(string filePath)
{
    private const string BackupPrefix = "remote-media-sources.invalid-";

    private readonly string _filePath = Path.GetFullPath(filePath);

    /// <summary>A store over <paramref name="filePath"/>.</summary>
    public static RemoteMediaSourceStore At(string filePath) => new(filePath);

    /// <summary>The file this store reads and writes.</summary>
    public string FilePath => _filePath;

    public async Task<RemoteSourceLoad> LoadAsync(CancellationToken token = default)
    {
        byte[]? payload;

        try
        {
            payload = await ReadIfExistsAsync(token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RemoteSourceLoad([], Describe(ex), FileExisted: true);
        }

        if (payload is null)
            return new RemoteSourceLoad([], Problem: null, FileExisted: false);

        var offset = HasUtf8Bom(payload) ? 3 : 0;
        ReadOnlyMemory<byte> json = payload.AsMemory(offset);

        if (IsBlank(json.Span))
            return new RemoteSourceLoad([], Problem: null, FileExisted: true);

        try
        {
            return new RemoteSourceLoad(Validate(Parse(json, _filePath), _filePath), Problem: null, FileExisted: true);
        }
        catch (InvalidDataException ex)
        {
            return new RemoteSourceLoad([], ex.Message, FileExisted: true);
        }
    }

    /// <summary>
    /// Replaces the file with <paramref name="sources"/>, or leaves it alone.
    ///
    /// <para>Throws <see cref="InvalidDataException"/> when the batch itself is not
    /// storable (nothing has been written at that point), and
    /// <see cref="IOException"/> / <see cref="UnauthorizedAccessException"/> when
    /// the file system refused. In both cases the previous file is intact.</para>
    /// </summary>
    public async Task SaveAsync(IReadOnlyList<RemoteMediaSource> sources, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        token.ThrowIfCancellationRequested();

        var validated = Validate(sources, _filePath);
        var payload = Serialize(validated);

        var directory = Path.GetDirectoryName(_filePath);

        if (string.IsNullOrEmpty(directory))
            directory = ".";

        Directory.CreateDirectory(directory);

        // Only when there is something readable-looking to protect. A load that
        // reported a problem sets no flag on this object by design - the caller
        // passes the load, not this store - so the check is done on the file: a
        // file that is present and does not parse is the one worth copying.
        await PreserveDamagedFileAsync(directory, token).ConfigureAwait(false);

        var tempPath = Path.Combine(directory, $".{Path.GetFileName(_filePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await WriteTempAsync(tempPath, payload, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            // Same-directory rename: atomic on NTFS. The overwrite form is
            // MoveFileEx with MOVEFILE_REPLACE_EXISTING, which is one operation,
            // so a reader never sees a moment with no file.
            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    private async Task PreserveDamagedFileAsync(string directory, CancellationToken token)
    {
        if (!File.Exists(_filePath))
            return;

        var exists = await TryReadAsync(_filePath, token).ConfigureAwait(false);

        if (exists is null)
            return;

        var offset = HasUtf8Bom(exists) ? 3 : 0;
        var body = exists.AsMemory(offset);

        if (IsBlank(body.Span))
            return;

        try
        {
            Validate(Parse(body, _filePath), _filePath);

            return;
        }
        catch (InvalidDataException)
        {
            // Fall through: this is the file worth copying.
        }

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

        try
        {
            File.Copy(_filePath, Path.Combine(directory, $"{BackupPrefix}{stamp}.json"), overwrite: false);
        }
        catch (IOException ex)
        {
            // A name collision between two saves in the same second, or a full
            // disk. Either way the original is about to be replaced, and the
            // caller has to hear about it: refusing the save keeps the bytes.
            throw new IOException(
                $"The remote media source file is unreadable and could not be preserved: {_filePath}", ex);
        }
    }

    private static async Task<byte[]?> TryReadAsync(string path, CancellationToken token)
    {
        try
        {
            return await ReadFileAsync(path, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<byte[]?> ReadIfExistsAsync(CancellationToken token)
    {
        try
        {
            return await ReadFileAsync(_filePath, token).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static async Task<byte[]> ReadFileAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
        });

        using MemoryStream buffer = new();
        await stream.CopyToAsync(buffer, token).ConfigureAwait(false);

        return buffer.ToArray();
    }

    private static async Task WriteTempAsync(string tempPath, byte[] payload, CancellationToken token)
    {
        SetHidden(tempPath);

        await using var stream = new FileStream(tempPath, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        });

        await stream.WriteAsync(payload.AsMemory(), token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);

        // The rename must not land before its bytes, or a power loss leaves the
        // new name present and empty.
        stream.Flush(flushToDisk: true);
    }

    private static byte[] Serialize(IReadOnlyList<RemoteMediaSource> sources)
    {
        ArrayBufferWriter<byte> buffer = new();

        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartArray();

            foreach (var source in sources)
            {
                writer.WriteStartObject();
                writer.WriteString("Id", source.Id);
                writer.WriteString("Name", source.Name);
                writer.WriteString("Root", source.Root);
                writer.WriteNumber("Kinds", (int)source.Kinds);

                // Written only when it is not the default, so a list of SMB sources
                // saves to the exact bytes the previous round wrote and no diff of a
                // user's file appears for a feature they did not use.
                if (!string.Equals(source.Protocol, RemoteProtocols.Smb, StringComparison.Ordinal))
                    writer.WriteString("Protocol", source.Protocol);

                // Same rule, and for the same reason: absent for every source that has
                // no Jellyfin user, and absent for an SMB or WebDAV record whose bytes are
                // therefore unchanged by this build.
                if (!string.IsNullOrEmpty(source.JellyfinUserId))
                    writer.WriteString("JellyfinUserId", source.JellyfinUserId);

                // And the same rule again for Emby. Both Emby members are omitted when empty,
                // so a Jellyfin-only or share-only install still saves to the bytes it read -
                // which is the whole compatibility story for this file, and the reason each
                // protocol's fields are written per record rather than as one nested object.
                if (!string.IsNullOrEmpty(source.EmbyUserId))
                    writer.WriteString("EmbyUserId", source.EmbyUserId);

                if (!string.IsNullOrEmpty(source.EmbyServerId))
                    writer.WriteString("EmbyServerId", source.EmbyServerId);

                // And the same rule for Plex: one non-secret member, written only when it is
                // set, so a Jellyfin-only, Emby-only or share-only install still saves to the
                // bytes it read. The TOKEN is not here and never will be - it is in the
                // credential store, keyed by this record's id.
                if (!string.IsNullOrEmpty(source.PlexMachineIdentifier))
                    writer.WriteString("PlexMachineIdentifier", source.PlexMachineIdentifier);

                // The revision of the token configuration this record stands for. A SECOND
                // member rather than a richer first one, and written under the same rule: an
                // install with no Plex source, and a Plex record that has not been verified,
                // both save to the bytes they read. It is what lets two accounts on ONE server
                // be told apart - see RemoteMediaSource.PlexCredentialRevision.
                if (!string.IsNullOrEmpty(source.PlexCredentialRevision))
                    writer.WriteString("PlexCredentialRevision", source.PlexCredentialRevision);

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static List<RemoteMediaSource> Parse(ReadOnlyMemory<byte> json, string origin)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{origin}: the remote media source file is not valid JSON.", ex);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{origin}: the remote media source file must contain a JSON array.");

            List<RemoteMediaSource> result = new();
            var index = 0;

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"{origin}: record {index} is not a JSON object.");

                var id = ReadGuid(element, "Id", origin, index);
                var name = ReadString(element, "Name", origin, index);
                var root = ReadString(element, "Root", origin, index);
                var kinds = ReadKinds(element, origin, index);

                // Absent is SMB; a value this build does not speak is refused by
                // validation rather than guessed at.
                var protocol = ReadOptionalString(element, "Protocol") is { } declared
                    ? RemoteMediaSource.NormalizeProtocol(declared)
                    : RemoteProtocols.Smb;

                result.Add(new RemoteMediaSource(id, name, root, kinds, protocol)
                {
                    JellyfinUserId = ReadOptionalString(element, "JellyfinUserId") ?? string.Empty,
                    EmbyUserId = ReadOptionalString(element, "EmbyUserId") ?? string.Empty,
                    EmbyServerId = ReadOptionalString(element, "EmbyServerId") ?? string.Empty,
                    PlexMachineIdentifier = ReadOptionalString(element, "PlexMachineIdentifier") ?? string.Empty,
                    PlexCredentialRevision = ReadOptionalString(element, "PlexCredentialRevision") ?? string.Empty,
                });

                index++;
            }

            return result;
        }
    }

    private static Guid ReadGuid(JsonElement element, string propertyName, string origin, int index)
    {
        if (!element.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.String
            || !Guid.TryParse(value.GetString(), out var parsed))
        {
            throw new InvalidDataException($"{origin}: record {index} has no valid '{propertyName}' GUID.");
        }

        return parsed;
    }

    private static string ReadString(JsonElement element, string propertyName, string origin, int index)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"{origin}: record {index} has no '{propertyName}' string.");

        return value.GetString() ?? string.Empty;
    }

    /// <summary>
    /// One optional string member: null when it is absent, and a refusal when it is
    /// present but not a string.
    ///
    /// <para>Refusing a wrong TYPE rather than ignoring it matters: a
    /// <c>"Protocol": 2</c> hand-edited into the file would otherwise be read as
    /// absent, and a WebDAV source would come back as an SMB one - opening an
    /// <c>https://</c> address as a share.</para>
    /// </summary>
    private static string? ReadOptionalString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;

        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"'{propertyName}' must be a string.");

        return value.GetString();
    }

    private static RemoteMediaKinds ReadKinds(JsonElement element, string origin, int index)
    {
        if (!element.TryGetProperty("Kinds", out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var kinds))
        {
            throw new InvalidDataException($"{origin}: record {index} has no numeric 'Kinds' value.");
        }

        return (RemoteMediaKinds)kinds;
    }

    private static List<RemoteMediaSource> Validate(IReadOnlyList<RemoteMediaSource> sources, string origin)
    {
        List<RemoteMediaSource> result = new(sources.Count);
        HashSet<Guid> ids = new();

        // Three sets rather than one, because the three protocols compare roots by
        // different rules: a share name is case-insensitive, an HTTP path is not, and
        // the two media servers and a WebDAV collection are four different things that
        // must not be able to collide with each other either.
        HashSet<string> uncRoots = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> davRoots = new(StringComparer.Ordinal);
        HashSet<string> jellyfinRoots = new(StringComparer.Ordinal);
        HashSet<string> embyRoots = new(StringComparer.Ordinal);
        HashSet<string> plexRoots = new(StringComparer.Ordinal);

        for (var index = 0; index < sources.Count; index++)
        {
            var source = sources[index];

            if (source is null)
                throw new InvalidDataException($"{origin}: record {index} is missing.");

            if (source.Id == Guid.Empty)
                throw new InvalidDataException($"{origin}: record {index} has an empty id.");

            if (!RemoteMediaSource.TryNormalizeName(source.Name, out var name))
                throw new InvalidDataException($"{origin}: record {index} has an unusable name.");

            if (!RemoteMediaSource.IsUsableKinds(source.Kinds))
                throw new InvalidDataException($"{origin}: record {index} has unsupported kinds '{source.Kinds}'.");

            if (!RemoteMediaSource.IsKnownProtocol(source.Protocol))
                throw new InvalidDataException($"{origin}: record {index} has unknown protocol '{source.Protocol}'.");

            if (!RemoteMediaSource.TryNormalizeRoot(source.Protocol, source.Root, out var root))
                throw new InvalidDataException($"{origin}: record {index} has an invalid root.");

            if (!ids.Add(source.Id))
                throw new InvalidDataException($"{origin}: record {index} repeats id '{source.Id}'.");

            // The user id, when present, has to be the shape the API takes. A hand-edited
            // value carrying a separator would compose a request path that names a
            // different route, so it is refused here rather than at the first request.
            if (source.JellyfinUserId.Length > 0 && !JellyfinIdentity.IsServerId(source.JellyfinUserId))
            {
                throw new InvalidDataException(
                    $"{origin}: record {index} has a malformed Jellyfin user id.");
            }

            // The Emby user id is REFUSED rather than dropped when it is malformed, for the
            // same reason and with more force: an Emby route names the user in its PATH
            // (/emby/Users/{UserId}/Items), so a value carrying "/" or "?" would compose a
            // different request entirely.
            if (source.EmbyUserId.Length > 0 && !EmbyIdentity.IsUserId(source.EmbyUserId))
            {
                throw new InvalidDataException(
                    $"{origin}: record {index} has a malformed Emby user id.");
            }

            // A user id on a source that is not that protocol is a leftover from a protocol
            // switch. It is dropped rather than refused: the record is otherwise valid,
            // and keeping it would either be written to the file for a share or silently
            // reappear if the protocol were switched back.
            var carried = source.HasJellyfinUser ? source.JellyfinUserId : string.Empty;
            var carriedEmbyUser = source.HasEmbyUser ? source.EmbyUserId : string.Empty;

            // The server id is informational (see RemoteMediaSource.EmbyServerId), so a
            // wrong-shaped one is dropped instead of failing the file: the value is not used
            // in any route, and refusing to load a working install over a display field would
            // be a hard failure caused by something nothing depends on.
            var carriedEmbyServer = source.IsEmby && EmbyIdentity.IsServerId(source.EmbyServerId)
                ? source.EmbyServerId
                : string.Empty;

            // Plex's identifier is treated the same way, for the same reason - but the SHAPE
            // rule is its own, because PMS documents machineIdentifier as an opaque string
            // rather than as a GUID (see PlexCredential.IsMachineIdentifier).
            var carriedPlexMachine = source.IsPlex && PlexCredential.IsMachineIdentifier(source.PlexMachineIdentifier)
                ? source.PlexMachineIdentifier
                : string.Empty;

            // And the revision of the token configuration, on the same rule and with one
            // difference: dropping it is not the same as leaving it out. A record whose revision
            // is dropped reads as "not verified", which the source then reports as "check the
            // token again" - the safe direction, because it can only ever cause one
            // re-verification rather than a listing filed under the wrong account. Refusing the
            // whole file over a field a hand-edit could corrupt would lose an otherwise working
            // install.
            var carriedPlexRevision =
                source.IsPlex && PlexCredential.IsRevision(source.PlexCredentialRevision)
                    ? source.PlexCredentialRevision
                    : string.Empty;

            // A record carrying a revision but no identifier would be half a binding: the
            // machine is what says WHICH server. The revision is therefore dropped with the
            // identifier rather than kept beside an empty one.
            if (carriedPlexMachine.Length == 0)
                carriedPlexRevision = string.Empty;

            var duplicate = RemoteMediaSource.NormalizeProtocol(source.Protocol) switch
            {
                var protocol when string.Equals(protocol, RemoteProtocols.WebDav, StringComparison.Ordinal)
                    => !davRoots.Add(root),
                var protocol when string.Equals(protocol, RemoteProtocols.Jellyfin, StringComparison.Ordinal)
                    => !jellyfinRoots.Add(root),
                var protocol when string.Equals(protocol, RemoteProtocols.Emby, StringComparison.Ordinal)
                    => !embyRoots.Add(root),
                var protocol when string.Equals(protocol, RemoteProtocols.Plex, StringComparison.Ordinal)
                    => !plexRoots.Add(root),
                _ => !uncRoots.Add(root),
            };

            // Two records over one root would scan it twice and list every file
            // twice, and the person would have no way to see which of the two rows
            // was the odd one. Cross-protocol duplicates cannot exist: a UNC root, an
            // HTTP URI and a media server address are never the same string.
            if (duplicate)
                throw new InvalidDataException($"{origin}: record {index} repeats root '{root}'.");

            result.Add(source with
            {
                Name = name,
                Root = root,
                Protocol = RemoteMediaSource.NormalizeProtocol(source.Protocol),
                JellyfinUserId = carried,
                EmbyUserId = carriedEmbyUser,
                EmbyServerId = carriedEmbyServer,
                PlexMachineIdentifier = carriedPlexMachine,
                PlexCredentialRevision = carriedPlexRevision,
            });
        }

        return result;
    }

    /// <summary>
    /// The batch after one source is added or edited: same list, same order, one
    /// record replaced in place or appended.
    ///
    /// <para>In place, by ID, because a person who renames source 2 of 3 expects it
    /// to still be the second row. Appending an edit would make it jump to the
    /// bottom and look like a second source.</para>
    ///
    /// <para>Throws <see cref="InvalidDataException"/> when the id is empty, when
    /// the edit would give two sources the same root, or when the name, root or
    /// kinds are unusable - the same rules a save enforces, checked here so the
    /// dialog can refuse before it offers to save.</para>
    /// </summary>
    internal static IReadOnlyList<RemoteMediaSource> Upsert(
        IReadOnlyList<RemoteMediaSource> sources,
        RemoteMediaSource source)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(source);

        if (source.Id == Guid.Empty)
            throw new InvalidDataException("A network source needs an id.");

        if (!RemoteMediaSource.TryNormalizeName(source.Name, out var name))
            throw new InvalidDataException("A network source needs a name.");

        if (!RemoteMediaSource.IsKnownProtocol(source.Protocol))
            throw new InvalidDataException($"Unknown network protocol '{source.Protocol}'.");

        if (!RemoteMediaSource.TryNormalizeRoot(source.Protocol, source.Root, out var root))
            throw new InvalidDataException("A network source needs a valid root.");

        if (!RemoteMediaSource.IsUsableKinds(source.Kinds))
            throw new InvalidDataException("A network source needs at least one library.");

        if (source.JellyfinUserId.Length > 0 && !JellyfinIdentity.IsServerId(source.JellyfinUserId))
            throw new InvalidDataException("The recorded Jellyfin user id is malformed.");

        if (source.EmbyUserId.Length > 0 && !EmbyIdentity.IsUserId(source.EmbyUserId))
            throw new InvalidDataException("The recorded Emby user id is malformed.");

        var normalized = source with
        {
            Name = name,
            Root = root,
            Protocol = RemoteMediaSource.NormalizeProtocol(source.Protocol),
            JellyfinUserId = source.HasJellyfinUser ? source.JellyfinUserId : string.Empty,
            EmbyUserId = source.HasEmbyUser ? source.EmbyUserId : string.Empty,
            EmbyServerId = source.IsEmby && EmbyIdentity.IsServerId(source.EmbyServerId)
                ? source.EmbyServerId
                : string.Empty,
            PlexMachineIdentifier = source.IsPlex && PlexCredential.IsMachineIdentifier(source.PlexMachineIdentifier)
                ? source.PlexMachineIdentifier
                : string.Empty,
            PlexCredentialRevision = source.IsPlex
                && PlexCredential.IsMachineIdentifier(source.PlexMachineIdentifier)
                && PlexCredential.IsRevision(source.PlexCredentialRevision)
                    ? source.PlexCredentialRevision
                    : string.Empty,
        };

        foreach (var other in sources)
        {
            // An edit is not a duplicate of itself: the record being replaced has this
            // same root by definition, and the loop's job is the OTHER records. Repointing
            // a Jellyfin source at a different server or account is therefore allowed here
            // - what it must invalidate is the old credential and the old cached trail,
            // and both are decided elsewhere (JellyfinCredential.AppliesTo, and the
            // cache's per-root slot).
            if (other.Id == normalized.Id)
                continue;

            // Only a record of the SAME protocol can be a duplicate. The two media servers put
            // their API in different places and identify their items with different schemes, so
            // a Jellyfin source and an Emby source that answer on one address are two records
            // for two products - and this is the same rule Validate applies on load, which is
            // what keeps "the store accepted it" and "the file loads" from disagreeing.
            if (!RemoteMediaSource.NormalizeProtocol(other.Protocol)
                .Equals(normalized.Protocol, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (other.HasRoot(root))
                throw new InvalidDataException($"Another network source already uses '{root}'.");
        }

        List<RemoteMediaSource> result = new(sources.Count + 1);
        var replaced = false;

        foreach (var other in sources)
        {
            if (!replaced && other.Id == normalized.Id)
            {
                result.Add(normalized);
                replaced = true;

                continue;
            }

            result.Add(other);
        }

        if (!replaced)
            result.Add(normalized);

        return result;
    }

    /// <summary>The batch without one source.</summary>
    internal static IReadOnlyList<RemoteMediaSource> Without(
        IReadOnlyList<RemoteMediaSource> sources,
        Guid id)
    {
        ArgumentNullException.ThrowIfNull(sources);

        return sources.Where(source => source.Id != id).ToList();
    }

    private static bool HasUtf8Bom(byte[] payload) =>
        payload.Length >= 3 && payload[0] == 0xEF && payload[1] == 0xBB && payload[2] == 0xBF;

    private static bool IsBlank(ReadOnlySpan<byte> payload)
    {
        foreach (var value in payload)
        {
            if (value is 0x20 or 0x09 or 0x0D or 0x0A)
                continue;

            return false;
        }

        return true;
    }

    private static string Describe(Exception ex) =>
        $"{ex.GetType().Name}: {ex.Message}";

    private static void SetHidden(string path)
    {
        try
        {
            new FileInfo(path).Attributes = FileAttributes.Hidden;
        }
        catch (IOException)
        {
            // Cosmetic: a file system that refuses the attribute must not fail
            // the write.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;

            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best-effort cleanup of this round's temporary file.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of this round's temporary file.
        }
    }
}
