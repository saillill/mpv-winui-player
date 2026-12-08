using Microsoft.UI.Xaml.Controls;
using mpv_winui.Platform.FileSystem;
using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    private async Task PlayResolvedWebAsync(Uri url, WebMediaInfo info, WebMediaFormat? video,
        WebMediaFormat? audio, WebMediaSubtitle? subtitle)
    {
        var lang = AppContext.AppLang;
        var player = _mediaPlayer;
        if (_tornDown || player is null)
            return;
        if (player.GetPropertyString("options/ytdl") == "no")
        {
            ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.WebMediaPlaybackFailed, lang.SchemaDesc_Mpv_ytdl);
            return;
        }

        var source = "ytdl://" + url.AbsoluteUri;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(65));
            var loaded = await AppContext.Components.UseWebResolverAsync(async executable =>
            {
                var options = WebMediaResolver.PlaybackOptions(executable, info, video, audio, subtitle,
                    CurrentWebResolverPath(player.GetPropertyString("options/script-opts")));
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var started = false;

                bool IsRequestedItem() =>
                    string.Equals(player.GetPropertyString("path"), source, StringComparison.Ordinal);

                void OnStarted()
                {
                    if (IsRequestedItem())
                        started = true;
                    else if (started)
                        completion.TrySetCanceled();
                }

                void OnLoaded()
                {
                    if (IsRequestedItem())
                        completion.TrySetResult(true);
                }

                void OnFailed(mpv_winrt.FileFailedEventArgs _)
                {
                    if (started || IsRequestedItem())
                        completion.TrySetResult(false);
                }

                player.FileStarted += OnStarted;
                player.FileLoaded += OnLoaded;
                player.FileFailed += OnFailed;
                try
                {
                    if (_tornDown)
                        return false;
                    ShowVideoForNextOpen();
                    return await WebMediaResolver.RunPlaybackAsync(AppData.Current.ResolveLocalData("web-resolver-work"),
                        async () =>
                        {
                            await player.CommandArgsAsync(["osd-auto", "loadfile", source, "replace+play", "-1", options]);
                            return await completion.Task.WaitAsync(deadline.Token);
                        });
                }
                finally
                {
                    player.FileStarted -= OnStarted;
                    player.FileLoaded -= OnLoaded;
                    player.FileFailed -= OnFailed;
                }
            }, deadline.Token);
            if (!loaded && !_tornDown)
                ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.WebMediaPlaybackFailed, string.Empty);
        }
        catch (OperationCanceledException) when (_tornDown || player.GetPropertyString("path") != source) { }
        catch (Exception)
        {
            if (!_tornDown)
                ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.WebMediaPlaybackFailed, string.Empty);
        }
    }

    private static string? CurrentWebResolverPath(string options)
    {
        if (string.IsNullOrWhiteSpace(options))
            return null;

        // libmpv exposes key/value options as an object string.
        try
        {
            using var parsed = JsonDocument.Parse(options);
            if (parsed.RootElement.ValueKind == JsonValueKind.Object &&
                parsed.RootElement.TryGetProperty("ytdl_hook-ytdl_path", out var value) &&
                value.ValueKind == JsonValueKind.String)
                return value.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
