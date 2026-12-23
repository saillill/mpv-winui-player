using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Playlist;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// The named playlists section: one row per list, and the verbs that act on
    /// one.
    ///
    /// <para><b>Rows, not cards.</b> A playlist is a name and a count. Its file
    /// is a <c>.m3u</c>, which <c>MediaKinds</c> classifies as neither audio nor
    /// video, so a card grid would have no aspect to draw and would fall back to
    /// the empty tile glyph on every list - a wall of placeholder squares. The
    /// queue page and the watch-later dialog already show their contents as
    /// rows, which is the shape a list of lists wants.</para>
    ///
    /// <para><b>Rebuilt on every entry.</b> The rows are files: one can appear
    /// from another window, a sync client, or the user's own editor while the
    /// page is up. There is no collection to observe, so the section reads the
    /// folder when it is shown rather than caching what it read once.</para>
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        private readonly NamedPlaylistStore _playlistStore = new();
        private string? _namedPlaylistDetail;
        private Button? _namedPlaylistTrigger;
        private readonly Dictionary<string, Button> _playlistRowButtons = new(StringComparer.OrdinalIgnoreCase);

        private void AddPlaylistDestinations(MenuFlyout menu, Action<string> append, Action create)
        {
            var playlists = _playlistStore.List();
            foreach (var playlist in playlists)
            {
                var name = playlist.Name;
                var item = new MenuFlyoutItem { Text = name };
                item.Click += (_, _) => append(name);
                menu.Items.Add(item);
            }

            if (playlists.Count > 0)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
            }

            var newPlaylist = new MenuFlyoutItem { Text = AppContext.AppLang.PlaylistCreate };
            newPlaylist.Click += (_, _) => create();
            menu.Items.Add(newPlaylist);
        }

        private async Task<bool> CreatePlaylistFromPathsAsync(IReadOnlyList<string> paths)
        {
            if (paths.Count == 0)
            {
                return false;
            }

            var name = await PromptForPlaylistNameAsync(
                AppContext.AppLang.PlaylistCreate,
                string.Empty,
                candidate => _playlistStore.List().Any(
                    list => string.Equals(list.Name, candidate, StringComparison.CurrentCultureIgnoreCase))
                        ? AppContext.AppLang.PlaylistNameTaken
                        : null);

            if (name is null)
            {
                return false;
            }

            _playlistStore.Create(name, paths);
            BuildPlaylistRows();
            return true;
        }

        /// <summary>Glyph for a row's own icon, shared by every row.</summary>
        private static readonly string PlaylistRowGlyph = "\uE8FD";

        /// <summary>
        /// Builds one row per named list, or hides the host when there is nothing
        /// to show.
        ///
        /// Called from ApplyLibraryFilter for the playlists section, and again
        /// after any action that changes the folder.
        /// </summary>
        private void BuildPlaylistRows()
        {
            PlaylistsHost.Children.Clear();
            _playlistRowButtons.Clear();
            var lists = _playlistStore.List();
            if (lists.Count > 0)
            {
                var add = new Button
                {
                    Content = AppContext.AppLang.PlaylistCreate,
                    Margin = new Thickness(0, 0, 0, 8),
                };
                AutomationProperties.SetAutomationId(add, "PlaylistNewButton");
                add.Click += (_, _) => ShowPlaylistForm(add);
                PlaylistsHost.Children.Add(add);
            }

            foreach (var list in lists)
            {
                PlaylistsHost.Children.Add(BuildPlaylistRow(list));
            }

            UpdatePlaylistsVisibility();
        }

        private UIElement BuildPlaylistRow(NamedPlaylist list)
        {
            var lang = AppContext.AppLang;

            var row = new Grid
            {
                Padding = new Thickness(12, 8, 8, 8),
                ColumnSpacing = 12,
                Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                CornerRadius = new CornerRadius(4),
            };

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new FontIcon
            {
                FontSize = 16,
                Glyph = PlaylistRowGlyph,
                VerticalAlignment = VerticalAlignment.Center,
            };

            Grid.SetColumn(icon, 0);
            row.Children.Add(icon);

            var open = new Button
            {
                Content = new TextBlock
                {
                    Text = list.Name,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Style = (Style)Application.Current.Resources["MpvPageActionButtonStyle"],
            };
            AutomationProperties.SetName(open, list.Name);
            AutomationProperties.SetAutomationId(open, $"PlaylistOpen_{list.Name}");
            ToolTipService.SetToolTip(open, lang.Open);
            _playlistRowButtons[list.Name] = open;
            open.Click += (_, _) => OpenNamedPlaylistDetails(list.Name, open);
            Grid.SetColumn(open, 1);
            row.Children.Add(open);

            // "12 items" - the count is the one fact a list has before you open
            // it, and it is what tells an empty list from a typo.
            var count = new TextBlock
            {
                Text = string.Format(lang.PlaylistItemCount, list.Count),
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                VerticalAlignment = VerticalAlignment.Center,
            };

            Grid.SetColumn(count, 2);
            row.Children.Add(count);

            var verbs = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var play = new Button
            {
                Padding = (Thickness)Application.Current.Resources["MpvActionButtonPaddingTight"],
                Content = new FontIcon { FontSize = 12, Glyph = "\uE768" },
            };

            AutomationProperties.SetName(play, $"{lang.PlaylistPlay}: {list.Name}");
            AutomationProperties.SetAutomationId(play, $"PlaylistPlay_{list.Name}");
            ToolTipService.SetToolTip(play, lang.PlaylistPlay);
            play.Click += (_, _) => PlayNamedPlaylist(list.Name);

            verbs.Children.Add(play);

            var more = new DropDownButton
            {
                Padding = (Thickness)Application.Current.Resources["MpvActionButtonPaddingTight"],
                Content = new FontIcon { FontSize = 12, Glyph = "\uE712" },
            };

            var menu = new MenuFlyout();

            var playItem = new MenuFlyoutItem { Text = lang.PlaylistPlay };
            playItem.Click += (_, _) => PlayNamedPlaylist(list.Name);

            var renameItem = new MenuFlyoutItem { Text = lang.PlaylistRename };
            renameItem.Click += (_, _) =>
            {
                void OpenAfterMenu(object? sender, object args)
                {
                    menu.Closed -= OpenAfterMenu;
                    if (more.IsLoaded) ShowPlaylistForm(more, list.Name);
                }
                menu.Closed += OpenAfterMenu;
            };

            var deleteItem = new MenuFlyoutItem { Text = lang.PlaylistDelete };
            deleteItem.Click += (_, _) => DeleteNamedPlaylistAsync(list.Name).FireAndForget(OnException);

            menu.Items.Add(playItem);
            menu.Items.Add(renameItem);
            menu.Items.Add(deleteItem);

            more.Flyout = menu;

            AutomationProperties.SetName(more, lang.PlaylistMore);
            ToolTipService.SetToolTip(more, lang.PlaylistMore);

            // A per-row automation id, because the accessible name cannot tell two
            // rows apart: every row's overflow button is called 「更多」, so a UIA
            // query matches them all and cannot choose one. Naming the row in the id
            // is what makes a specific list clickable by a test - and it is also
            // what a screen-reader user hears when they land on it.
            AutomationProperties.SetAutomationId(more, $"PlaylistMore_{list.Name}");
            AutomationProperties.SetName(more, $"{lang.PlaylistMore}: {list.Name}");

            verbs.Children.Add(more);

            Grid.SetColumn(verbs, 3);
            row.Children.Add(verbs);

            return row;
        }

        private void OpenNamedPlaylistDetails(string name, Button trigger)
        {
            var lang = AppContext.AppLang;
            var paths = _playlistStore.Read(name);
            _namedPlaylistDetail = name;
            _namedPlaylistTrigger = trigger;
            SavedPlaylistTitle.Text = name;
            SavedPlaylistClear.Content = lang.Cancel;
            SavedPlaylistView.ItemsSource = paths.Select(path => new PlaylistItem(null, path)).ToArray();
            AutomationProperties.SetName(SavedPlaylistView, name);
            var backLabel = lang.LibraryPlaylists;
            AutomationProperties.SetName(SavedPlaylistBackButton, backLabel);
            ToolTipService.SetToolTip(SavedPlaylistBackButton, backLabel);
            SavedPlaylistPlayButton.Content = lang.PlaylistPlay;
            SavedPlaylistPlayButton.IsEnabled = paths.Count > 0;
            SavedPlaylistQueueButton.Content = lang.LibrarySelectionQueue;
            SavedPlaylistQueueButton.IsEnabled = paths.Count > 0;
            SavedPlaylistEmpty.Text = string.Format(lang.PlaylistItemCount, paths.Count);
            SavedPlaylistEmpty.Visibility = paths.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdatePlaylistsVisibility();
            SavedPlaylistBackButton.Focus(FocusState.Programmatic);
        }

        private void SavedPlaylistBack_Click(object sender, RoutedEventArgs e)
        {
            var trigger = _namedPlaylistTrigger;
            ClearNamedPlaylistDetails();
            UpdatePlaylistsVisibility();
            trigger?.Focus(FocusState.Programmatic);
        }

        private void SavedPlaylistPlay_Click(object sender, RoutedEventArgs e)
        {
            if (_namedPlaylistDetail is { } name)
            {
                PlaySavedSelection(name, append: false);
            }
        }

        private void SavedPlaylistSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var count = SavedPlaylistView.SelectedItems.Count;
            SavedPlaylistTitle.Text = count == 0 ? _namedPlaylistDetail ?? string.Empty
                : string.Format(AppContext.AppLang.LibrarySelectionCount, count);
            SavedPlaylistClear.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SavedPlaylistClear_Click(object sender, RoutedEventArgs e)
        {
            SavedPlaylistView.SelectedItems.Clear();
            SavedPlaylistView.Focus(FocusState.Programmatic);
        }

        private void PlaySavedSelection(string name, bool append)
        {
            if (SavedPlaylistView.SelectedItems.Count == 0)
            {
                LoadNamedPlaylist(name, append);
                return;
            }
            if (_playlistStore.FilePath(name) is not { } file) return;
            var directory = Path.GetDirectoryName(file)!;
            // Index ranges preserve order and distinguish duplicate paths in imported lists.
            var paths = new List<string>();
            try
            {
                foreach (var range in SavedPlaylistView.SelectedRanges)
                {
                    for (var i = range.FirstIndex; i <= range.LastIndex; i++)
                    {
                        var item = (PlaylistItem)SavedPlaylistView.Items[i];
                        paths.Add(Uri.TryCreate(item.Path, UriKind.Absolute, out _)
                            ? item.Path : Path.GetFullPath(item.Path, directory));
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
                OnException(ex);
                return;
            }
            if (paths.Count == 0) return;
            PlayFiles(paths, append ? OpenMode.Append : OpenMode.Replace).FireAndForget(OnException);
        }

        private void ClearNamedPlaylistDetails()
        {
            if (_namedPlaylistDetail is null)
            {
                return;
            }
            _namedPlaylistDetail = null;
            _namedPlaylistTrigger = null;
            SavedPlaylistView.ItemsSource = null;
        }

        private void SavedPlaylistQueue_Click(object sender, RoutedEventArgs e)
        {
            if (_namedPlaylistDetail is { } name)
            {
                PlaySavedSelection(name, append: true);
            }
        }

        /// <summary>
        /// Shows the rows host for the playlists section and hands the content
        /// slot to the right surface.
        ///
        /// <para>Three callers need the same answer: the section switch, and any
        /// action that changes the row count (create, rename, delete). Those
        /// actions never touch the history, so they never reach
        /// ApplyLibraryFilter. Before this called into the slot logic, making a
        /// list left the empty state up and the new row invisible until the user
        /// switched sections and came back; deleting the last one left a blank
        /// scroll area with neither rows nor a message.</para>
        /// </summary>
        private void UpdatePlaylistsVisibility()
        {
            var isPlaylists = _librarySection == LibrarySectionPlaylists;

            PlaylistsHost.Visibility = isPlaylists && PlaylistsHost.Children.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            // The card count only matters outside this section: inside it there
            // are no cards by definition, and elsewhere the row host is down
            // anyway. Reading _visibleEntries rather than re-filtering keeps this
            // off the history entirely.
            ApplyContentSlotVisibility(
                isQueue: _librarySection == LibrarySectionQueue,
                hasCards: !isPlaylists && _visibleEntries.Count > 0);
        }

        /// <summary>
        /// Starts a saved playlist from the beginning, replacing the live queue.
        /// </summary>
        private void PlayNamedPlaylist(string name) => LoadNamedPlaylist(name, append: false);

        private void LoadNamedPlaylist(string name, bool append)
        {
            if (_playlistStore.Read(name).Count == 0)
            {
                return;
            }

            if (_playlistStore.FilePath(name) is not { } file)
            {
                return;
            }

            // mpv resolves relative entries against the playlist file's directory.
            _mediaPlayer.Command(["osd-auto", "loadlist", file, append ? "append" : "replace"]);
            if (!append)
            {
                _mediaPlayer.Play();
            }

            RefreshPlaylistAsync();
        }

        /// <summary>
        /// Deletes a list after asking.
        ///
        /// Confirmed because there is no undo: the file is gone, and the entries
        /// with it. Renaming needs no confirmation - it can be renamed back.
        /// </summary>
        private async Task DeleteNamedPlaylistAsync(string name)
        {
            var dialog = new ContentDialog
            {
                Title = AppContext.AppLang.PlaylistDelete,
                Content = string.Format(AppContext.AppLang.PlaylistDeleteConfirm, name),
                PrimaryButtonText = AppContext.AppLang.PlaylistDelete,
                CloseButtonText = AppContext.AppLang.Cancel,
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            _playlistStore.Delete(name);

            BuildPlaylistRows();
        }
    }
}
