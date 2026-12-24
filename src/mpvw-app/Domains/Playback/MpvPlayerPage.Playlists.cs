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
            newPlaylist.Click += (_, _) =>
            {
                void OpenAfterMenu(object? sender, object args)
                {
                    menu.Closed -= OpenAfterMenu;
                    create();
                }
                menu.Closed += OpenAfterMenu;
            };
            menu.Items.Add(newPlaylist);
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
            play.IsEnabled = list.Count > 0;
            play.Click += (_, _) => PlayNamedPlaylist(list.Name);

            verbs.Children.Add(play);

            var more = new DropDownButton
            {
                Padding = (Thickness)Application.Current.Resources["MpvActionButtonPaddingTight"],
                Content = new FontIcon { FontSize = 12, Glyph = "\uE712" },
            };

            var menu = new MenuFlyout();

            var playItem = new MenuFlyoutItem { Text = lang.PlaylistPlay, IsEnabled = list.Count > 0 };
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
            deleteItem.Click += (_, _) => DeleteNamedPlaylistAsync(list.Name, more).FireAndForget(OnException);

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
            _namedPlaylistDetail = name;
            _namedPlaylistTrigger = trigger;
            LoadNamedPlaylistDetail(focusBack: true);
        }

        private void LoadNamedPlaylistDetail(bool focusBack)
        {
            if (_namedPlaylistDetail is not { } name)
            {
                return;
            }

            var paths = _playlistStore.Read(name);
            var hasItems = paths.Count > 0;
            SavedPlaylistView.ItemsSource = paths.Select(path => new PlaylistItem(null, path)).ToArray();
            AutomationProperties.SetName(SavedPlaylistView, name);
            ApplyNamedPlaylistStrings();
            SavedPlaylistEmpty.Text = string.Format(AppContext.AppLang.PlaylistItemCount, paths.Count);
            SavedPlaylistEmpty.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
            UpdateSavedPlaylistSelectionControls();
            UpdatePlaylistsVisibility();
            if (focusBack)
            {
                SavedPlaylistBackButton.Focus(FocusState.Programmatic);
            }
        }

        private void ApplyNamedPlaylistStrings()
        {
            var lang = AppContext.AppLang;
            SavedPlaylistClear.Content = lang.LibrarySelectionClear;
            SavedPlaylistPlayButton.Content = lang.LibraryPlayAll;
            SavedPlaylistQueueButton.Content = lang.LibrarySelectionQueue;
            SavedPlaylistRemoveButton.Content = lang.PlaylistRemove;
            SavedPlaylistRenameButton.Content = lang.PlaylistRename;
            SavedPlaylistDeleteButton.Content = lang.PlaylistDelete;

            AutomationProperties.SetName(SavedPlaylistClear, lang.LibrarySelectionClear);
            AutomationProperties.SetName(SavedPlaylistPlayButton, lang.LibraryPlayAll);
            AutomationProperties.SetName(SavedPlaylistQueueButton, lang.LibrarySelectionQueue);
            AutomationProperties.SetName(SavedPlaylistRemoveButton, lang.PlaylistRemove);
            AutomationProperties.SetName(SavedPlaylistRenameButton, lang.PlaylistRename);
            AutomationProperties.SetName(SavedPlaylistDeleteButton, lang.PlaylistDelete);
            var backLabel = lang.LibraryPlaylists;
            AutomationProperties.SetName(SavedPlaylistBackButton, backLabel);
            ToolTipService.SetToolTip(SavedPlaylistBackButton, backLabel);
            if (_namedPlaylistDetail is not null)
            {
                AutomationProperties.SetName(SavedPlaylistView, _namedPlaylistDetail);
                UpdateSavedPlaylistSelectionControls();
            }
        }

        private void UpdateSavedPlaylistSelectionControls()
        {
            if (_namedPlaylistDetail is not { } name)
            {
                return;
            }

            var lang = AppContext.AppLang;
            var count = SavedPlaylistView.SelectedItems.Count;
            var selecting = count > 0;
            var hasItems = SavedPlaylistView.Items.Count > 0;
            SavedPlaylistTitle.Text = selecting
                ? string.Format(lang.LibrarySelectionCount, count)
                : name;
            var playLabel = selecting ? lang.LibrarySelectionPlay : lang.LibraryPlayAll;
            SavedPlaylistPlayButton.Content = playLabel;
            AutomationProperties.SetName(SavedPlaylistPlayButton, playLabel);
            SavedPlaylistClear.Visibility = selecting ? Visibility.Visible : Visibility.Collapsed;
            SavedPlaylistRemoveButton.Visibility = selecting ? Visibility.Visible : Visibility.Collapsed;
            SavedPlaylistRenameButton.Visibility = selecting ? Visibility.Collapsed : Visibility.Visible;
            SavedPlaylistDeleteButton.Visibility = selecting ? Visibility.Collapsed : Visibility.Visible;
            SavedPlaylistPlayButton.IsEnabled = hasItems;
            SavedPlaylistQueueButton.IsEnabled = hasItems;
            SavedPlaylistRemoveButton.IsEnabled = selecting;
            SavedPlaylistRenameButton.IsEnabled = !selecting;
            SavedPlaylistDeleteButton.IsEnabled = !selecting;
        }

        /// <summary>
        /// Focuses a row that may have just been rebuilt, waiting for its first
        /// Loaded pass instead of letting focus fall to the player transport.
        /// </summary>
        private void FocusPlaylistControl(Control? target)
        {
            if (target is null)
            {
                return;
            }

            if (target.IsLoaded && target.Focus(FocusState.Programmatic))
            {
                return;
            }

            void OnLoaded(object sender, RoutedEventArgs e)
            {
                target.Loaded -= OnLoaded;
                target.Focus(FocusState.Programmatic);
            }

            target.Loaded += OnLoaded;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (target.IsLoaded)
                {
                    target.Loaded -= OnLoaded;
                    target.Focus(FocusState.Programmatic);
                }
            });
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

        private void SavedPlaylistSelectionChanged(object sender, SelectionChangedEventArgs e) =>
            UpdateSavedPlaylistSelectionControls();

        private void SavedPlaylistClear_Click(object sender, RoutedEventArgs e)
        {
            SavedPlaylistView.SelectedItems.Clear();
            SavedPlaylistView.Focus(FocusState.Programmatic);
        }

        private void SavedPlaylistRemove_Click(object sender, RoutedEventArgs e)
        {
            if (_namedPlaylistDetail is not { } name || SavedPlaylistView.SelectedItems.Count == 0)
            {
                return;
            }

            var indices = new List<int>();
            foreach (var range in SavedPlaylistView.SelectedRanges)
            {
                for (var i = range.FirstIndex; i <= range.LastIndex; i++)
                {
                    indices.Add(i);
                }
            }

            if (indices.Count == 0)
            {
                return;
            }

            _playlistStore.RemoveAt(name, indices);
            LoadNamedPlaylistDetail(focusBack: false);
            SavedPlaylistView.Focus(FocusState.Programmatic);
        }

        private void SavedPlaylistRename_Click(object sender, RoutedEventArgs e)
        {
            if (_namedPlaylistDetail is not { } name || sender is not FrameworkElement anchor)
            {
                return;
            }

            ShowPlaylistForm(anchor, original: name, onSaved: renamed =>
            {
                _namedPlaylistDetail = renamed;
                _namedPlaylistTrigger = _playlistRowButtons.GetValueOrDefault(renamed);
                ApplyNamedPlaylistStrings();
                UpdateSavedPlaylistSelectionControls();
            });
        }

        private void SavedPlaylistDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_namedPlaylistDetail is { } name)
            {
                DeleteNamedPlaylistAsync(name, sender as FrameworkElement).FireAndForget(OnException);
            }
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
        /// </summary>
        private void UpdatePlaylistsVisibility()
        {
            var isPlaylists = _librarySection == LibrarySectionPlaylists;

            PlaylistsHost.Visibility = isPlaylists && PlaylistsHost.Children.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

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
        private async Task DeleteNamedPlaylistAsync(string name, FrameworkElement? trigger = null)
        {
            var before = _playlistStore.List().Select(list => list.Name).ToList();
            var index = before.FindIndex(item =>
                string.Equals(item, name, StringComparison.OrdinalIgnoreCase));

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
                trigger?.Focus(FocusState.Programmatic);
                return;
            }

            _playlistStore.Delete(name);
            if (string.Equals(_namedPlaylistDetail, name, StringComparison.OrdinalIgnoreCase))
            {
                ClearNamedPlaylistDetails();
            }

            var remaining = _playlistStore.List().Select(list => list.Name).ToList();
            var next = remaining.Count == 0
                ? null
                : remaining[Math.Clamp(index < 0 ? 0 : index, 0, remaining.Count - 1)];

            BuildPlaylistRows();

            if (_librarySection != LibrarySectionPlaylists)
            {
                FocusPlaylistControl(trigger as Control);
                return;
            }

            Control? focusTarget = next is not null
                ? _playlistRowButtons.GetValueOrDefault(next)
                : null;
            focusTarget ??= PlaylistsHost.Children.OfType<Button>().FirstOrDefault();
            if (focusTarget is null && LibraryOpenFileButton.Visibility == Visibility.Visible)
            {
                focusTarget = LibraryOpenFileButton;
            }

            FocusPlaylistControl(focusTarget);
        }
    }
}
