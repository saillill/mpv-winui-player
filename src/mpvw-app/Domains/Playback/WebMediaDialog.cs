using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Components;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

internal sealed partial class WebMediaDialog : ContentDialog
{
    private readonly TextBox _url = new();
    private readonly HyperlinkButton _resolve = new() { Visibility = Visibility.Collapsed };
    private readonly Button _cancel = new() { Visibility = Visibility.Collapsed };
    private readonly HyperlinkButton _components = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Visibility = Visibility.Collapsed };
    private readonly InfoBar _status = new() { IsClosable = false };
    private readonly TextBlock _title = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _video = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _audio = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _subtitle = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel _choices = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? _request;
    private bool _closed;
    private int _revision;

    internal WebMediaDialog()
    {
        var lang = AppContext.AppLang;
        Title = lang.OpenUrl;
        CloseButtonText = lang.Cancel;
        DefaultButton = ContentDialogButton.Primary;
        _url.Header = lang.WebMediaAddress;
        _url.PlaceholderText = lang.WebMediaAddressPlaceholder;
        _resolve.Content = lang.WebMediaResolve;
        _cancel.Content = lang.Stop;
        _components.Content = lang.SectionComponents;
        _video.Header = lang.WebMediaQuality;
        _audio.Header = lang.WebMediaAudio;
        _subtitle.Header = lang.WebMediaSubtitles;
        foreach (var (element, id) in new (UIElement Element, string Id)[]
        {
            (_url, "WebMediaUrl"), (_resolve, "WebMediaResolve"), (_cancel, "WebMediaCancel"),
            (_components, "WebMediaComponents"), (_video, "WebMediaQuality"), (_audio, "WebMediaAudio"),
            (_subtitle, "WebMediaSubtitles"), (_title, "WebMediaTitle"), (_progress, "WebMediaProgress"),
        })
            AutomationProperties.SetAutomationId(element, id);
        AutomationProperties.SetName(_progress, lang.WebMediaResolving);

        _url.TextChanged += (_, _) =>
        {
            _revision++;
            _request?.Cancel();
            ClearResult();
        };
        _resolve.Click += async (_, _) => await ResolveAsync();
        _cancel.Click += (_, _) => _request?.Cancel();
        _components.Click += (_, _) =>
        {
            OpenComponentsRequested = true;
            Hide();
        };
        _video.SelectionChanged += (_, _) => RefreshAudioChoice();
        Opened += (_, _) => _url.Focus(FocusState.Programmatic);
        Closed += (_, _) =>
        {
            _closed = true;
            _request?.Cancel();
        };

        _actions.Children.Add(_resolve);
        _actions.Children.Add(_cancel);
        _actions.Children.Add(_components);
        _choices.Children.Add(_title);
        _choices.Children.Add(_video);
        _choices.Children.Add(_audio);
        _choices.Children.Add(_subtitle);
        var body = new StackPanel { Spacing = 8, MaxWidth = 460 };
        body.Children.Add(_url);
        body.Children.Add(_actions);
        body.Children.Add(_progress);
        body.Children.Add(_status);
        body.Children.Add(_choices);
        Content = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled, Content = body };
        RefreshActions();
    }

    internal string DirectAddress => _url.Text.Trim();
    internal bool OpenComponentsRequested { get; private set; }
    internal Uri? ResolvedUrl { get; private set; }
    internal WebMediaInfo? Result { get; private set; }
    internal WebMediaFormat? Video => Choice<WebMediaFormat>(_video);
    internal WebMediaFormat? Audio => _audio.IsEnabled ? Choice<WebMediaFormat>(_audio) : null;
    internal WebMediaSubtitle? Subtitle => Choice<WebMediaSubtitle>(_subtitle);

    private static T? Choice<T>(ComboBox picker) where T : class =>
        (picker.SelectedItem as ComboBoxItem)?.Tag as T;

    private void RefreshActions()
    {
        var lang = AppContext.AppLang;
        var busy = _request is not null;
        _resolve.Visibility = !busy && WebMediaResolver.TryPageUrl(DirectAddress, out _)
            ? Visibility.Visible : Visibility.Collapsed;
        _cancel.Visibility = _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _actions.Visibility = busy || _resolve.Visibility == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
        PrimaryButtonText = Result is null ? lang.Open : lang.Play;
        SecondaryButtonText = Result is null ? string.Empty : lang.WebMediaOpenDirect;
        IsPrimaryButtonEnabled = !busy && DirectAddress.Length != 0;
        IsSecondaryButtonEnabled = !busy && Result is not null;
    }

    private async Task<bool> CheckComponentAsync(CancellationToken token)
    {
        var lang = AppContext.AppLang;
        string? unavailable = null;
        try
        {
            var row = await AppContext.Components.GetWebResolverComponentAsync().WaitAsync(token);
            if (row is not null)
            {
                unavailable = AppContext.Components.UnavailableReason(row.Definition);
                if (unavailable is null && row.Inspection.Status == ComponentInstallStatus.Installed)
                    return true;
            }
        }
        catch (Exception) { }

        if (token.IsCancellationRequested)
            return false;
        ShowStatus(unavailable ?? lang.WebMediaNeedsComponent, InfoBarSeverity.Warning);
        _components.Visibility = Visibility.Visible;
        return false;
    }

    private async Task ResolveAsync()
    {
        if (_closed || _request is not null)
            return;
        var lang = AppContext.AppLang;
        if (!WebMediaResolver.TryPageUrl(DirectAddress, out var url) || url is null)
        {
            ShowStatus(lang.WebMediaInvalidAddress, InfoBarSeverity.Warning);
            return;
        }

        ClearResult();
        using var request = new CancellationTokenSource();
        _request = request;
        var revision = _revision;
        RefreshActions();
        ShowStatus(lang.WebMediaResolving, InfoBarSeverity.Informational);
        try
        {
            if (!await CheckComponentAsync(request.Token))
            {
                request.Token.ThrowIfCancellationRequested();
                return;
            }

            var result = await AppContext.Components.UseWebResolverAsync(
                executable => WebMediaResolver.ProbeAsync(executable, url,
                    AppData.Current.ResolveLocalData("web-resolver-work"), request.Token), request.Token);
            if (_closed || revision != _revision)
                return;
            request.Token.ThrowIfCancellationRequested();
            if (result.Formats.Count == 0)
            {
                ShowStatus(lang.WebMediaNoStreams, InfoBarSeverity.Warning);
                return;
            }

            ResolvedUrl = url;
            Result = result;
            ShowChoices(result, url);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (!_closed && revision == _revision)
                ShowStatus(lang.WebMediaCancelled, InfoBarSeverity.Informational);
        }
        catch (Exception)
        {
            if (!_closed && revision == _revision)
            {
                if (!await CheckComponentAsync(request.Token) || _closed || revision != _revision)
                    return;
                var host = url.IdnHost;
                var videoPlatform = host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase) ||
                    host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase);
                ShowStatus(videoPlatform ? lang.WebMediaYouTubeFailed : lang.WebMediaFailed, InfoBarSeverity.Error);
            }
        }
        finally
        {
            _request = null;
            if (!_closed)
                RefreshActions();
        }
    }

    private void ClearResult()
    {
        Result = null;
        ResolvedUrl = null;
        _choices.Visibility = Visibility.Collapsed;
        _components.Visibility = Visibility.Collapsed;
        _status.IsOpen = false;
        RefreshActions();
    }

    private void ShowChoices(WebMediaInfo result, Uri url)
    {
        var lang = AppContext.AppLang;
        _title.Text = string.IsNullOrWhiteSpace(result.Title) ? url.IdnHost : result.Title;
        FillChoices(_video, lang.WebMediaAutomatic,
            result.Formats.Where(format => format.HasVideo)
                .OrderByDescending(format => format.Height).ThenByDescending(format => format.Fps)
                .Select(format => (FormatLabel(format), (object)format)));
        FillChoices(_audio, lang.WebMediaAutomatic,
            result.Formats.Where(format => format.HasAudio && !format.HasVideo)
                .OrderBy(format => format.Language, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(format => format.Bitrate)
                .Select(format => (FormatLabel(format), (object)format)));
        FillChoices(_subtitle, lang.WebMediaNoSubtitles, result.Subtitles.Select(subtitle =>
        {
            var name = string.IsNullOrWhiteSpace(subtitle.Name) ? subtitle.Code : $"{subtitle.Name} · {subtitle.Code}";
            var label = subtitle.Automatic ? string.Format(CultureInfo.CurrentCulture, lang.WebMediaAutoSubtitle, name) : name;
            return (label, (object)subtitle);
        }));
        _status.IsOpen = false;
        _choices.Visibility = Visibility.Visible;
        RefreshAudioChoice();
    }

    private void RefreshAudioChoice()
    {
        var combined = Video is { HasAudio: true };
        _audio.IsEnabled = !combined && _audio.Items.Count > 1;
        if (combined)
            _audio.SelectedIndex = 0;
        _audio.Visibility = combined || _audio.Items.Count <= 1 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void FillChoices(ComboBox picker, string defaultLabel, IEnumerable<(string Label, object Value)> choices)
    {
        picker.Items.Clear();
        picker.Items.Add(new ComboBoxItem { Content = defaultLabel });
        foreach (var (label, value) in choices)
            picker.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        picker.SelectedIndex = 0;
        picker.Visibility = picker.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string FormatLabel(WebMediaFormat format)
    {
        var parts = new List<string>();
        if (format.Height is int height)
            parts.Add($"{height}p");
        if (format.Fps is double fps)
            parts.Add($"{fps:0.##} fps");
        if (format.Bitrate is double bitrate)
            parts.Add($"{bitrate:0} kb/s");
        if (!string.IsNullOrWhiteSpace(format.Language))
            parts.Add(format.Language);
        if (!string.IsNullOrWhiteSpace(format.Note))
            parts.Add(format.Note);
        parts.Add(format.Id);
        return string.Join(" · ", parts);
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        _status.Message = message;
        _status.Severity = severity;
        _status.IsOpen = true;
    }
}
