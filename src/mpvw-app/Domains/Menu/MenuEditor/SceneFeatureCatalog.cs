using mpv_winui.Domains.Menu.Scene;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// The feature list the editor offers in "add feature".
///
/// <para><b>Where the list comes from.</b> R03 asks for "the feature list and
/// installed components" rather than a blank command box, and R04 says the
/// existing advanced capability must not be lost. So both exist: this is the
/// feature half — one row per thing a scene can run, with the caption it will
/// show and the scene it belongs to — and "add command" beside it is the
/// advanced half.</para>
///
/// <para><b>Why the list is stated here and not read from the scene files.</b>
/// The bundled scene file only uses some of what the surfaces can do; a user who
/// wants "screenshot" in the player menu, or "copy title" in the queue, has no
/// way to discover the id from the file. The list is the discoverable superset,
/// and the ids are the four registration arrays on the player page — one source,
/// asserted by a test, so an id cannot be offered that the page does not
/// implement.</para>
/// </summary>
public static class SceneFeatureCatalog
{
    /// <summary>One offerable row.</summary>
    /// <param name="Id">Stable id for the file.</param>
    /// <param name="LabelKey">The AppLang property the entry will render.</param>
    /// <param name="Action">The action id the page dispatches, or null.</param>
    /// <param name="MpvCommand">A raw command, or null.</param>
    /// <param name="Scenes">Which scenes this makes sense in. A concrete array
    /// rather than an interface: the WinRT type-info generator cannot give a
    /// collection expression targeting <see cref="IReadOnlyList{T}"/> a concrete
    /// type (CsWinRT1032).</param>
    public sealed record Entry(
        string Id,
        string LabelKey,
        string? Action,
        string? MpvCommand,
        SceneKind[] Scenes)
    {
        public string Caption => SceneLabelResolver.Resolve(LabelKey) ?? LabelKey;
    }

    private static readonly SceneKind[] AllScenes = [.. SceneKindNames.All];

    private static readonly SceneKind[] PlayerOnly = [SceneKind.PlayerView];

    private static readonly SceneKind[] CardAndMusic = [SceneKind.LibraryCard, SceneKind.MusicPage];

    private static readonly SceneKind[] QueueOnly = [SceneKind.Queue];

    /// <summary>
    /// Every entry, in a fixed order. The order is grouped by the surface it
    /// reads best on, not alphabetically: a user looking for "open a file" finds
    /// it under the player entries rather than between two queue commands.
    ///
    /// <para>Concrete array behind the interface — see
    /// <see cref="SceneKindNames.All"/> for why a collection expression on
    /// <see cref="IReadOnlyList{T}"/> is not allowed here.</para>
    /// </summary>
    public static IReadOnlyList<Entry> All => _all;

    private static readonly Entry[] _all =
    [
        // ---- player view: the menu bar's own action ids, reused verbatim
        new("open", "MenuOpenFile", "open", null, PlayerOnly),
        new("open-folder", "MenuOpenFolder", "open-folder", null, PlayerOnly),
        new("open-url", "MenuOpenUrl", "open-url", null, PlayerOnly),
        new("open-clipboard", "MenuOpenClipboard", "open-clipboard", null, PlayerOnly),
        new("open-dvd", "MenuOpenDvd", "open-dvd", null, PlayerOnly),
        new("open-bd", "MenuOpenBluRay", "open-bd", null, PlayerOnly),
        new("load-subtitle", "MenuLoadSubtitle", "load-subtitle", null, PlayerOnly),
        new("screenshot", "FileScreenshot", "screenshot", null, PlayerOnly),
        new("screenshot-no-sub", "FileScreenshotNoSub", "screenshot-no-sub", null, PlayerOnly),
        new("playlist", "MenuTogglePlaylist", "playlist", null, PlayerOnly),
        new("fullscreen", "MenuToggleFullScreen", "fullscreen", null, PlayerOnly),
        new("fullwindow", "MenuToggleFullWindow", "fullwindow", null, PlayerOnly),
        new("ontop", "MenuAlwaysOnTop", "ontop", null, PlayerOnly),
        new("media-info", "ViewMediaInfo", "media-info", null, PlayerOnly),
        new("mpv-command", "SettingsCommandMenuItem", "mpv-command", null, PlayerOnly),
        new("shortcut-search", "ShortcutSearchTitle", "shortcut-search", null, PlayerOnly),
        new("options", "ViewOptions", "options", null, PlayerOnly),
        new("conf-edit", "MpvConfEditorTitle", "conf-edit", null, PlayerOnly),
        new("quit", "MenuQuit", "quit", null, PlayerOnly),

        // ---- library card
        new("library-play", "LibraryCardPlay", "library-play", null, [SceneKind.LibraryCard]),
        new("library-add-to-queue", "LibraryCardAddToQueue", "library-add-to-queue", null, [SceneKind.LibraryCard]),
        new("library-open-location", "LibraryCardOpenLocation", "library-open-location", null, [SceneKind.LibraryCard]),
        new("library-copy-path", "LibraryCardCopyPath", "library-copy-path", null, [SceneKind.LibraryCard]),
        new("library-copy-title", "LibraryCardCopyTitle", "library-copy-title", null, [SceneKind.LibraryCard]),
        new("library-select", "LibraryCardSelect", "library-select", null, [SceneKind.LibraryCard]),

        // ---- queue
        new("queue-play", "PlaylistPlay", "queue-play", null, QueueOnly),
        new("queue-move-top", "PlaylistMoveTop", "queue-move-top", null, QueueOnly),
        new("queue-move-up", "PlaylistMoveUp", "queue-move-up", null, QueueOnly),
        new("queue-move-down", "PlaylistMoveDown", "queue-move-down", null, QueueOnly),
        new("queue-move-bottom", "PlaylistMoveBottom", "queue-move-bottom", null, QueueOnly),
        new("queue-remove", "PlaylistRemove", "queue-remove", null, QueueOnly),
        new("queue-copy-title", "PlaylistCopyTitle", "queue-copy-title", null, QueueOnly),
        new("queue-copy-path", "PlaylistCopyPath", "queue-copy-path", null, QueueOnly),
        new("queue-open-location", "PlaylistOpenLocation", "queue-open-location", null, QueueOnly),

        // ---- song actions, offered on both surfaces that have a track
        new("song-search-lyrics", "MusicLyricSearch", "song-search-lyrics", null, CardAndMusic),
        new("song-search-info", "MusicLookupMetadata", "song-search-info", null, CardAndMusic),
        new("song-recognize", "MusicRecognitionTitle", "song-recognize", null, CardAndMusic),
        new("song-transcribe-lyrics", "LyricTranscriptionTitle", "song-transcribe-lyrics", null, CardAndMusic),
        new("song-download-lyrics", "MusicLyricDownload", "song-download-lyrics", null, CardAndMusic),
        new("song-restore-local", "MusicLookupRestoreLocal", "song-restore-local", null, CardAndMusic),
        new("song-import-lyrics", "MusicLyricImport", "song-import-lyrics", null, CardAndMusic),
        new("song-edit-lyrics", "MusicLyricEdit", "song-edit-lyrics", null, CardAndMusic),
        new("song-edit-info", "TagEditDialogTitle", "song-edit-info", null, CardAndMusic),
        new("song-sync-lyrics", "MusicLyricSync", "song-sync-lyrics", null, CardAndMusic),
        new("song-open-folder", "TagEditOpenLocation", "song-open-folder", null, [SceneKind.MusicPage]),

        // ---- the two live blocks. Offered so a user who removed one can put it
        // back without hand-editing JSON; there is nothing to run, so no action.
        new("mpv-menu", "SceneBlockMpvMenu", null, null, PlayerOnly),
        new("disc-menu", "SceneBlockDiscMenu", null, null, PlayerOnly),
    ];

    /// <summary>The entries worth offering for one scene.</summary>
    public static IReadOnlyList<Entry> ForScene(SceneKind scene) =>
        _all.Where(entry => entry.Scenes.Contains(scene)).ToList();

    private static readonly HashSet<string> _dynamicIds =
        new(StringComparer.Ordinal) { "mpv-menu", "disc-menu" };

    /// <summary>
    /// True for the two rows that place a live block rather than run something.
    /// The editor needs the distinction: a block has no action and no command,
    /// so it would look like an entry that does nothing.
    /// </summary>
    public static bool IsDynamicBlock(string id) => _dynamicIds.Contains(id);

    /// <summary>
    /// Every action id this catalog offers. Asserted against the player page's
    /// registrations by a test, so the catalog cannot offer an id nothing
    /// dispatches.
    /// </summary>
    public static IReadOnlySet<string> ActionIds =>
        _all.Where(entry => !string.IsNullOrEmpty(entry.Action))
            .Select(entry => entry.Action!)
            .ToHashSet(StringComparer.Ordinal);
}
