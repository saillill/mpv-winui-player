using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Online;
using mpv_winui.Domains.Menu;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// The action tables for the four scenes, and the two live blocks.
    ///
    /// <para><b>Player view.</b> Its ids are the menu bar's own, because those
    /// handlers need no clicked target — opening a file, toggling full screen,
    /// quitting. Registering them here rather than reaching into the menu bar's
    /// registry keeps one dispatch path per surface, and the shared ids mean the
    /// same caption runs the same handler in both places.</para>
    ///
    /// <para><b>Library card, music page, queue.</b> Those need the clicked
    /// object, so each surface registers its ids with the target captured in the
    /// closure when the menu is built (see the surface files). What lives here
    /// is only the player-view table and the block builders.</para>
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// Registers the player-view actions. Called once, from the static
        /// constructor's neighbours, so a scene file naming <c>open</c> resolves
        /// to the same method the menu bar calls.
        /// </summary>
        private void RegisterPlayerViewSceneActions()
        {
            void Add(string id, Func<MpvPlayerPage, Task> handler) =>
                _sceneActions[id] = node => handler(this);

            // Most player-view ids are the menu bar's own handlers, so a scene
            // entry and a menu bar entry cannot drift. The four below are
            // player-only surfaces (the control panel and the PiP toggle) and
            // therefore register explicitly here.
            foreach (var id in PlayerViewSceneActionIds)
            {
                switch (id)
                {
                    case "control-panel":
                        Add(id, page => { page.PlayerControl.ToggleQuickPanel(); return Task.CompletedTask; });
                        break;
                    case "filters-panel":
                        Add(id, page => { page.PlayerControl.OpenQuickPanelPage(AppContext.AppLang.ShortcutSectionFilters); return Task.CompletedTask; });
                        break;
                    case "enhancements-panel":
                        Add(id, page => { page.PlayerControl.OpenQuickPanelPage(AppContext.AppLang.QuickEffects); return Task.CompletedTask; });
                        break;
                    case "picture-in-picture":
                        Add(id, page => { page.TogglePiPFromScene(); return Task.CompletedTask; });
                        break;
                    case "player-media-info":
                        Add(id, page => { page.OpenSceneMediaInfo(page.ActiveMediaPath); return Task.CompletedTask; });
                        break;
                    default:
                        Add(id, page => page.ExecuteMenuActionForScene(id));
                        break;
                }
            }
        }

        /// <summary>
        /// The player-view action ids. One list, used by the registration above
        /// and by the scene checks, so an id cannot be registered here and be
        /// missing from the whitelist the check validates against.
        /// </summary>
        internal static readonly string[] PlayerViewSceneActionIds =
        [
            "open",
            "open-folder",
            "open-url",
            "open-clipboard",
            "open-dvd",
            "open-bd",
            "open-cdda",
            "open-dvda",
            "open-cd-img",
            "open-dvd-img",
            "open-dvda-img",
            "open-bd-img",
            "load-subtitle",
            "screenshot",
            "screenshot-no-sub",
            "open-watch-history",
            "open-watch-later",
            "playlist",
            "fullscreen",
            "fullwindow",
            "ontop",
            "media-info",
            "mpv-command",
            "shortcut-search",
            "options",
            "conf-edit",
            "conf-folder",
            "mpv-folder",
            "open-mpv-log",
            "display-info",
            "control-panel",
            "filters-panel",
            "enhancements-panel",
            "picture-in-picture",
            "player-media-info",
            "quit",
        ];

        /// <summary>
        /// Runs a menu-bar action from a scene entry. A thin wrapper so the
        /// scene table does not have to know that the menu bar's registry is
        /// static: <see cref="ExecuteMenuAction"/> is the one dispatcher, and
        /// adding a second one here is how two dispatch paths start to differ.
        /// </summary>
        private Task ExecuteMenuActionForScene(string action) => ExecuteMenuAction(action);

        // -------------------------------------------------- library card actions

        /// <summary>The card scene's action ids. Asserted against the bundled
        /// scene file by the scene checks.</summary>
        internal static readonly string[] LibrarySceneActionIds =
        [
            "library-play",
            "library-add-to-queue",
            "library-open-location",
            "library-copy-path",
            "library-copy-title",
            "library-select",
            "library-media-info",
            "library-open-folder",
            "library-refresh-folder",
            "library-refresh-remote",
            "library-open-album",
            "library-open-artist",
        ];

        /// <summary>The song submenu's ids, shared by the card and the music
        /// page.</summary>
        internal static readonly string[] SongSceneActionIds =
        [
            "song-search-lyrics",
            "song-search-info",
            "song-recognize",
            "song-transcribe-lyrics",
            "song-download-lyrics",
            "song-restore-local",
            "song-import-lyrics",
            "song-edit-lyrics",
            "song-edit-info",
            "song-sync-lyrics",
            "song-open-folder",
            "song-play-pause",
            "song-show-queue",
            "song-copy-title",
            "song-copy-path",
            "song-audio-mini",
            "song-music-settings",
        ];

        /// <summary>The queue scene's action ids.</summary>
        internal static readonly string[] QueueSceneActionIds =
        [
            "queue-play",
            "queue-move-top",
            "queue-move-up",
            "queue-move-down",
            "queue-move-bottom",
            "queue-remove",
            "queue-copy-title",
            "queue-copy-path",
            "queue-open-location",
            "queue-play-next",
            "queue-media-info",
        ];

        /// <summary>
        /// The card table. <paramref name="entry"/> is baked in by the surface
        /// when the menu is built, because a shared flyout outlives the card it
        /// points at and a node carries no target.
        /// </summary>
        private void RegisterLibrarySceneActions(LibraryEntry entry)
        {
            void Add(string id, Func<Task> handler) =>
                _sceneActions[id] = _ => handler();

            Add("library-play", () =>
            {
                PlayLibraryEntry(entry);
                return Task.CompletedTask;
            });
            Add("library-add-to-queue", () =>
            {
                _mediaPlayer.OpenAsync((FileItem[])[new FileItem(entry.Path)], OpenMode.Append)
                    .FireAndForget(OnException);
                return Task.CompletedTask;
            });
            Add("library-open-location", () =>
            {
                FileLauncher.ShellLaunchFileAsync(entry.Path).FireAndForget(OnException);
                return Task.CompletedTask;
            });
            Add("library-copy-path", () =>
            {
                ClipboardHelper.SetCopyText(entry.Path);
                return Task.CompletedTask;
            });
            Add("library-copy-title", () =>
            {
                ClipboardHelper.SetCopyText(entry.Title);
                return Task.CompletedTask;
            });
            Add("library-select", () =>
            {
                entry.SetSelected(true);
                UpdateSelectionBar();
                return Task.CompletedTask;
            });
            Add("library-media-info", () =>
            {
                OpenSceneMediaInfo(entry.Path);
                return Task.CompletedTask;
            });
            Add("library-open-folder", () =>
            {
                HandleCardActivation(entry);
                return Task.CompletedTask;
            });
            Add("library-refresh-folder", () =>
            {
                ReloadLibraryForFolderChange();
                return Task.CompletedTask;
            });
            Add("library-refresh-remote", () =>
            {
                RescanRemoteSources();
                return Task.CompletedTask;
            });
            Add("library-open-album", () =>
            {
                OpenAlbum(string.IsNullOrWhiteSpace(entry.Album)
                    ? AppContext.AppLang.LibraryUnknownAlbum
                    : entry.Album);
                return Task.CompletedTask;
            });
            Add("library-open-artist", () =>
            {
                OpenArtist(entry.Artist);
                return Task.CompletedTask;
            });

            // The song-actions submenu's ten entries. They are the same handlers
            // the music page's own menu runs; the target differs (a card's entry
            // versus the playing track), which is why the submenu has its own
            // copy in the card scene rather than pointing at the music scene.
            RegisterSongSceneActions(entry);
        }

        /// <summary>
        /// Song handlers, shared by the card submenu and the music page. Built
        /// from a target so both surfaces run one implementation.
        /// </summary>
        private void RegisterSongSceneActions(LibraryEntry entry)
        {
            var target = new SongActionTarget(
                entry.Path, entry.Title, entry.Artist, entry.Album,
                entry.Duration?.TotalSeconds ?? 0, SongLyricTrack.Open(entry.Path));
            RegisterSongSceneActions(target, includeLocation: false);
        }

        private void RegisterSongSceneActions(SongActionTarget song, bool includeLocation)
        {
            // Each entry's enabled-ness is decided by the surface (see the state
            // callback), so these handlers are unconditional: the item is only
            // clickable when the surface allowed it.
            //
            // Wrapped in RunSongActionAsync, which is where the one-at-a-time
            // guard lives: these actions open dialogs, and two of them at once
            // is two ContentDialogs on one XamlRoot, which throws.
            void Add(string id, Func<Task> handler) =>
                _sceneActions[id] = _ => RunSongActionAsync(handler);

            Add("song-search-lyrics", () => SearchOnlineSongAsync(song, MusicLookupKind.Lyrics));
            Add("song-search-info", () => SearchOnlineSongAsync(song, MusicLookupKind.Metadata));
            Add("song-recognize", () => RecognizeSongAsync(song));
            Add("song-transcribe-lyrics", () => TranscribeSongLyricsAsync(song, fromPlayback: includeLocation));
            Add("song-download-lyrics", () => SearchSongLyricsAsync(song, download: true));
            Add("song-restore-local", () => RestoreSongLyricSourceAsync(song));
            Add("song-import-lyrics", () => ImportSongLyricsAsync(song));
            Add("song-edit-lyrics", () => EditSongLyricsAsync(song));
            Add("song-edit-info", () => EditSongInfoAsync(song.Path));
            Add("song-sync-lyrics", () => SyncSongLyricsAsync(song));
            Add("song-open-folder", () => FileLauncher.ShellLaunchFileAsync(song.Path).AsTask());
            Add("song-play-pause", () =>
            {
                _mediaPlayer?.TogglePlayPause();
                return Task.CompletedTask;
            });
            Add("song-show-queue", () =>
            {
                ShowPlayQueue();
                return Task.CompletedTask;
            });
            Add("song-copy-title", () =>
            {
                ClipboardHelper.SetCopyText(song.Title);
                return Task.CompletedTask;
            });
            Add("song-copy-path", () =>
            {
                ClipboardHelper.SetCopyText(song.Path);
                return Task.CompletedTask;
            });
            Add("song-audio-mini", () =>
            {
                PlayerControl_AudioMiniRequested(this, EventArgs.Empty);
                return Task.CompletedTask;
            });
            Add("song-music-settings", () =>
            {
                ShowMusicSettingsWindow();
                return Task.CompletedTask;
            });
        }

        /// <summary>
        /// What each song entry allows for one target: the same rules
        /// <c>AddSongActions</c> applied when it built the menu by hand, now
        /// stated as data so the menu's configuration can hide or show entries
        /// without the rules moving with them.
        /// </summary>
        private static SceneItemState SongSceneState(SceneMenuNode node, SongActionTarget song)
        {
            var lang = AppContext.AppLang;
            var local = song.LocalSong is not null;
            var localAudio = local && MediaKinds.IsAudio(song.Path);

            return node.Action switch
            {
                "song-recognize" => local ? SceneItemState.Shown
                    : SceneItemState.Disabled(lang.SceneMenuLocalFileOnly),
                "song-transcribe-lyrics" => localAudio ? SceneItemState.Shown
                    : SceneItemState.Disabled(lang.SceneMenuLocalFileOnly),
                "song-download-lyrics" or
                "song-restore-local" or
                "song-import-lyrics" or
                "song-edit-lyrics" or
                "song-edit-info" or
                "song-sync-lyrics" or
                "song-open-folder" => local ? SceneItemState.Shown
                    : SceneItemState.Disabled(lang.SceneMenuLocalFileOnly),
                _ => SceneItemState.Shown,
            };
        }

        // -------------------------------------------------------- queue actions

        /// <summary>
        /// The queue table. The clicked row is read from the page's
        /// <c>_contextMenuItem</c> rather than baked into the closure: the queue's
        /// rows, their indices and even their existence change while the menu is
        /// open, and the existing handler already re-reads the queue for exactly
        /// that reason.
        /// </summary>
        private void RegisterQueueSceneActions()
        {
            void Add(string id, Action handler) =>
                _sceneActions[id] = _ =>
                {
                    handler();
                    return Task.CompletedTask;
                };

            Add("queue-play", () => QueueAction("play"));
            Add("queue-move-top", () => QueueAction("move-top"));
            Add("queue-move-up", () => QueueAction("move-up"));
            Add("queue-move-down", () => QueueAction("move-down"));
            Add("queue-move-bottom", () => QueueAction("move-bottom"));
            Add("queue-remove", () => QueueAction("remove"));
            Add("queue-copy-title", () => QueueAction("copy-title"));
            Add("queue-copy-path", () => QueueAction("copy-path"));
            Add("queue-open-location", () => QueueAction("open-location"));
            Add("queue-play-next", QueuePlayNext);
            Add("queue-media-info", () => OpenSceneMediaInfo(_contextMenuItem.Path));
        }

        // -------------------------------------------------------- live blocks

        /// <summary>
        /// Places one live block and returns how many items it added.
        ///
        /// <para>Zero is a real answer, and it is what makes the marker
        /// configurable: a scene that places <c>disc-menu</c> shows nothing when
        /// no disc is playing, and the separator in front of it goes with it
        /// rather than leaving a divider pointing at nothing.</para>
        /// </summary>
        private int FillDynamicBlock(SceneKind scene, IList<MenuFlyoutItemBase> target, string? block, IReadOnlySet<string>? appOwned = null)
        {
            var before = target.Count;

            switch (block)
            {
                case SceneDynamicBlocks.MpvMenu:
                {
                    var items = _mediaPlayer.GetMenu();
                    if (items is { Count: > 0 })
                    {
                        AddMenuDataItems(target, items, appOwned);
                    }
                    break;
                }

                case SceneDynamicBlocks.DiscMenu:
                {
                    AddDiscPlaybackItems(target);
                    break;
                }

                default:
                    FillSceneStateBlock(scene, target, block);
                    break;
            }

            return target.Count - before;
        }
    }
}
