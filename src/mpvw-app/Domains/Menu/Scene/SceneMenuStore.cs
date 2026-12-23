using mpv_winui.Platform.FileSystem;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// Reads and writes the per-scene right-click menus.
///
/// <para><b>Two files, one meaning.</b> The bundled
/// <c>Menus/menus.scenes.json</c> ships the defaults — the same entries the four
/// surfaces were hard-coded to before, so an untouched install renders exactly
/// what it rendered before. A user file in the mpv config directory overrides
/// <em>per scene</em>: a scene section that the user file carries wins, and a
/// scene it does not carry keeps the bundled default. That is what makes the
/// four scenes independent — restoring one scene cannot reach into another, and
/// a file written by an older build that knows only one scene still renders the
/// other three.</para>
///
/// <para><b>Nothing else is written or read here.</b> The menu bar's own files
/// (<c>mpvw-menu.conf</c>, <c>Menus/menus.json</c> and the user override of the
/// latter) and mpv's <c>menu.conf</c> are left exactly as they were: they are
/// different menus with different consumers, and folding them in would have
/// meant guessing which scene a context-menu entry belonged to.</para>
///
/// <para><b>Cached on the file's own identity.</b> A right-click asks for a
/// scene; re-reading and re-parsing on every click would be waste, but a cache
/// that never expires would ignore an edit until the app restarts. The cache
/// key is <c>(last write time, length)</c> of both files, so an edit is picked
/// up on the next open and nothing has to publish an invalidation event across
/// windows.</para>
/// </summary>
public sealed class SceneMenuStore
{
    private static readonly Logger _logger = LogManager.GetLogger(nameof(SceneMenuStore));

    private static readonly Lazy<SceneMenuStore> _lazy = new(() => new SceneMenuStore(), true);
    public static SceneMenuStore Instance => _lazy.Value;

    private static readonly JsonSerializerOptions _writeOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly FileCache _bundled = new();
    private readonly FileCache _user = new();

    /// <summary>Uses the app's real locations. Tests take the other constructor.</summary>
    public SceneMenuStore()
        : this(
            Path.Combine(System.AppContext.BaseDirectory, "Menus", "menus.scenes.json"),
            Path.Combine(AppData.Current.MpvConfigDirectory, "menus.scenes.json"))
    {
    }

    /// <param name="bundledPath">Read-only defaults shipped next to the exe.</param>
    /// <param name="userPath">The user's overrides; created on first save.</param>
    public SceneMenuStore(string bundledPath, string userPath)
    {
        BundledPath = bundledPath ?? throw new ArgumentNullException(nameof(bundledPath));
        UserPath = userPath ?? throw new ArgumentNullException(nameof(userPath));
    }

    public string BundledPath { get; }

    public string UserPath { get; }

    // ------------------------------------------------------------------ read

    /// <summary>
    /// The entries to render for <paramref name="scene"/>: the user's section
    /// when there is one, otherwise the bundled default. Never null; an
    /// unreadable or absent pair of files yields an empty list rather than an
    /// exception, because a broken menu file must not take the surface down.
    /// </summary>
    public IReadOnlyList<SceneMenuItem> Load(SceneKind scene)
    {
        if (TryGetSection(TryReadUser(), scene) is { } user)
        {
            return user.Items ?? [];
        }

        if (TryGetSection(TryReadBundled(), scene) is { } bundled)
        {
            return bundled.Items ?? [];
        }

        _logger.Warn("no scene menu definition for {0}; nothing will be shown", SceneKindNames.ToWire(scene));
        return [];
    }

    /// <summary>The bundled default for one scene, regardless of any override.</summary>
    public IReadOnlyList<SceneMenuItem> LoadBundled(SceneKind scene) =>
        TryGetSection(TryReadBundled(), scene)?.Items ?? [];

    /// <summary>
    /// Whether the user file carries a section for this scene. Drives the
    /// editor's "this scene has been customised" state and the enabled-ness of
    /// "restore this scene's defaults".
    /// </summary>
    public bool HasUserOverride(SceneKind scene) => TryGetSection(TryReadUser(), scene) is not null;

    /// <summary>Which scenes the user file currently overrides.</summary>
    public IReadOnlySet<SceneKind> OverriddenScenes()
    {
        var result = new HashSet<SceneKind>();
        foreach (var section in TryReadUser()?.Scenes ?? [])
        {
            if (SceneKindNames.TryParse(section?.Id, out var kind))
            {
                result.Add(kind);
            }
        }
        return result;
    }

    private static SceneMenuSection? TryGetSection(SceneMenuDocument? document, SceneKind scene)
    {
        var wire = SceneKindNames.ToWire(scene);
        // First match wins: a hand edit that duplicated a scene should not
        // make the result depend on which duplicate the reader happened to hit.
        return document?.Scenes?.FirstOrDefault(
            section => section is not null && string.Equals(section.Id, wire, StringComparison.Ordinal));
    }

    private SceneMenuDocument? TryReadBundled() => ReadCached(_bundled, BundledPath, "bundled");

    private SceneMenuDocument? TryReadUser() => ReadCached(_user, UserPath, "user");

    private SceneMenuDocument? ReadCached(FileCache cache, string path, string what)
    {
        string key;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                cache.Set("", null);
                return null;
            }
            key = $"{info.LastWriteTimeUtc.Ticks}/{info.Length}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn(ex, "scene menu {0} file could not be inspected, path={1}", what, path);
            return null;
        }

        if (cache.TryGetFresh(key) is { } hit)
        {
            return hit;
        }

        try
        {
            var json = File.ReadAllText(path);
            var document = JsonSerializer.Deserialize(json, SceneMenuJsonContext.Default.SceneMenuDocument);
            cache.Set(key, document);
            return document;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A broken user file must not blank the surface: report it and let
            // the caller fall back to the bundled default.
            _logger.Warn(ex, "scene menu {0} file could not be read, path={1}", what, path);
            return null;
        }
    }

    /// <summary>
    /// One file's parsed document plus the identity it was parsed from, so a
    /// read can answer "still the same file?" without re-parsing.
    ///
    /// <para>An instance class with its own lock rather than two fields and a
    /// shared lock on the store: two files, two independent caches, and no
    /// chance of one file's lock being taken while the other's is held. A null
    /// document is a real cached answer ("this file is absent or broken"), which
    /// is why <see cref="TryGetFresh"/> returns null for both "no entry" and
    /// "cached absence" — the caller re-reads in both cases, and neither is
    /// expensive enough to be worth distinguishing.</para>
    /// </summary>
    private sealed class FileCache
    {
        private readonly object _lock = new();
        private string _key = "";
        private SceneMenuDocument? _document;

        public SceneMenuDocument? TryGetFresh(string key)
        {
            lock (_lock)
            {
                return string.Equals(_key, key, StringComparison.Ordinal) ? _document : null;
            }
        }

        public void Set(string key, SceneMenuDocument? document)
        {
            lock (_lock)
            {
                _key = key;
                _document = document;
            }
        }
    }

    // ----------------------------------------------------------------- write

    /// <summary>
    /// Replaces one scene's entries in the user file, leaving every other scene
    /// exactly as it was.
    ///
    /// <para>Read-modify-write of the whole document under one gate: two scenes
    /// saved from two windows would otherwise each write their own view of the
    /// file and the later writer would drop the earlier one's section.</para>
    /// </summary>
    public async Task SaveAsync(SceneKind scene, IReadOnlyList<SceneMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var wire = SceneKindNames.ToWire(scene);

        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var document = ReadUserForWrite();
            var replacement = new SceneMenuSection { Id = wire, Items = [.. items] };

            var index = document.Scenes.FindIndex(
                section => section is not null && string.Equals(section.Id, wire, StringComparison.Ordinal));
            if (index >= 0)
            {
                document.Scenes[index] = replacement;
            }
            else
            {
                document.Scenes.Add(replacement);
            }

            await WriteUserAsync(document).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// Drops one scene's override so it falls back to the bundled default —
    /// and only that scene. The other three keep whatever the user had.
    ///
    /// <para>Returns false when the file could not be rewritten; the caller
    /// shows that rather than reporting a restore that did not happen.</para>
    /// </summary>
    public async Task<bool> ResetSceneAsync(SceneKind scene)
    {
        var wire = SceneKindNames.ToWire(scene);

        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!File.Exists(UserPath))
            {
                // Nothing to drop; the scene is already on its default.
                return true;
            }

            var document = ReadUserForWrite();
            var removed = document.Scenes.RemoveAll(
                section => section is not null && string.Equals(section.Id, wire, StringComparison.Ordinal));
            if (removed == 0)
            {
                return true;
            }

            await WriteUserAsync(document).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.Error(ex, "scene menu reset failed, scene={0}, path={1}", wire, UserPath);
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// The user document as it should be written back. A file that exists but
    /// does not parse is a decision, not a detail: silently overwriting it would
    /// destroy whatever the user meant, so the write is refused and the caller
    /// reports it. (Saving is an explicit user action in the editor; refusing
    /// with a message is something a person can act on.)
    /// </summary>
    private SceneMenuDocument ReadUserForWrite()
    {
        if (!File.Exists(UserPath))
        {
            return new SceneMenuDocument();
        }

        var json = File.ReadAllText(UserPath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SceneMenuDocument();
        }

        return JsonSerializer.Deserialize(json, SceneMenuJsonContext.Default.SceneMenuDocument)
            ?? throw new JsonException("The scene menu file is empty.");
    }

    private async Task WriteUserAsync(SceneMenuDocument document)
    {
        var directory = Path.GetDirectoryName(UserPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(document, SceneMenuJsonContext.Default.SceneMenuDocument);

        // LF, explicitly. AtomicFile writes the string it is given; the scene
        // file is one this app owns end to end, so it gets one newline
        // convention rather than whatever the platform prefers.
        json = json.Replace("\r\n", "\n", StringComparison.Ordinal);

        await FileService.Instance.BackAndSaveAsync(UserPath, json, backup: false).ConfigureAwait(false);

        // The cache key is the file's identity; a write changes it, so the next
        // read reloads without the caller having to invalidate anything.
        _logger.Info("scene menu saved, path={0}", UserPath);
    }
}
