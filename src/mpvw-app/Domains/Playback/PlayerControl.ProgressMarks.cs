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
using System.Globalization;
using System.Linq;
using Windows.Foundation;
using Windows.UI;
namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Chapter tick and A/B-loop markers drawn over the progress slider.
    /// </summary>
    public sealed partial class PlayerControl
    {
            private ulong? _abLoopAObserver;
            private ulong? _abLoopBObserver;
            private Microsoft.UI.Dispatching.DispatcherQueue? _abLoopObserverDispatcher;

            private void AbLoopButton_Click(object sender, RoutedEventArgs e)
            {
                InvokeAbLoopAction();
            }

            /// <summary>Runs the existing single action and refreshes the progress marks.</summary>
            private void InvokeAbLoopAction()
            {
                ToggleAbLoop();
                UpdateAbLoopMarks();
            }

            /// <summary>
            /// Cycles the A-B loop: first action marks A at the current position,
            /// second closes the loop at B, third clears both.
            ///
            /// mpv exposes the two points as independent properties and has no
            /// toggle of its own, so the cycle lives here, next to the markers
            /// it drives. The shipped libmpv requires the explicit <c>set</c>
            /// command form; bare property names are rejected as invalid. The
            /// same live-state rule as the feedback picks the one next action,
            /// treats a stored zero as a real point, and sends nothing on an
            /// unknown readback.
            /// </summary>
            private void ToggleAbLoop()
            {
                if (MediaPlayer is not { } player)
                {
                    return;
                }

                switch (ReadAbLoopNextAction())
                {
                    // Neither point set yet -> mark A at the current position.
                    case AbLoopNextAction.SetStart:
                        player.Command(["set", AbLoopActionState.PropertyA, Seconds(player.Position())]);
                        return;

                    // A set but B not -> close the loop.
                    case AbLoopNextAction.SetEnd:
                        player.Command(["set", AbLoopActionState.PropertyB, Seconds(player.Position())]);
                        return;

                    // B set, with or without A -> clear both, as before.
                    case AbLoopNextAction.Clear:
                        player.Command(["set", AbLoopActionState.PropertyA, AbLoopActionState.ClearValue]);
                        player.Command(["set", AbLoopActionState.PropertyB, AbLoopActionState.ClearValue]);
                        return;

                    default:
                        return;
                }
            }

            /// <summary>Invariant formatting: mpv parses these as C locale numbers.</summary>
            private static string Seconds(double value) => value.ToString(CultureInfo.InvariantCulture);

            /// <summary>One live read of both mpv points; failures are unknown, never guessed.</summary>
            private AbLoopNextAction ReadAbLoopNextAction(out double a, out double b)
            {
                a = -1;
                b = -1;
                if (MediaPlayer is not { } player)
                {
                    return AbLoopNextAction.Unknown;
                }

                try
                {
                    // mpv reports "no" through the string view when a point is
                    // genuinely unset; a failed availability read is unknown.
                    if (!player.TryGetPropertyString(AbLoopActionState.PropertyA, out _)
                        || !player.TryGetPropertyString(AbLoopActionState.PropertyB, out _))
                    {
                        return AbLoopNextAction.Unknown;
                    }

                    a = player.AbLoopA();
                    b = player.AbLoopB();
                    return AbLoopActionState.Classify(a, b);
                }
                catch (Exception)
                {
                    a = -1;
                    b = -1;
                    return AbLoopNextAction.Unknown;
                }
            }

            private AbLoopNextAction ReadAbLoopNextAction() => ReadAbLoopNextAction(out _, out _);

            private string AbLoopActionLabel(AbLoopNextAction action)
            {
                var lang = AppContext.AppLang;
                return AbLoopActionState.SelectLabel(
                    action,
                    AppContext.AppSetting.CurrentLanguage,
                    lang.ControlBarIconAbLoop,
                    lang.ControlBarAbLoopSetStart,
                    lang.ControlBarAbLoopSetEnd,
                    lang.ControlBarAbLoopClear);
            }

            private string CurrentAbLoopActionLabel() =>
                AbLoopActionLabel(IsVideoP0Layout ? ReadAbLoopNextAction() : AbLoopNextAction.Unknown);

            private void UpdateAbLoopActionLabel() =>
                ApplyAbLoopActionLabel(IsVideoP0Layout ? ReadAbLoopNextAction() : AbLoopNextAction.Unknown);

            /// <summary>Writes the same short action label to both video entry points.</summary>
            private void ApplyAbLoopActionLabel(AbLoopNextAction action)
            {
                var label = AbLoopActionLabel(action);
                ToolTipService.SetToolTip(AbLoopButton, label);
                AutomationProperties.SetName(AbLoopButton, label);
                if (_abLoopMenuItem is { } item)
                {
                    item.Text = label;
                }
            }

            /// <summary>Watches both live properties so shortcuts update even while paused.</summary>
            private void ObserveAbLoopPoints()
            {
                if (MediaPlayer is not { } player)
                {
                    return;
                }

                _abLoopObserverDispatcher ??= DispatcherQueue;
                _abLoopAObserver ??= player.ObserveProperty(AbLoopActionState.PropertyA, AbLoopPropertyChanged);
                _abLoopBObserver ??= player.ObserveProperty(AbLoopActionState.PropertyB, AbLoopPropertyChanged);
            }

            private void UnobserveAbLoopPoints()
            {
                if (MediaPlayer is { } player)
                {
                    if (_abLoopAObserver is { } a)
                    {
                        player.UnobserveProperty(a);
                    }
                    if (_abLoopBObserver is { } b)
                    {
                        player.UnobserveProperty(b);
                    }
                }

                _abLoopAObserver = null;
                _abLoopBObserver = null;
                _abLoopObserverDispatcher = null;
            }

            private void AbLoopPropertyChanged(string name, string value)
            {
                if (_abLoopObserverDispatcher is { } dispatcher)
                {
                    dispatcher.TryEnqueue(() => UpdateAbLoopActionLabel());
                }
            }
    
    
            /// <summary>Positions the A/B markers on the progress bar from mpv's ab-loop properties.</summary>
            private void UpdateAbLoopMarks()
            {
                var duration = _draft is not null ? 100 : MediaPlayer?.Duration() ?? 0;
                var action = ReadAbLoopNextAction(out var a, out var b);
                ApplyAbLoopActionLabel(IsVideoP0Layout ? action : AbLoopNextAction.Unknown);
                if (_draft is not null) (a, b) = (45, 80);
                var width = AbLoopMarksCanvas.ActualWidth;
                var height = AbLoopMarksCanvas.ActualHeight;
                if (width <= 0 || height <= 0)
                {
                    return;
                }
    
                if (a >= 0 && duration > 0)
                {
                    AbLoopMarkA.Visibility = Visibility.Visible;
                    Canvas.SetLeft(AbLoopMarkA, ControlBarTimelineGeometry.MarkerLeft(
                        a / duration, width, AbLoopMarkA.Width));
                    Canvas.SetTop(AbLoopMarkA, ControlBarTimelineGeometry.CenterTop(
                        height, AbLoopMarkA.Height));
                }
                else
                {
                    AbLoopMarkA.Visibility = Visibility.Collapsed;
                }
    
                if (b > 0 && duration > 0)
                {
                    AbLoopMarkB.Visibility = Visibility.Visible;
                    Canvas.SetLeft(AbLoopMarkB, ControlBarTimelineGeometry.MarkerLeft(
                        b / duration, width, AbLoopMarkB.Width));
                    Canvas.SetTop(AbLoopMarkB, ControlBarTimelineGeometry.CenterTop(
                        height, AbLoopMarkB.Height));
                }
                else
                {
                    AbLoopMarkB.Visibility = Visibility.Collapsed;
                }
            }
    
            /// <summary>
            /// Draws thin tick marks on the progress bar at chapter starts. The
            /// chapter list and brush are cached per media; SizeChanged only
            /// repositions ticks when the bar width actually changed.
            /// </summary>
            private void InvalidateChapterCache()
            {
                _cachedChapterTimes = null;
                _cachedChapterDuration = double.NaN;
                _lastChapterMarkWidth = double.NaN;
            }
    
            private void UpdateChapterMarks(bool force = false)
            {
                var duration = _draft is not null ? 100 : MediaPlayer?.Duration() ?? 0;
                var width = ChapterMarksCanvas.ActualWidth;
                var height = ChapterMarksCanvas.ActualHeight;
                if (width <= 0 || height <= 0 || duration <= 0)
                {
                    ChapterMarksCanvas.Children.Clear();
                    return;
                }
    
                if (force
                    || _cachedChapterTimes is null
                    || Math.Abs(duration - _cachedChapterDuration) > 0.001)
                {
                    _cachedChapterTimes = _draft is not null ? [15, 30, 55, 70, 90]
                        : MediaPlayer?.GetChapters() is { Count: > 0 } chapters
                        ? chapters.Where(c => c.Time > 0).Select(c => c.Time).ToArray()
                        : [];
                    _cachedChapterDuration = duration;

                    // A theme resource, not a hard-coded white.
                    //
                    // It was #80FFFFFF - 50% white - which is invisible on a light
                    // surface and only just visible on a dark one, so chapter
                    // marks effectively did not exist. TextFillColorSecondary sits
                    // at the right contrast in BOTH themes, and it is the same
                    // brush the slider's own secondary text uses, so the marks read
                    // as part of the bar rather than as something stuck on it.
                    //
                    // Resolved through the control's own resource lookup: the
                    // Application indexer resolves against the APPLICATION theme,
                    // not this element's, which is the trap this codebase has hit
                    // before.
                    _chapterTickBrush = Resources.TryGetValue("MpvChapterTickBrush", out var brush)
                        && brush is SolidColorBrush resolved
                            ? resolved
                            : new SolidColorBrush(Windows.UI.Color.FromArgb(0xB3, 0x80, 0x80, 0x80));
                }
    
                if (Math.Abs(width - _lastChapterMarkWidth) < 1.0 && !force)
                {
                    return;
                }
                _lastChapterMarkWidth = width;
    
                ChapterMarksCanvas.Children.Clear();
                foreach (var time in _cachedChapterTimes)
                {
                    // 2 DIP wide with a 1 DIP radius and full track height: a 1
                    // DIP hairline at 100% scaling renders as a single subpixel
                    // column and the compositor can drop it entirely, which is the
                    // "chapter marks are almost invisible" report. The mark also
                    // spans the whole track rather than a third of it, so it reads
                    // as a segment boundary instead of a stray dot.
                    const double tickWidth = 2;
                    const double tickHeight = 10;
                    var tick = new Border
                    {
                        Width = tickWidth,
                        Height = tickHeight,
                        CornerRadius = new CornerRadius(1),
                        Background = _chapterTickBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                    };

                    // Centred and clamped inside the track canvas, so boundary
                    // chapters do not draw half a tick outside the row.
                    Canvas.SetLeft(tick, ControlBarTimelineGeometry.MarkerLeft(
                        time / duration, width, tickWidth));
                    Canvas.SetTop(tick, ControlBarTimelineGeometry.CenterTop(height, tickHeight));
                    ChapterMarksCanvas.Children.Add(tick);
                }
            }
    
    }
}
