using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Quick-control panel lifecycle (open / language refresh). The section
    /// builders live in the QuickControlPanel.* partials; this file only
    /// wires the host and composes the tab shell.
    /// </summary>
    public sealed partial class PlayerControl
    {
        private ContentDialog? _controlPanelDialog;
        internal Func<ControlDescriptor<double>>? SongLyricOffsetField { get; set; }

        private const double PanelWidth = 560;
        private const double DialogPadding = 12;
        private const double DialogMargin = 8;
        private const double PopupGap = 8;

        private void RefreshOpenControlPanel()
        {
            if (_controlPanelDialog?.Content is QuickControlPanel panel)
            {
                BuildControlPanel(panel);
            }
        }

        private void OnLanguageChanged()
        {
            if (_controlPanelDialog is { } dialog)
            {
                dialog.Title = AppContext.AppLang.ControlBarIconPanel;
                RefreshOpenControlPanel();
            }
        }

        private async void ControlPanelButton_Click(object sender, RoutedEventArgs e)
        {
            if (_controlPanelDialog is not null || XamlRoot is not { } root)
            {
                return;
            }

            var panel = new QuickControlPanel();
            var lang = AppContext.AppLang;
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = lang.ControlBarIconPanel,
                Content = panel,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetAutomationId(dialog, "PlaybackControlDialog");
            dialog.Resources["ContentDialogMaxWidth"] = PanelWidth + (2 * DialogPadding) + 2;
            dialog.Resources["ContentDialogPadding"] = new Thickness(DialogPadding);

            // Keep dialog chrome inside the current player, including the compact hosts.
            void FitDialog()
            {
                panel.Width = Math.Clamp(root.Size.Width - (2 * (DialogPadding + DialogMargin)) - 2, 0, PanelWidth);
                dialog.Resources["ContentDialogMaxHeight"] = Math.Max(0, root.Size.Height - (2 * DialogMargin));
            }
            void RootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => FitDialog();

            FitDialog();
            BuildControlPanel(panel);
            _controlPanelDialog = dialog;
            root.Changed += RootChanged;
            try
            {
                await dialog.ShowAsync();
            }
            finally
            {
                root.Changed -= RootChanged;
                _controlPanelDialog = null;
            }
        }

        internal void DismissQuickControls() => _controlPanelDialog?.Hide();

        /// <summary>Shows the track selector above its anchor.</summary>
        private void OpenTrackSelector(FrameworkElement anchor)
        {
            TrackSelectionPopup.PlacementTarget = anchor;
            TrackSelectionPopup.DesiredPlacement = PlacementFor(anchor, TrackSelectorWidth);
            TrackSelectionPopup.HorizontalOffset = 0;
            TrackSelectionPopup.VerticalOffset = -PopupGap;
            TrackSelectionPopup.IsOpen = true;
        }

        /// <summary>Size cap of the track selector, matching its XAML MaxWidth.</summary>
        private const double TrackSelectorWidth = 560;

        /// <summary>
        /// Picks the horizontal placement that keeps a popup on the display.
        ///
        /// <c>Top</c> centres the popup on its button, which is the house style.
        /// But these popups are deliberately <b>not</b> constrained to the window
        /// (that is the whole point of ShouldConstrainToRootBounds), so nothing
        /// pulls one back when centring it would run it off the edge of the
        /// screen -- the framework only constrains what it owns. When the centred
        /// box would not fit, the popup's edge is aligned to the button's edge
        /// instead: still directly above the button, just not centred on it.
        /// That is a bend, not a fallback -- it keeps every pixel on screen.
        ///
        /// The work area is read from the window's own DisplayArea, so a
        /// multi-monitor setup with different sizes is handled per window, and
        /// the taskbar is excluded because WorkArea is not Bounds.
        /// </summary>
        private static PopupPlacementMode PlacementFor(FrameworkElement anchor, double popupWidth)
        {
            if (anchor.XamlRoot?.Content is not UIElement root)
            {
                return PopupPlacementMode.Top;
            }
            if (App.Window?.AppWindow is not { } appWindow)
            {
                return PopupPlacementMode.Top;
            }

            // Physical pixels in, device-independent pixels out: the layout works
            // in DIPs and the display is described in raw pixels.
            var scale = anchor.XamlRoot.RasterizationScale;
            if (scale <= 0)
            {
                scale = 1;
            }

            var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest);
            if (area is null)
            {
                return PopupPlacementMode.Top;
            }

            // The usable strip, expressed relative to the window's own origin so
            // it can be compared with a point measured inside the XamlRoot.
            var work = area.WorkArea;
            var usableLeft = (work.X - appWindow.Position.X) / scale;
            var usableRight = (work.X + work.Width - appWindow.Position.X) / scale;

            var anchorLeft = anchor
                .TransformToVisual(root)
                .TransformPoint(new Windows.Foundation.Point(0, 0)).X;
            var centred = anchorLeft + ((anchor.ActualWidth - popupWidth) / 2);

            if (centred < usableLeft)
            {
                return PopupPlacementMode.TopEdgeAlignedLeft;
            }
            if (centred + popupWidth > usableRight)
            {
                return PopupPlacementMode.TopEdgeAlignedRight;
            }
            return PopupPlacementMode.Top;
        }

        private void BuildControlPanel(QuickControlPanel panel)
        {
            panel.MediaPlayer = _mediaPlayer;
            var lang = AppContext.AppLang;
            var content = panel.ContentPanel;
            content.Children.Clear();

            var bar = new SelectorBar
            {
                IsTabStop = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var playbackScope = BuildPlaybackScope();
            Grid.SetRow(playbackScope, 1);
            var pageHost = new Grid();
            Grid.SetRow(pageHost, 2);
            // A song has no picture to adjust, and a film has no ReplayGain
            // to normalise: the two sets are about different things, so the
            // panel builds one or the other rather than greying rows out.
            var pages = new List<(string Text, string Glyph, Action<StackPanel> Build)>();
            if (_audioOnly)
            {
                pages.Add((lang.SettingsCategoryPlayback, "\uF608", root => panel.BuildMusicPlay(root)));
                pages.Add((lang.PanelQuality, "\uEB30", root => panel.BuildMusicQuality(root)));
                pages.Add((lang.PanelEqualizer, "\uF407", root => panel.BuildMusicEqualizer(root)));
                if (SongLyricOffsetField is { } lyricOffset)
                {
                    pages.Add((lang.PanelLyrics, "\uF6EC", root => QuickControlPanel.BuildLyricsOffset(root, lyricOffset())));
                }

                var audioTracks = _mediaPlayer?.GetAudioTracks() ?? [];
                if (ControlBarButtonPolicy.ShowsAudioTrackEntry(
                    ControlBarMediaKind.Audio,
                    audioTracks.Count))
                {
                    pages.Add((lang.ControlBarIconTracks, "\uE8D6", root => panel.BuildMusicTracks(root, audioTracks)));
                }
            }
            else
            {
                pages.Add((lang.SettingsCategoryAudio, "\uF472", root => panel.BuildAudio(root)));
                pages.Add((lang.SettingsCategoryVideo, "\uF84D", root => panel.BuildVideo(root)));
                pages.Add((lang.SettingsCategorySubtitles, "\uEBCD", root => panel.BuildSubtitles(root)));
            }
            var items = new List<SelectorBarItem>(pages.Count);
            var scrollers = new List<ScrollViewer>(pages.Count);
            foreach (var (text, glyph, build) in pages)
            {
                var cards = new StackPanel
                {
                    Spacing = QuickControlPanel.PopupMetric("MpvSpaceS"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                build(cards);
                var scroller = new ScrollViewer
                {
                    Content = cards,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    HorizontalScrollMode = ScrollMode.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollMode = ScrollMode.Auto,
                    Padding = new Thickness(0, 0, QuickControlPanel.PopupMetric("MpvSpaceXs"), 0),
                    // Only the selected page is laid out, so the three
                    // scrollers cannot each grab the host's height.
                    Visibility = Visibility.Collapsed,
                };
                scrollers.Add(scroller);
                pageHost.Children.Add(scroller);

                // Text plus Icon, nothing else. The item template in WinUI
                // 2.3.9 presents exactly PART_IconVisual (bound to Icon) and
                // PART_TextVisual (bound to Text); Child sits behind a bare
                // "Placeholder for Child UIElement" comment and is never
                // presented, so a composite header put there would render an
                // empty tab and raise nothing anywhere.
                var item = new SelectorBarItem
                {
                    Text = text,
                    FontSize = QuickControlPanel.PopupMetric("MpvPopupLabelFontSize"),
                    Icon = new FontIcon
                    {
                        Glyph = glyph,
                        FontSize = QuickControlPanel.PopupMetric("MpvPopupIconSize"),
                        FontFamily = QuickControlPanel.PanelIconFont,
                    },
                };
                // The header is an icon plus text. WinUI leaves an item
                // unnamed whenever the caption is not a plain string on a
                // template part it owns, and this app measured exactly that
                // shape before the track selector's four tabs were named by
                // hand. Naming it here keeps the reads-the-same guarantee.
                AutomationProperties.SetName(item, text);
                items.Add(item);
                bar.Items.Add(item);
            }

            bar.SizeChanged += (_, args) =>
            {
                var columnWidth = Math.Floor(args.NewSize.Width / items.Count);
                // Compact hosts keep the selector's natural item widths and scrolling.
                var itemWidth = columnWidth >= 104 ? columnWidth : double.NaN;
                foreach (var item in items)
                {
                    item.Width = itemWidth;
                }
            };

            // Subscribed before the initial selection so the handler, not a
            // second hand-written line, is what decides which page is up.
            // Both orders end in the same state, and this one leaves a single
            // place that maps "selected item" to "visible page".
            bar.SelectionChanged += (sender, _) =>
            {
                var selected = sender.SelectedItem;
                for (var i = 0; i < items.Count; i++)
                {
                    scrollers[i].Visibility = ReferenceEquals(items[i], selected)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }
            };
            // The first page is the default, matching the Pivot's own
            // selection of its first item. Setting it can be a no-op until the
            // bar is templated, so the fallback is stated here rather than
            // inferred: the audio page is what the panel opens on.
            scrollers[0].Visibility = Visibility.Visible;
            bar.SelectedItem = items[0];

            content.Children.Add(bar);
            content.Children.Add(playbackScope);
            content.Children.Add(pageHost);
            var close = new Button
            {
                Content = lang.Close,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinHeight = 32,
            };
            AutomationProperties.SetAutomationId(close, "PlaybackControlCloseButton");
            close.Click += (_, _) => DismissQuickControls();
            Grid.SetRow(close, 3);
            content.Children.Add(close);
        }

        private Grid BuildPlaybackScope()
        {
            var lang = AppContext.AppLang;
            var scope = new Grid { ColumnSpacing = QuickControlPanel.PopupMetric("MpvSpaceS") };
            scope.ColumnDefinitions.Add(new ColumnDefinition());
            scope.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            scope.Children.Add(new TextBlock
            {
                Text = lang.SettingsCurrentPlaybackScopeHint,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = QuickControlPanel.PopupMetric("MpvPopupLabelFontSize"),
            });
            var defaultsLink = new HyperlinkButton { Content = lang.SettingsDefaultsLink };
            AutomationProperties.SetAutomationId(defaultsLink, "PlaybackDefaultsLink");
            ToolTipService.SetToolTip(defaultsLink, lang.SettingsDefaultsLink);
            defaultsLink.Click += (_, _) =>
            {
                DismissQuickControls();
                (App.Window as MainWindow)?.OpenSettingWindow(showPlaybackDefaults: true);
            };
            Grid.SetColumn(defaultsLink, 1);
            scope.Children.Add(defaultsLink);
            return scope;
        }
    }
}
