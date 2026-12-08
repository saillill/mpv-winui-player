using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Components;
using mpv_winui.Domains.Library;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

internal sealed partial class LyricTranscriptionDialog : ContentDialog
{
    private readonly string _path;
    private readonly Func<bool> _isValidTrack;
    private readonly CancellationToken _trackLifetime;
    private readonly ComboBox _model = new();
    private readonly ComboBox _language = new();
    private readonly Button _run = new() { IsEnabled = false };
    private readonly HyperlinkButton _components = new() { Visibility = Visibility.Collapsed };
    private readonly Button _cancel = new() { Visibility = Visibility.Collapsed };
    private readonly InfoBar _status = new() { IsClosable = false };
    private readonly ProgressBar _progress = new() { Visibility = Visibility.Collapsed };
    private readonly TextBox _preview = new()
    {
        AcceptsReturn = true,
        IsReadOnly = true,
        MaxHeight = 170,
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed,
    };
    private IReadOnlyList<ComponentRow> _packages = [];
    private CancellationTokenSource? _request;
    private bool _closed;

    internal LyricTranscriptionDialog(string path, string title, string artist, string album,
        Func<bool> isValidTrack, CancellationToken trackLifetime)
    {
        _path = path;
        _isValidTrack = isValidTrack;
        _trackLifetime = trackLifetime;
        var lang = AppContext.AppLang;

        Title = lang.LyricTranscriptionTitle;
        PrimaryButtonText = lang.MusicLookupUse;
        SecondaryButtonText = lang.MusicLookupSaveFile;
        CloseButtonText = lang.Close;
        DefaultButton = ContentDialogButton.Close;
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = false;

        var fields = new SongIdentityFields();
        fields.Configure(required: false, showAlbumArtist: false, readOnly: true);
        fields.SetValues(title, artist, album);

        _model.Header = lang.LyricTranscriptionModel;
        _language.Header = lang.LyricTranscriptionLanguage;
        _language.Items.Add(new ComboBoxItem { Content = lang.LyricTranscriptionAutomatic, Tag = "auto" });
        foreach (var code in new[] { "en", "zh", "ja", "ko", "fr", "de", "es", "ru", "pt", "it" })
            _language.Items.Add(new ComboBoxItem { Content = CultureInfo.GetCultureInfo(code).NativeName, Tag = code });
        _language.SelectedIndex = 0;

        _run.Content = lang.LyricTranscriptionStart;
        _cancel.Content = lang.Cancel;
        _components.Content = lang.SectionComponents;
        _preview.Header = lang.MusicLyricPreview;
        ScrollViewer.SetVerticalScrollBarVisibility(_preview, ScrollBarVisibility.Auto);

        AutomationProperties.SetAutomationId(_model, "LyricTranscriptionModel");
        AutomationProperties.SetAutomationId(_language, "LyricTranscriptionLanguage");
        AutomationProperties.SetAutomationId(_run, "LyricTranscriptionStart");
        AutomationProperties.SetAutomationId(_cancel, "LyricTranscriptionCancel");
        AutomationProperties.SetAutomationId(_components, "LyricTranscriptionComponents");
        AutomationProperties.SetAutomationId(_progress, "LyricTranscriptionProgress");
        AutomationProperties.SetName(_progress, lang.LyricTranscriptionRunning);
        AutomationProperties.SetAutomationId(_preview, "LyricTranscriptionPreview");

        _model.SelectionChanged += (_, _) => { ClearResult(); RefreshAvailability(); };
        _language.SelectionChanged += (_, _) =>
        {
            if (Lyrics is not null)
            {
                ClearResult();
                RefreshAvailability();
            }
        };
        _run.Click += async (_, _) => await TranscribeAsync();
        _cancel.Click += (_, _) => _request?.Cancel();
        _components.Click += (_, _) =>
        {
            OpenComponentsRequested = true;
            Hide();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_run);
        actions.Children.Add(_cancel);
        actions.Children.Add(_components);
        var body = new StackPanel { Spacing = 12, MaxWidth = 480 };
        body.Children.Add(fields);
        body.Children.Add(new TextBlock { Text = lang.LyricTranscriptionDescription, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(_model);
        body.Children.Add(_language);
        body.Children.Add(actions);
        body.Children.Add(_status);
        body.Children.Add(_progress);
        body.Children.Add(_preview);
        Content = new ScrollViewer { HorizontalScrollMode = ScrollMode.Disabled, Content = body };

        var trackChanged = trackLifetime.Register(() => DispatcherQueue.TryEnqueue(MarkTrackChanged));
        Opened += async (_, _) => await LoadPackagesAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            _request?.Cancel();
            trackChanged.Dispose();
        };
    }

    internal string? Lyrics { get; private set; }
    internal bool OpenComponentsRequested { get; private set; }

    private string? ModelId => (_model.SelectedItem as ComboBoxItem)?.Tag as string;

    private async Task LoadPackagesAsync()
    {
        var lang = AppContext.AppLang;
        _model.IsEnabled = false;
        ShowStatus(lang.LyricTranscriptionChecking, InfoBarSeverity.Informational);
        try
        {
            _packages = await AppContext.Components.GetLyricTranscriptionComponentsAsync();
            if (_closed)
                return;

            var models = _packages.Where(package => package.Definition.Id is
                ComponentAdapters.LyricBaseModelId or ComponentAdapters.LyricSmallModelId).ToArray();
            foreach (var package in models)
            {
                var label = package.Definition.Name;
                if (Problem(package) is { } problem)
                    label += $" ({problem})";
                _model.Items.Add(new ComboBoxItem { Content = label, Tag = package.Definition.Id });
            }

            var preferred = models.FirstOrDefault(package => Problem(package) is null) ?? models.FirstOrDefault();
            if (preferred is not null)
                _model.SelectedIndex = Array.IndexOf(models, preferred);
            _model.IsEnabled = models.Length > 0 && !_trackLifetime.IsCancellationRequested;
            RefreshAvailability();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not check local transcription components");
            if (!_closed)
            {
                ShowStatus(lang.LyricTranscriptionCheckFailed, InfoBarSeverity.Warning);
                _components.Visibility = Visibility.Visible;
            }
        }
    }

    private static string? Problem(ComponentRow? package)
    {
        var lang = AppContext.AppLang;
        if (package is null)
            return lang.ComponentsNotInstalled;
        return AppContext.Components.UnavailableReason(package.Definition) ?? (package.Inspection.Status switch
        {
            ComponentInstallStatus.Installed => null,
            ComponentInstallStatus.Damaged => lang.ComponentsDamaged,
            _ => lang.ComponentsNotInstalled,
        });
    }

    private void RefreshAvailability()
    {
        if (!_isValidTrack())
        {
            MarkTrackChanged();
            return;
        }
        var lang = AppContext.AppLang;
        var runtime = _packages.FirstOrDefault(package => package.Definition.Id == ComponentAdapters.LyricRuntimeId);
        var selected = _packages.FirstOrDefault(package => package.Definition.Id == ModelId);
        var problem = Problem(runtime) ?? Problem(selected);
        _run.IsEnabled = problem is null;
        _components.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        if (problem is null)
        {
            _status.IsOpen = false;
            return;
        }
        var platformProblem = runtime is null ? null : AppContext.Components.UnavailableReason(runtime.Definition);
        ShowStatus(platformProblem ?? lang.LyricTranscriptionNeedsComponents, InfoBarSeverity.Warning);
    }

    private async Task TranscribeAsync()
    {
        if (_request is not null || ModelId is not { } model)
            return;
        if (!_isValidTrack())
        {
            MarkTrackChanged();
            return;
        }

        var lang = AppContext.AppLang;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_trackLifetime);
        _request = request;
        var language = (_language.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
        ClearResult();
        _model.IsEnabled = _language.IsEnabled = _run.IsEnabled = false;
        _cancel.IsEnabled = true;
        _cancel.Visibility = _progress.Visibility = Visibility.Visible;
        _progress.IsIndeterminate = true;
        ShowStatus(lang.LyricTranscriptionPreparing, InfoBarSeverity.Informational);
        IProgress<int?> progress = new Progress<int?>(value =>
        {
            if (_closed || _request != request || request.IsCancellationRequested)
                return;
            _progress.IsIndeterminate = value is null;
            _progress.Value = value ?? 0;
            ShowStatus(value is null ? lang.LyricTranscriptionPreparing : lang.LyricTranscriptionRunning,
                InfoBarSeverity.Informational);
        });
        try
        {
            var lyrics = await AppContext.Components.UseLyricTranscriptionAsync(model, (ffmpeg, whisper, modelPath) =>
                LyricTranscriptionService.TranscribeAsync(ffmpeg, whisper, modelPath, _path, language, progress,
                    request.Token, AppData.Current.ResolveLocalData("lyric-transcription-work")),
                request.Token);
            if (_closed)
                return;
            request.Token.ThrowIfCancellationRequested();
            if (!_isValidTrack())
            {
                MarkTrackChanged();
                return;
            }
            if (string.IsNullOrWhiteSpace(lyrics))
            {
                ShowStatus(lang.LyricTranscriptionEmpty, InfoBarSeverity.Warning);
                return;
            }

            Lyrics = lyrics;
            _preview.Text = lyrics;
            _preview.Visibility = Visibility.Visible;
            IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = true;
            ShowStatus(lang.LyricTranscriptionReview, InfoBarSeverity.Success);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (!_closed)
                ShowStatus(_trackLifetime.IsCancellationRequested ? lang.LyricTranscriptionTrackChanged : lang.MusicLookupCancelled,
                    InfoBarSeverity.Informational);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Local lyrics transcription failed");
            if (!_closed)
            {
                ShowStatus(lang.LyricTranscriptionFailed, InfoBarSeverity.Error);
                _components.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            _request = null;
            if (!_closed)
            {
                _cancel.Visibility = _progress.Visibility = Visibility.Collapsed;
                if (_isValidTrack())
                    _model.IsEnabled = _language.IsEnabled = _run.IsEnabled = true;
                else
                    MarkTrackChanged();
            }
        }
    }

    private void MarkTrackChanged()
    {
        if (_closed)
            return;
        ClearResult();
        _run.IsEnabled = _cancel.IsEnabled = _model.IsEnabled = _language.IsEnabled = false;
        _components.Visibility = Visibility.Collapsed;
        ShowStatus(AppContext.AppLang.LyricTranscriptionTrackChanged, InfoBarSeverity.Warning);
    }

    private void ClearResult()
    {
        Lyrics = null;
        _preview.Text = string.Empty;
        _preview.Visibility = Visibility.Collapsed;
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = false;
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        _status.Message = message;
        _status.Severity = severity;
        _status.IsOpen = true;
    }
}
