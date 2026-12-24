using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using mpv_winui.Domains.Dlss5;

namespace mpv_winui.Domains.Playback;

/// <summary>One equalizer band shown by the quick-control audio page.</summary>
public sealed class EqualizerBand : INotifyPropertyChanged
{
    private double _value;

    public EqualizerBand(string band, double value, bool isKnown = true)
    {
        Band = band;
        _value = value;
        IsKnown = isKnown;
    }

    public string Band { get; }
    public bool IsKnown { get; private set; }

    /// <summary>Current gain formatted for the label above the slider.</summary>
    public string ValueText =>
        !IsKnown ? AppContext.AppLang.UnknownValue
            : _value == 0d
            ? "0"
            : _value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    public double Value
    {
        get => _value;
        set
        {
            if (Math.Abs(_value - value) < 0.0001)
            {
                return;
            }
            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
            ValueChanged?.Invoke(value);
        }
    }

    public void UpdateFromPlayer(double value, bool isKnown)
    {
        if (_value == value && IsKnown == isKnown)
        {
            return;
        }
        _value = value;
        IsKnown = isKnown;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
    }

    public Action<double>? ValueChanged { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>One tab in the quick-control panel.</summary>
internal sealed record QuickControlPanelPage(string Text, string Glyph, Action<StackPanel> Build);

/// <summary>
/// The playback control panel. The shell owns one fixed header, one tab strip,
/// one scrolling page host and one fixed footer; the builders in the
/// QuickControlPanel.* partials only fill a page. Keeping that split here is
/// what prevents each page from growing its own scroller, header or close row.
/// </summary>
public sealed partial class QuickControlPanel : UserControl
{
    private readonly List<QuickControlPanelPage> _pages = [];
    private readonly List<SelectorBarItem> _sectionItems = [];
    private int _selectedPageIndex;
    private bool _settingSection;
    private ToggleSwitch? _panelDlss5Toggle;
    private TextBlock? _panelDlss5Status;
    private bool _panelDlss5Updating;
    private Action? _dlss5PanelRefresh;
    private bool _headerDragging;
    private uint _headerPointerId;
    private Point _headerLastPoint;

    public ObservableCollection<EqualizerBand> EqualizerBands { get; } = [];

    /// <summary>Player wiring set by PlayerControl before the panel is built.</summary>
    public mpv_winrt.MpvPlayer? MediaPlayer
    {
        get;
        set;
    }

    internal bool PanelUpdating
    {
        get;
        set;
    }

    public QuickControlPanel()
    {
        InitializeComponent();
        Loaded += OnPanelLoaded;
        Unloaded += OnPanelUnloaded;
        SectionScroll.SizeChanged += (_, _) => FitTabs();
        SectionBar.SelectionChanged += OnSectionSelectionChanged;
        PlaybackDefaultsLink.Click += (_, _) => PlaybackDefaultsRequested?.Invoke();
        CloseButton.Click += (_, _) => CloseRequested?.Invoke();
        PanelPinButton.Click += (_, _) =>
        {
            UpdatePinName();
            PinChanged?.Invoke(PanelPinButton.IsChecked == true);
        };
        BackButton.Click += (_, _) =>
        {
            var effect = _detail;
            ShowPage(_selectedPageIndex);
            if (effect is { } key && _arrows.TryGetValue(key, out var arrow))
                arrow.Focus(FocusState.Programmatic);
        };
        HeaderRow.DoubleTapped += (_, args) =>
        {
            if (OverHeaderButton(args.OriginalSource)) return;
            ResetPositionRequested?.Invoke();
            args.Handled = true;
        };
        HeaderRow.PointerPressed += Header_PointerPressed;
        HeaderRow.PointerMoved += Header_PointerMoved;
        HeaderRow.PointerReleased += Header_PointerReleased;
        HeaderRow.PointerCaptureLost += Header_PointerCaptureLost;
        KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                CloseRequested?.Invoke();
                e.Handled = true;
            }
        };
    }

    internal event Action? PlaybackDefaultsRequested;
    internal event Action? CloseRequested;
    internal event Action<bool>? PinChanged;
    internal event Action? ResetPositionRequested;

    private void UpdatePinName()
    {
        var lang = AppContext.AppLang;
        var name = PanelPinButton.IsChecked == true ? lang.QuickUnpin : lang.QuickPin;
        AutomationProperties.SetName(PanelPinButton, name);
        ToolTipService.SetToolTip(PanelPinButton, name);
    }
    internal event Action? Dlss5SettingsRequested;
    internal event Action? FilterShadersSettingsRequested;
    internal event Action<double, double>? DragMoved;

    private static bool OverHeaderButton(object source)
    {
        for (var node = source as DependencyObject; node is not null;
             node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return true;
            if (node is QuickControlPanel) break;
        }
        return false;
    }

    private void Header_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (OverHeaderButton(e.OriginalSource) || !e.GetCurrentPoint(HeaderRow).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _headerDragging = true;
        _headerPointerId = e.Pointer.PointerId;
        _headerLastPoint = e.GetCurrentPoint(null).Position;
        HeaderRow.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void Header_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_headerDragging || e.Pointer.PointerId != _headerPointerId)
        {
            return;
        }
        var point = e.GetCurrentPoint(null).Position;
        DragMoved?.Invoke(point.X - _headerLastPoint.X, point.Y - _headerLastPoint.Y);
        _headerLastPoint = point;
        e.Handled = true;
    }

    private void Header_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_headerDragging || e.Pointer.PointerId != _headerPointerId)
        {
            return;
        }
        EndHeaderDrag();
        e.Handled = true;
    }

    private void Header_PointerCaptureLost(object sender, PointerRoutedEventArgs e) => EndHeaderDrag();

    private void EndHeaderDrag()
    {
        _headerDragging = false;
        HeaderRow.ReleasePointerCaptures();
    }

    private void OnPanelLoaded(object sender, RoutedEventArgs e)
    {
        Dlss5PreviewHub.Changed += OnPanelDlss5Changed;
        Dlss5RenoDxConfig.Changed += OnPanelRenoDxChanged;
        RefreshDlss5Card();
    }

    private void OnPanelUnloaded(object sender, RoutedEventArgs e)
    {
        EndCompare();
        ResetPresetPageState();
        StopEffects();
        Dlss5PreviewHub.Changed -= OnPanelDlss5Changed;
        Dlss5RenoDxConfig.Changed -= OnPanelRenoDxChanged;
    }

    private void OnPanelDlss5Changed() => DispatcherQueue.TryEnqueue(() =>
    {
        RefreshDlss5Card();
        _dlss5PanelRefresh?.Invoke();
    });
    private void OnPanelRenoDxChanged() => DispatcherQueue.TryEnqueue(() => _dlss5PanelRefresh?.Invoke());

    /// <summary>Replaces the tabs while keeping the selected tab and the one page host.</summary>
    internal void SetPages(IReadOnlyList<QuickControlPanelPage> pages)
    {
        var previous = _selectedPageIndex;
        _pages.Clear();
        _pages.AddRange(pages);
        _sectionItems.Clear();
        SectionBar.Items.Clear();

        var lang = AppContext.AppLang;
        HeaderTitle.Text = lang.ControlBarIconPanel;
        AutomationProperties.SetName(DragHint, lang.PanelDlss5DragHint);
        ToolTipService.SetToolTip(DragHint, lang.QuickResetPosition);
        AutomationProperties.SetName(BackButton, lang.QuickBack);
        ToolTipService.SetToolTip(BackButton, lang.QuickBack);
        ToolTipService.SetToolTip(HeaderTitle, lang.QuickResetPosition);
        UpdatePinName();
        ToolTipService.SetToolTip(PlaybackDefaultsLink, lang.SettingsDefaultsLink);
        AutomationProperties.SetName(PlaybackDefaultsLink, lang.SettingsDefaultsLink);
        ToolTipService.SetToolTip(CloseButton, lang.Close);
        AutomationProperties.SetName(CloseButton, lang.Close);

        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            var item = new SelectorBarItem
            {
                Text = page.Text,
                FontSize = PopupMetric("MpvPopupLabelFontSize"),
            };
            AutomationProperties.SetName(item, page.Text);
            _sectionItems.Add(item);
            SectionBar.Items.Add(item);
        }

        FitTabs();
        _selectedPageIndex = Math.Clamp(previous, 0, Math.Max(0, _pages.Count - 1));
        if (_pages.Count > 0)
        {
            _settingSection = true;
            try
            {
                SectionBar.SelectedItem = _sectionItems[_selectedPageIndex];
            }
            finally
            {
                _settingSection = false;
            }

            ShowPage(_selectedPageIndex);
        }
        else
        {
            PageHost.Children.Clear();
        }

        RefreshDlss5Card();
    }

    /// <summary>Selects an existing page by its localized caption. Used by the
    /// right-click menu's Filters and Enhancements entries; returns false for a
    /// caption this mode does not currently own (for example video pages in the
    /// audio-only mode).</summary>
    internal bool SelectPage(string caption)
    {
        var index = _pages.FindIndex(page => string.Equals(page.Text, caption, StringComparison.Ordinal));
        if (index < 0 || index >= _sectionItems.Count)
        {
            return false;
        }

        _settingSection = true;
        try
        {
            SectionBar.SelectedItem = _sectionItems[index];
        }
        finally
        {
            _settingSection = false;
        }

        ShowPage(index);
        return true;
    }

    private void FitTabs()
    {
        var compact = SectionScroll.ActualWidth < 320;
        foreach (var item in _sectionItems)
            compact |= item.Text.Length > 5;
        foreach (var tab in _sectionItems)
        {
            tab.Padding = new Thickness(compact ? 6 : 10, 6, compact ? 6 : 10, 8);
            tab.MinWidth = 0;
        }
    }

    private void OnSectionSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_settingSection || sender.SelectedItem is not SelectorBarItem selected)
        {
            return;
        }

        var index = _sectionItems.IndexOf(selected);
        if (index >= 0)
        {
            ShowPage(index);
        }
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pages.Count)
        {
            return;
        }

        _selectedPageIndex = index;
        ClearPage();
        _pages[index].Build(PageHost);
        PageScroll.ChangeView(null, 0, null, true);
        RefreshDlss5Card();
    }

    private void ClearPage()
    {
        StopEffects();
        EndCompare();
        ResetPresetPageState();
        _detail = null;
        HeaderTitle.Text = AppContext.AppLang.ControlBarIconPanel;
        BackButton.Visibility = Visibility.Collapsed;
        DragHint.Visibility = Visibility.Visible;
        _shaderRows.Clear();
        _filterUpdating = false;
        _dlss5Refreshers.Clear();
        _panelDlss5Compare = null;
        _panelDlss5Toggle = null;
        _panelDlss5Status = null;
        _dlss5PanelRefresh = null;
        PageHost.Children.Clear();
        FooterRow.Text = AppContext.AppLang.SettingsCurrentPlaybackScopeHint;
    }

    public void BuildAudio(StackPanel root) => BuildPanelAudio(root);

    public void BuildVideo(StackPanel root) => BuildPanelVideo(root);

    public void BuildSubtitles(StackPanel root) => BuildPanelSubtitles(root);

    /// <summary>Playback page for a song: shuffle, repeat, speed, gapless.</summary>
    public void BuildMusicPlay(StackPanel root) => BuildPanelMusicPlay(root);

    /// <summary>Quality page for a song: device, exclusive, rate, ReplayGain.</summary>
    public void BuildMusicQuality(StackPanel root) => BuildPanelMusicQuality(root);

    /// <summary>Equalizer page for a song: preset, bands, level offset.</summary>
    public void BuildMusicEqualizer(StackPanel root) => BuildPanelMusicEqualizer(root);

    /// <summary>Audio-track page, emitted only for a multi-track song.</summary>
    internal void BuildMusicTracks(StackPanel root, IReadOnlyList<mpv_winrt.MpvTrack> tracks) =>
        BuildPanelMusicTracks(root, tracks);

    internal static void BuildLyricsOffset(StackPanel root, ControlDescriptor<double> field)
    {
        var lang = AppContext.AppLang;
        root.Children.Add(PanelGroup(
            lang.PanelLyrics,
            PanelSliderRow(
            lang.MusicLyricOffset, field,
            SongLyricTiming.Minimum, SongLyricTiming.Maximum, SongLyricTiming.Step)));
        root.Children.Add(new TextBlock
        {
            Text = lang.MusicLyricOffsetHelp,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        });
    }

}
