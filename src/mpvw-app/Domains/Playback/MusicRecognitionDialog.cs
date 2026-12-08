using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Online;
using mpv_winui.Platform.AppModel;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

internal sealed partial class MusicRecognitionDialog : ContentDialog
{
    private readonly string _path;
    private readonly Button _run = new();
    private readonly Button _cancel = new() { Visibility = Visibility.Collapsed };
    private readonly InfoBar _status = new() { IsClosable = false };
    private readonly ListView _results = new() { MaxHeight = 220, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? _request;
    private bool _closed;

    internal MusicRecognitionDialog(string path, string title, string artist, string album)
    {
        _path = path;
        var lang = AppContext.AppLang;
        Title = lang.MusicRecognitionTitle;
        PrimaryButtonText = lang.MusicLookupUse;
        SecondaryButtonText = lang.MusicRecognitionFindLyrics;
        CloseButtonText = lang.Cancel;
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = false;
        DefaultButton = ContentDialogButton.Close;

        var fields = new SongIdentityFields();
        fields.Configure(required: false, showAlbumArtist: false, readOnly: true);
        fields.SetValues(title, artist, album);
        _run.Content = lang.MusicRecognitionStart;
        _cancel.Content = lang.Cancel;
        AutomationProperties.SetName(_results, lang.MusicRecognitionCandidates);
        AutomationProperties.SetAutomationId(_results, "MusicRecognitionCandidates");
        AutomationProperties.SetAutomationId(_run, "MusicRecognitionStart");
        AutomationProperties.SetAutomationId(_cancel, "MusicRecognitionCancel");
        _run.Click += async (_, _) => await RecognizeAsync();
        _cancel.Click += (_, _) => _request?.Cancel();
        _results.SelectionChanged += (_, _) =>
            IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = Selected is not null;
        Closed += (_, _) =>
        {
            _closed = true;
            _request?.Cancel();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_run);
        actions.Children.Add(_cancel);
        var body = new StackPanel { Spacing = 12, MaxWidth = 480 };
        body.Children.Add(fields);
        body.Children.Add(new TextBlock { Text = lang.MusicRecognitionDescription, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(actions);
        body.Children.Add(_status);
        body.Children.Add(_results);
        Content = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled, Content = body };

        if (!MusicRecognitionService.IsToolAvailable(AppContext.AppSetting.MusicFingerprintTool))
            ShowStatus(lang.MusicRecognitionToolMissing, InfoBarSeverity.Warning);
    }

    internal MusicRecognitionCandidate? Selected => (_results.SelectedItem as ListViewItem)?.Tag as MusicRecognitionCandidate;

    private async Task RecognizeAsync()
    {
        if (_request is not null)
            return;
        var lang = AppContext.AppLang;
        using var request = new CancellationTokenSource();
        _request = request;
        _results.Items.Clear();
        _results.Visibility = Visibility.Collapsed;
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = false;
        _run.IsEnabled = false;
        _cancel.Visibility = Visibility.Visible;
        ShowStatus(lang.MusicRecognitionSearching, InfoBarSeverity.Informational);
        try
        {
            var appKey = MusicServiceCredentials.ReadAcoustIdAppKey();
            var userKey = MusicServiceCredentials.ReadAcoustIdUserKey();
            var result = await AppContext.MusicRecognition.RecognizeAsync(
                AppContext.AppSetting.MusicFingerprintTool, _path, appKey, userKey, request.Token);
            if (_closed || request.IsCancellationRequested)
                return;

            foreach (var item in result.Candidates)
            {
                var candidate = item.Match;
                var caption = string.Join(" · ", new[] { candidate.Title, candidate.Artist, candidate.Album,
                    item.Score.ToString("P0", CultureInfo.CurrentCulture) }.Where(s => !string.IsNullOrWhiteSpace(s)));
                var label = new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap };
                var row = new ListViewItem { Content = label, Tag = item, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(row, caption);
                _results.Items.Add(row);
            }
            _results.Visibility = _results.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            var (message, severity) = result.Status switch
            {
                MusicRecognitionStatus.Found => (lang.MusicRecognitionPick, InfoBarSeverity.Informational),
                MusicRecognitionStatus.NoMatch => (lang.MusicRecognitionNoMatch, InfoBarSeverity.Informational),
                MusicRecognitionStatus.ToolMissing => (lang.MusicRecognitionToolMissing, InfoBarSeverity.Warning),
                MusicRecognitionStatus.ToolFailed => (lang.MusicRecognitionToolFailed, InfoBarSeverity.Error),
                MusicRecognitionStatus.InputUnavailable => (lang.MusicRecognitionInputUnavailable, InfoBarSeverity.Warning),
                MusicRecognitionStatus.KeyRequired => (lang.MusicRecognitionKeyRequired, InfoBarSeverity.Warning),
                MusicRecognitionStatus.KeyRejected => (lang.MusicRecognitionKeyRejected, InfoBarSeverity.Warning),
                MusicRecognitionStatus.UserKeyRequired => (lang.MusicRecognitionUserKeyRequired, InfoBarSeverity.Warning),
                MusicRecognitionStatus.RateLimited => (lang.MusicLookupRateLimited, InfoBarSeverity.Warning),
                MusicRecognitionStatus.InvalidResponse => (lang.MusicRecognitionInvalidResponse, InfoBarSeverity.Error),
                _ => (lang.MusicRecognitionOffline, InfoBarSeverity.Warning),
            };
            ShowStatus(message, severity);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (!_closed)
                ShowStatus(lang.MusicLookupCancelled, InfoBarSeverity.Informational);
        }
        catch (Win32Exception)
        {
            if (!_closed)
                ShowStatus(lang.MusicRecognitionKeyRequired, InfoBarSeverity.Warning);
        }
        finally
        {
            _request = null;
            if (!_closed)
            {
                _run.IsEnabled = true;
                _cancel.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void ShowStatus(string text, InfoBarSeverity severity)
    {
        _status.Message = text;
        _status.Severity = severity;
        _status.IsOpen = true;
    }
}
