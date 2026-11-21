using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.Media;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

public sealed partial class LyricSearchDialog : ContentDialog
{
    private CancellationTokenSource? _request;
    private double _duration;
    private bool _canDownload;

    public LyricSearchDialog()
    {
        InitializeComponent();
        Closed += (_, _) => _request?.Cancel();
    }

    internal void Initialize(string title, string artist, string album, double duration, bool canDownload, bool download)
    {
        var lang = AppContext.AppLang;
        Title = download ? lang.MusicLyricDownload : lang.MusicLyricSearch;
        PrimaryButtonText = canDownload ? lang.MusicLyricDownload : string.Empty;
        CloseButtonText = lang.TagEditCancel;
        IsPrimaryButtonEnabled = false;
        QueryFields.Configure(required: false, showAlbumArtist: false);
        QueryFields.SetValues(title, artist, album);
        _duration = duration;
        _canDownload = canDownload;
        RunLyricSearchButton.Content = lang.MusicLyricSearch;
        ToolTipService.SetToolTip(RunLyricSearchButton, lang.MusicLyricSearch);
        AutomationProperties.SetName(LyricCandidates, lang.MusicLyricResults);
        LyricPreview.Header = lang.MusicLyricPreview;
        AutomationProperties.SetName(LyricPreview, lang.MusicLyricPreview);
        TrackDuration.Text = double.IsFinite(duration) && duration > 0 && duration <= 86400
            ? $"{lang.MusicLyricDuration} {TimeSpan.FromSeconds(duration).ToString(@"h\:mm\:ss", CultureInfo.CurrentCulture)}"
            : $"{lang.MusicLyricDuration} {lang.UnknownValue}";
    }

    internal LyricCandidate? SelectedCandidate => (LyricCandidates.SelectedItem as LyricCandidateItem)?.Candidate;

    private async void Search_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    private async Task SearchAsync()
    {
        if (_request is not null)
        {
            return;
        }

        var lang = AppContext.AppLang;
        if (QueryFields.SongTitle.Length == 0)
        {
            ShowStatus(lang.TagEditTitleRequired, InfoBarSeverity.Warning);
            return;
        }

        using var request = new CancellationTokenSource();
        _request = request;
        LyricCandidates.ItemsSource = null;
        LyricCandidates.Visibility = Visibility.Collapsed;
        RunLyricSearchButton.IsEnabled = false;
        ShowStatus(lang.MusicLyricSearching, InfoBarSeverity.Informational);
        try
        {
            var result = await LyricSearchClient.SearchAsync(
                QueryFields.SongTitle, QueryFields.Artist, QueryFields.Album, _duration, request.Token);
            if (request.IsCancellationRequested)
            {
                return;
            }

            switch (result.Outcome)
            {
                case LyricSearchOutcome.Offline:
                    ShowStatus(lang.MusicLyricSearchOffline, InfoBarSeverity.Warning);
                    break;
                case LyricSearchOutcome.Empty:
                    ShowStatus(lang.MusicLyricSearchEmpty, InfoBarSeverity.Informational);
                    break;
                default:
                    LyricCandidates.ItemsSource = result.Candidates.Select(candidate => new LyricCandidateItem(
                        candidate, lang.MusicLyricSearchTimed, lang.MusicLyricSearchMatch,
                        lang.MusicLyricSearchUntimed, lang.MusicLyricDifferentRecording,
                        lang.MusicLyricMatchUnknown)).ToArray();
                    LyricCandidates.Visibility = Visibility.Visible;
                    SearchStatus.IsOpen = false;
                    break;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        finally
        {
            _request = null;
            RunLyricSearchButton.IsEnabled = true;
        }
    }

    private void Candidates_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var candidate = SelectedCandidate;
        LyricPreview.Visibility = candidate is null ? Visibility.Collapsed : Visibility.Visible;
        LyricPreview.Text = candidate?.Text ?? string.Empty;
        IsPrimaryButtonEnabled = _canDownload && candidate is not null;
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        SearchStatus.Severity = severity;
        SearchStatus.Message = message;
        SearchStatus.IsOpen = true;
    }
}
