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
        new("open-watch-history", "MenuOpenWatchHistory", "open-watch-history", null, PlayerOnly),
        new("open-watch-later", "MenuOpenWatchLater", "open-watch-later", null, PlayerOnly),
        new("open-dvd", "MenuOpenDvd", "open-dvd", null, PlayerOnly),
        new("open-bd", "MenuOpenBluRay", "open-bd", null, PlayerOnly),
        new("open-cdda", "FileOpenCdda", "open-cdda", null, PlayerOnly),
        new("open-dvda", "FileOpenDvda", "open-dvda", null, PlayerOnly),
        new("open-cd-img", "FileOpenCdImage", "open-cd-img", null, PlayerOnly),
        new("open-dvd-img", "FileOpenDvdImage", "open-dvd-img", null, PlayerOnly),
        new("open-dvda-img", "FileOpenDvdaImage", "open-dvda-img", null, PlayerOnly),
        new("open-bd-img", "FileOpenBdImage", "open-bd-img", null, PlayerOnly),
        new("load-subtitle", "MenuLoadSubtitle", "load-subtitle", null, PlayerOnly),
        new("screenshot", "FileScreenshot", "screenshot", null, PlayerOnly),
        new("screenshot-no-sub", "FileScreenshotNoSub", "screenshot-no-sub", null, PlayerOnly),
        new("playlist", "MenuTogglePlaylist", "playlist", null, PlayerOnly),
        new("fullscreen", "MenuToggleFullScreen", "fullscreen", null, PlayerOnly),
        new("fullwindow", "MenuToggleFullWindow", "fullwindow", null, PlayerOnly),
        new("ontop", "MenuAlwaysOnTop", "ontop", null, PlayerOnly),
        new("media-info", "SceneMenuStatistics", "media-info", null, PlayerOnly),
        new("mpv-command", "SettingsCommandMenuItem", "mpv-command", null, PlayerOnly),
        new("shortcut-search", "ShortcutSearchTitle", "shortcut-search", null, PlayerOnly),
        new("options", "ViewOptions", "options", null, PlayerOnly),
        new("conf-edit", "SettingsOpenMpvConf", "conf-edit", null, PlayerOnly),
        new("conf-folder", "ViewConfFolder", "conf-folder", null, PlayerOnly),
        new("mpv-folder", "ViewMpvFolder", "mpv-folder", null, PlayerOnly),
        new("open-mpv-log", "ViewMpvLog", "open-mpv-log", null, PlayerOnly),
        new("display-info", "DisplayInfo", "display-info", null, PlayerOnly),
        new("control-panel", "ControlBarIconPanel", "control-panel", null, PlayerOnly),
        new("filters-panel", "ShortcutSectionFilters", "filters-panel", null, PlayerOnly),
        new("enhancements-panel", "QuickEffects", "enhancements-panel", null, PlayerOnly),
        new("picture-in-picture", "SettingsPiP", "picture-in-picture", null, PlayerOnly),
        new("player-media-info", "MediaInfoTitle", "player-media-info", null, PlayerOnly),
        new("quit", "MenuQuit", "quit", null, PlayerOnly),

        // ---- library card
        new("library-play", "LibraryCardPlay", "library-play", null, [SceneKind.LibraryCard]),
        new("library-add-to-queue", "LibraryCardAddToQueue", "library-add-to-queue", null, [SceneKind.LibraryCard]),
        new("library-open-location", "LibraryCardOpenLocation", "library-open-location", null, [SceneKind.LibraryCard]),
        new("library-copy-path", "LibraryCardCopyPath", "library-copy-path", null, [SceneKind.LibraryCard]),
        new("library-copy-title", "LibraryCardCopyTitle", "library-copy-title", null, [SceneKind.LibraryCard]),
        new("library-select", "LibraryCardSelect", "library-select", null, [SceneKind.LibraryCard]),
        new("library-media-info", "MediaInfoTitle", "library-media-info", null, [SceneKind.LibraryCard]),
        new("library-open-folder", "MenuOpenFolder", "library-open-folder", null, [SceneKind.LibraryCard]),
        new("library-refresh-folder", "SceneMenuRefreshFolder", "library-refresh-folder", null, [SceneKind.LibraryCard]),
        new("library-refresh-remote", "SceneMenuRefreshSource", "library-refresh-remote", null, [SceneKind.LibraryCard]),
        new("library-open-album", "SceneMenuOpenAlbum", "library-open-album", null, [SceneKind.LibraryCard]),
        new("library-open-artist", "SceneMenuOpenArtist", "library-open-artist", null, [SceneKind.LibraryCard]),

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
        new("queue-play-next", "SceneMenuPlayNext", "queue-play-next", null, QueueOnly),
        new("queue-media-info", "MediaInfoTitle", "queue-media-info", null, QueueOnly),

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
        new("song-play-pause", "PlaybackPlayPause", "song-play-pause", null, [SceneKind.MusicPage]),
        new("song-show-queue", "ShellNavQueue", "song-show-queue", null, [SceneKind.MusicPage]),
        new("song-copy-title", "LibraryCardCopyTitle", "song-copy-title", null, [SceneKind.MusicPage]),
        new("song-copy-path", "LibraryCardCopyPath", "song-copy-path", null, [SceneKind.MusicPage]),
        new("song-audio-mini", "AudioMiniMeter", "song-audio-mini", null, [SceneKind.MusicPage]),
        new("song-music-settings", "SceneMenuMusicSettings", "song-music-settings", null, [SceneKind.MusicPage]),

        // ---- live blocks. Offered so a user who removed one can put it back
        // without hand-editing JSON; the page fills them from live state.
        new("mpv-menu", "SceneBlockMpvMenu", null, null, PlayerOnly),
        new("disc-menu", "SceneBlockDiscMenu", null, null, PlayerOnly),
        new("player-speed", "MorePlaybackRate", null, null, PlayerOnly),
        new("player-chapters", "SceneMenuChapters", null, null, PlayerOnly),
        new("player-repeat-mode", "MoreRepeat", null, null, PlayerOnly),
        new("player-ab-loop", "ControlBarIconAbLoop", null, null, PlayerOnly),
        new("player-video-tracks", "VideoTracks", null, null, PlayerOnly),
        new("player-audio-tracks", "AudioTracks", null, null, PlayerOnly),
        new("player-subtitle-tracks", "SceneMenuSubtitleTracks", null, null, PlayerOnly),
        new("player-aspect", "MoreZoom", null, null, PlayerOnly),
        new("player-rotate", "SceneMenuRotate", null, null, PlayerOnly),
        new("playlist-destinations", "SceneMenuAddToPlaylist", null, null,
            [SceneKind.LibraryCard, SceneKind.MusicPage, SceneKind.Queue]),
    ];

    /// <summary>The entries worth offering for one scene.</summary>
    public static IReadOnlyList<Entry> ForScene(SceneKind scene) =>
        _all.Where(entry => entry.Scenes.Contains(scene)).ToList();

    private static readonly HashSet<string> _dynamicIds =
        new(StringComparer.Ordinal)
        {
            "mpv-menu", "disc-menu",
            "player-speed", "player-chapters", "player-repeat-mode", "player-ab-loop",
            "player-video-tracks", "player-audio-tracks", "player-subtitle-tracks",
            "player-aspect", "player-rotate", "playlist-destinations",
        };

    /// <summary>
    /// True for the rows that place a live block rather than run something.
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
