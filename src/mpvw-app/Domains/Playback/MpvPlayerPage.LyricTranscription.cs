using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Settings;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    private CancellationTokenSource? _lyricTranscriptionLifetime;
    private bool _lyricTranscriptionFromPlayback;

    private void CancelLyricTranscription(bool playbackOnly = true)
    {
        if (!playbackOnly || _lyricTranscriptionFromPlayback)
            _lyricTranscriptionLifetime?.Cancel();
    }

    private async Task RestoreSongLyricSourceAsync(SongActionTarget target)
    {
        if (target.LocalSong is { } song)
            SongLyrics.Value.RestorePreTranscriptionSource(song);
        await ResetOnlineSongAsync(target);
    }

    private async Task TranscribeSongLyricsAsync(SongActionTarget target, bool fromPlayback)
    {
        if (target.LocalSong is not { } song)
            return;

        var lang = AppContext.AppLang;
        using var lifetime = new CancellationTokenSource();
        _lyricTranscriptionLifetime = lifetime;
        _lyricTranscriptionFromPlayback = fromPlayback;
        bool IsValidTrack() => !_tornDown && !lifetime.IsCancellationRequested
            && (!fromPlayback || (_playbackActive && IsCurrentSong(song.Path)))
            && song.IsUnchanged();

        try
        {
            if (!IsValidTrack() || LyricTranscriptionService.LocalAudioFormat(song.Path) is null)
            {
                ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.LyricTranscriptionUnavailableFile, string.Empty);
                return;
            }

            var dialog = new LyricTranscriptionDialog(song.Path, target.Title, target.Artist, target.Album,
                IsValidTrack, lifetime.Token) { XamlRoot = XamlRoot };
            var result = await dialog.ShowAsync();
            if (dialog.OpenComponentsRequested && !_tornDown)
            {
                ShowSettingsWindow();
                SettingsWindow.Instance?.ShowComponentCenter();
                return;
            }
            if (result == ContentDialogResult.None || dialog.Lyrics is not { } lyrics)
                return;

            if (!IsValidTrack())
            {
                if (!_tornDown)
                    ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.LyricTranscriptionTrackChanged, string.Empty);
                return;
            }

            if (result == ContentDialogResult.Primary)
            {
                await SongLyrics.Value.UseTranscriptionAsync(song, lyrics, lifetime.Token);
                await NotifyLyricsSavedAsync(target, lang.LyricTranscriptionUsed);
            }
            else if (result == ContentDialogResult.Secondary)
            {
                var sidecar = new FileInfo(song.Sidecar);
                var existingSidecar = sidecar.Exists ? sidecar : null;
                if (existingSidecar is not null && !await ConfirmLyricReplacementAsync(song.Sidecar))
                    return;
                if (!IsValidTrack())
                {
                    if (!_tornDown)
                        ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.LyricTranscriptionTrackChanged, string.Empty);
                    return;
                }

                await SongLyrics.Value.SaveTranscriptionSidecarAsync(song, lyrics, existingSidecar, lifetime.Token);
                await NotifyLyricsSavedAsync(target);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            _lyricTranscriptionLifetime = null;
        }
    }
}
