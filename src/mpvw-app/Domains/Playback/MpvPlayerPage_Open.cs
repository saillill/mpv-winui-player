using mpv_winui.Infrastructure.Common.Media;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using mpv_winui.Domains.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private async Task OpenFileAsync()
        {
            var picker = new FileOpenPicker(_appWindow.Id);
            var files = await picker.PickMultipleFilesAsync();
            if (files?.Count > 0)
            {
                await PlayFiles(files.Select(x => x.Path).ToList(), OpenMode.Replace);
            }
        }

        private async Task OpenFolderAsync()
        {
            var picker = new FolderPicker(_appWindow.Id);
            var folders = await picker.PickMultipleFoldersAsync();
            if (folders?.Count > 0)
            {
                await PlayFolders(folders.Select(x => x.Path).ToList(), OpenMode.Replace);
            }
        }

        private bool _openUrlDialogActive;

        private async Task OpenUrlAsync()
        {
            if (_openUrlDialogActive || _tornDown || XamlRoot is null)
                return;
            var urlDialog = new WebMediaDialog { XamlRoot = XamlRoot };
            _openUrlDialogActive = true;
            _suppressKeyboard = true;
            try
            {
                var result = await urlDialog.ShowAsync();
                if (_tornDown)
                    return;
                if (urlDialog.OpenComponentsRequested)
                {
                    ShowSettingsWindow();
                    SettingsWindow.Instance?.ShowComponentCenter();
                }
                else if (result == ContentDialogResult.Primary && urlDialog.ResolvedUrl is { } url &&
                    urlDialog.Result is { } media)
                {
                    try
                    {
                        await PlayResolvedWebAsync(url, media, urlDialog.Video, urlDialog.Audio, urlDialog.Subtitle);
                    }
                    catch (Exception)
                    {
                        if (!_tornDown)
                            ShowPlaybackInfoBar(InfoBarSeverity.Error, AppContext.AppLang.WebMediaPlaybackFailed, string.Empty);
                    }
                }
                else if ((result == ContentDialogResult.Primary || result == ContentDialogResult.Secondary) &&
                    urlDialog.DirectAddress.Length != 0)
                {
                    await PlayUrl(urlDialog.DirectAddress, OpenMode.Replace);
                }
            }
            finally
            {
                _openUrlDialogActive = false;
                _suppressKeyboard = false;
            }
        }

        private async Task OpenClipboardAsync()
        {
            var package = Clipboard.GetContent();
            if (package.Contains(StandardDataFormats.Text))
            {
                var text = await package.GetTextAsync();
                if (text?.Trim() is string path && !string.IsNullOrEmpty(path))
                {
                    await PlayUrl(path, OpenMode.Replace);
                }
            }
            else if (package.Contains(StandardDataFormats.Uri))
            {
                var uri = await package.GetUriAsync();
                if (uri?.ToString() is string path && !string.IsNullOrEmpty(path))
                {
                    await PlayUrl(path, OpenMode.Replace);
                }
            }
            else if (package.Contains(StandardDataFormats.StorageItems))
            {
                var storageItems = await package.GetStorageItemsAsync();
                if (storageItems?.Count > 0)
                {
                    await PlayStorageItems(storageItems, OpenMode.Replace);
                }
            }
        }

        private async Task LoadSubtitleAsync()
        {
            var subPicker = new FileOpenPicker(_appWindow.Id);
            var subFile = await subPicker.PickSingleFileAsync();
            if (!string.IsNullOrEmpty(subFile?.Path))
            {
                _mediaPlayer.AddSubtitle(subFile.Path, true, "");
            }
        }

        //TODO list
        private IReadOnlyList<FileItem>? _pendingPaths;
        private async ValueTask OpenPendingPath()
        {
            if (_pendingPaths is { } paths && paths.Count > 0)
            {
                await OpenActivatedItemsAsync(paths);
            }
            _pendingPaths = null;
        }

        /// <summary>
        /// Opens what started the app — a command-line path, a file association,
        /// a drop onto the icon.
        ///
        /// <para><b>Why this is not just <c>OpenAsync</c>.</b> That path knows
        /// nothing about discs: handing it a Blu-ray disc root asks the directory
        /// demuxer for a playlist of the files inside, so the film never plays as
        /// a disc; handing it <c>BDMV\index.bdmv</c> fails outright. The same
        /// classification the open dialog uses therefore runs here too, and a disc
        /// is opened through the disc path so that the title list, the chapter
        /// list and the progress preview all know which disc is playing.</para>
        ///
        /// <para>Single item only, and only when the disc structure is actually
        /// there: a startup argument list is a playlist, and turning one member
        /// of it into a whole disc would change what the others mean.</para>
        /// </summary>
        private async ValueTask OpenActivatedItemsAsync(IReadOnlyList<FileItem> items)
        {
            if (items.Count == 1
                && BluRayDisc.Classify(items[0].Path, out var discRoot) != BluRayDisc.PathKind.NotDisc
                && discRoot is not null)
            {
                await OpenBluRayPathAsync(discRoot);
                return;
            }

            await _mediaPlayer.OpenAsync(items, OpenMode.Replace);
        }

        // move
        private async ValueTask PlayStorageItems(IReadOnlyList<IStorageItem> storageItems, OpenMode openMode)
        {
            // The drag-and-drop half of the same question PlayFiles and
            // PlayFolders answer: dropping a disc root, a BDMV directory or a
            // parent folder holding one disc is a request to play the disc, not
            // to enqueue its internal files. Same single-item, Replace-only rule,
            // for the same reason.
            if (openMode == OpenMode.Replace && storageItems.Count == 1
                && storageItems[0].Path is string dropped
                && BluRayDisc.Classify(dropped, out var discRoot) != BluRayDisc.PathKind.NotDisc
                && discRoot is not null)
            {
                await OpenBluRayPathAsync(discRoot);
                return;
            }

            var items = storageItems
                .Where(x => !x.IsOfType(StorageItemTypes.None))
                .Select(x => new FileItem(x.Path, x.IsOfType(Windows.Storage.StorageItemTypes.File) ? FileType.File : FileType.Folder))
                .ToList();

            if (items?.Count > 0)
            {
                await _mediaPlayer.OpenAsync(items, openMode);
            }
        }

        private async ValueTask PlayFiles(IReadOnlyList<string> files, OpenMode openMode)
        {
            // A picked file can BE a disc: `BDMV\index.bdmv` is what a file
            // dialog shows first when someone browses into a disc folder, and the
            // installed core fails it outright ("unrecognized file format") because
            // it is just a file to the demuxer. A single such file is redirected to
            // the disc opener; anything else is unchanged.
            //
            // Only a single path, and only in Replace mode: a multi-selection that
            // happens to contain index.bdmv is a queue, and quietly turning one of
            // its members into a whole disc would change what the other entries
            // mean.
            if (openMode == OpenMode.Replace && files.Count == 1
                && BluRayDisc.Classify(files[0], out var discRoot) == BluRayDisc.PathKind.IndexFile
                && discRoot is not null)
            {
                ShowVideoForNextOpen();
                await OpenBluRayPathAsync(discRoot);
                return;
            }

            // The playing marker is moved HERE rather than at each call site, because
            // there are four of them that can start a library file: a card click, a
            // card's hover button, the album page's play-all, and the history list.
            // Only the first two went through PlayLibraryEntry, which is why the flag
            // was never set when an album was played from its own page - measured as
            // a marker that never appeared.
            MarkPlayingFirst(files);

            // **"A play button must land on the playing page" is decided HERE, by the
            // open mode.**
            //
            // Reported: most of the library's play keys start the file in the
            // background instead of showing it. Cause, measured: only PlayLibraryEntry
            // called ShowVideoForNextOpen, and it covers exactly two of the seven ways
            // into PlayFiles. Play all, shuffle all, an album's play and shuffle, and
            // the selection bar's play all went straight here, so with a session
            // already running FileStarted treated them as an auto-advance inside the
            // withdrawn session and left the library on screen.
            //
            // Replace is the mode that means "start this": every one of those verbs
            // passes it. Append is "queue this for later", which must NOT yank the user
            // off the page they are reading - so the two are told apart by the mode
            // rather than by the caller remembering to ask. A caller cannot forget a
            // flag it does not set, and a new play button is correct the day it is
            // written.
            if (openMode == OpenMode.Replace)
            {
                ShowVideoForNextOpen();
            }

            var items = files.Select(file => new FileItem(file, FileType.File)).ToList();
            await _mediaPlayer.OpenAsync(items, openMode);
        }

        /// <summary>
        /// Marks the library entry for the first file about to play.
        ///
        /// The first file, not every file: an album queues all of its tracks, and the
        /// card that should light up is the one for the track that is playing now.
        /// Whatever the queue advances to later is the queue's business, not a card's.
        ///
        /// A path with no entry in the library is not an error - a dropped file, a URL,
        /// a history row that has aged out - so this does nothing rather than failing
        /// the play.
        /// </summary>
        private void MarkPlayingFirst(IReadOnlyList<string> files)
        {
            if (files.Count == 0)
            {
                return;
            }

            var first = files[0];

            // The network half too: its entries are in _remoteEntries, not in
            // _libraryAll, so a card clicked in an SMB source would otherwise never
            // receive the playing stripe - the same "the marker never appeared"
            // shape the album page had.
            var entry = _libraryAll.FirstOrDefault(
                            e => string.Equals(e.Path, first, StringComparison.OrdinalIgnoreCase))
                        ?? RemoteEntryForPath(first);

            if (entry is not null)
            {
                MarkNowPlaying(entry);
            }
        }

        /// <summary>
        /// The entry one path stands for, across BOTH halves of the library.
        ///
        /// <para>Local first, then the network entries. A path can only be in one of
        /// them - a share root and a local folder do not overlap - but the order is
        /// written down because two lookups that could both answer is exactly the
        /// kind of thing that later gains a second meaning.</para>
        /// </summary>
        private LibraryEntry? LibraryEntryForPath(string path)
        {
            var local = _libraryAll.FirstOrDefault(
                entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

            return local ?? RemoteEntryForPath(path);
        }

        private LibraryEntry? RemoteEntryForPath(string path)
        {
            foreach (var entries in _remoteEntries.Values)
            {
                foreach (var entry in entries)
                {
                    if (string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))
                        return entry;
                }
            }

            return null;
        }

        private async ValueTask PlayFolders(IReadOnlyList<string> folders, OpenMode openMode)
        {
            // **A disc is not a folder full of files.**
            //
            // Handing the directory to mpv's directory demuxer builds a playlist
            // of everything inside it, which for a Blu-ray means the menus and
            // every m2ts become separate queue entries instead of one disc. The
            // installed core does detect a disc root, but only once it is actually
            // asked to open that path as a whole - and it does not detect the
            // `BDMV` subdirectory's index file at all.
            //
            // So each folder is classified first. A folder that denotes a disc is
            // opened as a disc; everything else keeps the existing path. Only the
            // Replace case is rerouted: appending a disc to a queue is the same
            // "one disc = one entry" question, and the disc opener has no append
            // form, so an append keeps the old behaviour rather than silently
            // replacing playback.
            if (openMode == OpenMode.Replace && folders.Count == 1
                && BluRayDisc.Classify(folders[0], out var discRoot) != BluRayDisc.PathKind.NotDisc
                && discRoot is not null)
            {
                await OpenBluRayPathAsync(discRoot);
                return;
            }

            var items = folders.Select(file => new FileItem(file, FileType.Folder)).ToList();
            await _mediaPlayer.OpenAsync(items, openMode);
        }

        private async ValueTask PlayUrl(string url, OpenMode openMode)
        {
            await _mediaPlayer.OpenAsync((FileItem[])[new FileItem(url, FileType.Url)], openMode);
        }

    }
}
