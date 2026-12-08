using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Online;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

internal sealed partial class MusicLookupDialog : ContentDialog
{
    private readonly MusicQuery _query;
    private readonly MusicLookupKind _kind;
    private readonly SongIdentityFields _fields = new();
    private readonly ComboBox _source = new();
    private readonly Button _search = new();
    private readonly Button _cancel = new();
    private readonly InfoBar _status = new() { IsClosable = false };
    private readonly ListView _candidates = new() { MaxHeight = 185, Visibility = Visibility.Collapsed };
    private readonly TextBox _lyrics = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 160, Visibility = Visibility.Collapsed };
    private readonly Image _cover = new() { Height = 136, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    private readonly CheckBox _saveTags = new() { IsChecked = true, Visibility = Visibility.Collapsed };
    private readonly CheckBox _saveArtwork = new() { Visibility = Visibility.Collapsed };
    private CancellationTokenSource? _request;
    private CancellationTokenSource? _preview;
    private bool _searched;

    public MusicLookupDialog(MusicQuery query, MusicLookupKind kind)
    {
        _query = query;
        _kind = kind;
        var lang = AppContext.AppLang;
        Title = kind == MusicLookupKind.Lyrics ? lang.MusicLyricSearch : lang.MusicLookupMetadata;
        PrimaryButtonText = query.SelectionKey is null ? "" : lang.MusicLookupUse;
        SecondaryButtonText = query.SelectionKey is null ? "" : lang.MusicLookupSaveFile;
        CloseButtonText = lang.TagEditCancel;
        IsPrimaryButtonEnabled = false;
        IsSecondaryButtonEnabled = false;

        _fields.Configure(required: false, showAlbumArtist: false);
        _fields.SetValues(query.Title, query.Artist, query.Album);
        var sourceIds = kind == MusicLookupKind.Lyrics
            ? AppContext.AppSetting.MusicLyricsSources
            : AppContext.AppSetting.MusicMetadataSources;
        _source.Header = lang.MusicLookupSource;
        _source.Items.Add(new ComboBoxItem { Content = lang.MusicLookupByPriority, Tag = "" });
        var availableSources = kind == MusicLookupKind.Lyrics ? "lrclib" : "musicbrainz,lastfm";
        foreach (var id in availableSources.Split(','))
            _source.Items.Add(new ComboBoxItem { Content = SourceName(id), Tag = id });
        _source.SelectedIndex = 0;

        _search.Content = lang.MusicLookupSearch;
        _cancel.Content = lang.Cancel;
        _cancel.Visibility = Visibility.Collapsed;
        _search.Click += async (_, _) => await SearchAsync(sourceIds);
        _cancel.Click += (_, _) => _request?.Cancel();
        _candidates.SelectionChanged += async (_, _) => await PreviewAsync();
        _source.SelectionChanged += (_, _) => ClearPreview();
        _saveTags.Checked += (_, _) => UpdateActions();
        _saveTags.Unchecked += (_, _) => UpdateActions();
        _saveArtwork.Checked += (_, _) => UpdateActions();
        _saveArtwork.Unchecked += (_, _) => UpdateActions();
        Closed += (_, _) =>
        {
            _request?.Cancel();
            _preview?.Cancel();
        };

        AutomationProperties.SetName(_candidates, lang.MusicLyricResults);
        AutomationProperties.SetName(_cover, lang.MusicLookupCoverPreview);
        AutomationProperties.SetAutomationId(_candidates, "MusicLookupCandidates");
        AutomationProperties.SetAutomationId(_search, "MusicLookupSearch");
        _lyrics.Header = lang.MusicLyricPreview;
        _saveTags.Content = lang.MusicLookupSaveTags;
        _saveArtwork.Content = lang.MusicLookupSaveCover;
        ScrollViewer.SetVerticalScrollBarVisibility(_lyrics, ScrollBarVisibility.Auto);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_search);
        actions.Children.Add(_cancel);
        var body = new StackPanel { MaxWidth = 480, Spacing = 12 };
        body.Children.Add(_fields);
        body.Children.Add(new TextBlock
        {
            Text = lang.MusicLyricDuration + " " + FormatDuration(query.DurationSeconds),
            TextWrapping = TextWrapping.Wrap,
        });
        body.Children.Add(_source);
        body.Children.Add(actions);
        body.Children.Add(_status);
        body.Children.Add(_candidates);
        body.Children.Add(_lyrics);
        body.Children.Add(_cover);
        body.Children.Add(_saveTags);
        body.Children.Add(_saveArtwork);
        Content = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled, Content = body };
    }

    internal MusicMatch? SelectedMatch => (_candidates.SelectedItem as ListViewItem)?.Tag as MusicMatch;
    internal byte[]? SelectedCover { get; private set; }
    internal bool SaveTags => _saveTags.IsChecked == true;
    internal bool SaveCover => _saveArtwork.IsChecked == true;

    private async Task SearchAsync(string sourceIds)
    {
        if (_request is not null)
            return;

        var lang = AppContext.AppLang;
        if (string.IsNullOrWhiteSpace(_fields.SongTitle))
        {
            SetStatus(lang.TagEditTitleRequired, InfoBarSeverity.Warning);
            return;
        }

        ClearPreview();
        using var request = new CancellationTokenSource();
        _request = request;
        _search.IsEnabled = false;
        _source.IsEnabled = false;
        _cancel.Visibility = Visibility.Visible;
        SetStatus(lang.MusicLyricSearching, InfoBarSeverity.Informational);
        try
        {
            var edited = _query with
            {
                Title = _fields.SongTitle,
                Artist = _fields.Artist,
                Album = _fields.Album,
            };
            var chosenSource = (_source.SelectedItem as ComboBoxItem)?.Tag as string;
            var sources = string.IsNullOrEmpty(chosenSource)
                ? sourceIds.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                : new[] { chosenSource };
            var result = await AppContext.MusicLookup.SearchAsync(edited, _kind, sources, _searched, request.Token);
            _searched = true;
            request.Token.ThrowIfCancellationRequested();

            foreach (var candidate in result.Candidates)
            {
                var line = new TextBlock
                {
                    Text = string.Join(" · ", new[] { candidate.Title, candidate.Artist, candidate.Album,
                        FormatDuration(candidate.DurationSeconds), SourceName(candidate.Source) }.Where(value => !string.IsNullOrWhiteSpace(value))),
                    TextWrapping = TextWrapping.Wrap,
                };
                var item = new ListViewItem { Content = line, Tag = candidate, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(item, line.Text);
                _candidates.Items.Add(item);
            }
            _candidates.Visibility = result.Candidates.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var status = string.Join(Environment.NewLine, result.Sources.Select(SourceStatus));
            if (status.Length == 0)
                status = lang.MusicLyricSearchEmpty;
            SetStatus(status, result.Candidates.Count > 0 ? InfoBarSeverity.Informational : InfoBarSeverity.Warning);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            SetStatus(lang.MusicLookupCancelled, InfoBarSeverity.Informational);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Music search failed");
            SetStatus(lang.MusicLyricSearchOffline, InfoBarSeverity.Warning);
        }
        finally
        {
            _request = null;
            _search.IsEnabled = true;
            _search.Content = lang.MusicLookupSearchAgain;
            _source.IsEnabled = true;
            _cancel.Visibility = Visibility.Collapsed;
        }
    }

    private string SourceStatus(MusicSourceResult result)
    {
        var lang = AppContext.AppLang;
        var description = result.Status switch
        {
            MusicSourceStatus.Found => result.FromCache ? lang.MusicLookupCached : lang.MusicLookupFound,
            MusicSourceStatus.KeyRequired => lang.MusicLookupKeyRequired,
            MusicSourceStatus.RateLimited => lang.MusicLookupRateLimited,
            MusicSourceStatus.NoMatch => lang.MusicLyricSearchEmpty,
            _ => lang.MusicLyricSearchOffline,
        };
        return $"{SourceName(result.Source)} · {description}";
    }

    private void ClearPreview()
    {
        _preview?.Cancel();
        _candidates.Items.Clear();
        _candidates.Visibility = Visibility.Collapsed;
        _lyrics.Visibility = Visibility.Collapsed;
        _cover.Visibility = Visibility.Collapsed;
        _saveTags.Visibility = Visibility.Collapsed;
        _saveArtwork.Visibility = Visibility.Collapsed;
        _cover.Source = null;
        SelectedCover = null;
        UpdateActions();
    }

    private void UpdateActions()
    {
        var selected = SelectedMatch;
        IsPrimaryButtonEnabled = _query.SelectionKey is not null && selected is not null;
        IsSecondaryButtonEnabled = IsPrimaryButtonEnabled && (_kind == MusicLookupKind.Lyrics
            ? !string.IsNullOrWhiteSpace(selected?.LyricsText)
            : SaveTags || (SaveCover && SelectedCover is not null));
    }

    private async Task PreviewAsync()
    {
        _preview?.Cancel();
        SelectedCover = null;
        _cover.Source = null;
        _cover.Visibility = Visibility.Collapsed;
        var match = SelectedMatch;
        _lyrics.Visibility = _kind == MusicLookupKind.Lyrics && match is not null ? Visibility.Visible : Visibility.Collapsed;
        _lyrics.Text = match?.LyricsText ?? "";
        _saveTags.Visibility = _kind == MusicLookupKind.Metadata && match is not null ? Visibility.Visible : Visibility.Collapsed;
        _saveArtwork.Visibility = Visibility.Collapsed;
        UpdateActions();
        if (_kind != MusicLookupKind.Metadata || match?.CoverUrl is null)
            return;

        using var preview = new CancellationTokenSource();
        _preview = preview;
        try
        {
            var bytes = await AppContext.MusicLookup.GetCoverAsync(match, preview.Token);
            if (preview.IsCancellationRequested || !ReferenceEquals(match, SelectedMatch))
                return;
            if (bytes is null)
            {
                SetStatus(AppContext.AppLang.MusicLookupCoverUnavailable, InfoBarSeverity.Warning);
                return;
            }

            using var stream = new MemoryStream(bytes).AsRandomAccessStream();
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (preview.IsCancellationRequested || !ReferenceEquals(match, SelectedMatch))
                return;
            SelectedCover = bytes;
            _cover.Source = bitmap;
            _cover.Visibility = Visibility.Visible;
            _saveArtwork.IsChecked = true;
            _saveArtwork.Visibility = Visibility.Visible;
            UpdateActions();
        }
        catch (OperationCanceledException) when (preview.IsCancellationRequested) { }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Music cover preview failed");
        }
        finally
        {
            if (ReferenceEquals(_preview, preview))
                _preview = null;
        }
    }

    private static string FormatDuration(double seconds) =>
        double.IsFinite(seconds) && seconds > 0 && seconds <= 86400
            ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss", CultureInfo.CurrentCulture)
            : AppContext.AppLang.UnknownValue;

    private static string SourceName(string id) => id switch
    {
        "lrclib" => "LRCLIB",
        "musicbrainz" => "MusicBrainz",
        "lastfm" => "Last.fm",
        _ => id,
    };

    private void SetStatus(string message, InfoBarSeverity severity)
    {
        _status.Severity = severity;
        _status.Message = message;
        _status.IsOpen = true;
    }
}
