using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Online;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage.Streams;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    private CancellationTokenSource? _onlineLyricRequest;
    private CancellationTokenSource? _onlineCoverRequest;
    private MusicQuery _musicOnlineQuery = new("", "", "", 0);

    private MusicQuery CurrentMusicQuery()
    {
        var duration = _mediaPlayer?.Duration() ?? 0;
        return _musicOnlineQuery with { DurationSeconds = duration };
    }

    private static string[] OnlineSources(MusicLookupKind kind) =>
        (kind == MusicLookupKind.Lyrics ? AppContext.AppSetting.MusicLyricsSources : AppContext.AppSetting.MusicMetadataSources)
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private void CancelAutomaticMusicLookup()
    {
        _onlineLyricRequest?.Cancel();
        _onlineCoverRequest?.Cancel();
    }

    private void MusicLookup_FileLoaded()
    {
        var path = _mediaPlayer?.GetCurrentPath();
        if (string.IsNullOrEmpty(path) || !MediaKinds.IsAudio(path))
            return;

        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_tornDown && IsCurrentSong(path))
            {
                ApplyMusicMetadata();
                LoadSongLyricsAsync(path, resetScroll: false).FireAndForget(OnException);
            }
        });
    }

    private void RefreshOnlineSong()
    {
        CancelAutomaticMusicLookup();
        if (!_tornDown && _musicPath is { Length: > 0 } path && _musicPageIsAudio)
        {
            UpdateArtwork();
            LoadSongLyricsAsync(path, resetScroll: false).FireAndForget(OnException);
        }
    }

    private static string? ReadEmbeddedLyricText(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            return file.Tag.Lyrics;
        }
        catch (Exception)
        {
            // A file unsupported by TagLib can still use sidecar or online lyrics.
            return null;
        }
    }

    private static LyricSheet ReadEmbeddedLyrics(string path)
    {
        var raw = ReadEmbeddedLyricText(path);
        if (string.IsNullOrWhiteSpace(raw))
            return LyricSheet.Empty;

        var lines = LyricsLoader.Parse(raw, allowPlain: true);
        return new LyricSheet(lines, LyricSourceKind.EmbeddedTag, null, lines.Any(line => line.Words.Count > 0), raw);
    }

    private static async Task<(MusicMatch? Match, bool Offline)> FindOnlineMatchAsync(
        MusicQuery query, MusicLookupKind kind, CancellationToken token)
    {
        if (!AppContext.AppSetting.MusicAutoLookup || string.IsNullOrWhiteSpace(query.Title)
            || string.IsNullOrWhiteSpace(query.Artist) || !double.IsFinite(query.DurationSeconds)
            || query.DurationSeconds <= 0)
            return (null, false);

        // Query providers in priority order. A lower source need not receive the
        // track tags if the first source supplied a verified recording.
        var offline = false;
        foreach (var source in OnlineSources(kind))
        {
            var result = await AppContext.MusicLookup.SearchAsync(query, kind, new[] { source }, cancellationToken: token);
            offline |= result.Sources.Any(entry => entry.Status is MusicSourceStatus.Offline or MusicSourceStatus.RateLimited);
            var candidates = kind == MusicLookupKind.Lyrics
                ? result.Candidates.Where(candidate => !string.IsNullOrWhiteSpace(candidate.LyricsText))
                : result.Candidates;
            var match = kind == MusicLookupKind.Lyrics
                ? MusicMatcher.SelectAutomatic(query, candidates)
                : MusicMatcher.SelectAutomaticCover(query, candidates);
            if (match is not null && (kind == MusicLookupKind.Lyrics || match.CoverUrl is not null))
                return (match, false);
        }
        return (null, offline);
    }

    private async void StartOnlineLyrics(string path, int revision, MusicQuery query)
    {
        _onlineLyricRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _onlineLyricRequest = request;
        try
        {
            var canSearch = AppContext.AppSetting.MusicAutoLookup && !string.IsNullOrWhiteSpace(query.Artist)
                && !string.IsNullOrWhiteSpace(query.Title) && query.DurationSeconds > 0;
            if (!canSearch)
                return;
            MusicLyricsEmptyHint.Text = AppContext.AppLang.MusicLookupLyricsSearching;
            var (match, offline) = await FindOnlineMatchAsync(query, MusicLookupKind.Lyrics, request.Token);
            if (request.IsCancellationRequested || _tornDown || revision != _lyricRevision || !IsCurrentSong(path))
                return;

            MusicLyricsEmptyHint.Text = offline ? AppContext.AppLang.MusicLyricSearchOffline : AppContext.AppLang.MusicLookupNoSafeMatch;
            var sheet = ParseOnlineLyrics(match);
            var lines = sheet.Lines;
            if (lines.Count == 0)
                return;
            _musicLyricSheet = sheet;
            _lyrics = lines;
            ApplyLyrics(lines);
            RefreshLyricAtPlaybackPosition();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Online lyrics could not be loaded");
        }
        finally
        {
            if (ReferenceEquals(_onlineLyricRequest, request))
                _onlineLyricRequest = null;
        }
    }

    private static LyricSheet ParseOnlineLyrics(MusicMatch? match)
    {
        if (string.IsNullOrWhiteSpace(match?.LyricsText))
            return LyricSheet.Empty;
        var lines = LyricsLoader.Parse(match.LyricsText, allowPlain: true);
        return new LyricSheet(lines, LyricSourceKind.Online, null, lines.Any(line => line.Words.Count > 0), match.LyricsText);
    }

    private async Task<IRandomAccessStream?> ResolveSongArtworkAsync(string path, int revision, IRandomAccessStream? embedded)
    {
        _onlineCoverRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _onlineCoverRequest = request;
        var token = request.Token;
        try
        {
            var query = CurrentMusicQuery();
            var identity = await Task.Run(() => SongLyricTrack.Open(path), token);
            if (identity is null || revision != _artworkSwap)
                return embedded;

            query = query with { SelectionKey = identity.Key };
            var selected = await AppContext.MusicLookup.ReadSelectionAsync(query, MusicLookupKind.Metadata, token);
            token.ThrowIfCancellationRequested();
            if (revision != _artworkSwap)
                return embedded;

            if (selected is not null)
            {
                MusicTitle.Text = NonEmpty(selected.Title) ?? query.Title;
                MusicArtist.Text = NonEmpty(selected.Artist) ?? query.Artist;
                _musicAlbum = NonEmpty(selected.Album) ?? query.Album;
                RefreshAudioMiniHeader();
                var chosenCover = await AppContext.MusicLookup.GetCachedCoverAsync(selected, token);
                if (chosenCover is not null)
                {
                    embedded?.Dispose();
                    return new MemoryStream(chosenCover).AsRandomAccessStream();
                }
            }
            if (embedded is not null)
                return embedded;

            var bytes = await ReadLocalCoverAsync(identity.Path, token);
            if (bytes is null)
            {
                var match = selected;
                if (match is null)
                    (match, _) = await FindOnlineMatchAsync(query, MusicLookupKind.Metadata, token);
                if (match is not null && AppContext.AppSetting.MusicAutoLookup)
                    bytes = await AppContext.MusicLookup.GetCoverAsync(match, token);
            }
            token.ThrowIfCancellationRequested();
            return bytes is null || revision != _artworkSwap ? null : new MemoryStream(bytes).AsRandomAccessStream();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return embedded;
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Music artwork lookup failed");
            return embedded;
        }
        finally
        {
            if (ReferenceEquals(_onlineCoverRequest, request))
                _onlineCoverRequest = null;
        }
    }

    private static async Task<byte[]?> ReadLocalCoverAsync(string path, CancellationToken token)
    {
        var folder = Path.GetDirectoryName(path);
        if (folder is null)
            return null;

        foreach (var name in new[] { Path.GetFileNameWithoutExtension(path), "cover", "folder", "front" })
        foreach (var extension in new[] { ".jpg", ".png", ".jpeg" })
        {
            try
            {
                var candidate = new FileInfo(Path.Combine(folder, name + extension));
                if (candidate.Exists && candidate.Length is > 0 and <= 12 * 1024 * 1024)
                    return await File.ReadAllBytesAsync(candidate.FullName, token);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    private async Task SearchOnlineSongAsync(SongActionTarget target, MusicLookupKind kind)
    {
        var lang = AppContext.AppLang;
        var query = new MusicQuery(target.Title, target.Artist, target.Album, target.Duration)
        {
            SelectionKey = target.LocalSong?.Key,
        };
        var dialog = new MusicLookupDialog(query, kind) { XamlRoot = XamlRoot };
        var outcome = await dialog.ShowAsync();
        if (outcome == ContentDialogResult.None || dialog.SelectedMatch is not { } match
            || target.LocalSong is not { } song)
            return;

        if (SongLyricTrack.Open(song.Path)?.Key != song.Key)
        {
            ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.MusicLookupSongChanged, string.Empty);
            return;
        }

        if (outcome == ContentDialogResult.Primary)
        {
            await AppContext.MusicLookup.SaveSelectionAsync(query, kind, match);
            if (IsCurrentSong(song.Path))
                RefreshOnlineSong();
            ShowPlaybackInfoBar(InfoBarSeverity.Success, lang.MusicLookupSelected, string.Empty);
            return;
        }

        if (kind == MusicLookupKind.Lyrics)
        {
            var mayReplace = File.Exists(song.Sidecar);
            if (mayReplace && !await ConfirmLyricReplacementAsync(song.Sidecar))
                return;
            await SongLyrics.Value.SaveSidecarAsync(song, match.LyricsText!, overwrite: mayReplace);
            await NotifyLyricsSavedAsync(target);
            return;
        }

        var edit = new SongTagEdit
        {
            Path = song.Path,
            Title = dialog.SaveTags ? NonEmpty(match.Title) : null,
            Artist = dialog.SaveTags ? NonEmpty(match.Artist) : null,
            Album = dialog.SaveTags ? NonEmpty(match.Album) : null,
            Year = dialog.SaveTags ? match.Year : null,
            Genre = dialog.SaveTags ? NonEmpty(match.Genre) : null,
            Track = dialog.SaveTags ? match.TrackNumber : null,
        };
        var failure = await ApplyTagEditAsync(edit, dialog.SaveCover ? dialog.SelectedCover : null);
        if (failure is not null)
        {
            ShowPlaybackInfoBar(InfoBarSeverity.Error, failure, string.Empty);
            return;
        }
        ShowPlaybackInfoBar(InfoBarSeverity.Success, lang.TagEditSaved, string.Empty);
    }

    private async Task RecognizeSongAsync(SongActionTarget target)
    {
        if (target.LocalSong is not { } song)
            return;

        var dialog = new MusicRecognitionDialog(song.Path, target.Title, target.Artist, target.Album) { XamlRoot = XamlRoot };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || dialog.Selected is not { } selected)
            return;
        if (SongLyricTrack.Open(song.Path)?.Key != song.Key)
        {
            ShowPlaybackInfoBar(InfoBarSeverity.Warning, AppContext.AppLang.MusicLookupSongChanged, string.Empty);
            return;
        }

        var match = selected.Match;
        var recognized = target with { Title = match.Title, Artist = match.Artist, Album = match.Album };
        if (result == ContentDialogResult.Secondary)
        {
            await SearchOnlineSongAsync(recognized, MusicLookupKind.Lyrics);
            return;
        }

        var query = new MusicQuery(recognized.Title, recognized.Artist, recognized.Album, recognized.Duration)
        {
            SelectionKey = song.Key,
        };
        await AppContext.MusicLookup.SaveSelectionAsync(query, MusicLookupKind.Metadata, match);
        if (IsCurrentSong(song.Path))
            RefreshOnlineSong();
        ShowPlaybackInfoBar(InfoBarSeverity.Success, AppContext.AppLang.MusicLookupSelected, string.Empty);
    }

    private async Task ResetOnlineSongAsync(SongActionTarget target)
    {
        if (target.LocalSong is not { } song)
            return;
        var query = new MusicQuery(target.Title, target.Artist, target.Album, target.Duration) { SelectionKey = song.Key };
        await AppContext.MusicLookup.SaveSelectionAsync(query, MusicLookupKind.Lyrics, null);
        await AppContext.MusicLookup.SaveSelectionAsync(query, MusicLookupKind.Metadata, null);
        if (IsCurrentSong(song.Path))
        {
            ApplyMusicMetadata();
            await LoadSongLyricsAsync(song.Path, resetScroll: false);
        }
    }

    private static async Task TransferOnlineSongChoicesAsync(SongLyricTrack previous, SongLyricTrack current)
    {
        if (previous.Key == current.Key)
            return;

        var previousQuery = new MusicQuery("", "", "", 0) { SelectionKey = previous.Key };
        var currentQuery = previousQuery with { SelectionKey = current.Key };
        foreach (var kind in new[] { MusicLookupKind.Lyrics, MusicLookupKind.Metadata })
        {
            var selected = await AppContext.MusicLookup.ReadSelectionAsync(previousQuery, kind);
            if (selected is not null && await AppContext.MusicLookup.ReadSelectionAsync(currentQuery, kind) is null)
            {
                await AppContext.MusicLookup.SaveSelectionAsync(currentQuery, kind, selected);
                await AppContext.MusicLookup.SaveSelectionAsync(previousQuery, kind, null);
            }
        }
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
