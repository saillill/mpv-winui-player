using mpv_winui.Infrastructure.Controls;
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
using mpv_winui.Domains.Settings.Controls;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using Windows.Foundation;
using Windows.UI;
namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Control-bar composition: PiP bar switching, layout/zones application,
    /// width-adaptive states and the narrow-window overflow menu.
    /// </summary>
    public sealed partial class PlayerControl
    {
            /// <summary>Current per-button slot width, or 0 before the first apply.</summary>
            private double _barPitch;
            private ControlBarVideoPlan? _videoBarPlan;

            /// <summary>
            /// The P0 presentation is scoped to the normal video bar. PiP and the
            /// independent audio mini window keep their compact branch, and the
            /// music page keeps the legacy audio ordering/visibility policy.
            /// </summary>
            private bool IsVideoP0Layout => !_compactMode && !_isPiPHost && !_isAudioMiniHost && !_audioOnly;

            private void OnPiPClick(object sender, RoutedEventArgs e)
            {
                AppContext.AppSetting.WindowPiP = !AppContext.AppSetting.WindowPiP;
                AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.WindowPiP), AppContext.AppSetting.WindowPiP);
                UpdatePiPButton();
            }

            /// <summary>Raised when the music-mode mini-player entry is pressed.</summary>
            public event EventHandler? AudioMiniRequested;
            internal event EventHandler? MusicQueueRequested;
            internal Func<MenuFlyoutSubItem>? ScreenshotMenu { get; set; }
            internal Action? ToggleMediaStatistics { get; set; }

            private bool _showVideoTools;
            internal bool ShowVideoTools
            {
                get => _showVideoTools;
                set
                {
                    if (_showVideoTools == value)
                    {
                        return;
                    }
                    _showVideoTools = value;
                    ApplyControlBarStyle();
                }
            }
            internal event EventHandler<bool>? MusicLyricsChanged;

            private void OnMusicQueueClick(object sender, RoutedEventArgs e) =>
                MusicQueueRequested?.Invoke(sender, EventArgs.Empty);

            private static bool IsPlaylistPanelFocusEntryUsable(Control? entry) =>
                entry is
                {
                    Visibility: Visibility.Visible,
                    IsLoaded: true,
                    IsEnabled: true,
                    IsHitTestVisible: true,
                    ActualWidth: > 0,
                    ActualHeight: > 0,
                };

            private Control? PlaylistPanelFocusButton(PlaylistPanelFocusEntry entry) => entry switch
            {
                PlaylistPanelFocusEntry.MoreButton => MoreButton,
                PlaylistPanelFocusEntry.MusicQueueButton => MusicQueueButton,
                _ => null,
            };

            /// <summary>
            /// Returns focus to the queue entry that opened the playlist panel.
            /// During the panel's lifetime an adaptive width change can swap the
            /// direct MusicQueueButton with the More overflow entry. A still
            /// usable original wins; otherwise its currently usable counterpart
            /// is chosen, and with neither usable focus stays where dismissal
            /// left it. Non-video modes keep their existing behavior.
            /// </summary>
            internal bool RestorePlaylistPanelFocus(Control? trigger, bool restoreFocus)
            {
                if (!IsVideoP0Layout)
                {
                    return restoreFocus
                        && trigger?.Focus(FocusState.Programmatic) == true;
                }

                var original = ReferenceEquals(trigger, MoreButton)
                    ? PlaylistPanelFocusEntry.MoreButton
                    : ReferenceEquals(trigger, MusicQueueButton)
                        ? PlaylistPanelFocusEntry.MusicQueueButton
                        : PlaylistPanelFocusEntry.None;
                if (original == PlaylistPanelFocusEntry.None)
                {
                    return false;
                }

                var counterpart = PlaylistPanelFocusPolicy.Counterpart(original);
                var target = PlaylistPanelFocusPolicy.Resolve(
                    restoreFocus: restoreFocus,
                    original: original,
                    originalUsable: IsPlaylistPanelFocusEntryUsable(PlaylistPanelFocusButton(original)),
                    counterpartUsable: IsPlaylistPanelFocusEntryUsable(PlaylistPanelFocusButton(counterpart)));
                if (target == PlaylistPanelFocusEntry.None)
                {
                    return false;
                }

                var button = PlaylistPanelFocusButton(target);
                if (button is not null && button.Focus(FocusState.Programmatic))
                {
                    return true;
                }

                var fallback = PlaylistPanelFocusPolicy.Counterpart(target);
                var fallbackButton = PlaylistPanelFocusButton(fallback);
                return IsPlaylistPanelFocusEntryUsable(fallbackButton)
                    && fallbackButton!.Focus(FocusState.Programmatic);
            }

            private void OnMusicLyricsClick(object sender, RoutedEventArgs e) =>
                MusicLyricsChanged?.Invoke(this, MusicLyricsButton.IsChecked == true);

            private void ToggleMusicLyricsFromMenu()
            {
                MusicLyricsButton.IsChecked = MusicLyricsButton.IsChecked != true;
                MusicLyricsChanged?.Invoke(this, MusicLyricsButton.IsChecked == true);
            }

            private void OnAudioMiniClick(object sender, RoutedEventArgs e) =>
                AudioMiniRequested?.Invoke(this, EventArgs.Empty);

            /// <summary>Reflects the mini window's open state on the bar button.</summary>
            public void SetAudioMiniOpen(bool open)
            {
                AudioMiniButton.IsChecked = open;
            }
    
            private void UpdatePiPButton()
            {
                PiPButton.IsChecked = AppContext.AppSetting.WindowPiP;
                // Windows system symbols: MiniContract2Mirrored (EE49) enters PiP;
                // MiniExpand2Mirrored (EE47) returns from active PiP.
                PiPSymbol.Glyph = AppContext.AppSetting.WindowPiP ? "\uEE47" : "\uEE49";
            }
    
            /// <summary>
            /// Hides the main control bar while the dedicated PiP window is shown.
            /// The PiP window has its own compact controls.
            /// </summary>
            public void UpdatePiPBar()
            {
                var pip = AppContext.AppSetting.WindowPiP;
                if (_isPiPHost)
                {
                    // The PiP window hosts this control bar, so it stays visible
                    // even while WindowPiP is enabled.
                    StopPanelAnimations();
                    ControlPanelGrid.Visibility = Visibility.Visible;
                    _controlPanelIsVisible = true;
                    return;
                }
                if (pip)
                {
                    StopPanelAnimations();
                    ControlPanelGrid.Visibility = Visibility.Collapsed;
                    _controlPanelIsVisible = false;
                }
            }
    
            /// <summary>Applies control-bar layout and hidden-icon preferences from the settings.</summary>
            public void ApplyControlBarStyle()
            {
                ApplyBarProfile();
                var layout = _compactMode ? "modernx" : _barProfile.Layout;
                ApplyControlBarOrder(layout);

                if (_isAudioMiniHost)
                {
                    ResetVideoBarGeometry();
                    ApplyBarPitch(false);
                    _currentSegment = 0;
                    ApplyBarOrders(
                        LeftCommandBar,
                        MiddleCommandBar,
                        RightCommandBar,
                        [VolumeMuteButton, VolumeSliderContainer],
                        [PreviousTrackButton, PlayPauseButton, NextTrackButton],
                        []);
                    SetHidden(true,
                        SkipBackwardButton, SkipForwardButton,
                        ShuffleButton, RepeatButton, TrackSelectionButton,
                        PlaybackRateButton, EqualizerButton, DelayButton,
                        ZoomButton, PiPButton, AudioMiniButton,
                        FullWindowButton, FullScreenButton, MoreButton);
                    SetHidden(false, VolumeSliderContainer);
                    TimeTextGrid.Visibility = Visibility.Visible;
                    CompactTimeContainer.Visibility = Visibility.Collapsed;
                    UpdateTimeTexts(MediaPlayer?.Position() ?? 0, MediaPlayer?.Duration() ?? 0);
                    return;
                }

                if (_compactMode)
                {
                    ResetVideoBarGeometry();
                    ApplyBarPitch(false);
                    // PiP: volume button + always-visible horizontal slider
                    // on the far left (the same strip as the main status
                    // bar — no popup), transport centered, subtitle toggle
                    // on the far right.
                    _currentSegment = 0;
                    var pipRight = PiPRightToggle is { } toggle
                        ? new ICommandBarElement[] { BuildPiPRightItem(toggle) }
                        : [];
                    ApplyBarOrders(
                        LeftCommandBar,
                        MiddleCommandBar,
                        RightCommandBar,
                        [VolumeMuteButton, VolumeSliderContainer, CompactTimeContainer],
                        [SkipBackwardButton, PlayPauseButton, SkipForwardButton],
                        pipRight);
                    SetHidden(true, PreviousTrackButton, NextTrackButton, RepeatButton,
                               TrackSelectionButton, ShuffleButton, PlaybackRateButton,
                               ZoomButton, PiPButton, FullWindowButton, FullScreenButton);
                    SetHidden(false, VolumeSliderContainer);
                    TimeTextGrid.Visibility = Visibility.Collapsed;
                    CompactTimeContainer.Visibility = Visibility.Visible;
                    UpdateTimeTexts(MediaPlayer?.Position() ?? 0, MediaPlayer?.Duration() ?? 0);
                    return;
                }
    
                TimeTextGrid.Visibility = Visibility.Visible;
                CompactTimeContainer.Visibility = Visibility.Collapsed;

                // A Viewbox can retain the previous ActualWidth until the next arrange.
                // Resolve the toolbar and its overflow once at the requested draft width.
                var layoutWidth = _draft is null ? ActualWidth : Width;
                if (IsVideoP0Layout)
                {
                    ApplyVideoControlBarLayout(layoutWidth);
                    return;
                }

                ResetVideoBarGeometry();
    
                var hiddenValue = _barProfile.Active.Hidden;
                var hidden = ControlBarLayoutGrammar.ParseHiddenIcons(hiddenValue);

                // Single decision point: the user's hidden-icon preference and
                // the width tier both feed ApplyControlBarVisibility. Rebuilding
                // the bars is ApplyControlBarOrder's job (it is skipped when
                // nothing moved), so this only sets Visibility.
                var tier = TierForWidth(layoutWidth);
                _currentSegment = (int)tier;
                ApplyControlBarVisibility(tier, hidden);
            }

            private void ResetVideoBarGeometry()
            {
                _videoBarPlan = null;
                LeftCommandBar.Margin = new Thickness(12, 0, 0, 0);
                RightCommandBar.Margin = new Thickness(0, 0, 12, 0);
            }

            private void ApplyCommandBarColumnGeometry(string layout, bool videoP0)
            {
                var columns = MediaControlsCommandBar.ColumnDefinitions;
                if (videoP0 && layout == "classic")
                {
                    // Classic keeps transport at the left and tools at the right;
                    // the empty middle star is only a spacer, not a centre group.
                    columns[0].Width = GridLength.Auto;
                    columns[1].Width = new GridLength(1, GridUnitType.Star);
                    columns[2].Width = GridLength.Auto;
                }
                else
                {
                    // modernx: equal star columns keep the auto-width middle
                    // cluster on the bar's geometric centre when both fit.
                    columns[0].Width = new GridLength(1, GridUnitType.Star);
                    columns[1].Width = GridLength.Auto;
                    columns[2].Width = new GridLength(1, GridUnitType.Star);
                }
            }

            /// <summary>
            /// The tier for a given bar width. The bar's own ActualWidth is the
            /// window's width, but its ActualHeight is the bar's own height, so
            /// the orientation half of the rule has to be read from the XamlRoot.
            /// </summary>
            private ControlBarTier TierForWidth(double width)
            {
                if (_appearancePreview) return ControlBarAdaptiveLayout.TierFor(width, width * 9 / 16);
                var size = XamlRoot?.Size;
                return ControlBarAdaptiveLayout.TierFor(width, size?.Height ?? 0);
            }

            /// <summary>
            /// Applies the P0 width solver to the real command-bar elements. The
            /// command bars already hold the user's custom order and zones, so the
            /// solver receives those facts instead of assuming a default order.
            /// </summary>
            private void ApplyVideoControlBarLayout(double width)
            {
                if (!IsVideoP0Layout)
                {
                    return;
                }

                var slotIds = new Dictionary<FrameworkElement, string>();
                foreach (var (id, elements) in AdaptiveControlMap())
                {
                    foreach (var element in elements)
                    {
                        slotIds[element] = id;
                    }
                }

                var leftIds = SlotIds(LeftCommandBar, slotIds);
                var centerIds = SlotIds(MiddleCommandBar, slotIds);
                var rightIds = SlotIds(RightCommandBar, slotIds);
                var layout = _barProfile.Layout;
                var plan = ControlBarAdaptiveLayout.ResolveVideo(
                    width,
                    centered: layout == "modernx",
                    leftIds,
                    centerIds,
                    rightIds,
                    CurrentHiddenIconIds(),
                    ShowVideoTools,
                    AppContext.AppSetting.PlayerStyle,
                    id => ControlBarButtonPolicy.IsAvailable(id, ControlBarMediaKind.Video, _audioTrackCount));

                _videoBarPlan = plan;

                foreach (var (id, elements) in AdaptiveControlMap())
                {
                    SetHidden(!plan.VisibleIds.Contains(id), elements);
                }
                SetHidden(!plan.ShowMore, MoreButton);
                LeftCommandBar.Margin = new Thickness(plan.Gutter, 0, 0, 0);
                RightCommandBar.Margin = new Thickness(0, 0, plan.Gutter, 0);
                ApplyBarPitchValue(ControlBarAdaptiveLayout.VideoButtonWidth);
            }

            private List<string> SlotIds(CommandBar bar, IReadOnlyDictionary<FrameworkElement, string> slotIds)
            {
                var result = new List<string>();
                foreach (var command in bar.PrimaryCommands)
                {
                    if (command is FrameworkElement element && slotIds.TryGetValue(element, out var id))
                    {
                        result.Add(id);
                    }
                }
                return result;
            }

            /// <summary>
            /// Control id -> the elements it controls. Ids match the ones the
            /// settings channel uses ("volume", "tracks", ...) plus ids for the
            /// fixed transport, so one table drives both writers.
            /// </summary>
            private IEnumerable<(string Id, FrameworkElement[] Elements)> AdaptiveControlMap()
            {
                yield return ("play", [PlayPauseButton]);
                yield return ("previous", [PreviousTrackButton]);
                yield return ("next", [NextTrackButton]);
                yield return ("skip-back", [SkipBackwardButton]);
                yield return ("skip-forward", [SkipForwardButton]);
                yield return ("rate", [PlaybackRateButton]);
                yield return ("equalizer", [EqualizerButton]);
                yield return ("delay", [DelayButton]);
                yield return ("ab-loop", [AbLoopButton]);
                yield return ("random", [ShuffleButton]);
                yield return (ControlBarAdaptiveLayout.VolumeId, [VolumeMuteButton]);
                yield return (ControlBarAdaptiveLayout.VolumeSliderId, [VolumeSliderContainer]);
                yield return ("tracks", [TrackSelectionButton]);
                yield return ("panel", [ControlPanelButton]);
                yield return ("aspect", [ZoomButton]);
                yield return ("pip", [PiPButton]);
                yield return (ControlBarButtonPolicy.AudioMiniId, [AudioMiniButton]);
                yield return (ControlBarButtonPolicy.MusicQueueId, [MusicQueueButton]);
                yield return (ControlBarButtonPolicy.MusicLyricsId, [MusicLyricsButton]);
                yield return ("fullwindow", [FullWindowButton]);
                yield return ("fullscreen", [FullScreenButton]);
            }

            /// <summary>
            /// True when the current track is audio, so the quick-control panel can
            /// offer the music pages instead of the picture pages.
            ///
            /// It used to also strip zoom / aspect / PiP / fullwindow off the bar,
            /// on the reasoning that they act on a video frame. That was wrong
            /// about what the bar is for: the bar carries the window's controls,
            /// and PiP and full screen mean the same thing with a song playing as
            /// with a film - the only difference is that there is no picture to
            /// scale. Measured on the music page the right half had collapsed to a
            /// single full-screen glyph, which is the "the music screen is missing
            /// most of its buttons" report. Both modes now show the same set; only
            /// the panel's pages differ.
            /// </summary>
            public bool IsAudioOnly
            {
                get => _audioOnly;
                set
                {
                    if (_audioOnly == value)
                    {
                        return;
                    }

                    _audioOnly = value;

                    ApplyControlBarStyle();

                    // The panel's tabs are the other half of this flag: a song
                    // gets the four music pages instead of the picture ones.
                    RefreshOpenControlPanel();
                }
            }

            private bool _audioOnly;

            /// <summary>
            /// Number of audio tracks in the current file. The panel's track
            /// page only exists above one; the bar entry does not exist in music
            /// mode at all.
            /// </summary>
            public int AudioTrackCount
            {
                get => _audioTrackCount;
                set
                {
                    var next = Math.Max(0, value);
                    if (_audioTrackCount == next)
                    {
                        return;
                    }

                    _audioTrackCount = next;
                    ApplyControlBarStyle();
                    RefreshOpenControlPanel();
                }
            }

            private int _audioTrackCount;

            /// <summary>
            /// Applies the resolved visibility to every control-bar button and
            /// shows the overflow button whenever something is hidden (by the
            /// user or by the width tier) so no action is ever unreachable.
            /// </summary>
            private void ApplyControlBarVisibility(ControlBarTier tier, IReadOnlySet<string> userHidden)
            {
                foreach (var (id, elements) in AdaptiveControlMap())
                {
                    var visible = ControlBarAdaptiveLayout.IsVisible(id, tier, userHidden);

                    if (visible
                        && !ControlBarButtonPolicy.IsAvailable(
                            id,
                            _audioOnly ? ControlBarMediaKind.Audio : ControlBarMediaKind.Video,
                            _audioTrackCount))
                    {
                        visible = false;
                    }

                    // The settings channel only knows "volume" and hides the
                    // mute button and its slider together; the tier treats the
                    // slider separately, so merge the two here.
                    if (visible
                        && string.Equals(id, ControlBarAdaptiveLayout.VolumeSliderId, StringComparison.OrdinalIgnoreCase)
                        && userHidden.Contains(ControlBarAdaptiveLayout.VolumeId))
                    {
                        visible = false;
                    }

                    // The PlayerStyle skin, a third input beside the width tier and the
                    // user's hidden-icon preference.
                    //
                    // This is what `SettingsHelpPlayerStyle` promises: "Compact narrows the
                    // bar and drops the volume slider". Before this, PlayerStyle reached only
                    // `ApplyPlayerStyle`, which assigns a Style whose single setter is
                    // Template -- and WinUI never applies a Template setter to a UserControl,
                    // so all three skins rendered the same inline tree and the setting had no
                    // visible effect at all (instrumented: styleSet=True while Template
                    // stayed null).
                    //
                    // Only the volume slider is dropped: that is the one claim in the string
                    // that names a control, so it is the one that can be asserted.
                    if (visible
                        && ControlBarAdaptiveLayout.SkinHides(AppContext.AppSetting.PlayerStyle, id))
                    {
                        visible = false;
                    }

                    SetHidden(!visible, elements);
                }

                // The More button exists only to reach what the bar cannot show,
                // so its visibility is the menu's own "is there anything to
                // offer" question, asked of the same table the menu is built
                // from. It used to be shown whenever the tier was below Wide,
                // which is not that question: at the narrower tiers every
                // surviving control can still be on the bar, and a control the
                // user hid on purpose is never offered back -- in both cases the
                // button appeared and opened an empty menu.
                SetHidden(
                    !ShowVideoTools && !ControlBarAdaptiveLayout.HasOverflowContent(
                        tier,
                        userHidden,
                        id => ControlBarButtonPolicy.IsAvailable(
                            id,
                            _audioOnly ? ControlBarMediaKind.Audio : ControlBarMediaKind.Video,
                            _audioTrackCount)),
                    MoreButton);

                // Three controls a side plus the transport is more than the
                // default 40px pitch fits in a portrait window; tighten it
                // rather than dropping controls to make room.
                ApplyBarPitch(ControlBarAdaptiveLayout.IsTight(tier));
            }

            /// <summary>
            /// Sets the per-button pitch. The command bars lay their items out
            /// edge to edge, so an item's width is what the pitch really is;
            /// narrowing it tightens the row without touching the glyph size or
            /// the hit target's height.
            ///
            /// These two numbers are AppBarButtonStyle's own width and a step
            /// below it, and that relationship is the point. The style used to
            /// declare 62 while this method wrote 40, so 40 is what the bar
            /// actually showed - which is why measuring the built app reported a
            /// 40 DIP pitch against a 62 DIP style, and why "the buttons are too
            /// small" could not be fixed by editing the style alone. Whatever
            /// the style says, this is the value that lands.
            ///
            /// PlayPauseButton is deliberately absent from the loop below: it is
            /// the one control meant to be larger than its neighbours, and
            /// equalising it here would cancel that.
            /// </summary>
            private void ApplyBarPitch(bool tight)
            {
                // 44 = the style's own button, and the official player's own
                // transport pitch; 36 is the widest step down that still keeps
                // ten slots inside a 340 window.
                const double Wide = 44;
                const double Tight = 36;

                var width = tight ? Tight : Wide;
                ApplyBarPitchValue(width);
            }

            private void ApplyBarPitchValue(double width)
            {
                if (_barPitch == width)
                {
                    return;
                }
                _barPitch = width;

                foreach (var button in PitchControlledButtons())
                {
                    button.Width = width;
                    button.MinWidth = 0;
                }
            }

            /// <summary>
            /// Buttons whose slot width the pitch rule owns. PlayPauseButton is
            /// absent on purpose: it keeps MpvTransportPlayButtonStyle's own 56,
            /// because a play button the same size as everything beside it is
            /// the one thing the official player's bar never does.
            /// </summary>
            private IEnumerable<FrameworkElement> PitchControlledButtons()
            {
                yield return PreviousTrackButton;
                yield return NextTrackButton;
                yield return SkipBackwardButton;
                yield return SkipForwardButton;
                yield return ShuffleButton;
                yield return PlaybackRateButton;
                yield return EqualizerButton;
                yield return DelayButton;
                yield return AbLoopButton;
                yield return TrackSelectionButton;
                yield return ControlPanelButton;
                yield return ZoomButton;
                yield return PiPButton;
                yield return AudioMiniButton;
                yield return MusicQueueButton;
                yield return MusicLyricsButton;
                yield return FullWindowButton;
                yield return FullScreenButton;
                yield return VolumeMuteButton;
                yield return MoreButton;
            }

            /// <summary>
            /// True when this control is hosted in the dedicated PiP window. The
            /// bar switches to the centered layout and shows only volume plus the
            /// transport buttons.
            /// </summary>
            public bool IsPiPHost
            {
                get => _isPiPHost;
                set
                {
                    if (_isPiPHost == value)
                    {
                        return;
                    }
                    _isPiPHost = value;
                    _compactMode = value;
                    ApplyControlBarStyle();
                    UpdatePiPBar();
                    if (value)
                    {
                        DispatcherQueue.TryEnqueue(() => SetOverlayMode(true));
                    }
                    else
                    {
                        SetOverlayMode(false);
                    }
                }
            }

            /// <summary>
            /// Compact host used by the independent audio mini window. It is not
            /// PiP: there is no swap chain and no video surface, and the main
            /// window stays visible.
            /// </summary>
            public bool IsAudioMiniHost
            {
                get => _isAudioMiniHost;
                set
                {
                    if (_isAudioMiniHost == value)
                    {
                        return;
                    }

                    _isAudioMiniHost = value;
                    _compactMode = value;
                    VolumeSlider.Width = (double)Application.Current.Resources[
                        value ? "MpvMiniVolumeSliderWidth" : "MpvTransportVolumeSliderWidth"];
                    ApplyControlBarStyle();
                    SetOverlayMode(false);
                }
            }

            private bool _isAudioMiniHost;

            internal void FocusPlayPause() => PlayPauseButton.Focus(FocusState.Programmatic);
    
            /// <summary>PiP-only toggle hosted at the compact bar's far right (subtitle switch).</summary>
            public ToggleButton? PiPRightToggle
            {
                get;
                set;
            }
    
            /// <summary>Invoked with the new checked state when the PiP subtitle toggle is clicked.</summary>
            public Action<bool>? PiPRightToggleAction
            {
                get;
                set;
            }
    
            /// <summary>
            /// Enables the gradient mask behind the control bar (fullscreen and
            /// PiP overlay). While active, the bar appears when the pointer is
            /// over the mask and retracts when it leaves.
            /// </summary>
    
            /// <summary>
            /// 原版 keeps the upstream control order. 居中 reorders the buttons to
            /// match ModernX: tracks and volume on the left edge, previous/skip/
            /// play/skip/next centered, window controls on the right edge. The
            /// command bars sit in star columns so the middle cluster is centered
            /// between the two edges.
            /// </summary>
            private void ApplyControlBarOrder(string layout)
            {
                // The settings canvas assigns every movable button to the left or
                // right frame (zone 0/2) and orders it inside that frame; the
                // transport group stays fixed. Volume maps to two controls that
                // share the "volume" id and zone.
                bool videoP0 = IsVideoP0Layout;
                var custom = ControlBarLayoutGrammar.ParseCustomOrder(_barProfile.Active.Order);
                var zones = ControlBarLayoutGrammar.ParseZones(_barProfile.Active.Zones);

                (string Id, ICommandBarElement Element)[] catalog =
                [
                    ("volume", VolumeMuteButton),
                    ("volume", VolumeSliderContainer),
                    ("tracks", TrackSelectionButton),
                    ("random", ShuffleButton),
                    ("panel", ControlPanelButton),
                    ("aspect", ZoomButton),
                    ("pip", PiPButton),
                    (ControlBarButtonPolicy.AudioMiniId, AudioMiniButton),
                    (ControlBarButtonPolicy.MusicQueueId, MusicQueueButton),
                    (ControlBarButtonPolicy.MusicLyricsId, MusicLyricsButton),
                    ("fullwindow", FullWindowButton),
                    ("fullscreen", FullScreenButton),
                ];
    
                var leftMovable = new List<(string, ICommandBarElement)>();
                var rightMovable = new List<(string, ICommandBarElement)>();
                foreach (var entry in catalog)
                {
                    var zone = zones.TryGetValue(entry.Id, out var saved) ? saved : ControlBarIconCatalog.DefaultZone(layout, entry.Id);
                    (zone == 0 ? leftMovable : rightMovable).Add(entry);
                }
    
                ICommandBarElement[] left, middle, right;
                var orderedRightMovable = ControlBarLayoutEngine.ReorderMovable(rightMovable.ToArray(), custom);
                ICommandBarElement[] videoTools = videoP0
                    ? [PlaybackRateButton, EqualizerButton, DelayButton, AbLoopButton]
                    : [];

                if (layout == "modernx")
                {
                    left = ControlBarLayoutEngine.ReorderMovable(leftMovable.ToArray(), custom);
                    middle =
                    [
                        PreviousTrackButton, SkipBackwardButton,
                        PlayPauseButton, SkipForwardButton,
                        NextTrackButton,
                    ];
                    right = videoP0
                        ? [.. orderedRightMovable, .. videoTools, MoreButton]
                        : [MoreButton, .. orderedRightMovable];
                }
                else
                {
                    left =
                    [
                        PlayPauseButton, PreviousTrackButton, NextTrackButton, SkipBackwardButton,
                        SkipForwardButton,
                        .. ControlBarLayoutEngine.ReorderMovable(leftMovable.ToArray(), custom),
                    ];
                    middle = [];
                    right = videoP0
                        ? [.. orderedRightMovable, .. videoTools, MoreButton]
                        : [MoreButton, .. orderedRightMovable];
                }
    
                ApplyBarOrders(LeftCommandBar, MiddleCommandBar, RightCommandBar, left, middle, right);
                ApplyCommandBarColumnGeometry(layout, videoP0);
            }
    
            private static void ApplyBarOrders(
                CommandBar left,
                CommandBar middle,
                CommandBar right,
                ICommandBarElement[] leftDesired,
                ICommandBarElement[] middleDesired,
                ICommandBarElement[] rightDesired)
            {
                // The PiP subtitle toggle is defined in PiPWindow.xaml and gets
                // reparented here; make sure it is visible once it joins the bar.
                foreach (var element in rightDesired)
                {
                    if (element is AppBarElementContainer { Content: ToggleButton toggle })
                    {
                        toggle.Visibility = Visibility.Visible;
                    }
                }
    
                // Rebuild from the canonical lists on every apply. The previous
                // implementation only re-added elements that were already present
                // in the bars, so after the PiP compact pass stripped a subset of
                // buttons, later applies silently dropped the missing buttons and
                // the control bar could end up empty (progress bar + times only).
                //
                // When the desired set is unchanged (same button objects, same
                // order), skip the rebuild entirely: PrimaryCommands clears + adds
                // cause visual churn on every settings/language change even though
                // nothing moved. Visibility is a separate channel, so a pure
                // show/hide change still works without rebuilding.
                if (SameElements(left.PrimaryCommands, leftDesired)
                    && SameElements(middle.PrimaryCommands, middleDesired)
                    && SameElements(right.PrimaryCommands, rightDesired))
                {
                    return;
                }
    
                left.PrimaryCommands.Clear();
                middle.PrimaryCommands.Clear();
                right.PrimaryCommands.Clear();
    
                foreach (var element in leftDesired)
                {
                    left.PrimaryCommands.Add(element);
                }
                foreach (var element in middleDesired)
                {
                    middle.PrimaryCommands.Add(element);
                }
                foreach (var element in rightDesired)
                {
                    right.PrimaryCommands.Add(element);
                }
            }
    
            private AppBarButton BuildPiPRightItem(ToggleButton source)
            {
                // A ToggleButton that has already been realized in the XAML tree
                // cannot be reparented into the command bar (Content setter throws
                // E_INVALIDARG), so build a fresh button each time and forward the
                // click through PiPRightToggleAction. The active state tints the
                // glyph with the accent color instead of the AppBarToggleButton
                // checked pill, which paints the whole 40px slot.
                var icon = source.Content as FontIcon;
                var buttonIcon = new FontIcon
                {
                    // The source toggle supplies the system CC glyph F15F;
                    // fallback is the same official ClosedCaptionsInternational.
                    Glyph = icon?.Glyph ?? "\uF15F",
                    FontSize = 19,
                    FontFamily = new FontFamily(IconFonts.SegoeFluentIcons),
                };
                var activeBrush = (Brush)RootGrid.Resources["PiPSubtitleActiveBrush"];
                var button = new AppBarButton
                {
                    Icon = buttonIcon,
                    Style = (Style)RootGrid.Resources["AppBarButtonStyle"],
                    Visibility = Visibility.Visible,
                };
                AutomationProperties.SetName(button, AppContext.AppLang.Subtitles);
                ToolTipService.SetToolTip(button, AppContext.AppLang.Subtitles);
                var active = source.IsChecked == true;
                SetPiPSubtitleTint(buttonIcon, activeBrush, active);
                button.Click += (_, _) =>
                {
                    active = !active;
                    SetPiPSubtitleTint(buttonIcon, activeBrush, active);
                    if (PiPRightToggleAction is { } action)
                    {
                        action(active);
                    }
                };
                return button;
            }

            /// <summary>Tints the active glyph with the accent; when off, the
            /// local value must be cleared (not set to null) so the theme
            /// style's foreground applies again — a local null would override
            /// it and render the glyph near-invisible black.</summary>
            private static void SetPiPSubtitleTint(FontIcon icon, Brush activeBrush, bool active)
            {
                if (active)
                {
                    icon.Foreground = activeBrush;
                }
                else
                {
                    icon.ClearValue(FontIcon.ForegroundProperty);
                }
            }
    
            private static bool SameElements(IList<ICommandBarElement> current, ICommandBarElement[] desired)
            {
                if (current.Count != desired.Length)
                {
                    return false;
                }
                for (int i = 0; i < desired.Length; i++)
                {
                    if (!ReferenceEquals(current[i], desired[i]))
                    {
                        return false;
                    }
                }
                return true;
            }
    
            private static void SetHidden(bool hide, params FrameworkElement[] elements)
            {
                foreach (var element in elements)
                {
                    if (element is not null)
                    {
                        element.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
                    }
                }
            }
    
            /// <summary>Ids the user explicitly hid in the control-bar settings.</summary>
            private HashSet<string> CurrentHiddenIconIds() =>
                ControlBarLayoutGrammar.ParseHiddenIcons(_barProfile.Active.Hidden);

            private IEnumerable<(string Id, Func<string> Label, Action? Invoke, Func<MenuFlyoutSubItem>? Submenu)> OverflowCommands()
            {
                var userHidden = CurrentHiddenIconIds();
                var videoPlan = IsVideoP0Layout ? _videoBarPlan : null;
                var ids = videoPlan is not null
                    ? videoPlan.OverflowIds
                    : ControlBarAdaptiveLayout.OverflowEntries.Select(entry => entry.Id);

                foreach (var id in ids)
                {
                    if (!ControlBarButtonPolicy.IsAvailable(
                        id,
                        _audioOnly ? ControlBarMediaKind.Audio : ControlBarMediaKind.Video,
                        _audioTrackCount))
                    {
                        continue;
                    }

                    // The video plan already excludes user-hidden ids and only
                    // lists entries it demoted for width. Rechecking the shared
                    // table makes that guarantee impossible to undo here.
                    if (userHidden.Contains(id) || !ControlBarAdaptiveLayout.OffersInOverflow(id, userHidden))
                    {
                        continue;
                    }

                    var ui = OverflowUiFor(id);
                    if (ui is null)
                    {
                        continue;
                    }
                    var (button, label, invoke, submenu) = ui.Value;
                    if (videoPlan is not null)
                    {
                        if (videoPlan.VisibleIds.Contains(id))
                        {
                            continue;
                        }
                    }
                    else if (!OffersInOverflow(button, userHidden, null))
                    {
                        continue;
                    }
                    yield return (id, label, invoke, submenu);
                }
            }

            private void MoreFlyout_Opening(object? sender, object e)
            {
                ClearAbLoopMenuItem();
                ClearZoomSubmenuItems();
                MoreFlyout.Items.Clear();
                ClearPlaybackRateSubmenuItems();
                ClearPlaybackModeMenuItem();
                ClearFullWindowMenuItem();
                ClearFullScreenMenuItem();
                var videoPlan = IsVideoP0Layout ? _videoBarPlan : null;
                foreach (var (id, label, invoke, submenu) in OverflowCommands())
                {
                    if (submenu is not null)
                    {
                        MoreFlyout.Items.Add(submenu());
                        continue;
                    }
                    if (id == ControlBarButtonPolicy.MusicLyricsId)
                    {
                        var toggle = new ToggleMenuFlyoutItem { Text = label(), IsChecked = MusicLyricsButton.IsChecked == true };
                        toggle.Click += (_, _) => invoke?.Invoke();
                        MoreFlyout.Items.Add(toggle);
                        continue;
                    }
                    if (videoPlan is not null && id == "random")
                    {
                        MoreFlyout.Items.Add(BuildPlaybackModeMenuItem());
                        continue;
                    }
                    if (videoPlan is not null && id == "ab-loop")
                    {
                        MoreFlyout.Items.Add(BuildAbLoopMenuItem());
                        continue;
                    }
                    if (videoPlan is not null && id == "music-queue")
                    {
                        var musicQueueItem = new MenuFlyoutItem { Text = label() };
                        musicQueueItem.Click += (_, _) => OnMusicQueueClick(MoreButton, new RoutedEventArgs());
                        MoreFlyout.Items.Add(musicQueueItem);
                        continue;
                    }
                    if (videoPlan is not null && id == "fullwindow")
                    {
                        MoreFlyout.Items.Add(BuildFullWindowMenuItem(label()));
                        continue;
                    }
                    if (videoPlan is not null && id == "fullscreen")
                    {
                        MoreFlyout.Items.Add(BuildFullScreenMenuItem(label()));
                        continue;
                    }
                    var item = new MenuFlyoutItem { Text = label() };
                    item.Click += (_, _) => invoke?.Invoke();
                    MoreFlyout.Items.Add(item);
                }
                if (ShowVideoTools && ScreenshotMenu is { } screenshot && ToggleMediaStatistics is { } toggleStatistics)
                {
                    if (MoreFlyout.Items.Count > 0)
                    {
                        MoreFlyout.Items.Add(new MenuFlyoutSeparator());
                    }
                    MoreFlyout.Items.Add(screenshot());
                    var mediaInfo = new MenuFlyoutItem { Text = AppContext.AppLang.ViewMediaInfo };
                    mediaInfo.Click += (_, _) => toggleStatistics();
                    MoreFlyout.Items.Add(mediaInfo);
                }
            }

            /// <summary>
            /// The overflow entry for the one playback-mode cycle button. It is
            /// rebuilt per opening and tracked so its text can follow the same
            /// current-mode label as ShuffleButton while the menu is open.
            /// </summary>
            private MenuFlyoutItem? _playbackModeMenuItem;

            private void ClearPlaybackModeMenuItem()
            {
                if (_playbackModeMenuItem is { } item)
                {
                    item.Click -= OnPlaybackModeClick;
                    _playbackModeMenuItem = null;
                }
            }

            /// <summary>
            /// Names the video More entry after the mode it currently presents,
            /// exactly like the direct ShuffleButton, because the click advances
            /// the four-state cycle instead of selecting shuffle directly. The
            /// legacy audio branch keeps its existing fixed row.
            /// </summary>
            private MenuFlyoutItem BuildPlaybackModeMenuItem()
            {
                ClearPlaybackModeMenuItem();
                var item = new MenuFlyoutItem { Text = PlaybackModeLabel() };
                item.Click += OnPlaybackModeClick;
                _playbackModeMenuItem = item;
                return item;
            }

            /// <summary>
            /// Video More entries for the two window-mode toggles. They are native
            /// ToggleMenuFlyoutItems built per opening and tracked, so their check
            /// state is seeded from, and follows, the same field that drives the
            /// direct button's glyph. A toggle's provisional pre-Click flip is never
            /// read as state: the click runs the original command once and then
            /// reconciles the check mark from that field.
            /// </summary>
            private ToggleMenuFlyoutItem? _fullWindowMenuItem;
            private ToggleMenuFlyoutItem? _fullScreenMenuItem;

            private void ClearFullWindowMenuItem()
            {
                if (_fullWindowMenuItem is { } item)
                {
                    item.Click -= MoreFullWindowItem_Click;
                    _fullWindowMenuItem = null;
                }
            }

            private void ClearFullScreenMenuItem()
            {
                if (_fullScreenMenuItem is { } item)
                {
                    item.Click -= MoreFullScreenItem_Click;
                    _fullScreenMenuItem = null;
                }
            }

            private ToggleMenuFlyoutItem BuildFullWindowMenuItem(string label)
            {
                ClearFullWindowMenuItem();
                var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = _fullWindowActive };
                item.Click += MoreFullWindowItem_Click;
                _fullWindowMenuItem = item;
                return item;
            }

            private ToggleMenuFlyoutItem BuildFullScreenMenuItem(string label)
            {
                ClearFullScreenMenuItem();
                var item = new ToggleMenuFlyoutItem { Text = label, IsChecked = _fullScreenActive };
                item.Click += MoreFullScreenItem_Click;
                _fullScreenMenuItem = item;
                return item;
            }

            private void MoreFullWindowItem_Click(object sender, RoutedEventArgs e)
            {
                ToggleFullWindow();
                SyncFullWindowMenuItem();
            }

            private void MoreFullScreenItem_Click(object sender, RoutedEventArgs e)
            {
                ToggleFullScreen();
                SyncFullScreenMenuItem();
            }

            private void SyncFullWindowMenuItem()
            {
                if (_fullWindowMenuItem is { } item)
                {
                    item.IsChecked = _fullWindowActive;
                }
            }

            private void SyncFullScreenMenuItem()
            {
                if (_fullScreenMenuItem is { } item)
                {
                    item.IsChecked = _fullScreenActive;
                }
            }

            /// <summary>
            /// One rule for "does the overflow menu offer this control right now".
            /// The menu reads it directly, and
            /// ControlBarAdaptiveLayout.HasOverflowContent applies the same rule to
            /// the same table to decide the More button's visibility. A control
            /// already on the bar is not offered again; one the user hid through
            /// the settings is not offered back, because the menu never undoes a
            /// deliberate choice.
            /// </summary>
            private static bool OffersInOverflow(
                FrameworkElement sourceButton,
                IReadOnlySet<string> userHidden,
                string? hiddenId) =>
                sourceButton.Visibility != Visibility.Visible
                && (hiddenId is null || !userHidden.Contains(hiddenId));

            /// <summary>
            /// What the overflow menu needs in order to render one entry, keyed by
            /// the ids in ControlBarAdaptiveLayout.OverflowEntries. The label is a
            /// delegate rather than a captured string, so a language change is
            /// picked up on the next open without rebuilding anything.
            /// </summary>
            private (FrameworkElement Button, Func<string> Label, Action? Invoke, Func<MenuFlyoutSubItem>? Submenu)? OverflowUiFor(string id) =>
                id switch
                {
                    "skip-back" => (SkipBackwardButton, () => AppContext.AppLang.MoreSkipBackward, Backward, null),
                    "skip-forward" => (SkipForwardButton, () => AppContext.AppLang.MoreSkipForward, Forward, null),
                    "random" => (ShuffleButton, () => AppContext.AppLang.MoreShuffle, () => OnPlaybackModeClick(null, null), null),
                    "rate" => (PlaybackRateButton, () => AppContext.AppLang.MorePlaybackRate, null, BuildPlaybackRateSubmenu),
                    "aspect" => (ZoomButton, () => AppContext.AppLang.MoreZoom, null, BuildZoomSubmenu),
                    "previous" => (PreviousTrackButton, () => AppContext.AppLang.MorePreviousTrack, () => PreviousTrackButton_Click(null, null), null),
                    "next" => (NextTrackButton, () => AppContext.AppLang.MoreNextTrack, () => NextTrackButton_Click(null, null), null),
                    "fullwindow" => (FullWindowButton, () => AppContext.AppLang.MoreFullWindow, () => ToggleFullWindow(), null),
                    "tracks" => (TrackSelectionButton, () => AppContext.AppLang.ControlBarIconTracks, OpenTrackSelectorFromMore, null),
                    "panel" => (ControlPanelButton, () => AppContext.AppLang.ControlBarIconPanel, () => ControlPanelButton_Click(ControlPanelButton, new RoutedEventArgs()), null),
                    "pip" => (PiPButton, () => AppContext.AppLang.SettingsPiP, () => OnPiPClick(PiPButton, new RoutedEventArgs()), null),
                    "fullscreen" => (FullScreenButton, () => AppContext.AppLang.MoreFullScreen, () => ToggleFullScreen(), null),
                    "equalizer" => (EqualizerButton, () => AppContext.AppLang.PanelEqualizer, ShowEqualizerFlyoutFromMore, null),
                    "delay" => (DelayButton, () => AppContext.AppLang.PanelDelay, ShowDelayFlyoutFromMore, null),
                    "ab-loop" => (AbLoopButton, () => AppContext.AppLang.ControlBarIconAbLoop, ToggleAbLoopFromMore, null),
                    "music-queue" => (MusicQueueButton, () => AppContext.AppLang.ShellNavQueue, () => OnMusicQueueClick(MusicQueueButton, new RoutedEventArgs()), null),
                    ControlBarButtonPolicy.MusicLyricsId => (MusicLyricsButton, () => AppContext.AppLang.PanelLyrics, ToggleMusicLyricsFromMenu, null),
                    _ => null,
                };

            private FrameworkElement? _trackSelectorAnchor;

            private void OpenTrackSelectorFromMore()
            {
                _trackSelectorAnchor = MoreButton;
                try
                {
                    TrackSelectionButton_Click(TrackSelectionButton, new RoutedEventArgs());
                }
                finally
                {
                    _trackSelectorAnchor = null;
                }
            }

            private void ShowEqualizerFlyoutFromMore() =>
                DispatcherQueue.TryEnqueue(() => EqualizerFlyout.ShowAt(MoreButton));

            private void ShowDelayFlyoutFromMore() =>
                DispatcherQueue.TryEnqueue(() => DelayFlyout.ShowAt(MoreButton));

            private void ToggleAbLoopFromMore()
            {
                InvokeAbLoopAction();
            }

            /// <summary>
            /// Video More's A-B row is plain text named after the live next action,
            /// never a two-state check. It is rebuilt on every open and updated
            /// while open; the legacy/audio branch keeps its original label.
            /// </summary>
            private MenuFlyoutItem? _abLoopMenuItem;

            private void ClearAbLoopMenuItem()
            {
                if (_abLoopMenuItem is { } item)
                {
                    item.Click -= AbLoopMenuItem_Click;
                    _abLoopMenuItem = null;
                }
            }

            private MenuFlyoutItem BuildAbLoopMenuItem()
            {
                ClearAbLoopMenuItem();
                var item = new MenuFlyoutItem { Text = CurrentAbLoopActionLabel() };
                item.Click += AbLoopMenuItem_Click;
                _abLoopMenuItem = item;
                return item;
            }

            private void AbLoopMenuItem_Click(object sender, RoutedEventArgs e)
            {
                ToggleAbLoopFromMore();
            }

            /// <summary>
            /// Tracks overflow-clone handlers so every rebuild and unload detaches
            /// the previous menu generation instead of leaking subscriptions.
            /// </summary>
            private readonly List<MenuFlyoutItem> _playbackRateSubmenuItems = [];

            private void ClearPlaybackRateSubmenuItems()
            {
                foreach (var item in _playbackRateSubmenuItems)
                {
                    item.Click -= PlaybackRateFlyout_MenuFlyoutItem_Click;
                }
                _playbackRateSubmenuItems.Clear();
            }

            /// <summary>
            /// Clones the standard rate flyout into a submenu item. Presets stay
            /// ToggleMenuFlyoutItem clones so WinUI draws the native check mark;
            /// the custom command stays a plain MenuFlyoutItem.
            /// </summary>
            private MenuFlyoutSubItem BuildPlaybackRateSubmenu()
            {
                ClearPlaybackRateSubmenuItems();
                var submenu = new MenuFlyoutSubItem { Text = AppContext.AppLang.MorePlaybackRate };
                foreach (var item in PlaybackRateFlyout.Items)
                {
                    MenuFlyoutItem? clone = item switch
                    {
                        ToggleMenuFlyoutItem preset => new ToggleMenuFlyoutItem { Text = preset.Text, Tag = preset.Tag, IsChecked = preset.IsChecked },
                        MenuFlyoutItem source => new MenuFlyoutItem { Text = source.Text, Tag = source.Tag },
                        _ => null,
                    };
                    if (clone is null)
                    {
                        continue;
                    }
                    clone.Click += PlaybackRateFlyout_MenuFlyoutItem_Click;
                    _playbackRateSubmenuItems.Add(clone);
                    submenu.Items.Add(clone);
                }
                if (_mediaPlayer is { } player)
                {
                    UpdatePlaybackRateUI(player.PlaybackSpeed());
                }
                return submenu;
            }
    
            /// <summary>Clones the zoom flyout into a submenu item, so the aspect
            /// control stays reachable at the tiers that take its button off the
            /// bar (Minimal).</summary>
            private MenuFlyoutSubItem BuildZoomSubmenu()
            {
                var submenu = new MenuFlyoutSubItem { Text = AppContext.AppLang.MoreZoom };
                AddZoomOptions(submenu.Items, ZoomSelectionMenu_Click, _zoomSubmenuItems);
                return submenu;
            }

        private void UpdateToolbarVisibility(double w)
            {
                if (_isPiPHost || _isAudioMiniHost)
                {
                    // Compact windows have their own button and width policy.
                    if (_currentSegment != 0)
                    {
                        _currentSegment = 0;
                    }
                    return;
                }

                if (IsVideoP0Layout)
                {
                    _currentSegment = (int)TierForWidth(w);
                    ApplyVideoControlBarLayout(w);
                    return;
                }

                var tier = TierForWidth(w);
                if ((int)tier == _currentSegment)
                {
                    return;
                }

                _currentSegment = (int)tier;
                ApplyControlBarVisibility(tier, CurrentHiddenIconIds());
            }

            /// <summary>Re-applies the width-adaptive state after a layout mode change.</summary>
            public void RefreshAdaptiveState()
            {
                UpdateToolbarVisibility(ActualWidth);
            }

            /// <summary>
            /// Converts a point expressed relative to the control bar into the
            /// coordinate space of <paramref name="target"/> (the video panel).
            /// Used to place the seek-bar hover thumbnail over the video surface.
            /// </summary>
            public Point TransformSliderPoint(UIElement target, double x, double y)
            {
                return TransformToVisual(target).TransformPoint(new Point(x, y));
            }

            /// <summary>Flips the overlay control panel between shown and hidden.</summary>
            public void ToggleControlPanel()
            {
                // The requested state, not just the last settled flag, decides
                // the action. A second press during the debounce or the conceal
                // animation must cancel the hide; a late completion must never
                // leave the flag saying "shown" over a collapsed tree.
                var hiding = _panelAnimation.IsHiding || _hideDelayTimer.IsEnabled;
                var actuallyShown = _controlPanelIsVisible
                    && ControlPanelGrid.Visibility == Visibility.Visible;
                if (actuallyShown && !hiding)
                {
                    HideControlPanel();
                }
                else
                {
                    ShowControlPanel();
                }
            }
    }
}
