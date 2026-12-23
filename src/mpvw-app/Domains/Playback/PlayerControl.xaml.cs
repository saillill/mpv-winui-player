using Microsoft.UI.Xaml;

using Microsoft.UI.Composition;

using Microsoft.UI.Xaml.Automation;

using Microsoft.UI.Xaml.Controls;

using Microsoft.UI.Xaml.Controls.Primitives;

using Microsoft.UI.Xaml.Hosting;

using Microsoft.UI.Xaml.Input;

using Microsoft.UI.Xaml.Media;

using Microsoft.UI.Xaml.Media.Animation;

using mpv_winrt;

using mpv_winui.Infrastructure.Common.View;

using mpv_winui.Infrastructure.Common.Utils;

using mpv_winui.Infrastructure.Motion;

using mpv_winui.Domains.SettingsModel;
using mpv_winui.Domains.Settings.Controls;

using System;

using System.Diagnostics;

using System.Collections.Generic;

using System.Linq;

using Windows.Foundation;

using Windows.UI;



namespace mpv_winui.Domains.Playback

{

    public sealed partial class PlayerControl : UserControl

    {



        public delegate bool FullScreenRequestHandler();

        public delegate bool FullWindowRequestHandler();

        public delegate void OnPanelVisibleChangedHandler(bool hide);

        public delegate void OnPositionChangedHandler();



        public event FullScreenRequestHandler? OnFullScreenRequest;

        public event FullWindowRequestHandler? OnFullWindowRequest;

        public event OnPanelVisibleChangedHandler? OnPanelVisibleChanged;

        public event OnPositionChangedHandler? OnPositionChanged;

        /// <summary>

        /// Applies the user's control-bar skin.

        ///

        /// Three states, and the default is "no style" - the control draws its own

        /// template from PlayerControl.xaml. The two alternates are whole

        /// ControlTemplates in their own resource dictionaries, which is why this

        /// assigns a Style rather than setting properties.

        ///

        /// Idempotent: assigning the same Style twice is a no-op in WinUI, and this

        /// runs once per setting change rather than per frame.

        /// </summary>

        internal void ApplyPlayerStyle()

        {

            var style = AppContext.AppSetting.PlayerStyle;



            switch (style)

            {

                case AppSettings.PlayerStyle_Center:

                {

                    Style = Application.Current.Resources["CenterPlayerControlStyle"] as Style;

                    break;

                }



                case AppSettings.PlayerStyle_Compact:

                {

                    Style = Application.Current.Resources["CompactPlayerControlStyle"] as Style;

                    break;

                }



                default:

                {

                    Style = null;

                    break;

                }

            }

        }



        /// <summary>
        /// The coalesced position, for consumers that need the value rather than
        /// just "it moved" - the music page's lyric highlight is the only one.
        /// Separate from OnPositionChanged so existing subscribers are untouched.
        /// </summary>
        public event Action<double>? PositionTicked;



        public event EventHandler<(double HoverSec, double RelativeX, double RelativeY)>? PreviewUpdateRequested;

        public event EventHandler? PreviewClearRequested;




        private bool _controlPanelIsVisible = true;

        private bool _compactMode;

        private bool _isPiPHost;

        private bool _overlayMode;

        private readonly DispatcherTimer _hideDelayTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };

        private readonly DispatcherTimer _overlayIdleTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };

        private Point _lastOverlayActivity = new(double.NaN, double.NaN);

        private const double OverlayMoveThreshold = 5.0;

        private readonly DispatcherTimer _positionUpdateTimer;

        private readonly object _positionLock = new();

        private (double Position, double Duration)? _pendingPosition;

        private double _lastPolledPosition = double.NaN;

        private double _lastPolledDuration = double.NaN;

        private bool _hasError = false;

        private bool _isBuffering = false;

        private bool _isInScrubMode = false;

        private bool _isDragging = false;

        private bool _isHoveringProgress = false;

        private long _suppressBufferingUntil;

        private bool _sourceLoaded = false;

        private double[]? _cachedChapterTimes;

        private double _cachedChapterDuration = double.NaN;

        private double _lastChapterMarkWidth = double.NaN;

        private SolidColorBrush? _chapterTickBrush;



        private mpv_winrt.MpvPlayer? _mediaPlayer;



        public static readonly DependencyProperty FullWindowButtonVisibilityProperty = DependencyProperty.Register("FullWindowButtonVisibility", typeof(Visibility), typeof(PlayerControl), new PropertyMetadata(Visibility.Collapsed, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>

        {

            var control = (PlayerControl)d;

            control.FullWindowButton.Visibility = (Visibility)e.NewValue;

        }));



        public static readonly DependencyProperty NextTrackButtonVisibilityProperty = DependencyProperty.Register("NextTrackButtonVisibility", typeof(Visibility), typeof(PlayerControl), new PropertyMetadata(Visibility.Collapsed, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>

        {

            var control = (PlayerControl)d;

            control.NextTrackButton.Visibility = (Visibility)e.NewValue;

        }));



        public static readonly DependencyProperty IsNextTrackButtonEnabledProperty = DependencyProperty.Register("IsNextTrackButtonEnabled", typeof(bool), typeof(PlayerControl), new PropertyMetadata(true, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>

        {

            var control = (PlayerControl)d;

            control.NextTrackButton.IsEnabled = (bool)e.NewValue;

        }));



        public static readonly DependencyProperty PreviousTrackButtonVisibilityProperty = DependencyProperty.Register("PreviousTrackButtonVisibility", typeof(Visibility), typeof(PlayerControl), new PropertyMetadata(Visibility.Collapsed, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>

        {

            var control = (PlayerControl)d;

            control.PreviousTrackButton.Visibility = (Visibility)e.NewValue;

        }));



        public static readonly DependencyProperty IsPreviousTrackButtonEnabledProperty = DependencyProperty.Register("IsPreviousTrackButtonEnabled", typeof(bool), typeof(PlayerControl), new PropertyMetadata(true, (DependencyObject d, DependencyPropertyChangedEventArgs e) =>

        {

            var control = (PlayerControl)d;

            control.PreviousTrackButton.IsEnabled = (bool)e.NewValue;

        }));



        public PlayerControl()

        {

            this.InitializeComponent();

            ApplyLocalizedStrings();

            ApplyControlBarStyle();

            UpdatePiPBar();

            ActualThemeChanged += (_, _) => ApplyBarBackground();
            this.Loaded += PlayerControl_Loaded;

            this.Unloaded += PlayerControl_Unloaded;



            // Coalescing timer for event-driven time-pos updates: the native

            // observation can fire at frame rate, so the UI applies the

            // latest value at most ~10 times per second.

            _positionUpdateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };

        }



        /// <summary>
        /// True once a file is loaded. While false the whole bar is inert.
        ///
        /// The bar is the transport for what is playing, so with nothing playing
        /// there is no valid action on it - and it used to be fully interactive
        /// anyway, which let a click issue a seek or a volume change into an idle
        /// mpv and quietly change a setting that would apply to the NEXT file.
        /// Reported as "with no video loaded, every button in the bottom bar
        /// should be greyed out and not interactive".
        ///
        /// IsHitTestVisible rather than IsEnabled: a Grid has no enable state of
        /// its own to propagate, and IsEnabled on the container would grey the
        /// glyphs twice (once for the container, once for each button) - the bar
        /// would read as broken rather than as waiting. Opacity does the dimming
        /// once, and hit-testing is what actually stops the click.
        /// </summary>
        public void SetTransportEnabled(bool enabled)
        {
            if (_transportEnabled == enabled)
            {
                return;
            }

            _transportEnabled = enabled;

            ControlPanelGrid.IsHitTestVisible = enabled;

            ApplyTransportRestOpacity();
        }

        /// <summary>
        /// The opacity the bar sits at when nothing is animating.
        ///
        /// Every path that resets <c>ControlPanelGrid.Opacity</c> after an
        /// interrupted fade must come through here rather than writing 1. They used
        /// to write 1 directly, and three of them run immediately after
        /// <see cref="SetTransportEnabled"/> during startup: the reveal animation's
        /// completion wrote 1 over the 0.4 that marks the bar disabled, so the grey
        /// state existed for one frame and then vanished. The bar was still inert -
        /// only the visual state was lost, which is exactly how it was reported:
        /// the grey "全没用了".
        /// </summary>
        private void ApplyTransportRestOpacity()
        {
            ControlPanelGrid.Opacity = _transportEnabled ? 1.0 : DisabledTransportOpacity;
        }

        /// <summary>How far the bar dims while there is nothing for it to drive.</summary>
        private const double DisabledTransportOpacity = 0.4;

        private bool _transportEnabled = true;

        public void ApplyLocalizedStrings()

        {

            ToolTipService.SetToolTip(PiPButton, AppContext.AppLang.SettingsPiP);

            ToolTipService.SetToolTip(AudioMiniButton, AppContext.AppLang.AudioMiniPlayer);
            ToolTipService.SetToolTip(MusicQueueButton, AppContext.AppLang.ShellNavQueue);
            ToolTipService.SetToolTip(MusicLyricsButton, AppContext.AppLang.PanelLyrics);

            ToolTipService.SetToolTip(PlayPauseButton, AppContext.AppLang.Play);

            ToolTipService.SetToolTip(PreviousTrackButton, AppContext.AppLang.MorePreviousTrack);

            ToolTipService.SetToolTip(NextTrackButton, AppContext.AppLang.MoreNextTrack);

            ToolTipService.SetToolTip(SkipBackwardButton, AppContext.AppLang.MoreSkipBackward);

            ToolTipService.SetToolTip(SkipForwardButton, AppContext.AppLang.MoreSkipForward);

            ToolTipService.SetToolTip(ShuffleButton, AppContext.AppLang.MoreShuffle);

            ToolTipService.SetToolTip(VolumeMuteButton, AppContext.AppLang.PiPMute);

            ToolTipService.SetToolTip(VolumeSlider, AppContext.AppLang.ControlBarIconVolume);

            ToolTipService.SetToolTip(PlaybackRateButton, AppContext.AppLang.MorePlaybackRate);

            ToolTipService.SetToolTip(TrackSelectionButton, AppContext.AppLang.ControlBarIconTracks);

            ToolTipService.SetToolTip(ZoomButton, AppContext.AppLang.MoreZoom);

            ToolTipService.SetToolTip(FullWindowButton, AppContext.AppLang.MoreFullWindow);

            ToolTipService.SetToolTip(FullScreenButton, AppContext.AppLang.MoreFullScreen);

            ToolTipService.SetToolTip(ControlPanelButton, AppContext.AppLang.ControlBarIconPanel);

            AutomationProperties.SetName(ControlPanelButton, AppContext.AppLang.ControlBarIconPanel);

            ToolTipService.SetToolTip(MoreButton, AppContext.AppLang.ControlBarIconMore);

            UpdateTimeToggleAccessibility();



            // Flyout labels that XAML holds as English placeholders.

            ToolTipService.SetToolTip(AbLoopButton, AppContext.AppLang.ControlBarIconAbLoop);

            AutomationProperties.SetName(AbLoopButton, AppContext.AppLang.ControlBarIconAbLoop);

            UpdateAbLoopActionLabel();

            ToolTipService.SetToolTip(EqualizerButton, AppContext.AppLang.PanelEqualizer);

            AutomationProperties.SetName(EqualizerButton, AppContext.AppLang.PanelEqualizer);

            EqualizerTitle.Text = AppContext.AppLang.PanelEqualizer;

            EqualizerResetButton.Content = AppContext.AppLang.Reset;

            EqualizerOffButton.Content = AppContext.AppLang.Off;

            CustomRateItem.Text = AppContext.AppLang.CustomRate;

            ToolTipService.SetToolTip(DelayButton, AppContext.AppLang.PanelDelay);

            AutomationProperties.SetName(DelayButton, AppContext.AppLang.PanelDelay);

            DelayTitle.Text = AppContext.AppLang.PanelDelay;

            AudioDelayLabel.Text = AppContext.AppLang.SettingsAudioDelay;

            SubDelayLabel.Text = AppContext.AppLang.SettingsSubDelay;

            AutomationProperties.SetName(AudioDelaySlider, AppContext.AppLang.SettingsAudioDelay);

            AutomationProperties.SetName(SubDelaySlider, AppContext.AppLang.SettingsSubDelay);

            DelayResetButton.Content = AppContext.AppLang.Reset;



            // Keyboard/screen-reader names (XAML holds English placeholders).

            AutomationProperties.SetName(ProgressSlider, AppContext.AppLang.ControlBarIconPlayback);

            AutomationProperties.SetName(PlayPauseButton, AppContext.AppLang.Play);

            AutomationProperties.SetName(PreviousTrackButton, AppContext.AppLang.MorePreviousTrack);

            AutomationProperties.SetName(NextTrackButton, AppContext.AppLang.MoreNextTrack);

            AutomationProperties.SetName(SkipBackwardButton, AppContext.AppLang.MoreSkipBackward);

            AutomationProperties.SetName(SkipForwardButton, AppContext.AppLang.MoreSkipForward);

            AutomationProperties.SetName(ShuffleButton, AppContext.AppLang.MoreShuffle);

            // RepeatButton is hidden (mode button reuses it) but stays in

            // the tree; give it a localized name for screen readers.

            AutomationProperties.SetName(RepeatButton, AppContext.AppLang.MoreRepeat);

            ToolTipService.SetToolTip(RepeatButton, AppContext.AppLang.MoreRepeat);

            AutomationProperties.SetName(VolumeMuteButton, AppContext.AppLang.PiPMute);

            AutomationProperties.SetName(VolumeSlider, AppContext.AppLang.ControlBarIconVolume);

            AutomationProperties.SetName(PlaybackRateButton, AppContext.AppLang.MorePlaybackRate);

            AutomationProperties.SetName(TrackSelectionButton, AppContext.AppLang.ControlBarIconTracks);

            AutomationProperties.SetName(ZoomButton, AppContext.AppLang.MoreZoom);

            AutomationProperties.SetName(PiPButton, AppContext.AppLang.SettingsPiP);

            AutomationProperties.SetName(AudioMiniButton, AppContext.AppLang.AudioMiniPlayer);
            AutomationProperties.SetName(MusicQueueButton, AppContext.AppLang.ShellNavQueue);
            AutomationProperties.SetName(MusicLyricsButton, AppContext.AppLang.PanelLyrics);

            AutomationProperties.SetName(FullWindowButton, AppContext.AppLang.MoreFullWindow);

            AutomationProperties.SetName(FullScreenButton, AppContext.AppLang.MoreFullScreen);

            AutomationProperties.SetName(MoreButton, AppContext.AppLang.ControlBarIconMore);

            // This method just reset ShuffleButton's name to the generic "Shuffle"
            // string; re-apply the real playback mode so the direct button and its
            // video More row keep the same current-mode label after a language change.
            if (_mediaPlayer is not null)
            {
                UpdatePlaybackModeUI();
            }
        }



        private void OnAppSettingChanged(string key, object? value)

        {

            if (key == nameof(AppContext.AppSetting.PlayerStyle))

            {

                // The skin is a Style on this control, so it is applied here rather

                // than by the page: the settings window has no reference to the

                // page, and routing it through the page would be a second path for

                // one setting.

                DispatcherQueue.TryEnqueue(() => { ApplyPlayerStyle(); ApplyControlBarStyle(); });

            }

            else if (key == nameof(AppContext.AppSetting.VolumeMax))

            {

                VolumeSlider.Maximum = Math.Max(100, Convert.ToInt32(value));

            }

            else if (key == nameof(AppContext.AppSetting.WindowPiP))

            {

                DispatcherQueue.TryEnqueue(() =>

                {

                    UpdatePiPButton();

                    UpdatePiPBar();

                });

            }

            else if (key == nameof(AppContext.AppSetting.ControlBarProfiles)
                || key == nameof(AppContext.AppSetting.ControlBarLayout)

                || key == nameof(AppContext.AppSetting.ControlBarHiddenIconsClassic)

                || key == nameof(AppContext.AppSetting.ControlBarHiddenIconsModernX)

                || key == nameof(AppContext.AppSetting.ControlBarCustomOrderClassic)

                || key == nameof(AppContext.AppSetting.ControlBarCustomOrderModernX)

                || key == nameof(AppContext.AppSetting.ControlBarZonesClassic)

                || key == nameof(AppContext.AppSetting.ControlBarZonesModernX))

            {

                DispatcherQueue.TryEnqueue(() =>
                {
                    _profiles = null;
                    ApplyControlBarStyle();
                });

            }

        }



        private void ProgressSlider_GotFocus(object sender, RoutedEventArgs e) => mpv_winui.AppContext.UiFocusInSlider = true;

        private void ProgressSlider_LostFocus(object sender, RoutedEventArgs e) => mpv_winui.AppContext.UiFocusInSlider = false;

        private void VolumeSlider_GotFocus(object sender, RoutedEventArgs e) => mpv_winui.AppContext.UiFocusInSlider = true;

        private void VolumeSlider_LostFocus(object sender, RoutedEventArgs e) => mpv_winui.AppContext.UiFocusInSlider = false;



        // Right-side time: click toggles between total duration and the

        // remaining time (minus-prefixed), like mainstream players.

        private bool _showRemainingTime;



        private void UpdateTimeTexts(double position, double duration)

        {

            TimeElapsedElement.Text = FormatTime(position);

            TimeRemainingElement.Text = _showRemainingTime && duration > 0

                ? "-" + FormatTime(Math.Max(0, duration - position))

                : FormatTime(duration);

            CompactTimeText.Text = $"{FormatCompactTime(position)}/{FormatCompactTime(duration)}";

        }



        private void TimeRemainingElement_Click(object sender, RoutedEventArgs e)

        {

            _showRemainingTime = !_showRemainingTime;

            UpdateTimeToggleAccessibility();

            UpdateTimeTexts(MediaPlayer?.Position() ?? 0.0, MediaPlayer?.Duration() ?? 0.0);

        }



        private void UpdateTimeToggleAccessibility()

        {

            var hint = _showRemainingTime ? AppContext.AppLang.TimeShowTotal : AppContext.AppLang.TimeShowRemaining;

            ToolTipService.SetToolTip(TimeRemainingButton, hint);

            AutomationProperties.SetName(TimeRemainingButton, hint);

        }



        private static string FormatCompactTime(double seconds)

        {

            if (seconds < 0)

            {

                seconds = 0;

            }



            var ts = TimeSpan.FromSeconds(seconds);

            return ts.TotalHours >= 1

                ? $"{(int)ts.TotalHours:D2}.{ts.Minutes:D2}.{ts.Seconds:D2}"

                : $"{ts.Minutes:D2}.{ts.Seconds:D2}";

        }





        public mpv_winrt.MpvPlayer? MediaPlayer

        {

            get

            {

                return _mediaPlayer;

            }

            set

            {

                if (_mediaPlayer != value)

                {

                    RemoveEventListeners();



                    _mediaPlayer = value;



                    if (null != value)

                    {

                        AddEventListeners();



                        UpdatePlaybackModeUI();

                        UpdateAbLoopActionLabel();

                        UpdatePlaybackRateUI(value.PlaybackSpeed());

                        // The slider must reach every level volume-max allows,

                        // otherwise hotkey/wheel volume above 100 displays as

                        // a pinned 100 on the slider.

                        VolumeSlider.Maximum = Math.Max(100, AppContext.AppSetting.VolumeMax);

                        VolumeSlider.Value2 = _mediaPlayer?.Volume() ?? 50;



                        // Initialize time/progress from the current media state.

                        // The position timer only refreshes while playing, so a

                        // control created while paused (e.g. the PiP window)

                        // would otherwise keep the placeholder "00.00/00.00".

                        UpdateProgressSliderValue(value.Position(), value.Duration());

                        UpdateTimeTexts(value.Position(), value.Duration());

                        UpdateChapterMarks();

                    }

                }

            }

        }



        public Visibility FullWindowButtonVisibility

        {

            get

            {

                return (Visibility)GetValue(FullWindowButtonVisibilityProperty);

            }

            set

            {

                SetValue(FullWindowButtonVisibilityProperty, value);

            }

        }



        public Visibility NextTrackButtonVisibility

        {

            get

            {

                return (Visibility)GetValue(NextTrackButtonVisibilityProperty);

            }

            set

            {

                SetValue(NextTrackButtonVisibilityProperty, value);

            }

        }



        public bool IsNextTrackButtonEnabled

        {

            get

            {

                return (bool)GetValue(IsNextTrackButtonEnabledProperty);

            }

            set

            {

                SetValue(IsNextTrackButtonEnabledProperty, value);

            }

        }



        public Visibility PreviousTrackButtonVisibility

        {

            get

            {

                return (Visibility)GetValue(PreviousTrackButtonVisibilityProperty);

            }

            set

            {

                SetValue(PreviousTrackButtonVisibilityProperty, value);

            }

        }



        public bool IsPreviousTrackButtonEnabled

        {

            get

            {

                return (bool)GetValue(IsPreviousTrackButtonEnabledProperty);

            }

            set

            {

                SetValue(IsPreviousTrackButtonEnabledProperty, value);

            }

        }



        /// <summary>
        /// Raised on any transport interaction, before the interaction's own
        /// meaning runs.
        ///
        /// The page uses it for one thing: while the library is up over a running
        /// video, the first press of ANY transport button returns to the video
        /// and then does what it was asked. Driving the bar from the browse
        /// screen is otherwise a blind interaction - you are looking at a grid
        /// while seeking a picture you cannot see. Reported as "if there is video
        /// loaded, clicking any button on the bar should go back to the video page
        /// first and then do the thing".
        ///
        /// Raised from the control rather than wired per button in the page:
        /// there are a dozen buttons, three of them are rebuilt into different
        /// CommandBars by the layout engine, and a handler list that has to be
        /// kept in step with them is how a new button silently escapes.
        /// </summary>
        public event EventHandler? TransportInteraction;

        /// <summary>
        /// The bar's single interaction funnel.
        ///
        /// PointerPressed rather than each button's Click: the press is what
        /// should bring the video back, and awaiting a Click would mean the
        /// button had already acted on a screen the user cannot see. Handled is
        /// deliberately left false so the press still reaches the button that was
        /// actually hit.
        /// </summary>
        private void ControlPanelGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // The grid is the bar's whole background, so this fires for every press that
            // lands on the bar - the empty space between two buttons included. Firing on
            // those is what made the bar read as one large "back to the video" surface: a
            // press that hit nothing still pulled the picture out from under the library.
            // Only a press that landed on a control counts, and the peek card is one, so
            // clicking the thumbnail still does exactly what it looks like it does.
            if (e.OriginalSource is not DependencyObject source
                || FindButtonAncestor(source) is null)
            {
                return;
            }

            TransportInteraction?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Walks up from whatever the press hit until it finds the control it belongs to.</summary>
        private static ButtonBase? FindButtonAncestor(DependencyObject source)
        {
            for (var node = source; node is not null; node = VisualTreeHelper.GetParent(node))
            {
                if (node is ButtonBase button)
                {
                    return button;
                }
            }

            return null;
        }

        private void PlayerControl_Loaded(object sender, RoutedEventArgs e)

        {
            if (_appearancePreview) { RefreshAppearancePreview(); return; }
            _profiles = null;
            ApplyControlBarStyle();

            // Re-hook media events on every load: Unloaded removes them, so a

            // reload cycle (fullscreen presenter switch, window hide/restore,

            // navigation) would otherwise leave the bar dead (volume/repeat/

            // shuffle/duration/seek updates stop). Remove-then-add keeps the

            // subscription exactly once even when the MediaPlayer setter has

            // already subscribed.

            RemoveEventListeners();

            AddEventListeners();



            RootGrid.PointerMoved += RootGrid_PointerMoved;

            PiPButton.Click += OnPiPClick;

            AudioMiniButton.Click += OnAudioMiniClick;

            AppContext.SettingChanged += OnAppSettingChanged;

            AppContext.LanguageChanged += OnLanguageChanged;

            PlayPauseButton.Click += OnPlayPauseClick;

            SkipBackwardButton.Click += SkipBackwardButton_Click;

            SkipForwardButton.Click += SkipForwardButton_Click;

            VolumeMuteButton.Click += OnMuteClick;


            FullScreenButton.Click += OnFullScreenClick;

            FullWindowButton.Click += FullWindowButton_Click;

            ShuffleButton.Click += OnPlaybackModeClick;

            TrackSelectionButton.Click += TrackSelectionButton_Click;

            ZoomButton.Click += ZoomButton_Click;

            PreviousTrackButton.Click += PreviousTrackButton_Click;

            NextTrackButton.Click += NextTrackButton_Click;



            foreach (var item in PlaybackRateFlyout.Items)

            {

                if (item is MenuFlyoutItem menuFlyoutItem)

                {

                    menuFlyoutItem.Click += PlaybackRateFlyout_MenuFlyoutItem_Click;

                }

            }



            TimeElapsedElement.Text = "00:00";

            TimeRemainingElement.Text = "00:00";

            CompactTimeText.Text = "00.00/00.00";

            ProgressSlider.ValueChanged += OnPositionSliderValueChanged;

            ProgressSlider.PointerPressed += ProgressSlider_PointerPressed;

            ProgressSlider.PointerReleased += ProgressSlider_PointerReleased;

            ProgressSlider.Tapped += ProgressSlider_Tapped;

            DelayFlyout.Opened += DelayFlyout_Opened;

            ProgressSlider.GotFocus += ProgressSlider_GotFocus;

            ProgressSlider.LostFocus += ProgressSlider_LostFocus;

            VolumeSlider.GotFocus += VolumeSlider_GotFocus;

            VolumeSlider.LostFocus += VolumeSlider_LostFocus;

            if (AppContext.AppSetting.EnableVideoPreview || AppContext.AppSetting.EnableVideoBuiltInPreview)

            {

                ProgressSlider.PointerEntered += ProgressSlider_PointerEntered;

                ProgressSlider.PointerMoved += ProgressSlider_PointerMoved;

                ProgressSlider.PointerExited += ProgressSlider_PointerExited;

            }



            VolumeSlider.ValueChanged2 += OnVolumeSliderValueChanged;



            _positionUpdateTimer.Tick += OnPositionUpdateTimerTick;

            _overlayIdleTimer.Tick += OverlayIdleTimer_Tick;



            UpdateToolbarVisibility(ActualWidth);



            this.SizeChanged += PlayerControl_SizeChanged;



            if (_mediaPlayer is { } player)

            {

                VolumeSlider.Value2 = player.Volume();

                UpdateProgressSliderValue(player.Position(), player.Duration());

                UpdateTimeTexts(player.Position(), player.Duration());

            }

        }



        private void PlayerControl_Unloaded(object sender, RoutedEventArgs e)

        {
            if (_appearancePreview) return;
            DismissQuickControls();

            PiPButton.Click -= OnPiPClick;

            AudioMiniButton.Click -= OnAudioMiniClick;

            RootGrid.PointerMoved -= RootGrid_PointerMoved;

            AppContext.SettingChanged -= OnAppSettingChanged;

            AppContext.LanguageChanged -= OnLanguageChanged;

            PlayPauseButton.Click -= OnPlayPauseClick;

            SkipBackwardButton.Click -= SkipBackwardButton_Click;

            SkipForwardButton.Click -= SkipForwardButton_Click;

            VolumeMuteButton.Click -= OnMuteClick;


            FullScreenButton.Click -= OnFullScreenClick;

            FullWindowButton.Click -= FullWindowButton_Click;

            ShuffleButton.Click -= OnPlaybackModeClick;

            foreach (var item in PlaybackRateFlyout.Items)

            {

                if (item is MenuFlyoutItem menuFlyoutItem)

                {

                    menuFlyoutItem.Click -= PlaybackRateFlyout_MenuFlyoutItem_Click;

                }

            }



            ClearPlaybackRateSubmenuItems();

            ClearPlaybackModeMenuItem();

            ClearFullWindowMenuItem();

            ClearFullScreenMenuItem();

            ClearZoomFlyoutItems();

            ClearZoomSubmenuItems();

            ClearAbLoopMenuItem();



            ProgressSlider.ValueChanged -= OnPositionSliderValueChanged;

            ProgressSlider.PointerPressed -= ProgressSlider_PointerPressed;

            ProgressSlider.PointerReleased -= ProgressSlider_PointerReleased;

            ProgressSlider.Tapped -= ProgressSlider_Tapped;

            DelayFlyout.Opened -= DelayFlyout_Opened;

            ProgressSlider.GotFocus -= ProgressSlider_GotFocus;

            ProgressSlider.LostFocus -= ProgressSlider_LostFocus;

            VolumeSlider.GotFocus -= VolumeSlider_GotFocus;

            VolumeSlider.LostFocus -= VolumeSlider_LostFocus;

            ProgressSlider.PointerEntered -= ProgressSlider_PointerEntered;

            ProgressSlider.PointerMoved -= ProgressSlider_PointerMoved;

            ProgressSlider.PointerExited -= ProgressSlider_PointerExited;



            VolumeSlider.ValueChanged2 -= OnVolumeSliderValueChanged;



            SizeChanged -= PlayerControl_SizeChanged;

            _positionUpdateTimer.Stop();

            _positionUpdateTimer.Tick -= OnPositionUpdateTimerTick;

            _overlayIdleTimer.Stop();

            _overlayIdleTimer.Tick -= OverlayIdleTimer_Tick;

            _hideDelayTimer.Stop();

            _hideDelayTimer.Tick -= HideDelayTimer_Tick;

            StopPanelAnimations();


            RemoveEventListeners();

        }



        private void AddEventListeners()

        {

            _mediaPlayer?.FileLoaded += MediaPlayer_MediaOpened;

            // FileFailed, not PlaybackFailed. The latter is the pre-c49b461
            // name for this event and the component has not raised it since
            // that refactor renamed the raise to m_fileFailedEvent; the C#
            // side kept subscribing to the old name, so a file that failed to
            // load never reached MediaPlayer_MediaFailed and the Error visual
            // state was unreachable. The arg type differs in name only --
            // both runtimeclasses carry one String Message.
            _mediaPlayer?.FileFailed += MediaPlayer_MediaFailed;

            _mediaPlayer?.PlaybackStateChanged += PlaybackSession_PlaybackStateChanged;

            _mediaPlayer?.SeekStarted += PlaybackSession_SeekingStarted;

            _mediaPlayer?.PlaybackRestarted += PlaybackSession_SeekingEnded;

            _mediaPlayer?.VolumeChanged += PlaybackSession_VolumeChanged;

            // No Seeked subscription: the component declares that event but has
            // not raised it since c49b461 renamed the raise to
            // m_seekStartedEvent. Subscribing was a no-op that read as a live
            // handler -- the seek-finished state is already covered by
            // PlaybackRestarted (PlaybackSession_SeekingEnded clears buffering
            // and refreshes the UI). tools/check-winrt-events.py fails the build
            // if this is ever re-added without a raise behind it.

            _mediaPlayer?.LoopFileChanged += MediaPlayer_RepeatStateChanged;

            _mediaPlayer?.LoopPlaylistChanged += MediaPlayer_RepeatStateChanged;

            _mediaPlayer?.ShuffleChanged += MediaPlayer_ShuffleEnabledChanged;

            _mediaPlayer?.PositionChanged += PlaybackSession_PositionChanged;

            _mediaPlayer?.SpeedChanged += PlaybackSession_SpeedChanged;

            ObserveAbLoopPoints();

        }



        private void RemoveEventListeners()

        {

            _mediaPlayer?.FileLoaded -= MediaPlayer_MediaOpened;

            _mediaPlayer?.FileFailed -= MediaPlayer_MediaFailed;

            _mediaPlayer?.PlaybackStateChanged -= PlaybackSession_PlaybackStateChanged;

            _mediaPlayer?.SeekStarted -= PlaybackSession_SeekingStarted;

            _mediaPlayer?.PlaybackRestarted -= PlaybackSession_SeekingEnded;

            _mediaPlayer?.VolumeChanged -= PlaybackSession_VolumeChanged;

            _mediaPlayer?.LoopFileChanged -= MediaPlayer_RepeatStateChanged;

            _mediaPlayer?.LoopPlaylistChanged -= MediaPlayer_RepeatStateChanged;

            _mediaPlayer?.ShuffleChanged -= MediaPlayer_ShuffleEnabledChanged;

            _mediaPlayer?.PositionChanged -= PlaybackSession_PositionChanged;

            _mediaPlayer?.SpeedChanged -= PlaybackSession_SpeedChanged;

            UnobserveAbLoopPoints();

        }



        private void NextTrackButton_Click(object? sender, RoutedEventArgs? e)

        {

            _mediaPlayer?.PlaylistNext();

        }



        private void PreviousTrackButton_Click(object? sender, RoutedEventArgs? e)

        {

            _mediaPlayer?.PlaylistPrevious();

        }



        /// <summary>Native checkable entries in the direct zoom flyout, rebuilt
        /// on every ZoomButton_Click; never used as a source of truth.</summary>
        private readonly List<ToggleMenuFlyoutItem> _zoomFlyoutItems = [];

        /// <summary>Native checkable clones in More → Zoom, rebuilt on every
        /// MoreFlyout_Opening; cleared and detached with the rest of More.</summary>
        private readonly List<ToggleMenuFlyoutItem> _zoomSubmenuItems = [];

        private static void ClearZoomItems(List<ToggleMenuFlyoutItem> items, RoutedEventHandler onClick)
        {
            foreach (var item in items)
            {
                item.Click -= onClick;
            }
            items.Clear();
        }

        private void ClearZoomFlyoutItems() => ClearZoomItems(_zoomFlyoutItems, ZoomSelectionMenu_Click);

        private void ClearZoomSubmenuItems() => ClearZoomItems(_zoomSubmenuItems, ZoomSelectionMenu_Click);

        /// <summary>The one live state read: mpv's own reported
        /// video-aspect-override string, or null when unavailable.</summary>
        private string? ReadZoomAspectReadback()
        {
            if (_mediaPlayer is null)
            {
                return null;
            }

            return _mediaPlayer.TryGetPropertyString(AspectRatioOverrideMenuState.PropertyName, out var raw)
                ? raw
                : null;
        }

        private void ZoomButton_Click(object sender, RoutedEventArgs e)
        {
            ZoomSelectionFlyout.Items.Clear();
            AddZoomOptions(ZoomSelectionFlyout.Items, ZoomSelectionMenu_Click, _zoomFlyoutItems);

            if (sender is MenuFlyoutItem)
            {
                ZoomSelectionFlyout.ShowAt(ZoomButton);
            }
        }

        /// <summary>Single source of the aspect-ratio presets shared by the
        /// direct zoom flyout and the narrow-window overflow submenu. Each row
        /// is a native WinUI ToggleMenuFlyoutItem; its check is seeded from
        /// mpv's live readback on every rebuild, never from a remembered click.
        /// An unknown or custom override leaves every preset clear.</summary>
        internal void AddZoomOptions(
            IList<MenuFlyoutItemBase> items,
            RoutedEventHandler onClick,
            List<ToggleMenuFlyoutItem> owner)
        {
            ClearZoomItems(owner, onClick);
            var readback = ReadZoomAspectReadback();
            foreach (var (label, tag) in new[]
                     {
                         (AppContext.AppLang.MoreZoomAuto, AspectRatioOverrideMenuState.AutoTag),
                         ("4:3", AspectRatioOverrideMenuState.Ratio43Tag),
                         ("16:9", AspectRatioOverrideMenuState.Ratio169Tag),
                         ("16:10", AspectRatioOverrideMenuState.Ratio1610Tag),
                     })
            {
                var item = new ToggleMenuFlyoutItem
                {
                    Text = label,
                    Tag = tag,
                    IsChecked = AspectRatioOverrideMenuState.IsChecked(readback, tag),
                };
                item.Click += onClick;
                owner.Add(item);
                items.Add(item);
            }
        }

        private void ZoomSelectionMenu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuFlyoutItemBase item && item.Tag is string ar)
            {
                _mediaPlayer?.SetAspectRatio(ar);
                SyncZoomOptionItems();
            }
        }

        /// <summary>Reconciles WinUI's pre-Click toggle with mpv's actual
        /// readback: re-picking the same preset stays ticked; a failed or
        /// unknown read leaves no preset ticked.</summary>
        private void SyncZoomOptionItems()
        {
            var readback = ReadZoomAspectReadback();
            SyncZoomItems(_zoomFlyoutItems, readback);
            SyncZoomItems(_zoomSubmenuItems, readback);
        }

        private static void SyncZoomItems(List<ToggleMenuFlyoutItem> items, string? readback)
        {
            foreach (var item in items)
            {
                if (item.Tag is string tag)
                {
                    item.IsChecked = AspectRatioOverrideMenuState.IsChecked(readback, tag);
                }
            }
        }



        private void TrackSelectionButton_Click(object sender, RoutedEventArgs e)

        {

            if (_mediaPlayer == null)

            {

                return;

            }



            try

            {

                TrackSelectorControl.VideoTrackSelected -= TrackSelectorControl_VideoTrackSelected;

                TrackSelectorControl.LoadVideoTracks(_mediaPlayer?.GetVideoTracks() ?? []);

                TrackSelectorControl.VideoTrackSelected += TrackSelectorControl_VideoTrackSelected;

            }

            catch (Exception ex)

            {

                Debug.WriteLine($"TrackSelectionButton_Click video error: {ex.Message}");

            }



            try

            {

                TrackSelectorControl.SubtitleTrackSelected -= TrackSelectorControl_SubtitleTrackSelected;

                TrackSelectorControl.LoadSubtitleTracks(_mediaPlayer?.GetSubtitleTracks() ?? [], AppContext.AppLang.Off);

                TrackSelectorControl.SubtitleTrackSelected += TrackSelectorControl_SubtitleTrackSelected;

            }

            catch (Exception ex)

            {

                Debug.WriteLine($"TrackSelectionButton_Click sub error: {ex.Message}");

            }



            try

            {

                TrackSelectorControl.AudioTrackSelected -= TrackSelectorControl_AudioTrackSelected;

                TrackSelectorControl.LoadAudioTracks(_mediaPlayer?.GetAudioTracks() ?? []);

                TrackSelectorControl.AudioTrackSelected += TrackSelectorControl_AudioTrackSelected;

            }

            catch (Exception ex)

            {

                Debug.WriteLine($"TrackSelectionButton_Click audio error: {ex.Message}");

            }



            try

            {

                TrackSelectorControl.SecondSubTrackSelected -= TrackSelectorControl_SecondSubTrackSelected;

                // The second-subtitle picker is a second slot over the same
                // native subtitle track list; mpv has no separate list for it.
                TrackSelectorControl.LoadSecondSubtitleTracks(_mediaPlayer?.GetSubtitleTracks() ?? [], _mediaPlayer?.CurrentSecondSubtitleTrack() ?? -1, AppContext.AppLang.Off);

                TrackSelectorControl.SecondSubTrackSelected += TrackSelectorControl_SecondSubTrackSelected;

                TrackSelectorControl.SetSecondSubVisibility(true);

            }

            catch (Exception ex)

            {

                Debug.WriteLine($"TrackSelectionButton_Click second-sub error: {ex.Message}");

            }

            // The button no longer carries a Flyout, so the popup is opened here
            // instead of by the framework -- and it is opened after the lists
            // above have been filled, not before.
            OpenTrackSelector(_trackSelectorAnchor ?? TrackSelectionButton);

        }



        private void TrackSelectorControl_VideoTrackSelected(object? sender, int trackIndex)

        {

            _mediaPlayer?.CurrentVideoTrack(trackIndex);

        }



        private void TrackSelectorControl_SubtitleTrackSelected(object? sender, int trackIndex)

        {

            _mediaPlayer?.CurrentSubtitleTrack(trackIndex);

        }



        private void TrackSelectorControl_AudioTrackSelected(object? sender, int trackIndex)

        {

            _mediaPlayer?.CurrentAudioTrack(trackIndex);

        }



        private void TrackSelectorControl_SecondSubTrackSelected(object? sender, int trackIndex)

        {

            _mediaPlayer?.CurrentSecondSubtitleTrack(trackIndex);

        }



        private void PlaybackRateFlyout_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)

        {

            if (_mediaPlayer == null || sender is not MenuFlyoutItem item)

            {

                return;

            }

            if (item.Tag is string tag && tag == "custom")

            {

                CustomRateItem_Click(sender, e);

                return;

            }

            if (double.TryParse(item.Tag?.ToString(), out double speed))

            {

                _mediaPlayer.PlaybackSpeed(speed);
                // ToggleMenuFlyoutItem flips before Click; reconcile from the actual speed so
                // re-selecting the active preset (no SpeedChanged) never leaves it unchecked.
                UpdatePlaybackRateUI(_mediaPlayer.PlaybackSpeed());

            }

        }



        private void PlaybackSession_SpeedChanged(SpeedChangedEventArgs args)

        {

            DispatcherQueue.RunAsync(() => UpdatePlaybackRateUI(args.Speed));

        }



        /// <summary>

        /// Marks the matching rate preset in the flyout and shows the current

        /// speed in the button tooltip; keeps the UI in sync when speed is

        /// changed from mpv commands (menu/input.conf) as well as the flyout.

        /// </summary>

        private void UpdatePlaybackRateUI(double speed)

        {

            foreach (var item in PlaybackRateFlyout.Items.Concat<MenuFlyoutItemBase>(_playbackRateSubmenuItems))

            {

                if (item is ToggleMenuFlyoutItem toggle

                    && item.Tag is string tag

                    && tag != "custom"

                    && double.TryParse(tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var preset))

                {

                    toggle.IsChecked = Math.Abs(preset - speed) < 0.001;

                }

            }

            var label = speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

            ToolTipService.SetToolTip(PlaybackRateButton, $"{AppContext.AppLang.MorePlaybackRate} — {label}x");

        }





        private void SkipForwardButton_Click(object sender, RoutedEventArgs e)

        {

            Forward();

        }



        private void SkipBackwardButton_Click(object sender, RoutedEventArgs e)

        {

            Backward();

        }



        public void Forward()

        {

            SeekRelative(10);

        }



        /// <summary>
        /// Relative seeks are queued by mpv so repeated presses build on its seek target.
        /// </summary>
        private void SeekRelative(double delta)
        {
            if (_mediaPlayer is null)
            {
                return;
            }

            _mediaPlayer.CommandString("seek " + delta.ToString(System.Globalization.CultureInfo.InvariantCulture) + " relative+exact");
        }

        public void Backward()

        {

            SeekRelative(-10);

        }



        private void PlaybackSession_PlaybackStateChanged(mpv_winrt.PlaybackStateChangedEventArgs args)

        {

            DispatcherQueue.RunAsync(() =>

            {

                if (!(MediaPlayer?.IsPaused() ?? true))

                {

                    _positionUpdateTimer.Stop();

                    lock (_positionLock)

                    {

                        _pendingPosition = null;

                    }

                }



                // The parameter is "is the playback paused"; passing the negated
                // value made PlayState/PauseState swap, so the button showed a
                // play glyph while playing and a pause glyph while paused.
                UpdatePlayPauseUI(MediaPlayer?.IsPaused() ?? true, true);

            });

        }



        private void MediaPlayer_MediaOpened()

        {

            _hasError = false;

            _sourceLoaded = true;

            DispatcherQueue.RunAsync(() =>

            {

                InvalidateChapterCache();

                UpdateChapterMarks(force: true);
                UpdateAbLoopMarks();

                var duration = MediaPlayer?.Duration() ?? 0.0;

                UpdateProgressSliderValue(0, duration);

                if (duration > 0)

                {

                    ApplySliderStep();

                }



                UpdatePlaybackStatusUI(false);


                UpdateVolumeUI(false);

            });

        }



        // MediaPlayer_Seeked was here. It became unreachable when c49b461 renamed
        // the native raise from m_seekedEvent to m_seekStartedEvent, and it was
        // kept for one round "as a record of what it did" -- which was a mistake:
        // a dead method is not documentation, and its presence suggested the
        // seek-finished path was handled there when it is handled by
        // PlaybackSession_SeekingEnded. Deleted, with the reasoning recorded in
        // the subscription site above and in tools/check-winrt-events.py.



        private void ApplySliderStep()
        {
            // Keys seek by time, independent of how long the film is.
            ProgressSlider.SmallChange = 5;
            ProgressSlider.LargeChange = 30;
            ProgressSlider.StepFrequency = 1;
        }

        private void MediaPlayer_MediaFailed(FileFailedEventArgs args)

        {

            _hasError = true;

            _sourceLoaded = false;



            DispatcherQueue.RunAsync(() =>

            {

                ErrorTextBlock.Text = args.Message;

                UpdatePlaybackStatusUI(true);

            });

        }



        private void PlaybackSession_SeekingStarted()

        {

            // Local files briefly enter mpv's buffering state when seeking;

            // do not flash the loading strip for user-initiated scrubs.

            if (_isDragging || Environment.TickCount64 < _suppressBufferingUntil)

            {

                return;

            }

            _isBuffering = true;

            DispatcherQueue.RunAsync(() => { UpdatePlaybackStatusUI(true); });

        }



        private void PlaybackSession_SeekingEnded()

        {

            _isBuffering = false;

            DispatcherQueue.RunAsync(() => { UpdatePlaybackStatusUI(true); });

        }



        private void PlaybackSession_VolumeChanged(VolumeChangedEventArgs args)

        {

            DispatcherQueue.RunAsync(() =>

            {

                VolumeSlider.Value2 = (int)args.Volume;

                UpdateVolumeUI(true);

            });

        }



        private void MediaPlayer_RepeatStateChanged()

        {

            DispatcherQueue.RunAsync(UpdatePlaybackModeUI);

        }



        private void MediaPlayer_ShuffleEnabledChanged()

        {

            DispatcherQueue.RunAsync(UpdatePlaybackModeUI);

        }



        private void OnPlayPauseClick(object sender, RoutedEventArgs e)

        {

            TogglePlay();

        }



        public void TogglePlay()

        {

            if (MediaPlayer == null)

            {

                return;

            }



            if (!MediaPlayer.IsPaused())

            {

                MediaPlayer?.Pause();

            }

            else

            {

                MediaPlayer?.Play();

            }

        }



        /// <summary>True while the compact-bar volume flyout is open: the

        /// overlay bar must not retract under a user who is dragging its

        /// slider (pointer events land on the popup, not this control).</summary>

        private bool _volumeFlyoutOpen;



        private void OnMuteClick(object sender, RoutedEventArgs e)

        {

            if (MediaPlayer == null)

            {

                return;

            }



            // The PiP compact bar always shows the horizontal slider, so this

            // flyout is only reached when the main window's volume strip is

            // hidden through the control-bar customization.

            if (VolumeSliderContainer.Visibility != Visibility.Visible)

            {

                var control = new VolumeFlyoutControl(MediaPlayer);

                // Same chrome as the track selector and the More menu
                // (MpvPlayerPopupPresenterStyle). The strip is the only consumer
                // that adds size bounds of its own: it is a fixed 56x176 control,
                // and left to itself the presenter shrink-wraps it and cuts the
                // thumb and the foot of the track off.

                var presenterStyle = new Style(typeof(FlyoutPresenter))

                {

                    BasedOn = (Style)Application.Current.Resources["MpvPlayerPopupPresenterStyle"],

                };

                presenterStyle.Setters.Add(new Setter(FlyoutPresenter.PaddingProperty, new Thickness(4)));

                presenterStyle.Setters.Add(new Setter(FlyoutPresenter.MinWidthProperty, 0d));

                // The strip is a fixed 56x176. Left to itself the presenter
                // shrink-wraps it and the thumb and the foot of the track are
                // cut off, so give it the strip's own height as both a floor and
                // a generous ceiling -- the earlier version handed the presenter
                // numbers derived from what happened to fit, which is how the
                // strip ended up smaller than its contents.
                presenterStyle.Setters.Add(new Setter(FlyoutPresenter.MinHeightProperty, 168d));
                presenterStyle.Setters.Add(new Setter(FlyoutPresenter.MaxHeightProperty, 240d));

                var flyout = new Flyout

                {

                    Content = control,

                    Placement = FlyoutPlacementMode.Top,

                    FlyoutPresenterStyle = presenterStyle,

                };

                _volumeFlyoutOpen = true;

                flyout.Closed += (_, _) => _volumeFlyoutOpen = false;

                // Centred on the button, so the strip reads as belonging to the
                // icon that opened it. This used to be nudged right by the
                // button's width plus 12, to keep a left-edge button's flyout
                // inside the window; that nudge is exactly what put the strip
                // visibly out of line with its own button in a portrait window.
                // The framework already moves a flyout back inside the window
                // when centring it would overhang, so the nudge was guarding
                // against something that does not happen.

                flyout.ShowAt(VolumeMuteButton, new FlyoutShowOptions

                {

                    Placement = FlyoutPlacementMode.Top,

                });

                return;

            }



            MediaPlayer.IsMuted(!MediaPlayer.IsMuted());

            UpdateVolumeUI(true);

        }



        private void FullWindowButton_Click(object sender, RoutedEventArgs e)

        {

            ToggleFullWindow();

        }



        public bool ToggleFullWindow()

        {

            var full = OnFullWindowRequest?.Invoke();

            if (null != full)

            {

                UpdateFullWindowUI(full.Value);

                return full.Value;

            }



            return false;

        }



        private void OnFullScreenClick(object sender, RoutedEventArgs e)

        {

            ToggleFullScreen();

        }






        public void ToggleFullScreen()

        {

            OnFullScreenRequest?.Invoke();

        }



        public void UpdateFullScreen(bool enabled)

        {

            UpdateFullScreenUI(enabled);

        }



        private void OnPlaybackModeClick(object? sender, RoutedEventArgs? e)

        {

            if (MediaPlayer is { } player)

            {

                // Cycle: no repeat -> sequential -> single loop -> shuffle.
                // "No repeat" runs the playlist in order and stops at the
                // end; "sequential" loops the list in order; "single loop"
                // repeats the current file; shuffle hands ordering to the
                // patched mpv shuffle state.
                //
                // mpv keeps the two repeat states in separate flags;
                // GetRepeatState/SetRepeatState (MpvPlayerExtensions) are the
                // tri-state view over them.
                if (player.Shuffle())
                {
                    player.SetShuffle(false);
                    player.SetRepeatState(RepeatState.None);
                }
                else
                {
                    switch (player.GetRepeatState())
                    {
                        case RepeatState.None:
                            player.SetRepeatState(RepeatState.All);
                            break;

                        case RepeatState.All:
                            player.SetRepeatState(RepeatState.One);
                            break;

                        default:
                            player.SetShuffle(true);
                            player.SetRepeatState(RepeatState.None);
                            break;
                    }
                }

                UpdatePlaybackModeUI();

            }

        }



        private void OnPositionSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)

        {

            if (MediaPlayer == null)

            {

                return;

            }



            if (!_isInScrubMode)

            {

                // Never seek onto the very end.
                //
                // Setting time-pos to the file's duration is indistinguishable to
                // mpv from reaching EOF, and with a playlist loaded that advances
                // to the next item - so dragging the scrubber to the right edge
                // started the next video. Reported as "dragging to the end should
                // not jump to the next video; only a natural EOF may".
                //
                // Half a second short is close enough to be invisible (the last
                // frame is still shown) and far enough that mpv does not treat it
                // as the end of file. A natural end-of-file still advances,
                // because that path never goes through this method.
                var duration = MediaPlayer?.Duration() ?? 0.0;

                var requested = e.NewValue;

                if (duration > 0 && requested >= duration - 0.05)

                {

                    requested = Math.Max(0, duration - 0.5);

                }

                MediaPlayer?.Position(requested);

                UpdateTimeTexts(requested, duration);

                if (PreviewAvailable && ProgressSlider.Maximum > 0)

                {

                    UpdatePreview(e.NewValue / ProgressSlider.Maximum);

                }

            }

        }



        private void OnVolumeSliderValueChanged(object sender, double value)

        {

            MediaPlayer?.Volume(value);

        }



        private void PlaybackSession_PositionChanged(PositionChangedEventArgs args)

        {

            // Runs on the native mpv event thread; store the latest snapshot

            // and let the UI-thread coalescing timer apply it.

            lock (_positionLock)

            {

                _pendingPosition = (args.Position, args.Duration);

            }

            DispatcherQueue.TryEnqueue(() =>

            {

                if (!_positionUpdateTimer.IsEnabled)

                {

                    _positionUpdateTimer.Start();

                }

            });

        }



        private void OnPositionUpdateTimerTick(object? sender, object e)

        {

            _positionUpdateTimer.Stop();

            (double Position, double Duration)? pending;

            lock (_positionLock)

            {

                pending = _pendingPosition;

                _pendingPosition = null;

            }

            if (pending is not { } value)

            {

                return;

            }



            var position = value.Position;

            var duration = value.Duration;

            if (Math.Abs(position - _lastPolledPosition) < 0.001

                && Math.Abs(duration - _lastPolledDuration) < 0.001)

            {

                return;

            }



            _lastPolledPosition = position;

            _lastPolledDuration = duration;

            if (!_isDragging) UpdateProgressSliderValue(position, duration);

            UpdateTimeTexts(position, duration);
            UpdateAbLoopMarks();

            OnPositionChanged?.Invoke();

            PositionTicked?.Invoke(position);

        }



        private void UpdateProgressSliderValue(double? value, double? max = null)

        {

            _isInScrubMode = true;

            if (null != value)

            {

                ProgressSlider.Value = value ?? 0;

            }



            if (null != max)

            {

                ProgressSlider.Maximum = max ?? 0;

            }



            _isInScrubMode = false;

        }





        private string FormatTime(double second)

        {

            var ts = TimeSpan.FromSeconds(second);

            return ts.TotalHours switch

            {

                >= 1 => $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}",

                _ => $"{ts.Minutes:D2}:{ts.Seconds:D2}"

            };

        }









        /// <summary>
        /// Active fullscreen state as presented by FullScreenButton's glyph. Only
        /// UpdateFullScreenUI writes it; the video More toggle reads and re-syncs
        /// to this same field, so the two surfaces cannot disagree.
        /// </summary>
        private bool _fullScreenActive;

        /// <summary>
        /// Active full-window state as presented by FullWindowButton's glyph.
        /// Only UpdateFullWindowUI writes it; the video More toggle reads and
        /// re-syncs to this same field.
        /// </summary>
        private bool _fullWindowActive;

        private void UpdateFullScreenUI(bool enabled)
        {
            var changed = _fullScreenActive != enabled;
            _fullScreenActive = enabled;
            if (changed) ApplyControlBarStyle();
            VisualStateManager.GoToState(this, _fullScreenActive ? "FullScreenState" : "NonFullScreenState", false);
            SyncFullScreenMenuItem();
        }

        private void UpdateFullWindowUI(bool enabled)
        {
            _fullWindowActive = enabled;
            VisualStateManager.GoToState(this, _fullWindowActive ? "FullWindowState" : "NonFullWindowState", false);
            SyncFullWindowMenuItem();
        }

        /// <summary>
        /// The current playback mode as the bar presents it: the PlayerControl
        /// visual-state name whose glyph setter shows the mode, and the localized
        /// label. The direct ShuffleButton and its video More entry both read this
        /// one answer, so the four-state cycle cannot be described two ways.
        /// </summary>
        private (string StateName, string Label) PlaybackModePresentation()
        {
            var lang = mpv_winui.AppContext.AppLang;
            if (MediaPlayer?.Shuffle() == true)
            {
                return ("ModeShuffle", lang.MoreShuffle);
            }

            return MediaPlayer?.GetRepeatState() switch
            {
                RepeatState.All => ("ModeSequence", lang.ControlBarModeSequence),
                RepeatState.One => ("ModeRepeatOne", lang.ControlBarModeRepeatOne),
                _ => ("ModeNoRepeat", lang.ControlBarModeNoRepeat),
            };
        }

        private string PlaybackModeLabel() => PlaybackModePresentation().Label;

        private void UpdatePlaybackModeUI()
        {
            var (stateName, label) = PlaybackModePresentation();

            VisualStateManager.GoToState(this, stateName, false);

            ToolTipService.SetToolTip(ShuffleButton, label);

            AutomationProperties.SetName(ShuffleButton, label);

            // The overflow row is a second presentation of the same cycle: its
            // text is the current-mode label, so it follows every state change.
            if (_playbackModeMenuItem is { } overflowItem)
            {
                overflowItem.Text = label;
            }
        }



        private void UpdatePlaybackStatusUI(bool useTransitions)

        {

            if (_hasError)

            {

                VisualStateManager.GoToState(this, "Error", useTransitions);

            }

            else if (_isBuffering)

            {

                VisualStateManager.GoToState(this, "Buffering", useTransitions);

            }

            else if (!_sourceLoaded)

            {

                VisualStateManager.GoToState(this, "MediaLoading", useTransitions);

            }

            else

            {

                VisualStateManager.GoToState(this, "Normal", useTransitions);

            }

        }



        private void UpdatePlayPauseUI(bool isPaused, bool useTransitions)



{

            // The one place every play/pause path converges: the button, the

            // keyboard shortcut, the media key, and playback starting by itself.

            // Hooking the click handler instead would have missed three of those.

            MotionBehaviors.SpringPop(PlayPauseButton);

            if (isPaused)

            {

                VisualStateManager.GoToState(this, "PlayState", useTransitions);

            }

            else

            {

                VisualStateManager.GoToState(this, "PauseState", useTransitions);

            }

        }



        private void UpdateVolumeUI(bool useTransitions)

        {

            if (MediaPlayer?.IsMuted() == true)

            {

                VisualStateManager.GoToState(this, "MuteState", useTransitions);

            }

            else

            {

                var volume = MediaPlayer?.Volume();

                switch (volume)

                {

                    case < 0.01:

                        VisualStateManager.GoToState(this, "VolumeState0", useTransitions);

                        break;

                    case < 34:

                        VisualStateManager.GoToState(this, "VolumeState1", useTransitions);

                        break;

                    default:

                        // Medium and high volume retain their established shared
                        // system Volume2 glyph, so both ranges land in VolumeState2.

                        VisualStateManager.GoToState(this, "VolumeState2", useTransitions);

                        break;

                }

            }

        }



        private int _currentSegment = -1; // 0=wide, 1=medium, 2=compact, 3=narrow

        private void PlayerControl_SizeChanged(object sender, SizeChangedEventArgs e)

        {

            UpdateToolbarVisibility(e.NewSize.Width);

            UpdateChapterMarks();
            UpdateAbLoopMarks();

            // The peek card is a share of the bar, so it has to be re-sized with it - the
            // track-change path is the only other caller and it does not run on a resize.

            if (PlayingPeekCard is not null)

            {

                UpdatePeekCardWidth();

            }

        }











        private void VolumeMuteButton_PointerWheelChanged(object sender, PointerRoutedEventArgs e)

        {

            if (_mediaPlayer?.Volume() is double value && sender is UIElement element)

            {

                var delta = e.GetCurrentPoint(element).Properties.MouseWheelDelta;



                if (delta > 0)

                {

                    _mediaPlayer?.Volume(Math.Min(value + 2, 100));

                }

                else if (delta < 0)

                {

                    _mediaPlayer?.Volume(Math.Max(value - 2, 0));

                }

            }

        }

        /// <summary>
        /// The peek plate: a song's cover is square, a video's still is 16:9.
        ///
        /// <para>72, which is what the official bar draws and what this row has room for: an
        /// 80-tall plate holding a picture inset 4 on every side, in a 117 bar. The row here
        /// is 84, the card keeps 4 under the bar's own bottom edge, so the card may be 80 - and
        /// 80 less the 4 above the picture and the 4 below it is 72.</para>
        /// </summary>
        private const double PeekPlateSize = 72;

        /// <summary>16:9 of <see cref="PeekPlateSize"/>, for a video's still.</summary>
        private const double PeekPlateWide = 128;

        /// <summary>
        /// How much of the bar the card may claim, as a share of its width.
        ///
        /// <para>39 %, which is the official player's own ratio measured exactly: 442 of a
        /// 1130-wide bar. It was a third while the report was that the card read too small -
        /// a third of a 1058 client is 353 where the official's share of the same bar would
        /// be 413, and the missing 60 was coming out of the picture and the two lines beside
        /// it. The title still truncates inside the card; the card simply has more to give it
        /// now.</para>
        /// </summary>
        private const double PeekCardBarShare = 0.39;

        /// <summary>
        /// The ceiling on the card, so a wide window does not draw a banner. It has to stay
        /// above what the share wants on a wide window or the ceiling, not the share, is what
        /// the card ends up measuring: at 460 against a 2856-pixel client the card was capped
        /// there while the bar around it had grown, and the title truncated harder the wider
        /// the window got. 640 leaves the share in charge up to a 1640-DIP client.
        /// </summary>
        private const double PeekCardMaxWidth = 640;

        /// <summary>
        /// The floor. Below this the picture and the two words beside it cannot both be
        /// legible, so the card stops shrinking before the text does.
        /// </summary>
        private const double PeekCardMinWidth = 200;

        /// <summary>
        /// The gap between the picture and the words: the 4 the picture keeps to its right
        /// plus the 12 the words keep to their left. Measured between the two boxes, not read
        /// off a single margin - the two margins add up, which is how a "wider gap" can be
        /// asked for and not happen.
        /// </summary>
        private const double PeekTextGap = 16;

        /// <summary>
        /// The card's own inset - the picture's margin on every side, and the words' margin
        /// on the right. Held by the children's margins rather than by a Padding on the card,
        /// for the reason spelled out in the markup above the card.
        /// </summary>
        private const double PeekCardPadding = 4;

        /// <summary>
        /// The narrowest the words may be squeezed to before the card simply overflows its
        /// share. Two characters of a title and an ellipsis is not a caption, so the card
        /// stops giving before this.
        /// </summary>
        private const double PeekTextMinWidth = 60;

        /// <summary>
        /// What separates an artist from an album on the peek's second line.
        ///
        /// The same bullet the library's own artist line uses (LibraryArtistKindLine),
        /// and uniform across every language file the same way that one is: it is
        /// punctuation between two names, not a word that needs translating.
        /// </summary>
        private const string PeekCreditSeparator = " \u2022 ";

        /// <summary>
        /// Puts the playing peek in the status bar, or takes it away.
        ///
        /// <para><b>One rule, two surfaces.</b> The peek is up exactly while the bar's
        /// right-hand buttons are hidden, because the two are the same decision seen twice:
        /// "the user is looking at something other than the picture, so show them what IS
        /// playing instead of the controls for it".</para>
        ///
        /// <para>The whole right-hand cluster stands down, not a chosen few of its buttons.
        /// The official player's own peeking state shows the media and nothing else on that
        /// side; hiding three controls out of nine was what left the thumbnail painted across
        /// the volume strip and the "..." button, because the peek and that CommandBar are the
        /// same grid cell and the bar was still occupying it.</para>
        ///
        /// <para>The bar is restored through ApplyControlBarStyle, which owns every child's
        /// Visibility: handing them back one at a time would answer the tier question a second
        /// time and get a different answer the first time the window changed size.</para>
        /// </summary>
        /// <param name="entry">The library entry that is playing, or null when nothing is.</param>
        /// <param name="browsing">True while the user is looking at something else.</param>
        /// <param name="isMusic">Whether the loaded media is audio.</param>
        /// <param name="fallbackTitle">The media title, for a file opened outside the library.</param>
        /// <param name="artwork">
        /// The picture for that entry, already resolved. It arrives as an argument because
        /// the entry's own Thumbnail is the weaker of the two sources the library keeps:
        /// LoadThumbnailsAsync writes the decoded cover into the page's cache first and onto
        /// the entry second, so an entry the wall never walked has a null Thumbnail while its
        /// sleeve sits ready in that cache. Reading the entry here is what drew the fallback
        /// glyph beside a card that was showing its artwork perfectly.
        /// </param>
        private void PlayingPeekVisual_Loaded(object sender, RoutedEventArgs e)
            => mpv_winui.Infrastructure.Common.View.RoundedVisualClip.Apply((FrameworkElement)sender, 4);

        private void PlayingPeekVisual_SizeChanged(object sender, SizeChangedEventArgs e)
            => mpv_winui.Infrastructure.Common.View.RoundedVisualClip.Apply((FrameworkElement)sender, 4);

        internal Microsoft.UI.Xaml.Controls.SwapChainPanel PeekVideoPanel => PlayingPeekVideo;
        internal void SetPeekVideoLive(bool live)
        {
            PlayingPeekVideo.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void UpdatePlayingPeek(
            LibraryEntry? entry,
            bool browsing,
            bool isMusic,
            string? fallbackTitle,
            Microsoft.UI.Xaml.Media.ImageSource? artwork)
        {
            var show = browsing;

            PlayingPeek.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

            RightCommandBar.Visibility = show ? Visibility.Collapsed : Visibility.Visible;

            if (!show)
            {
                // The pointer cannot leave a collapsed block, so the exit handler would
                // never run and the frame would still be showing the next time the peek
                // came up - over a different picture, with no pointer on it.
                ApplyPeekHover(false);

                ApplyControlBarStyle();

                return;
            }

            var lang = AppContext.AppLang;

            // A song is a square cover and a video is a 16:9 plate; drawing both in the
            // same square is what made a film look cropped and squeezed. The plate is the
            // tallest thing the peek draws, and the reason the button row has room for it.
            PlayingPeekArtworkBox.Width = isMusic ? PeekPlateSize : PeekPlateWide;

            PlayingPeekArtworkBox.Height = PeekPlateSize;

            UpdatePeekCardWidth();

            PlayingPeekArtwork.Source = artwork;

            var hasArtwork = artwork is not null;

            PlayingPeekArtwork.Visibility = hasArtwork ? Visibility.Visible : Visibility.Collapsed;

            PlayingPeekFallbackIcon.Visibility = hasArtwork ? Visibility.Collapsed : Visibility.Visible;

            // Double note for a song, film frame for a video: the same two codepoints the
            // navigation pane uses for the same two kinds, and both of them exist in the
            // system symbol font this icon inherits. The pair it replaced was taken from
            // the bundled icon font, which this FontIcon does not use - a song with no
            // artwork drew nothing at all.
            PlayingPeekFallbackIcon.Glyph = isMusic ? "\uE8D6" : "\uE8B2";

            var title = entry?.Title;

            PlayingPeekTitle.Text = string.IsNullOrWhiteSpace(title)
                ? fallbackTitle ?? string.Empty
                : title;

            if (isMusic)
            {
                // Two lines, not three. The album line was the tallest of the three and
                // it is the one the official player does not draw: its now-playing block
                // is a title with a single caption under it. Keeping it pushed the block
                // past the height of its own row - measured, 97 DIP of ink where the plate
                // beside it is 72.
                PlayingPeekOverline.Visibility = Visibility.Collapsed;

                // "artist, album" on one line, which is what the official player puts
                // under a song's name. Either half may be missing: an untagged file has
                // neither, a single from a compilation has an artist and no album, and a
                // nameless track still knows what record it is on.
                var artist = entry?.Artist;

                var album = entry?.Album;

                var credit = string.Join(
                    PeekCreditSeparator,
                    new[] { artist, album }.Where(part => !string.IsNullOrWhiteSpace(part)));

                PlayingPeekSubtitle.Text = credit.Length > 0
                    ? credit
                    : lang.LibraryUnknownArtist;

                PlayingPeekSubtitle.Visibility = Visibility.Visible;
            }
            else
            {
                // A video is a thumbnail and a title; the other two lines have nothing to say.
                PlayingPeekOverline.Visibility = Visibility.Collapsed;

                PlayingPeekSubtitle.Visibility = Visibility.Collapsed;
            }

            // The accessible name stays; the tooltip does not. A bubble big enough to name
            // the action covered the card it was describing - and once the card carries its
            // own hover frame, the frame is what tells the pointer it has arrived on something.
            AutomationProperties.SetName(PlayingPeekButton, lang.ShellBackToPlaying);

            ToolTipService.SetToolTip(PlayingPeekButton, null);
        }

        /// <summary>
        /// Bounds the peek card by the bar it sits in.
        ///
        /// <para>Separate from <see cref="UpdatePlayingPeek"/> because that runs when the
        /// TRACK changes and this has to run when the WINDOW does: the bound is a share of
        /// the bar, so a window narrowed after a track started kept the width the old bar
        /// gave it, and the picture was pushed out of the window. Measured on an 806-DIP
        /// client: a 544-wide card, picture cut off at the edge.</para>
        ///
        /// <para><b>A ceiling on the words, not a width on the plate.</b> The card is sized
        /// by its own contents - a picture and a stack of lines - so measuring the hover
        /// frame against it gives a frame that hugs what is drawn. Handing the card a fixed
        /// width instead is what made that frame enclose a stretch of empty bar beside a
        /// short title: the plate was as wide as the bar allowed whether or not there were
        /// words to fill it. The share survives as the limit the words may reach, so a long
        /// title still stops short of the transport buttons.</para>
        /// </summary>
        private void UpdatePeekCardWidth()
        {
            var share = Math.Clamp(
                ActualWidth * PeekCardBarShare,
                PeekCardMinWidth,
                PeekCardMaxWidth);

            var plate = PlayingPeekArtworkBox.Width;

            // Plate, the gap between the two columns, and the card's own padding.
            var chrome = plate + PeekTextGap + (PeekCardPadding * 2);

            PlayingPeekText.MaxWidth = Math.Max(share - chrome, PeekTextMinWidth);
        }

        /// <summary>
        /// Shows or hides the plate's hover highlight.
        ///
        /// <para>Visibility rather than an opacity animation. The library card measured why:
        /// a fading boundary reads as the thing resizing, and its frame is toggled without
        /// a fade for that reason.</para>
        /// </summary>
        /// <param name="inside">True while the pointer is over the plate.</param>
        private void ApplyPeekHover(bool inside)
        {
            var state = inside ? Visibility.Visible : Visibility.Collapsed;

            PlayingPeekHoverFrame.Visibility = state;

            PlayingPeekHoverWash.Visibility = state;
        }

        /// <summary>The pointer reached the card: light it, the way a library card lights.</summary>
        private void PlayingPeekCard_PointerEntered(object sender, PointerRoutedEventArgs e) =>
            ApplyPeekHover(true);

        /// <summary>The pointer left the card. Picture and title go dark together.</summary>
        private void PlayingPeekCard_PointerExited(object sender, PointerRoutedEventArgs e) =>
            ApplyPeekHover(false);

        /// <summary>The peek was pressed: the shell decides where that goes.</summary>
        private void PlayingPeek_Click(object sender, RoutedEventArgs e) =>
            PlayingPeekRequested?.Invoke();

        /// <summary>Raised when the peek is pressed. The shell owns the destination.</summary>
        internal event Action? PlayingPeekRequested;

    }

}
