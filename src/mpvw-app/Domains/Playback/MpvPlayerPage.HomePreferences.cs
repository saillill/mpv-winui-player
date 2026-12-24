using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.SettingsModel;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Lexicon.Language;
using Windows.Foundation;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private bool _homeQuickActionsEnabled;
        private string _homeQuickSignature = string.Empty;

        /// <summary>
        /// B01: applies the configured home shortcuts. Size and language changes
        /// rebuild the same command set; resize only rebuilds when its responsive
        /// mode crosses the available-width boundary.
        /// </summary>
        private void ApplyHomeQuickActions(bool show)
        {
            _homeQuickActionsEnabled = show;
            HomeOpenControls.Children.Clear();
            _homeQuickSignature = string.Empty;

            if (!show)
            {
                HomeOpenControls.Visibility = Visibility.Collapsed;
                return;
            }

            RebuildHomeQuickActions(force: true);
        }

        private void LibraryHeader_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_homeQuickActionsEnabled)
            {
                RebuildHomeQuickActions(force: false);
            }
        }

        private void RebuildHomeQuickActions(bool force)
        {
            if (!_homeQuickActionsEnabled)
            {
                return;
            }

            var lang = AppContext.AppLang;
            var preferences = HomeNavigationPreferences
                .Read(AppContext.AppSetting.HomeNavigationPreferences)
                .Normalize();
            var actions = preferences.QuickActions
                .Where(item => item.Visible
                    && HomeNavigationIds.QuickActions.Contains(item.Id, StringComparer.Ordinal))
                .Select(item => item.Id)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (actions.Count == 0)
            {
                HomeOpenControls.Children.Clear();
                HomeOpenControls.Visibility = Visibility.Collapsed;
                _homeQuickSignature = "none";
                return;
            }

            var available = HomeQuickAvailableWidth();
            var spacing = (double)Application.Current.Resources["MpvSpaceXs"];
            var natural = MeasureHomeQuickButtons(actions, lang);
            var overflowWidth = actions.Count > 1
                ? MeasureHomeQuickOverflow(actions.Skip(1).ToList(), lang)
                : 0d;
            var primaryAndOverflow = MeasureHomeQuickButtons(new[] { actions[0] }, lang)
                + spacing + overflowWidth;
            var compact = natural > available && actions.Count > 1;
            var allInOverflow = natural > available
                && (actions.Count == 1 || primaryAndOverflow > available);
            var mode = allInOverflow ? "overflow" : compact ? "compact" : "wide";
            var signature = string.Join(",", actions) + "|" + mode;
            if (!force && string.Equals(signature, _homeQuickSignature, StringComparison.Ordinal))
            {
                return;
            }

            HomeOpenControls.Children.Clear();
            foreach (var id in actions)
            {
                if (allInOverflow || (compact && id != actions[0]))
                {
                    continue;
                }

                HomeOpenControls.Children.Add(CreateHomeQuickButton(id, lang));
            }

            if (compact || allInOverflow)
            {
                var overflow = new List<string>();
                if (allInOverflow)
                {
                    overflow.AddRange(actions);
                }
                else
                {
                    overflow.AddRange(actions.Skip(1));
                }

                if (overflow.Count > 0)
                {
                    HomeOpenControls.Children.Add(CreateHomeQuickOverflow(overflow, lang));
                }
            }

            HomeOpenControls.Visibility = Visibility.Visible;
            _homeQuickSignature = signature;
        }

        private double HomeQuickAvailableWidth()
        {
            if (LibraryHost.ActualWidth <= 0)
            {
                return double.PositiveInfinity;
            }

            // Measure the host, not the heading grid: once the button row no
            // longer fits, that grid's ActualWidth grows to its desired width
            // (the button row itself), so it can never report the shortfall.
            var margin = (Thickness)Application.Current.Resources["MpvLibraryHeaderMargin"];
            var spacing = (double)Application.Current.Resources["MpvPageSectionSpacing"];
            return Math.Max(
                0d,
                LibraryHost.ActualWidth - margin.Left - margin.Right
                - LibrarySectionTitle.ActualWidth - (3d * spacing) - 8d);
        }

        private double MeasureHomeQuickButtons(IReadOnlyList<string> actions, AppLang lang)
        {
            var probe = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = (double)Application.Current.Resources["MpvSpaceXs"],
            };
            foreach (var action in actions)
            {
                probe.Children.Add(CreateHomeQuickButton(action, lang));
            }

            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (probe.DesiredSize.Width > 0)
            {
                return probe.DesiredSize.Width;
            }

            var spacing = (double)Application.Current.Resources["MpvSpaceXs"];
            return (actions.Count * 110d) + (Math.Max(0, actions.Count - 1) * spacing);
        }

        private double MeasureHomeQuickOverflow(IReadOnlyList<string> actions, AppLang lang)
        {
            var probe = CreateHomeQuickOverflow(actions, lang);
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return probe.DesiredSize.Width > 0 ? probe.DesiredSize.Width : 48d;
        }
        private Button CreateHomeQuickButton(string action, AppLang lang)
        {
            var (label, description, glyph) = HomeQuickText(action, lang);
            var button = new Button
            {
                MinHeight = (double)Application.Current.Resources["MpvActionMinHeight"],
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = (double)Application.Current.Resources["MpvSpaceS"],
                    Children =
                    {
                        new FontIcon
                        {
                            Glyph = glyph,
                            FontFamily = new FontFamily("Segoe Fluent Icons"),
                            FontSize = (double)Application.Current.Resources["MpvInlineIconSize"],
                        },
                        new TextBlock { Text = label },
                    },
                },
            };
            AutomationProperties.SetAutomationId(button, "HomeQuick_" + action);
            AutomationProperties.SetName(button, label);
            AutomationProperties.SetHelpText(button, description);
            ToolTipService.SetToolTip(button, description);
            button.Click += (_, _) => RunHomeQuickAction(action);
            return button;
        }

        private DropDownButton CreateHomeQuickOverflow(IReadOnlyList<string> actions, AppLang lang)
        {
            var menu = new MenuFlyout
            {
                Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
            };
            foreach (var action in actions)
            {
                var (label, description, iconPath) = HomeQuickMenuText(action, lang);
                var item = new MenuFlyoutItem();
                DescriptiveMenuItem.Configure(item, iconPath, label, description);
                AutomationProperties.SetAutomationId(item, "HomeQuickMenu_" + action);
                item.Click += (_, _) => RunHomeQuickAction(action);
                menu.Items.Add(item);
            }

            var button = new DropDownButton
            {
                MinHeight = (double)Application.Current.Resources["MpvActionMinHeight"],
                MinWidth = 36,
                Padding = new Thickness(8, 4, 8, 4),
                Content = new FontIcon
                {
                    Glyph = "\uE712",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = (double)Application.Current.Resources["MpvInlineIconSize"],
                },
                Flyout = menu,
            };
            AutomationProperties.SetAutomationId(button, "HomeQuickOverflow");
            AutomationProperties.SetName(button, lang.HomeOpenMenuLabel);
            ToolTipService.SetToolTip(button, lang.HomeOpenMenuLabel);
            return button;
        }

        private static (string Label, string Description, string Glyph) HomeQuickText(string action, AppLang lang) =>
            action switch
            {
                HomeNavigationIds.OpenFile => (lang.LibraryOpenFile, lang.HomeOpenFileDescription, "\uE838"),
                HomeNavigationIds.OpenFolder => (lang.FileOpenFolder, lang.HomeOpenFolderDescription, "\uE8B7"),
                HomeNavigationIds.OpenUrl => (lang.FileOpenUrl, lang.HomeOpenUrlDescription, "\uE774"),
                _ => (string.Empty, string.Empty, "\uE838"),
            };

        private static (string Label, string Description, string IconPath) HomeQuickMenuText(
            string action, AppLang lang) =>
            action switch
            {
                HomeNavigationIds.OpenFile =>
                    (lang.LibraryOpenFile, lang.HomeOpenFileDescription, FluentIcons.File),
                HomeNavigationIds.OpenFolder =>
                    (lang.FileOpenFolder, lang.HomeOpenFolderDescription, FluentIcons.Folder),
                HomeNavigationIds.OpenUrl =>
                    (lang.FileOpenUrl, lang.HomeOpenUrlDescription, FluentIcons.Globe),
                _ => (string.Empty, string.Empty, FluentIcons.File),
            };

        private void RunHomeQuickAction(string action)
        {
            switch (action)
            {
                case HomeNavigationIds.OpenFile:
                    OpenFileFromShell();
                    break;
                case HomeNavigationIds.OpenFolder:
                    OpenFolderFromShell();
                    break;
                case HomeNavigationIds.OpenUrl:
                    OpenUrlFromShell();
                    break;
            }
        }

        /// <summary>Called from the settings page whenever B01 preferences are committed.</summary>
        internal void RefreshHomeNavigationPreferences()
        {
            ApplyHomeQuickActions(
                _librarySection == LibrarySectionHome && string.IsNullOrWhiteSpace(_libraryFilter));
            if (_libraryLoaded && _librarySection == LibrarySectionHome)
            {
                ApplyLibraryFilter();
            }
        }

        /// <summary>
        /// The candidate pool for the home bands. Sections with different source
        /// restrictions share this pool; BuildHomeSections filters each band by
        /// its own source and media kind. A selected remote source that is gone
        /// contributes nothing rather than falling back to local media.
        /// </summary>
        private IEnumerable<LibraryEntry> HomeCandidateEntries()
        {
            var preferences = HomeNavigationPreferences
                .Read(AppContext.AppSetting.HomeNavigationPreferences)
                .Normalize();
            var includeLocal = false;
            var includeAllRemote = false;
            var sourceIds = new HashSet<Guid>();

            foreach (var section in preferences.HomeSections)
            {
                if (!section.Visible
                    || !HomeNavigationIds.HomeSections.Contains(section.Id, StringComparer.Ordinal))
                {
                    continue;
                }

                var source = HomeNavigationPolicy.NormalizeSource(section.Source);
                if (string.Equals(source, HomeNavigationPreferences.LocalSource, StringComparison.Ordinal))
                {
                    includeLocal = true;
                }
                else if (string.Equals(source, HomeNavigationPreferences.AllSources, StringComparison.Ordinal))
                {
                    includeLocal = true;
                    includeAllRemote = true;
                }
                else if (HomeNavigationPolicy.TryGetRemoteSourceId(source, out var sourceId))
                {
                    sourceIds.Add(sourceId);
                }
            }

            var result = new List<LibraryEntry>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (includeLocal)
            {
                foreach (var entry in _libraryAll)
                {
                    if (!string.IsNullOrEmpty(entry.Path) && seenPaths.Add(entry.Path))
                    {
                        result.Add(entry);
                    }
                }
            }

            if (includeAllRemote)
            {
                sourceIds.UnionWith(_remoteSources.Select(source => source.Id));
            }

            if (sourceIds.Count > 0)
            {
                foreach (var entry in RemoteEntriesForHome(sourceIds))
                {
                    if (!string.IsNullOrEmpty(entry.Path) && seenPaths.Add(entry.Path))
                    {
                        result.Add(entry);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Remote cards from the home source choices, without applying the library
        /// page's own source filter. Nested sources still resolve to the most
        /// specific root, matching RemoteEntriesFor.
        /// </summary>
        private IEnumerable<LibraryEntry> RemoteEntriesForHome(ISet<Guid> sourceIds)
        {
            var byPath = new Dictionary<string, (int RootLength, LibraryEntry Entry)>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var source in _remoteSources)
            {
                if (!sourceIds.Contains(source.Id)
                    || !_remoteEntries.TryGetValue(source.Id, out var entries))
                {
                    continue;
                }

                foreach (var entry in entries)
                {
                    if (entry.RemoteUp)
                    {
                        continue;
                    }

                    if (!byPath.TryGetValue(entry.Path, out var existing)
                        || source.Root.Length > existing.RootLength)
                    {
                        byPath[entry.Path] = (source.Root.Length, entry);
                    }
                }
            }

            return byPath.Values.Select(pair => pair.Entry);
        }
    }
}