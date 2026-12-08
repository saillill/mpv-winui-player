using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Online;
using mpv_winui.Domains.Playback.Audio;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    private static readonly Lazy<SongLyricStore> SongLyrics = new(
        () => new SongLyricStore(AppData.Current.ResolveLocalData("song-lyrics")));

    private MenuFlyout? _songActionMenu;
    private bool _songDialogActive;
    private int _lyricRevision;
    private SongLyricTrack? _musicLyricTrack;
    private double _musicLyricOffset;
    private LyricSheet _musicLyricSheet = LyricSheet.Empty;
    private SongTagEdit? _musicEditedTags;

    private sealed record SongActionTarget(
        string Path, string Title, string Artist, string Album, double Duration, SongLyricTrack? LocalSong);

    private void ClearSongLyricState()
    {
        _lyricRevision++;
        CancelAutomaticMusicLookup();
        _musicLyricTrack = null;
        _musicLyricOffset = 0;
        _musicLyricSheet = LyricSheet.Empty;
        _lyrics = [];
    }

    private async Task LoadSongLyricsAsync(string path, bool resetScroll)
    {
        _onlineLyricRequest?.Cancel();
        var revision = ++_lyricRevision;
        if (resetScroll)
        {
            _musicLyricTrack = null;
            _musicLyricOffset = 0;
            _musicLyricSheet = LyricSheet.Empty;
            _lyrics = [];
            ApplyLyrics(_lyrics);
        }

        var title = MusicTitle.Text;
        var artist = MusicArtist.Text;
        var album = _musicAlbum;
        var query = CurrentMusicQuery();
        MusicLyricsEmptyHint.Text = AppContext.AppLang.MusicLyricEmptyHint;
        var (song, offset, sheet) = await Task.Run(async () =>
        {
            var identity = SongLyricTrack.Open(path);
            var store = SongLyrics.Value;
            var selected = identity is null ? null : await AppContext.MusicLookup.ReadSelectionAsync(
                query with { SelectionKey = identity.Key }, MusicLookupKind.Lyrics);
            var loaded = ParseOnlineLyrics(selected);
            if (loaded.Lines.Count == 0)
            {
                loaded = await LyricsLoader.LoadSheetAsync(
                    path, title, artist, album, identity is null ? null : store.PreferredFile(identity));
            }
            if (loaded.Lines.Count == 0 && identity is not null)
            {
                loaded = ReadEmbeddedLyrics(identity.Path);
            }
            return (identity, identity is null ? 0 : store.ReadOffset(identity), loaded);
        });

        if (revision != _lyricRevision || !IsCurrentSong(path))
        {
            return;
        }

        _musicLyricTrack = song;
        _musicLyricOffset = offset;
        _musicLyricSheet = sheet;
        _lyrics = sheet.Lines;
        if (sheet.Lines.Count == 0 && song is not null)
        {
            StartOnlineLyrics(path, revision, query with { SelectionKey = song.Key });
        }
        else
        {
            _onlineLyricRequest?.Cancel();
        }
        if (resetScroll)
        {
            ReturnLyricScrollToTheSong();
        }
        ApplyLyrics(_lyrics);
        RefreshLyricAtPlaybackPosition();
    }

    private bool IsCurrentSong(string path) =>
        string.Equals(_musicPath?.Replace('/', '\\'), path.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    private void RefreshLyricAtPlaybackPosition()
    {
        if (_mediaPlayer is { } player)
        {
            var time = player.Position();
            UpdateLyricsHighlight(time, seeked: false);
            UpdateLyricSweep(time);
            PaintLyricSweep();
        }
    }

    private void ApplySongActionStrings()
    {
        var lang = AppContext.AppLang;
        AutomationProperties.SetName(MusicSongActionsButton, lang.MusicSongActions);
        ToolTipService.SetToolTip(MusicSongActionsButton, lang.MusicSongActions);
        MusicLyricsEmptyTitle.Text = lang.MusicNoLyrics;
        MusicLyricsEmptyHint.Text = lang.MusicLyricEmptyHint;
    }

    private void MusicSongActions_Click(object sender, RoutedEventArgs e) =>
        ShowMusicSongActions(MusicSongActionsButton, null);

    private void MusicHost_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        Windows.Foundation.Point? position = args.TryGetPosition(MusicHost, out var anchor) ? anchor : null;
        args.Handled = ShowMusicSongActions(MusicHost, position);
    }

    private bool ShowMusicSongActions(FrameworkElement anchor, Windows.Foundation.Point? position)
    {
        if (string.IsNullOrEmpty(_musicPath))
        {
            return false;
        }

        var song = new SongActionTarget(
            _musicPath, MusicTitle.Text, MusicArtist.Text, _musicAlbum,
            _mediaPlayer?.Duration() ?? 0, SongLyricTrack.Open(_musicPath));
        var menu = _songActionMenu ??= new MenuFlyout();
        menu.Items.Clear();
        AddSongActions(menu.Items, song, includeLocation: true);
        if (position is { } point)
        {
            menu.ShowAt(anchor, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = point });
        }
        else
        {
            menu.ShowAt(anchor);
        }
        return true;
    }

    private void AddSongActions(IList<MenuFlyoutItemBase> items, SongActionTarget song, bool includeLocation)
    {
        var lang = AppContext.AppLang;
        void Add(string id, string caption, Func<Task> action, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = caption, IsEnabled = enabled };
            AutomationProperties.SetAutomationId(item, id);
            item.Click += (_, _) => RunSongActionAsync(action).FireAndForget(OnException);
            items.Add(item);
        }

        var local = song.LocalSong is not null;
        Add("SongSearchLyrics", lang.MusicLyricSearch, () => SearchOnlineSongAsync(song, MusicLookupKind.Lyrics));
        Add("SongSearchInfo", lang.MusicLookupMetadata, () => SearchOnlineSongAsync(song, MusicLookupKind.Metadata));
        Add("SongRecognize", lang.MusicRecognitionTitle, () => RecognizeSongAsync(song), local);
        Add("SongTranscribeLyrics", lang.LyricTranscriptionTitle,
            () => TranscribeSongLyricsAsync(song, fromPlayback: includeLocation), local && MediaKinds.IsAudio(song.Path));
        Add("SongDownloadLyrics", lang.MusicLyricDownload, () => SearchSongLyricsAsync(song, download: true), local);
        Add("SongRestoreLocal", lang.MusicLookupRestoreLocal, () => RestoreSongLyricSourceAsync(song), local);
        Add("SongImportLyrics", lang.MusicLyricImport, () => ImportSongLyricsAsync(song), local);
        Add("SongEditLyrics", lang.MusicLyricEdit, () => EditSongLyricsAsync(song), local);
        Add("SongEditInfo", lang.TagEditDialogTitle, () => EditSongInfoAsync(song.Path), local);
        Add("SongSyncLyrics", lang.MusicLyricSync, () => SyncSongLyricsAsync(song), local);
        if (includeLocation)
        {
            Add("SongOpenFolder", lang.TagEditOpenLocation, () => FileLauncher.ShellLaunchFileAsync(song.Path).AsTask(), local);
        }
    }

    private void UpdateLibrarySongActions(MenuFlyout menu, LibraryEntry entry)
    {
        var old = menu.Items.OfType<MenuFlyoutSubItem>().FirstOrDefault(item => item.Tag is "song-actions");
        if (old is not null)
        {
            menu.Items.Remove(old);
        }
        if (entry.IsMissing || !MediaKinds.IsAudio(entry.Path))
        {
            return;
        }

        var target = new SongActionTarget(
            entry.Path, entry.Title, entry.Artist, entry.Album, entry.Duration?.TotalSeconds ?? 0,
            SongLyricTrack.Open(entry.Path));
        var songActions = new MenuFlyoutSubItem { Tag = "song-actions", Text = AppContext.AppLang.MusicSongActions };
        AddSongActions(songActions.Items, target, includeLocation: false);
        menu.Items.Add(songActions);
    }

    private async Task RunSongActionAsync(Func<Task> action)
    {
        if (_songDialogActive)
        {
            return;
        }

        _songDialogActive = true;
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn(ex, "Song action failed");
            ShowPlaybackInfoBar(InfoBarSeverity.Error, AppContext.AppLang.MusicLyricSaveFailed, string.Empty);
        }
        finally
        {
            _songDialogActive = false;
        }
    }

    private async Task SearchSongLyricsAsync(SongActionTarget target, bool download)
    {
        var dialog = new LyricSearchDialog { XamlRoot = XamlRoot };
        dialog.Initialize(target.Title, target.Artist, target.Album, target.Duration, target.LocalSong is not null, download);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary
            || dialog.SelectedCandidate is not { } candidate || target.LocalSong is not { } song)
        {
            return;
        }

        var mayReplace = File.Exists(song.Sidecar);
        if (mayReplace && !await ConfirmLyricReplacementAsync(song.Sidecar))
        {
            return;
        }

        await SongLyrics.Value.SaveSidecarAsync(song, candidate.Text, overwrite: mayReplace);
        await NotifyLyricsSavedAsync(target);
    }

    private async Task<bool> ConfirmLyricReplacementAsync(string path)
    {
        var lang = AppContext.AppLang;
        var confirm = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = lang.MusicLyricOverwrite,
            Content = new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            PrimaryButtonText = lang.TagEditSave,
            CloseButtonText = lang.TagEditCancel,
            DefaultButton = ContentDialogButton.Close,
        };
        return await confirm.ShowAsync() == ContentDialogResult.Primary;
    }

    private async Task ImportSongLyricsAsync(SongActionTarget target)
    {
        if (target.LocalSong is not { } song)
        {
            return;
        }

        var picked = await FilePickerHelper.PickSingleFileAsync(picker =>
        {
            picker.FileTypeFilter.Add(".lrc");
            picker.FileTypeFilter.Add(".txt");
        });
        if (picked is null)
        {
            return;
        }

        var text = await File.ReadAllTextAsync(picked.Path, LyricsLoader.DetectEncoding(picked.Path));
        if (LyricsLoader.Parse(text, allowPlain: true).Count == 0)
        {
            ShowPlaybackInfoBar(InfoBarSeverity.Warning, AppContext.AppLang.MusicLyricImportFailed, string.Empty);
            return;
        }

        await SongLyrics.Value.ImportAsync(song, text);
        await NotifyLyricsSavedAsync(target);
    }

    private async Task<LyricSheet> ReadSongLyricsAsync(SongActionTarget target, SongLyricTrack song)
    {
        if (IsCurrentSong(song.Path) && _musicLyricTrack?.Key == song.Key && _musicLyricSheet.Lines.Count > 0)
            return _musicLyricSheet;

        var query = new MusicQuery(target.Title, target.Artist, target.Album, target.Duration) { SelectionKey = song.Key };
        var selected = ParseOnlineLyrics(await AppContext.MusicLookup.ReadSelectionAsync(query, MusicLookupKind.Lyrics));
        if (selected.Lines.Count > 0)
            return selected;

        var sheet = await LyricsLoader.LoadSheetAsync(target.Path, target.Title, target.Artist, target.Album, SongLyrics.Value.PreferredFile(song));
        return sheet.Lines.Count == 0 ? await Task.Run(() => ReadEmbeddedLyrics(song.Path)) : sheet;
    }

    private async Task EditSongLyricsAsync(SongActionTarget target)
    {
        if (target.LocalSong is not { } song)
        {
            return;
        }
        var store = SongLyrics.Value;
        var sheet = await ReadSongLyricsAsync(target, song);
        var origin = sheet.Origin;
        var original = sheet.EmbeddedOrOnlineText
            ?? (origin is null ? string.Empty : await File.ReadAllTextAsync(origin, LyricsLoader.DetectEncoding(origin)));
        var editingImport = string.Equals(origin, store.ImportedFile(song), StringComparison.OrdinalIgnoreCase);
        var editingTranscription = string.Equals(origin, store.TranscriptionFile(song), StringComparison.OrdinalIgnoreCase);
        var destination = editingImport ? store.ImportedFile(song) : editingTranscription ? store.TranscriptionFile(song) : song.Sidecar;
        var isOriginalFile = string.Equals(origin, destination, StringComparison.OrdinalIgnoreCase);
        var mayReplace = File.Exists(destination);
        if (mayReplace && !isOriginalFile && !await ConfirmLyricReplacementAsync(destination))
        {
            return;
        }

        var lang = AppContext.AppLang;
        var identity = new SongIdentityFields();
        identity.Configure(required: false, showAlbumArtist: false, readOnly: true);
        identity.SetValues(target.Title, target.Artist, target.Album);
        var status = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        var editor = new TextBox
        {
            Text = original,
            Header = lang.MusicLyricText,
            AcceptsReturn = true,
            Height = QuickControlPanel.PopupMetric("MpvLyricEditorHeight"),
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetName(editor, lang.MusicLyricText);
        AutomationProperties.SetAutomationId(editor, "SongLyricEditor");
        ScrollViewer.SetVerticalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        var content = NewSongDialogBody();
        content.Children.Add(identity);
        content.Children.Add(status);
        content.Children.Add(editor);

        var dialog = CreateSongDialog(lang.MusicLyricEdit, content);
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (editor.Text == original && isOriginalFile)
                {
                    return;
                }
                var editedText = editor.Text.ReplaceLineEndings("\n");
                if (LyricsLoader.Parse(editedText, allowPlain: true).Count == 0)
                {
                    args.Cancel = true;
                    status.Message = lang.MusicLyricImportFailed;
                    status.IsOpen = true;
                    return;
                }
                if (isOriginalFile
                    && await File.ReadAllTextAsync(destination, LyricsLoader.DetectEncoding(destination)) != original)
                {
                    throw new IOException("The lyric file changed while the editor was open.");
                }

                if (editingTranscription)
                {
                    await store.UseTranscriptionAsync(song, editedText, CancellationToken.None);
                }
                else if (editingImport)
                {
                    await store.ImportAsync(song, editedText);
                }
                else
                {
                    await store.SaveSidecarAsync(song, editedText, overwrite: mayReplace);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn(ex, "Lyrics were not saved");
                args.Cancel = true;
                status.Message = lang.MusicLyricSaveFailed;
                status.IsOpen = true;
            }
            finally
            {
                deferral.Complete();
            }
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await NotifyLyricsSavedAsync(target);
        }
    }

    private async Task NotifyLyricsSavedAsync(SongActionTarget target, string? feedback = null)
    {
        if (target.LocalSong is { } song)
        {
            var query = new MusicQuery(target.Title, target.Artist, target.Album, target.Duration) { SelectionKey = song.Key };
            await AppContext.MusicLookup.SaveSelectionAsync(query, MusicLookupKind.Lyrics, null);
        }
        if (_tornDown)
            return;
        if (IsCurrentSong(target.Path))
        {
            await LoadSongLyricsAsync(target.Path, resetScroll: false);
        }
        ShowPlaybackInfoBar(InfoBarSeverity.Success, feedback ?? AppContext.AppLang.MusicLyricSaved, string.Empty);
    }

    private static StackPanel NewSongDialogBody() => new()
    {
        Width = QuickControlPanel.PopupMetric("MpvSongDialogWidth"),
        Spacing = QuickControlPanel.PopupMetric("MpvSpaceM"),
    };

    private static ControlDescriptor<double> OffsetField(Func<FieldReadResult<double>> read, Action<double> write) =>
        new("lyric-offset", ControlScope.CurrentFile, ControlSource.Composite,
            read, FieldReadResult<double>.Known(0), () => FieldReadResult<double>.Known(0),
            write, false, () => false);

    private ControlDescriptor<double> CreateMusicLyricOffsetField()
    {
        var track = _musicLyricTrack;
        bool IsActive() => track is not null && _musicLyricTrack?.Key == track.Key && IsCurrentSong(track.Path);
        return OffsetField(
            () => IsActive() ? FieldReadResult<double>.Known(_musicLyricOffset)
                : FieldReadResult<double>.Unknown("song unavailable"),
            value =>
            {
                if (IsActive())
                {
                    try
                    {
                        CommitSongLyricOffset(track!, value);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        _logger.Warn(ex, "Lyric offset was not saved");
                        ShowPlaybackInfoBar(InfoBarSeverity.Error, AppContext.AppLang.MusicLyricSaveFailed, string.Empty);
                    }
                }
            });
    }

    private void CommitSongLyricOffset(SongLyricTrack song, double value)
    {
        var offset = SongLyricTiming.Normalize(value);
        SongLyrics.Value.SaveOffset(song, offset);
        if (IsCurrentSong(song.Path) && _musicLyricTrack?.Key == song.Key)
        {
            _musicLyricOffset = offset;
            RefreshLyricAtPlaybackPosition();
        }
    }

    private async Task SyncSongLyricsAsync(SongActionTarget target)
    {
        if (target.LocalSong is not { } song)
        {
            return;
        }

        var lang = AppContext.AppLang;
        var lines = (await ReadSongLyricsAsync(target, song)).Lines;
        var timestamps = lines.Count > 0 && lines[0].HasTiming
            ? lines.Select(line => line.Time.TotalSeconds).ToArray()
            : [];
        var original = SongLyrics.Value.ReadOffset(song);
        var draft = original;
        var status = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(preview, "LyricSyncPreview");
        var body = NewSongDialogBody();
        QuickControlPanel.BuildLyricsOffset(body, OffsetField(
            () => FieldReadResult<double>.Known(draft),
            value =>
            {
                draft = SongLyricTiming.Normalize(value);
                RefreshPreview();
            }));
        body.Children.Add(status);
        body.Children.Add(preview);

        void RefreshPreview()
        {
            if (timestamps.Length == 0)
            {
                preview.Text = lines.Count == 0 ? lang.MusicNoLyrics : lang.MusicLyricSearchUntimed;
                return;
            }

            var position = IsCurrentSong(target.Path) ? _mediaPlayer?.Position() ?? 0 : 0;
            var row = LyricIndex.FindLastAtOrBefore(timestamps, SongLyricTiming.LyricTime(position, draft));
            var current = row >= 0 ? lines[row].Text : "—";
            var next = row + 1 < lines.Count ? lines[row + 1].Text : "—";
            preview.Text = $"{lang.MusicLyricCurrent}  {current}\n{lang.MusicLyricNext}  {next}";
        }

        var dialog = CreateSongDialog(lang.MusicLyricSync, body);
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (draft == original)
            {
                return;
            }
            try
            {
                CommitSongLyricOffset(song, draft);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn(ex, "Lyric offset was not saved");
                args.Cancel = true;
                status.Message = lang.MusicLyricSaveFailed;
                status.IsOpen = true;
            }
        };
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(200);
        timer.Tick += (_, _) => RefreshPreview();
        RefreshPreview();
        timer.Start();
        try
        {
            await dialog.ShowAsync();
        }
        finally
        {
            timer.Stop();
        }
    }

    private ContentDialog CreateSongDialog(string title, UIElement body) => new()
    {
        Title = title,
        Content = new ScrollViewer { Content = body },
        XamlRoot = XamlRoot,
        PrimaryButtonText = AppContext.AppLang.TagEditSave,
        CloseButtonText = AppContext.AppLang.TagEditCancel,
        DefaultButton = ContentDialogButton.Primary,
    };
}
