using mpv_winui.Infrastructure.Common.Media;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using mpv_winrt;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.Playlist;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Foundation;
using Microsoft.Windows.Storage.Pickers;

namespace mpv_winui.Domains.Playback
{
    public struct PlaylistItem(MpvPlaylistItem? item, string? savedPath = null)
    {
        public readonly int Index => item?.Index ?? -1;
        public readonly int Id => item?.Id ?? -1;
        public readonly bool IsCurrent => item is not null && (item.IsCurrent || item.IsPlaying);
        public readonly string Title => item?.Title ?? string.Empty;
        public readonly string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Filename : Title;
        public override readonly string ToString() =>
            IsCurrent ? $"{AppContext.AppLang.ShellNowPlaying}: {DisplayTitle}" : DisplayTitle;
        public readonly string Path => item?.Filename ?? savedPath ?? string.Empty;
        public readonly string Filename => System.IO.Path.GetFileName(Path);

        /// <summary>Media duration in seconds, or &lt;= 0 when unknown.</summary>
        public readonly double Duration => item?.Duration ?? 0;

        /// <summary>
        /// " · WxH" for the currently playing row - mpv only exposes video
        /// dimensions for the playing entry, so every other row stays empty.
        /// </summary>
        public string ResolutionText { get; set; } = string.Empty;

        /// <summary>Formatted "m:ss" / "h:mm:ss" for the playlist row, empty when unknown.</summary>
        public readonly string DurationText
        {
            get
            {
                if (Duration <= 0)
                {
                    return string.Empty;
                }
                var total = (int)Math.Round(Duration);
                var hours = total / 3600;
                var minutes = (total % 3600) / 60;
                var seconds = total % 60;
                return hours > 0
                    ? $"{hours}:{minutes:D2}:{seconds:D2}"
                    : $"{minutes}:{seconds:D2}";
            }
        }
    };

    public sealed partial class MpvPlayerPage
    {
        /// <summary>All rows as mpv reports them, in mpv's order.</summary>
        public ObservableCollection<PlaylistItem> PlaylistItems { get; } = [];

        private readonly List<PlaylistItem> _allPlaylistItems = [];
        private DispatcherQueueTimer? _playlistRefreshTimer;
        private bool _playlistRefreshPending;
        private int _lastCurrentPlaylistIndex = -1;
        private int _lastPanelItemId = -1;

        private void RefreshPlaylistAsync()
        {
            // Coalesce bursty mpv playlist events (a loadlist can emit one
            // PlaylistChanged per entry) into a single refresh.
            _playlistRefreshPending = true;
            _playlistRefreshTimer ??= CreatePlaylistRefreshTimer();
            _playlistRefreshTimer.Start();
        }

        private DispatcherQueueTimer CreatePlaylistRefreshTimer()
        {
            var timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Tick += PlaylistRefreshTimer_Tick;
            return timer;
        }

        private void PlaylistRefreshTimer_Tick(object? sender, object args)
        {
            if (sender is DispatcherQueueTimer timer)
            {
                timer.Stop();
            }

            if (!_playlistRefreshPending)
            {
                return;
            }
            _playlistRefreshPending = false;
            GetPlaylistAsync().FireAndForget(OnException);
        }

        private void CleanupPlaylistRefresh()
        {
            if (_playlistRefreshTimer is { } timer)
            {
                timer.Stop();
                timer.Tick -= PlaylistRefreshTimer_Tick;
                _playlistRefreshTimer = null;
            }
            _playlistRefreshPending = false;
        }

        private async Task GetPlaylistAsync()
        {
            // _videoWidth/_videoHeight are plain uints written on the UI
            // thread: reads here stay atomic and at worst one refresh stale.
            var videoWidth = _videoWidth;
            var videoHeight = _videoHeight;
            var items = await Task.Run(() => _mediaPlayer.GetPlaylist().Select(x => new PlaylistItem(x)
            {
                ResolutionText = x.IsCurrent && videoWidth > 0
                    ? $" · {videoWidth}×{videoHeight}"
                    : string.Empty,
            }).ToList());
            ApplyPlaylistDiff(items ?? []);
            SelectCurrentPlayListItem();

            // The queue is another view of this same collection; flips between
            // its rows and its empty message as the collection grows or empties.
            RefreshQueueChrome();
        }

        /// <summary>
        /// Updates the two playlist collections by diff instead of clearing
        /// and re-adding every entry: stale ids are removed, moved ids are
        /// relocated, and only changed entries are replaced in place. Clearing
        /// the collection would reset the scroll position and drop the
        /// selection on every mpv event.
        /// </summary>
        private void ApplyPlaylistDiff(IReadOnlyList<PlaylistItem> newItems)
        {
            var newIds = new HashSet<int>(newItems.Count);
            foreach (var item in newItems)
            {
                newIds.Add(item.Id);
            }

            // Remove entries that no longer exist in mpv's playlist.
            for (int i = _allPlaylistItems.Count - 1; i >= 0; i--)
            {
                if (!newIds.Contains(_allPlaylistItems[i].Id))
                {
                    _allPlaylistItems.RemoveAt(i);
                    PlaylistItems.RemoveAt(i);
                }
            }

            var insertAt = 0;
            foreach (var item in newItems)
            {
                if (insertAt < _allPlaylistItems.Count
                    && _allPlaylistItems[insertAt].Id == item.Id)
                {
                    if (PlaylistItemChanged(_allPlaylistItems[insertAt], item))
                    {
                        _allPlaylistItems[insertAt] = item;
                        PlaylistItems[insertAt] = item;
                    }
                    insertAt++;
                    continue;
                }

                var found = -1;
                for (int j = insertAt + 1; j < _allPlaylistItems.Count; j++)
                {
                    if (_allPlaylistItems[j].Id == item.Id)
                    {
                        found = j;
                        break;
                    }
                }

                if (found >= 0)
                {
                    var existing = _allPlaylistItems[found];
                    _allPlaylistItems.RemoveAt(found);
                    PlaylistItems.RemoveAt(found);
                    _allPlaylistItems.Insert(insertAt, existing);
                    PlaylistItems.Insert(insertAt, existing);
                    if (PlaylistItemChanged(existing, item))
                    {
                        _allPlaylistItems[insertAt] = item;
                        PlaylistItems[insertAt] = item;
                    }
                }
                else
                {
                    _allPlaylistItems.Insert(insertAt, item);
                    PlaylistItems.Insert(insertAt, item);
                }
                insertAt++;
            }

            // Drop any leftovers beyond the new playlist length.
            while (_allPlaylistItems.Count > insertAt)
            {
                _allPlaylistItems.RemoveAt(_allPlaylistItems.Count - 1);
                PlaylistItems.RemoveAt(PlaylistItems.Count - 1);
            }

            // The music page lists what plays next from this same collection, so
            // it has to be told when the queue moved: an auto-advance is exactly
            // the case where the slice it drew is already wrong.
        }

        private static bool PlaylistItemChanged(PlaylistItem a, PlaylistItem b)
        {
            return a.Id != b.Id
                || a.Index != b.Index
                || a.IsCurrent != b.IsCurrent
                || a.Title != b.Title
                || a.Path != b.Path
                || a.Duration != b.Duration
                || a.ResolutionText != b.ResolutionText;
        }

        /// <summary>
        /// Follow the current entry once per change. Each view has its own
        /// viewport, and metadata refreshes must not undo manual scrolling.
        /// </summary>
        private void SelectCurrentPlayListItem()
        {
            var libraryQueue = _librarySection == LibrarySectionQueue && _libraryVisible;
            if (!_playlistPanelOpen && !libraryQueue) return;

            var currentIndex = -1;
            for (int i = 0; i < PlaylistItems.Count; i++)
            {
                if (PlaylistItems[i].IsCurrent)
                {
                    currentIndex = i;
                    break;
                }
            }

            if (_playlistPanelOpen)
            {
                int id = currentIndex < 0 ? -1 : PlaylistItems[currentIndex].Id;
                if (id != _lastPanelItemId && currentIndex >= 0)
                {
                    PlaylistPanelView.ScrollIntoView(PlaylistItems[currentIndex]);
                }
                _lastPanelItemId = id;
            }
            if (!libraryQueue) return;

            // Only scroll when the current row actually changed; playlist
            // refresh events otherwise keep re-scrolling the same row and
            // fight the user's own scrolling.
            if (currentIndex == _lastCurrentPlaylistIndex)
            {
                return;
            }
            _lastCurrentPlaylistIndex = currentIndex;
            if (currentIndex < 0)
            {
                return;
            }

            // No SelectedIndex: the queue's SelectionMode is None, and the
            // now-playing row is marked by the template's own IsCurrent
            // highlight rather than by selection.
            QueueView.ScrollIntoView(PlaylistItems[currentIndex], ScrollIntoViewAlignment.Leading);
        }

        private async Task ImportPlaylistAsync()
        {
            var file = await FilePickerHelper.PickSingleFileAsync(picker =>
            {
                picker.SuggestedStartLocation = PickerLocationId.VideosLibrary;
                picker.FileTypeFilter.Add(".m3u");
                picker.FileTypeFilter.Add(".m3u8");
            });
            if (string.IsNullOrEmpty(file?.Path))
            {
                return;
            }
            // mpv's loadlist replaces the current playlist with the file's
            // entries (relative paths resolve against the m3u's directory).
            _mediaPlayer.Command(["osd-auto", "loadlist", file.Path]);
            RefreshPlaylistAsync();
        }

        private async Task ExportPlaylistAsync()
        {
            if (PlaylistItems.Count == 0)
            {
                return;
            }
            var file = await FilePickerHelper.PickSaveFileAsync(picker =>
            {
                picker.SuggestedFileName = "playlist.m3u";
                picker.FileTypeChoices.Add("M3U Playlist", [".m3u"]);
            });
            if (file is null)
            {
                return;
            }
            // One writer, not two. The named-playlist store writes through
            // NamedPlaylistFile.Format; this export used to build the same bytes by
            // hand, and the two differed by a space whenever a title held a line
            // break - the old double Replace turned CRLF into two spaces where
            // Format collapses it to one. An exported playlist and a saved one are
            // the same file format, so they go through the same function.
            var text = NamedPlaylistFile.Format(
                PlaylistItems.Select(item => (item.Title, item.Path)).ToList());

            await System.IO.File.WriteAllTextAsync(file.Path, text);
            AppContext.AppLogger.Info($"exported playlist ({PlaylistItems.Count} items): {file.Path}");
        }

        // ------------------------------------------------------- play queue

        /// <summary>
        /// The play queue page's row click: start playing the clicked entry.
        /// </summary>
        private void QueueView_ItemClick(object sender, ItemClickEventArgs e)
        {
            try
            {
                if (e.ClickedItem is PlaylistItem item)
                {
                    PlayQueueItem(item);
                }
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        }

        /// <summary>
        /// The queue page's Clear button.
        ///
        /// mpv's own <c>playlist-clear</c> empties the playlist but keeps the
        /// currently playing entry, which is what "clear the queue" should mean
        /// - it drops what is queued next without stopping what is on screen,
        /// the same way the official player's queue behaves. The alternative,
        /// removing every entry by index in reverse, would also stop the
        /// current file, which is not what a Clear button should do.
        /// </summary>
        private void QueueClear_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _mediaPlayer.Command("playlist-clear");
                RefreshPlaylistAsync();
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        }

        /// <summary>
        /// The queue page's Add to button.
        ///
        /// A multi-select file picker whose picks join the end of the queue
        /// without interrupting playback, through the same
        /// <c>loadfile &lt;path&gt; append</c> path the rest of the app already
        /// uses (<see cref="MpvPlayerExtensions.Open"/>, OpenMode.Append).
        /// </summary>
        private async Task AddToQueueAsync()
        {
            // Named for what it does. The old helper was PickFolderAsync but
            // opened a FILE picker, and the explicit lambda parameter existed
            // only to pick between two overloads of that name; both are gone.
            var files = await FilePickerHelper.PickMultipleFilesAsync(picker =>
            {
                picker.SuggestedStartLocation = PickerLocationId.VideosLibrary;
            });

            if (files is null || files.Count == 0)
            {
                return;
            }

            var items = new List<FileItem>(files.Count);
            foreach (var file in files)
            {
                if (!string.IsNullOrEmpty(file?.Path))
                {
                    items.Add(new FileItem(file.Path));
                }
            }

            if (items.Count == 0)
            {
                return;
            }

            await _mediaPlayer.OpenAsync(items, OpenMode.Append);
            RefreshPlaylistAsync();
        }

        private void QueueAppendFiles_Click(object sender, RoutedEventArgs e)
        {
            AddToQueueAsync().FireAndForget(OnException);
        }

        private string[] ReadQueuePaths() => _mediaPlayer.GetPlaylist()
            .Select(item => item.Filename)
            .Where(path => !string.IsNullOrEmpty(path))
            .ToArray();

        private void QueueAddTo_Opening(object? sender, object e)
        {
            if (sender is not MenuFlyout menu)
            {
                return;
            }

            menu.Items.Clear();
            AddPlaylistDestinations(menu,
                name =>
                {
                    var paths = ReadQueuePaths();
                    if (paths.Length > 0)
                    {
                        _playlistStore.Append(name, paths);
                    }
                },
                () => ShowPlaylistForm(QueueAddToButton, initialPaths: ReadQueuePaths()));
        }

        /// <summary>
        /// The queue's right-hand 添加文件. Opens the shell's file picker and plays what was
        /// picked.
        ///
        /// Calls OpenFileFromShell directly rather than routing through
        /// LibraryOpenFileButton_Click, and that distinction is the whole reason this method
        /// exists. That handler branches on the current section:
        ///
        ///     if (_librarySection is LibrarySectionMusic or LibrarySectionVideos)
        ///         AddLibraryFoldersAsync(...)   // adds a FOLDER, not a file
        ///     else
        ///         OpenFileFromShell();
        ///
        /// From the queue the else branch happens to be taken, so it would work today -- but it
        /// is one added section check away from silently turning this button into a
        /// folder-picker. Naming the action keeps the two from drifting.
        /// </summary>
        private void QueueOpenFile_Click(object sender, RoutedEventArgs e)
        {
            OpenFileFromShell();
        }

        private void MpvPlayerPage_PlaylistChanged()
        {
            // Unconditional now. The playlist used to be refreshed only while
            // one of its two old surfaces was on screen; the right-hand pane is
            // gone and the remaining one - the play queue - is not the only
            // reader: the shell's tab strip mirrors the same collection all the
            // time, so a refresh that skipped the hidden case would leave the
            // tabs showing a playlist mpv no longer has. The 100ms coalescing
            // timer is what keeps this cheap.
            DispatcherQueue.RunAsync(RefreshPlaylistAsync);
        }

        /// <summary>
        /// Shows the play queue: the playlist, in the section the navigation
        /// pane calls "queue".
        ///
        /// This is what the old right-hand playlist pane turned into. The pane
        /// was a second rendering of one collection in a resizable column, and
        /// keeping the video in a three-star column beside it is what produced
        /// the split layouts this round removes. The queue section shows the
        /// same rows with the page's own width, so there is one place a
        /// playlist can appear.
        /// </summary>
        internal void ShowPlayQueue()
        {
            SetLibraryVisible(true);
            ShowLibrarySection(LibrarySectionQueue);
        }

        private void QueueView_ContextRequested(UIElement sender, ContextRequestedEventArgs args) =>
            ShowPlaylistContextMenu(QueueView, args);

        /// <summary>
        /// The playlist row menu, shared by the queue section and the side panel.
        ///
        /// One implementation with the view passed in, because the two views are
        /// two windows onto one collection: an action that existed in one and not
        /// the other would be a bug nobody could see from the code that owns it.
        /// The menu is anchored on the view that was right-clicked, which is why
        /// the position is asked of it rather than of QueueView.
        /// </summary>
        private void ShowPlaylistContextMenu(ListView view, ContextRequestedEventArgs args)
        {
            if (FindPlaylistItem(args.OriginalSource as DependencyObject) is not { } item)
            {
                return;
            }

            _contextMenuItem = item;

            if (Resources["PlaylistContextMenu"] is MenuFlyout flyout)
            {
                Windows.Foundation.Point? position =
                    args.TryGetPosition(view, out var point) ? point : null;

                // The queue's menu is a scene menu: its entries come from
                // Menus\menus.scenes.json. What stays here is the part that needs
                // this row — which entries a given position allows.
                ShowSceneMenu(
                    SceneKind.Queue,
                    flyout,
                    view,
                    position,
                    registerActions: RegisterQueueSceneActions,
                    state: node => QueueSceneState(node, item.Index, PlaylistItems.Count));

                args.Handled = true;
            }
        }

        /// <summary>
        /// What this queue row allows.
        ///
        /// <para>"Move up" on the first row and "move down" on the last are
        /// shown but dead, which is the rule the hand-built menu already applied:
        /// the user learns the command exists and this row is the wrong place
        /// for it, where hiding it would make the menu's shape change from row
        /// to row with no explanation.</para>
        /// </summary>
        private SceneItemState QueueSceneState(SceneMenuNode node, int index, int count)
        {
            var lang = AppContext.AppLang;
            var path = _contextMenuItem.Path;
            return node.Action switch
            {
                "queue-move-up" or "queue-move-top" =>
                    index > 0 ? SceneItemState.Shown : SceneItemState.Disabled(),
                "queue-move-down" or "queue-move-bottom" =>
                    index < count - 1 ? SceneItemState.Shown : SceneItemState.Disabled(),
                "queue-play-next" =>
                    _contextMenuItem.IsCurrent
                        ? SceneItemState.Disabled(lang.SceneMenuCurrentItem)
                        : PlaylistItems.Any(item => item.IsCurrent)
                            ? SceneItemState.Shown
                            : SceneItemState.Disabled(lang.SceneMenuNoActiveMedia),
                "queue-copy-path" =>
                    string.IsNullOrWhiteSpace(path)
                        ? SceneItemState.Disabled(lang.SceneMenuMissingFile)
                        : SceneItemState.Shown,
                "queue-open-location" or "queue-media-info" =>
                    string.IsNullOrWhiteSpace(path)
                        ? SceneItemState.Disabled(lang.SceneMenuMissingFile)
                        : !IsLocalQueuePath(path)
                            ? SceneItemState.Disabled(lang.SceneMenuLocalFileOnly)
                            : File.Exists(path)
                                ? SceneItemState.Shown
                                : SceneItemState.Disabled(lang.SceneMenuMissingFile),
                _ => SceneItemState.Shown,
            };
        }

        /// <summary>True only for a path Windows MediaInfo and Explorer can open
        /// as a local file; stream URLs (http, rtsp, smb/WebDAV URIs, media-server
        /// identities) deliberately do not pass.</summary>
        private static bool IsLocalQueuePath(string path) =>
            Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile;

        /// <summary>
        /// Runs one queue action against the row the menu was opened on.
        ///
        /// <para>The row is re-read from the live queue rather than trusted from
        /// the captured entry: the queue changes while a menu is open (a track
        /// can finish and be removed), so the index recorded at open time may
        /// point at a different item by the time the click lands. Looking the
        /// entry up again by id is the existing handler's rule, kept.</para>
        /// </summary>
        private void QueueAction(string action)
        {
            var item = _contextMenuItem;
            try
            {
                var queue = _mediaPlayer.GetPlaylist();
                var entry = queue.FirstOrDefault(candidate => candidate.Id == item.Id);
                if (entry is null)
                {
                    return;
                }

                var index = entry.Index;
                switch (action)
                {
                    case "play":
                        _mediaPlayer.PlaylistPlayIndex(index);
                        break;
                    case "move-up":
                        MovePlaylistItem(index, Math.Max(0, index - 1));
                        break;
                    case "move-down":
                        MovePlaylistItem(index, Math.Min(queue.Count - 1, index + 1));
                        break;
                    case "move-top":
                        MovePlaylistItem(index, 0);
                        break;
                    case "move-bottom":
                        MovePlaylistItem(index, queue.Count - 1);
                        break;
                    case "remove":
                        _mediaPlayer.PlaylistRemove(index);
                        RefreshPlaylistAsync();
                        break;
                    case "copy-title":
                        ClipboardHelper.SetCopyText(item.DisplayTitle);
                        break;
                    case "copy-path":
                        ClipboardHelper.SetCopyText(item.Path);
                        break;
                    case "open-location":
                        _ = FileLauncher.ShellLaunchFileAsync(item.Path);
                        break;
                }
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        }

        /// <summary>The row the queue's context menu was opened on.</summary>
        private PlaylistItem _contextMenuItem;

        private void PlayQueueItem(PlaylistItem item)
        {
            var entry = _mediaPlayer.GetPlaylist().FirstOrDefault(entry => entry.Id == item.Id);
            if (entry is not null)
            {
                _mediaPlayer.PlaylistPlayIndex(entry.Index);
            }
        }

        private void MovePlaylistItem(int from, int visualTo)
        {
            // PlaylistMove in the native component converts the visual index for mpv.
            _mediaPlayer.PlaylistMove(from, visualTo);
            RefreshPlaylistAsync();
        }

        // Observe handled events as well: ListViewItem consumes the mouse
        // press for ItemClick. Never reorder the collection independently of mpv.
        private void AttachQueueDrag(ListView list)
        {
            list.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(QueueView_PointerPressed), true);
            list.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(QueueView_PointerMoved), true);
            list.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(QueueView_PointerReleased), true);
        }

        private const double DragThreshold = 12.0;
        private int _dragSourceId = -1;
        private Point _dragStartPoint;
        private bool _dragActive;

        private static PlaylistItem? FindPlaylistItem(DependencyObject? source)
        {
            while (source is not null)
            {
                if (source is FrameworkElement { DataContext: PlaylistItem item })
                {
                    return item;
                }
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }

        private void QueueView_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _dragSourceId = -1;
            _dragActive = false;
            var point = e.GetCurrentPoint((ListView)sender);
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse || !point.Properties.IsLeftButtonPressed
                || FindPlaylistItem(e.OriginalSource as DependencyObject) is not { } item) return;
            _dragSourceId = item.Id;
            _dragStartPoint = point.Position;
        }

        private void QueueView_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_dragSourceId < 0 || _dragActive) return;
            var point = e.GetCurrentPoint((ListView)sender);
            if (!point.Properties.IsLeftButtonPressed)
            {
                _dragSourceId = -1;
                return;
            }
            _dragActive = Math.Abs(point.Position.Y - _dragStartPoint.Y) >= DragThreshold;
        }

        private void QueueView_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            var id = _dragSourceId;
            _dragSourceId = -1;
            if (!_dragActive || id < 0) return;
            _dragActive = false;

            var list = (ListView)sender;
            var point = e.GetCurrentPoint(list).Position;
            if (point.X < 0 || point.X >= list.ActualWidth || point.Y < 0 || point.Y >= list.ActualHeight) return;

            // The pressed ListViewItem can retain capture until release. Hit
            // test the realized rows instead of trusting OriginalSource.
            if (list.ItemsPanelRoot is not ItemsStackPanel rows) return;
            for (int i = rows.FirstVisibleIndex; i >= 0 && i <= rows.LastVisibleIndex; i++)
            {
                if (list.ContainerFromIndex(i) is not ListViewItem row || row.Content is not PlaylistItem item) continue;
                var bottom = row.TransformToVisual(list).TransformPoint(new Point(0, row.ActualHeight)).Y;
                if (point.Y > bottom && i != PlaylistItems.Count - 1) continue;

                // Re-resolve both ids in case the playlist changed mid-drag.
                var entries = _mediaPlayer.GetPlaylist();
                var source = entries.FirstOrDefault(x => x.Id == id);
                var target = entries.FirstOrDefault(x => x.Id == item.Id);
                if (source is not null && target is not null && source.Id != target.Id)
                {
                    MovePlaylistItem(source.Index, target.Index);
                    e.Handled = true;
                }
                return;
            }
        }
    }
}
