using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Components;

/// <summary>Owns package receipts, verified payloads and local preferences, never mpv configuration.</summary>
public sealed class ComponentManager
{
    private const long MaxExpandedBytes = 64 * 1024 * 1024;
    private const long MaxLyricRuntimeBytes = 160 * 1024 * 1024;
    private const long MaxPayloadBytes = 2L * 1024 * 1024 * 1024;
    private const int MaxCatalogBytes = 2 * 1024 * 1024;
    private readonly string _root;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _preferenceLock = new();
    private IReadOnlyList<ComponentDefinition> _approvedComponents = [];
    private List<ComponentPreference> _preferences;
    public ComponentCatalog Catalog { get; private set; } = new();

    public ComponentManager(string root, HttpClient http)
    {
        _root = Path.GetFullPath(root);
        _http = http ?? throw new ArgumentNullException(nameof(http));
        ComponentPaths.NoLinks(_root);
        var path = ComponentPaths.Under(_root, "state.json");
        if (File.Exists(path) && new FileInfo(path).Length > MaxCatalogBytes) throw new InvalidDataException("Component preferences are too large.");
        _preferences = File.Exists(path)
            ? JsonSerializer.Deserialize(File.ReadAllBytes(path), ComponentJsonContext.Default.ListComponentPreference)
                ?? throw new InvalidDataException("Component preferences are empty.")
            : [];
        foreach (var preference in _preferences) ValidatePreference(preference);
        if (_preferences.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _preferences.Count)
            throw new InvalidDataException("Duplicate component preferences.");
    }

    public async Task<ComponentCatalog> LoadCatalogAsync(string bundledPath, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var bundled = ReadCatalog(await ReadSmallFile(bundledPath, cancellationToken).ConfigureAwait(false));
            _approvedComponents = bundled.Components.Where(ComponentAdapters.RequiresAppApproval)
                .Select(CloneDefinition).ToArray();
            var cache = ComponentPaths.Under(_root, "catalog.json");
            if (File.Exists(cache))
            {
                try { return Catalog = IncludeApprovedComponents(ReadCatalog(await ReadSmallFile(cache, cancellationToken).ConfigureAwait(false))); }
                catch (Exception e) when (e is JsonException or InvalidDataException or IOException) { }
            }
            return Catalog = IncludeApprovedComponents(bundled);
        }
        finally { _gate.Release(); }
    }

    public async Task<ComponentCatalog> RefreshCatalogAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        Https(uri.AbsoluteUri);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            Https(response.RequestMessage?.RequestUri?.AbsoluteUri ?? uri.AbsoluteUri);
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var memory = new MemoryStream();
            await CopyBounded(input, memory, MaxCatalogBytes, cancellationToken).ConfigureAwait(false);
            var bytes = memory.ToArray(); var catalog = ReadCatalog(bytes);
            await AtomicWrite(ComponentPaths.Under(_root, "catalog.json"), bytes, cancellationToken).ConfigureAwait(false);
            return Catalog = IncludeApprovedComponents(catalog);
        }
        finally { _gate.Release(); }
    }

    public async Task<ComponentInspection> InspectAsync(string id, CancellationToken cancellationToken = default)
    {
        ComponentPaths.Segment(id);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await InspectCore(id, cancellationToken).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    public IReadOnlyList<string> EnumerateInstalledIds()
    {
        var packages = ComponentPaths.Under(_root, "packages");
        if (!Directory.Exists(packages)) return [];
        var ids = new List<string>();
        foreach (var directory in Directory.EnumerateDirectories(packages))
        {
            var id = Path.GetFileName(directory);
            try
            {
                ComponentPaths.Segment(id); ComponentPaths.NoLinks(directory);
                if (File.Exists(Receipt(id))) ids.Add(id);
            }
            catch (InvalidDataException) { }
        }
        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    private async Task<ComponentInspection> InspectCore(string id, CancellationToken token)
    {
        ComponentInstallation? installation = null;
        try
        {
            var receiptPath = Receipt(id);
            if (!File.Exists(receiptPath)) return new(ComponentInstallStatus.NotInstalled, null, "");
            installation = JsonSerializer.Deserialize(await ReadSmallFile(receiptPath, token).ConfigureAwait(false), ComponentJsonContext.Default.ComponentInstallation)
                ?? throw new InvalidDataException("Missing installation receipt.");
            ValidateDefinition(installation.Definition);
            if (!string.Equals(installation.Definition.Id, id, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installation receipt identity mismatch.");
            var versionPath = VersionPath(id, installation.Definition.Version); installation.VersionPath = versionPath;
            if (installation.Files is null || installation.Files.Count == 0 || installation.Files.Count > 4096) throw new InvalidDataException("Installation receipt has no payload files.");
            if (ComponentAdapters.HasReservedIdentity(installation.Definition))
            {
                ValidateApprovedInstallation(installation);
                if (id == ComponentAdapters.LyricRuntimeId || ComponentAdapters.IsWebResolver(installation.Definition))
                    ValidateExecutableDirectories(installation);
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in installation.Files)
            {
                token.ThrowIfCancellationRequested();
                if (file is null || file.Length < 0) throw new InvalidDataException("Invalid installed payload metadata.");
                if (!names.Add(ComponentPaths.Relative(file.RelativePath))) throw new InvalidDataException("Duplicate installed payload path.");
                var path = ComponentPaths.Under(versionPath, file.RelativePath);
                if (!File.Exists(path) || new FileInfo(path).Length != file.Length || !ValidHash(file.Sha256)
                    || !string.Equals(await HashFile(path, token).ConfigureAwait(false), file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("An installed payload file is missing or has changed.");
            }
            foreach (var required in installation.Definition.Payloads.SelectMany(x => x.RequiredFiles))
                if (!names.Contains(ComponentPaths.Relative(required))) throw new InvalidDataException("A required payload file is missing.");
            return new(ComponentInstallStatus.Installed, installation, "");
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        { return new(ComponentInstallStatus.Damaged, installation, e.Message); }
    }

    public async Task InstallAsync(ComponentDefinition definition, IProgress<ComponentProgress>? progress = null,
        CancellationToken cancellationToken = default, string? mirrorUrl = null)
    {
        ValidateDefinition(definition);
        // Detach from mutable UI/catalog objects before the first await.
        definition = CloneDefinition(definition);
        var sources = definition.Payloads.Select(payload => Source(definition, payload, mirrorUrl)).ToArray();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? staging = null;
        try
        {
            if (ComponentAdapters.HasReservedIdentity(definition)) ApprovedDefinition(definition);
            var packageRoot = ComponentPaths.Under(_root, "packages/" + definition.Id);
            Directory.CreateDirectory(packageRoot);
            staging = ComponentPaths.Under(packageRoot, ".staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var payloadRoot = ComponentPaths.Under(staging, "payload"); Directory.CreateDirectory(payloadRoot);
            var total = definition.Payloads.Sum(x => x.Size); long received = 0; long expanded = 0;
            for (var i = 0; i < definition.Payloads.Count; i++)
            {
                var payload = definition.Payloads[i];
                var download = ComponentPaths.Under(staging, "download-" + i);
                received = await Download(definition.Id, payload, sources[i], download, received, total, progress, cancellationToken).ConfigureAwait(false);
                progress?.Report(new(definition.Id, "Verifying", received, total));
                if (!string.Equals(await HashFile(download, cancellationToken).ConfigureAwait(false), payload.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Downloaded payload checksum does not match the catalog.");
                if (payload.Archive == "zip")
                {
                    var lyricFiles = definition.Id == ComponentAdapters.LyricRuntimeId
                        ? payload.RequiredFiles.ToHashSet(StringComparer.Ordinal) : null;
                    expanded = await Extract(download, payloadRoot, expanded, lyricFiles, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    var target = ComponentPaths.Under(payloadRoot, payload.FileName);
                    File.Move(download, target, false);
                }
                foreach (var required in payload.RequiredFiles)
                    if (!File.Exists(ComponentPaths.Under(payloadRoot, required))) throw new InvalidDataException("Downloaded package is missing a required file.");
            }
            var installation = new ComponentInstallation { Definition = definition };
            foreach (var file in Directory.EnumerateFiles(payloadRoot, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested(); ComponentPaths.NoLinks(file);
                installation.Files.Add(new() { RelativePath = Path.GetRelativePath(payloadRoot, file).Replace('\\', '/'), Length = new FileInfo(file).Length, Sha256 = await HashFile(file, cancellationToken).ConfigureAwait(false) });
            }
            if (installation.Files.Count == 0) throw new InvalidDataException("Downloaded package contains no files.");
            if (ComponentAdapters.RequiresAppApproval(definition)) ValidateApprovedInstallation(installation);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new(definition.Id, "Installing", received, total));
            // Publishing is a short non-cancellable transaction: receipt and version must agree.
            var versionPath = VersionPath(definition.Id, definition.Version);
            var backup = ComponentPaths.Under(packageRoot, ".backup-" + Guid.NewGuid().ToString("N"));
            var replaced = Directory.Exists(versionPath);
            if (replaced) { ComponentPaths.NoLinks(versionPath); Directory.Move(versionPath, backup); }
            var promoted = false;
            try
            {
                Directory.Move(payloadRoot, versionPath); promoted = true;
                await AtomicWrite(Receipt(definition.Id), JsonSerializer.SerializeToUtf8Bytes(installation, ComponentJsonContext.Default.ComponentInstallation), CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                if (promoted) ComponentPaths.DeleteTree(_root, versionPath);
                if (replaced && Directory.Exists(backup)) Directory.Move(backup, versionPath);
                throw;
            }
            if (replaced) ComponentPaths.DeleteTree(_root, backup);
            progress?.Report(new(definition.Id, "Installed", received, total));
        }
        finally
        {
            try { if (staging is not null) ComponentPaths.DeleteTree(_root, staging); }
            finally { _gate.Release(); }
        }
    }

    public async Task UninstallAsync(string id, CancellationToken cancellationToken = default)
    {
        ComponentPaths.Segment(id);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var preference = GetPreference(id); preference.Enabled = false;
            await SavePreferenceCore(preference, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var directory = ComponentPaths.Under(_root, "packages/" + id);
            // No catalog-supplied or user-imported paths are followed by deletion.
            ComponentPaths.DeleteTree(_root, directory);
        }
        finally { _gate.Release(); }
    }

    public ComponentPreference GetPreference(string id)
    {
        ComponentPaths.Segment(id);
        lock (_preferenceLock)
        {
            var value = _preferences.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            return value is null ? new() { Id = id } : ClonePreference(value);
        }
    }

    public Task SavePreferenceAsync(ComponentPreference preference, CancellationToken cancellationToken = default) =>
        SavePreferencesAsync(new ComponentPreference[] { preference }, cancellationToken);

    public async Task SavePreferencesAsync(IReadOnlyList<ComponentPreference> preferences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var copies = preferences.Select(preference => { ValidatePreference(preference); return ClonePreference(preference); }).ToArray();
        if (copies.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != copies.Length)
            throw new InvalidDataException("Duplicate component preferences in a batch.");
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var preference in copies)
                if (preference.Enabled && !GetPreference(preference.Id).Enabled
                    && (await InspectCore(preference.Id, cancellationToken).ConfigureAwait(false)).Status != ComponentInstallStatus.Installed)
                    throw new InvalidOperationException("The component must finish installation and pass verification before it can be enabled.");
            await SavePreferencesCore(copies, cancellationToken).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private Task SavePreferenceCore(ComponentPreference preference, CancellationToken token) => SavePreferencesCore(new ComponentPreference[] { preference }, token);

    private async Task SavePreferencesCore(IReadOnlyList<ComponentPreference> preferences, CancellationToken token)
    {
        var ids = preferences.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<ComponentPreference> next;
        lock (_preferenceLock) next = _preferences.Where(x => !ids.Contains(x.Id)).Select(ClonePreference).ToList();
        next.AddRange(preferences.Select(ClonePreference));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(next, ComponentJsonContext.Default.ListComponentPreference);
        if (next.Count > 1024 || bytes.Length > MaxCatalogBytes) throw new InvalidDataException("Component preferences exceed their size limit.");
        await AtomicWrite(ComponentPaths.Under(_root, "state.json"), bytes, token).ConfigureAwait(false);
        lock (_preferenceLock) _preferences = next;
    }

    public string GetInstalledPath(string id, string relativePath)
    {
        ComponentPaths.Segment(id); var name = ComponentPaths.Relative(relativePath);
        var receiptPath = Receipt(id);
        if (!File.Exists(receiptPath)) throw new InvalidOperationException("The component is not installed.");
        var installation = JsonSerializer.Deserialize(File.ReadAllBytes(receiptPath), ComponentJsonContext.Default.ComponentInstallation)
            ?? throw new InvalidDataException("Missing installation receipt.");
        ValidateDefinition(installation.Definition);
        if (!string.Equals(installation.Definition.Id, id, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installation receipt identity mismatch.");
        if (installation.Files is null || !installation.Files.Any(x => x is not null && string.Equals(ComponentPaths.Relative(x.RelativePath), name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The requested path is not an installed payload.");
        return ComponentPaths.Under(VersionPath(id, installation.Definition.Version), name);
    }

    private string Receipt(string id) => ComponentPaths.Under(_root, "packages/" + id + "/install.json");
    private string VersionPath(string id, string version) => ComponentPaths.Under(_root, "packages/" + id + "/" + version);
    private static ComponentPreference ClonePreference(ComponentPreference value) => new()
    { Id = value.Id, Enabled = value.Enabled, Order = value.Order, Preset = value.Preset, MirrorUrl = value.MirrorUrl, Parameters = new(value.Parameters, StringComparer.Ordinal) };
    private static ComponentDefinition CloneDefinition(ComponentDefinition value) =>
        JsonSerializer.Deserialize(SerializeDefinition(value), ComponentJsonContext.Default.ComponentCatalog)!.Components[0];

    private static byte[] SerializeDefinition(ComponentDefinition value) => JsonSerializer.SerializeToUtf8Bytes(
        new ComponentCatalog { Revision = "snapshot", Components = [value] }, ComponentJsonContext.Default.ComponentCatalog);

    private ComponentCatalog IncludeApprovedComponents(ComponentCatalog catalog)
    {
        catalog.Components.RemoveAll(ComponentAdapters.HasReservedIdentity);
        catalog.Components.AddRange(_approvedComponents.Select(CloneDefinition));
        return catalog;
    }

    private ComponentDefinition ApprovedDefinition(ComponentDefinition definition)
    {
        var approved = _approvedComponents.SingleOrDefault(item => item.Id == definition.Id);
        if (approved is null || !SerializeDefinition(approved).AsSpan().SequenceEqual(SerializeDefinition(definition)))
            throw new InvalidDataException("The component does not match the version supported by this app.");
        return approved;
    }

    private void ValidateApprovedInstallation(ComponentInstallation installation)
    {
        var expected = ComponentAdapters.ApprovedInstalledFiles(ApprovedDefinition(installation.Definition));
        if (installation.Files.Count != expected.Count || installation.Files.Any(file => file is null
            || !expected.TryGetValue(file.RelativePath, out var hash)
            || !string.Equals(file.Sha256, hash, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The component files do not match the approved installation.");
    }

    private static void ValidateExecutableDirectories(ComponentInstallation installation)
    {
        var expected = installation.Files.Select(file => ComponentPaths.Under(installation.VersionPath, file.RelativePath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in expected.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any(path => !expected.Contains(path)))
                throw new InvalidDataException("The component executable directory contains an unexpected file.");
    }

    private static void ValidatePreference(ComponentPreference preference)
    {
        if (preference is null) throw new InvalidDataException("Missing component preferences.");
        ComponentPaths.Segment(preference.Id);
        if (preference.Preset is null || preference.Preset.Length > 128 || preference.Parameters is null || preference.Parameters.Count > 128
            || preference.Parameters.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Key.Length > 128 || !double.IsFinite(x.Value)))
            throw new InvalidDataException("Invalid component preferences.");
        if (!string.IsNullOrWhiteSpace(preference.MirrorUrl)) Https(preference.MirrorUrl);
    }

    private static ComponentCatalog ReadCatalog(byte[] bytes)
    {
        if (bytes.Length > MaxCatalogBytes) throw new InvalidDataException("Component catalog is too large.");
        ComponentCatalog catalog;
        try { catalog = JsonSerializer.Deserialize(bytes, ComponentJsonContext.Default.ComponentCatalog) ?? throw new InvalidDataException("Component catalog is empty."); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid component catalog JSON.", ex); }
        if (catalog.SchemaVersion != 1 || string.IsNullOrWhiteSpace(catalog.Revision) || catalog.Revision.Length > 128 || catalog.Components is null || catalog.Components.Count > 1024)
            throw new InvalidDataException("Unsupported component catalog schema.");
        foreach (var component in catalog.Components) ValidateDefinition(component);
        if (catalog.Components.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != catalog.Components.Count)
            throw new InvalidDataException("Duplicate component IDs.");
        return catalog;
    }

    private static void ValidateDefinition(ComponentDefinition definition)
    {
        if (definition is null) throw new InvalidDataException("Missing component definition.");
        ComponentPaths.Segment(definition.Id); ComponentPaths.Segment(definition.Version);
        if (string.IsNullOrWhiteSpace(definition.Name) || string.IsNullOrWhiteSpace(definition.Kind) || string.IsNullOrWhiteSpace(definition.Adapter)
            || definition.Payloads is null || definition.Payloads.Count is 0 or > 32 || definition.Platforms is null || definition.Platforms.Count == 0
            || definition.Dependencies is null || definition.License is null || definition.Compatibility is null)
            throw new InvalidDataException("Incomplete component definition.");
        Https(definition.OfficialUrl);
        foreach (var dependency in definition.Dependencies) ComponentPaths.Segment(dependency);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var payload in definition.Payloads)
        {
            if (payload is null) throw new InvalidDataException("Missing component payload.");
            var name = ComponentPaths.Relative(payload.FileName);
            if (name.Contains('/') || !names.Add(name) || payload.Size <= 0 || payload.Size > MaxPayloadBytes || !ValidHash(payload.Sha256)
                || payload.Archive is not ("file" or "zip") || payload.RequiredFiles is null || payload.RequiredFiles.Count == 0 || payload.Mirrors is null)
                throw new InvalidDataException("Invalid component payload metadata.");
            Https(payload.Url);
            foreach (var mirror in payload.Mirrors) Https(mirror);
            foreach (var required in payload.RequiredFiles) ComponentPaths.Relative(required);
        }
    }

    private static Uri Https(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidDataException("Component sources must be absolute HTTPS URLs without embedded credentials.");
        return uri;
    }
    private static Uri Source(ComponentDefinition definition, ComponentPayload payload, string? mirror)
    {
        if (string.IsNullOrWhiteSpace(mirror)) return Https(payload.Url);
        var uri = Https(mirror);
        if (mirror.EndsWith('/')) return new(uri, Uri.EscapeDataString(payload.FileName));
        if (definition.Payloads.Count != 1) throw new InvalidDataException("A multi-file component requires a mirror base URL ending in '/'.");
        return uri;
    }
    private static bool ValidHash(string hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);
    private static async Task<string> HashFile(string path, CancellationToken token)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));
    }

    private async Task<long> Download(string id, ComponentPayload payload, Uri source, string destination, long received,
        long total, IProgress<ComponentProgress>? progress, CancellationToken token)
    {
        using var response = await _http.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode(); Https(response.RequestMessage?.RequestUri?.AbsoluteUri ?? source.AbsoluteUri);
        if (response.Content.Headers.ContentLength is long length && length != payload.Size)
            throw new InvalidDataException("Downloaded payload length does not match the catalog.");
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920]; long count = 0;
        progress?.Report(new(id, "Downloading", received, total));
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            count += read;
            if (count > payload.Size) throw new InvalidDataException("Downloaded payload exceeds its declared length.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            progress?.Report(new(id, "Downloading", received + count, total));
        }
        if (count != payload.Size) throw new InvalidDataException("Downloaded payload is incomplete.");
        await output.FlushAsync(token).ConfigureAwait(false);
        return received + count;
    }

    private static async Task<long> Extract(string archivePath, string root, long expanded, IReadOnlySet<string>? requiredOnly,
        CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        if (zip.Entries.Count > 4096) throw new InvalidDataException("Package contains too many files.");
        var expandedLimit = requiredOnly is null ? MaxExpandedBytes : MaxLyricRuntimeBytes;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Package contains a symbolic link.");
            var isDirectory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var relative = isDirectory ? entry.FullName.TrimEnd('/', '\\') : entry.FullName;
            if (relative.Length == 0) continue;
            var target = ComponentPaths.Under(root, relative);
            if (requiredOnly is not null && (isDirectory || !requiredOnly.Contains(ComponentPaths.Relative(relative)))) continue;
            if (isDirectory) { Directory.CreateDirectory(target); continue; }
            if (entry.Length < 0 || entry.Length > expandedLimit - expanded) throw new InvalidDataException("Package exceeds the expanded size limit.");
            expanded += entry.Length;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var input = entry.Open();
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            var copied = await CopyBounded(input, output, entry.Length, token).ConfigureAwait(false);
            if (copied != entry.Length) throw new InvalidDataException("Package entry is incomplete.");
        }
        return expanded;
    }

    private static async Task<long> CopyBounded(Stream input, Stream output, long limit, CancellationToken token)
    {
        var buffer = new byte[81920]; long count = 0; int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            count += read;
            if (count > limit) throw new InvalidDataException("Component data exceeds its size limit.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        return count;
    }
    private static async Task<byte[]> ReadSmallFile(string path, CancellationToken token)
    {
        if (new FileInfo(path).Length > MaxCatalogBytes) throw new InvalidDataException("Component metadata is too large.");
        return await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
    }
    private async Task AtomicWrite(string path, byte[] bytes, CancellationToken token)
    {
        ComponentPaths.NoLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                await file.WriteAsync(bytes, token).ConfigureAwait(false); await file.FlushAsync(token).ConfigureAwait(false);
                file.Flush(true);
            }
            token.ThrowIfCancellationRequested(); ComponentPaths.NoLinks(path);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
