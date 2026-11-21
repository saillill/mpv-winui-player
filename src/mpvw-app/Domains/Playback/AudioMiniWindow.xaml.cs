using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using mpv_winrt;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Platform.FileSystem;
using System;
using System.IO;
using Windows.Foundation;
using Windows.Graphics;
using VirtualKey = Windows.System.VirtualKey;

namespace mpv_winui.Domains.Playback;

internal readonly record struct MiniLyricFrame(
    int Revision, int CurrentIndex, int NextIndex, string? Current, string? Next)
{
    internal bool HasText => Current is not null || Next is not null;
}

public sealed partial class AudioMiniWindow : Window
{
    private const int DefaultWidth = 460;
    private const int DefaultHeight = 300;
    private const int MinimumWidth = 372;
    private const int MinimumHeight = 246;

    private readonly Window _owner;
    private readonly FrameworkElement _ownerRoot;
    private readonly long _ownerThemeToken;
    private readonly Func<double, MiniLyricFrame> _readLyrics;
    private readonly DispatcherQueueTimer _refresh;
    private readonly string _settingsPath;
    private readonly double _lyricRowHeight;
    private AudioMiniSettings _settings;
    private MiniLyricFrame _shownLyrics;
    private MpvPlayer? _player;
    private bool _meterActive;
    private bool _closing;

    internal AudioMiniWindow(Window owner, Func<double, MiniLyricFrame> readLyrics)
    {
        _owner = owner;
        _ownerRoot = (FrameworkElement)owner.Content;
        _readLyrics = readLyrics;
        _settingsPath = AppData.Current.ResolveLocalData("audio-mini-window.txt");
        _settings = ReadSettings();

        InitializeComponent();
        _lyricRowHeight = (double)Application.Current.Resources["MpvMiniLyricRowHeight"];
        _refresh = RootGrid.DispatcherQueue.CreateTimer();
        _refresh.Interval = TimeSpan.FromMilliseconds(75);
        _refresh.Tick += (_, _) => RefreshPlayback();
        MiniControls.IsAudioMiniHost = true;
        PinButton.IsOn = _settings.IsPinned;
        LevelMeterButton.IsOn = _settings.MeterEnabled;
        PinButton.Toggled += PinButton_Toggled;
        LevelMeterButton.Toggled += LevelMeterButton_Toggled;
        ApplyLocalizedStrings();

        RootGrid.RequestedTheme = _ownerRoot.RequestedTheme;
        _ownerThemeToken = _ownerRoot.RegisterPropertyChangedCallback(
            FrameworkElement.RequestedThemeProperty, Owner_ThemeChanged);
        RootGrid.Loaded += (_, _) => RefreshLayout();
        RootGrid.SizeChanged += (_, _) => RefreshLayout();
        LyricsViewport.SizeChanged += (_, args) =>
            LyricsClip.Rect = new Rect(0, 0, args.NewSize.Width, args.NewSize.Height);
        MiniControls.SizeChanged += (_, _) => RefreshLayout();

        RestorePlacement();
        AppWindow.Changed += AppWindow_Changed;
        AppWindow.Closing += AppWindow_Closing;
        AppContext.LanguageChanged += ApplyLocalizedStrings;

        var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escape.Invoked += (_, args) =>
        {
            args.Handled = true;
            HideForMain();
        };
        RootGrid.KeyboardAccelerators.Add(escape);
    }

    public event EventHandler? ReturnedToMain;
    public bool IsMiniVisible => AppWindow.IsVisible;

    internal void SetSong(string title, string artist, ImageSource? cover) =>
        MiniHeader.SetCompactSong(title, artist, cover);

    internal void ShowMini(MpvPlayer player)
    {
        _player = player;
        MiniControls.MediaPlayer = player;
        MiniControls.ApplyPlayerStyle();
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        Activate();
        RootGrid.DispatcherQueue.TryEnqueue(() => MiniControls.FocusPlayPause());
        RefreshPlayback();
        _refresh.Start();
    }

    internal void HideForMain()
    {
        CaptureBounds();
        SaveSettings();
        StopUpdates();
        AppWindow.Hide();
        _owner.ShowWindow();
        ReturnedToMain?.Invoke(this, EventArgs.Empty);
    }

    internal void CloseForTeardown()
    {
        _closing = true;
        CaptureBounds();
        SaveSettings();
        StopUpdates();
        AppContext.LanguageChanged -= ApplyLocalizedStrings;
        _ownerRoot.UnregisterPropertyChangedCallback(FrameworkElement.RequestedThemeProperty, _ownerThemeToken);
        AppWindow.Changed -= AppWindow_Changed;
        AppWindow.Closing -= AppWindow_Closing;
        Close();
    }

    private void StopUpdates()
    {
        _refresh.Stop();
        StopMeter();
        MotionBehaviors.Reset(LyricRows);
        _shownLyrics = default;
        _player = null;
        MiniControls.MediaPlayer = null;
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_closing)
        {
            args.Cancel = true;
            HideForMain();
        }
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if ((args.DidPositionChange || args.DidSizeChange) && sender.IsVisible)
        {
            CaptureBounds();
        }
    }

    private void CaptureBounds()
    {
        if (AppWindow.IsVisible
            && AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            var size = AppWindow.Size;
            var location = AppWindow.Position;
            _settings = _settings with { Bounds = new(location.X, location.Y, size.Width, size.Height) };
        }
    }

    private void RestorePlacement()
    {
        var scale = _ownerRoot.XamlRoot?.RasterizationScale ?? 1;
        var reference = _settings.Bounds is { } saved
            ? DisplayArea.GetFromRect(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.Nearest)
            : DisplayArea.GetFromWindowId(_owner.AppWindow.Id, DisplayAreaFallback.Primary);
        var work = reference.WorkArea;
        var workArea = new AudioMiniBounds(work.X, work.Y, work.Width, work.Height);
        var width = (int)(DefaultWidth * scale);
        var height = (int)(DefaultHeight * scale);
        var gap = (int)((double)Application.Current.Resources["MpvSpaceL"] * scale);
        var bounds = _settings.Bounds ?? new(work.X + work.Width - width - gap, work.Y + gap, width, height);
        var restored = bounds.FitInside(workArea, (int)(MinimumWidth * scale), (int)(MinimumHeight * scale));
        AppWindow.MoveAndResize(new RectInt32(restored.X, restored.Y, restored.Width, restored.Height));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = _settings.IsPinned;
            presenter.IsMaximizable = false;
        }
    }

    private AudioMiniSettings ReadSettings()
    {
        try
        {
            return AudioMiniSettings.Parse(File.ReadAllText(_settingsPath));
        }
        catch (FileNotFoundException)
        {
            return AudioMiniSettings.Default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppContext.AppLogger.Warn(ex, "Could not read audio mini window preferences");
            return AudioMiniSettings.Default;
        }
    }

    private void SaveSettings()
    {
        try
        {
            AtomicFile.WriteAllText(_settingsPath, _settings.Serialize());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppContext.AppLogger.Warn(ex, "Could not save audio mini window preferences");
        }
    }

    private void RefreshLayout()
    {
        this.SetWindowMinSize(MinimumWidth, MinimumHeight);
        var lyricSpace = RootGrid.ActualHeight - HeaderBand.ActualHeight - HeaderBand.Margin.Top
            - HeaderBand.Margin.Bottom - MiniControls.ActualHeight;
        LyricsViewport.Visibility = _shownLyrics.HasText && lyricSpace >= 2 * _lyricRowHeight
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshPlayback()
    {
        if (_player is not { } player
            || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            StopMeter();
            return;
        }

        var playing = !player.IsPaused();
        var frame = _readLyrics(player.Position());
        if (frame != _shownLyrics)
        {
            var advance = playing && frame.HasText && frame.Revision == _shownLyrics.Revision
                && frame.CurrentIndex >= 0 && frame.CurrentIndex == _shownLyrics.NextIndex
                && LyricsViewport.Visibility == Visibility.Visible;
            _shownLyrics = frame;
            CurrentLyric.Text = frame.Current ?? string.Empty;
            NextLyric.Text = frame.Next ?? string.Empty;
            RefreshLayout();
            if (advance)
            {
                MotionBehaviors.RowReveal(LyricRows, (float)_lyricRowHeight);
            }
            else
            {
                MotionBehaviors.Reset(LyricRows);
            }
        }

        if (_settings.MeterEnabled && playing)
        {
            _meterActive = true;
            var peak = player.ReadAudioOutputPeak();
            MiniHeader.ShowOutputLevel(true, peak < 0 ? null : peak);
        }
        else
        {
            StopMeter();
            MiniHeader.ShowOutputLevel(_settings.MeterEnabled, 0);
        }
    }

    private void StopMeter()
    {
        if (_meterActive)
        {
            _player?.ResetAudioOutputMeter();
            _meterActive = false;
        }
    }

    private void ReturnButton_Click(object sender, RoutedEventArgs e) => HideForMain();

    private void PinButton_Toggled(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { IsPinned = PinButton.IsOn };
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = _settings.IsPinned;
        }
        CaptureBounds();
        SaveSettings();
    }

    private void LevelMeterButton_Toggled(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { MeterEnabled = LevelMeterButton.IsOn };
        RefreshPlayback();
        CaptureBounds();
        SaveSettings();
    }

    private void Owner_ThemeChanged(DependencyObject sender, DependencyProperty property) =>
        RootGrid.RequestedTheme = _ownerRoot.RequestedTheme;

    private void ApplyLocalizedStrings()
    {
        var lang = AppContext.AppLang;
        AppWindow.Title = lang.AudioMiniPlayer;
        AutomationProperties.SetName(PinButton, lang.SettingsAlwaysOnTop);
        ToolTipService.SetToolTip(PinButton, lang.SettingsAlwaysOnTop);
        AutomationProperties.SetName(ReturnButton, lang.AudioMiniReturn);
        ToolTipService.SetToolTip(ReturnButton, lang.AudioMiniReturn);
        AutomationProperties.SetName(LevelMeterButton, lang.AudioMiniMeter);
        ToolTipService.SetToolTip(LevelMeterButton, lang.AudioMiniMeter);
        AutomationProperties.SetHelpText(CurrentLyric, lang.MusicLyricCurrent);
        AutomationProperties.SetHelpText(NextLyric, lang.MusicLyricNext);
    }

}
