using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// Renders standalone cards, continuous parameter groups and controls with their own surface.
/// All three share the same option editors, subscriptions and search reveal path.
/// </summary>
public sealed partial class SettingsShellPageHost : UserControl
{
    private readonly List<SettingsShellRowControl> _rows = new();
    private readonly Dictionary<string, Expander> _rowExpanders = new(StringComparer.Ordinal);

    public SettingsShellPageHost()
    {
        InitializeComponent();
    }

    /// <summary>Raised when a row that carries a navigation tag is activated.</summary>
    internal event EventHandler<SettingsShellItem>? NavigationRequested;

    /// <summary>Raised when a row's context menu asks to reset that row.</summary>
    internal event EventHandler<SettingsShellItem>? ResetRequested;

    /// <summary>Releases every row editor subscription and owned content before a rebuild or hide.</summary>
    internal void DetachRows()
    {
        foreach (var row in _rows)
        {
            row.Detach();
        }

        CurrentGroups = [];
        _rows.Clear();
        _rowExpanders.Clear();
    }

    internal IReadOnlyList<SettingsShellGroup> CurrentGroups { get; private set; } = [];

    internal void SetPage(SettingsShellPage page)
    {
        DetachRows();
        CurrentGroups = page.Groups;
        GroupsHost.Children.Clear();
        AutomationProperties.SetName(this, page.Title);

        // One navigation row is enough to make the whole page reserve the
        // chevron column: Windows Settings keeps every switch and picker on one
        // right edge, and the arrow is what moves on the rows that have one.
        var reserveChevron = page.Groups
            .SelectMany(group => group.Items)
            .Any(item => item.NavigationTag is not null);

        var first = true;
        foreach (var group in page.Groups)
        {
            AddGroup(group, first, reserveChevron, page.ContinuousGroups);
            first = false;
        }
    }

    /// <summary>
    /// Brings a rendered option row into view after a search path activation.
    /// A row inside a collapsed group expands its owning block first; the row
    /// is scrolled into view after the following dispatcher turn. Expanding
    /// adds measured rows above the target after that first request can already
    /// have used a stale offset; a few short, non-animated follow-up requests
    /// let the expanded layout settle without animating the page.
    /// </summary>
    internal bool RevealKey(string key)
    {
        var row = _rows.FirstOrDefault(candidate =>
            string.Equals(candidate.Item?.Key, key, StringComparison.Ordinal));
        if (row is null)
        {
            return false;
        }

        if (_rowExpanders.TryGetValue(key, out var expander))
        {
            expander.IsExpanded = true;
        }

        row.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (row.XamlRoot is null)
            {
                return;
            }

            row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });

            row.HighlightSearchMatch();

            // The first request can run before the newly expanded rows have
            // contributed their full height. Re-request on the next UI frames:
            // the scroll is non-animated, so only the settled position is seen.
            var retries = 3;
            var timer = row.DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(90);
            timer.IsRepeating = true;
            timer.Tick += (_, _) =>
            {
                if (--retries <= 0 || row.XamlRoot is null)
                {
                    timer.Stop();
                    return;
                }

                row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            };
            timer.Start();
        });
        return true;
    }

    private void AddGroup(SettingsShellGroup group, bool first, bool reserveChevron, bool continuous)
    {
        if (group.IsExpander)
        {
            GroupsHost.Children.Add(BuildExpander(group, first, reserveChevron));
            return;
        }

        var section = new StackPanel();
        var captioned = !string.IsNullOrWhiteSpace(group.Caption);
        if (captioned)
        {
            section.Children.Add(new TextBlock
            {
                Text = group.Caption,
                Style = (Style)Application.Current.Resources["MpvShellGroupCaptionStyle"],
                Margin = first ? new Thickness(0, 12, 0, 8) : new Thickness(0, 24, 0, 8),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        var gap = (double)Application.Current.Resources["MpvShellCardGap"];
        var rows = new StackPanel();
        if (!first && !captioned)
            rows.Margin = new Thickness(0, gap, 0, 0);
        var joined = (continuous || captioned) && group.Items.Count > 1
            && group.Items.All(OptionEditorFactory.IsParameter);
        if (joined)
            section.Children.Add(BuildRowCard(rows));
        else
        {
            rows.Spacing = gap;
            section.Children.Add(rows);
        }

        var entries = new List<(SettingsShellRowControl Row, Border? Card, Border? Divider)>();
        foreach (var item in group.Items)
        {
            var native = OptionEditorFactory.OwnsSurface(item.Setting);
            var row = BuildRow(item, !native && reserveChevron);
            Border? card = native || joined ? null : BuildRowCard(row);
            Border? divider = null;
            if (joined && entries.Count != 0)
            {
                divider = new Border { Style = (Style)Application.Current.Resources["MpvShellRowDividerStyle"] };
                rows.Children.Add(divider);
            }
            rows.Children.Add(card is null ? row : card);
            entries.Add((row, card, divider));
            row.ApplicabilityChanged += Refresh;
        }

        // Visibility can change while the page stays open. Keep borders, header and
        // note in sync, including the divider above the first remaining parameter.
        void Refresh()
        {
            bool any = false;
            foreach (var (row, card, divider) in entries)
            {
                if (card is not null) card.Visibility = row.Visibility;
                if (divider is not null) divider.Visibility = any ? row.Visibility : Visibility.Collapsed;
                any |= row.Visibility == Visibility.Visible;
            }
            section.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(group.Note))
        {
            section.Children.Add(new TextBlock
            {
                Text = group.Note,
                Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            });
        }
        Refresh();
        GroupsHost.Children.Add(section);
    }

    private static Border BuildRowCard(FrameworkElement row) => new()
    {
        Style = (Style)Application.Current.Resources["MpvShellCardStyle"],
        Child = row,
    };

    private SettingsShellRowControl BuildRow(SettingsShellItem item, bool reserveChevron)
    {
        var row = new SettingsShellRowControl { ReserveChevronColumn = reserveChevron };
        row.Build(item);
        row.NavigationRequested += (_, requested) => NavigationRequested?.Invoke(this, requested);
        row.ResetRequested += (_, requested) => ResetRequested?.Invoke(this, requested);
        _rows.Add(row);
        return row;
    }

    // The expander supplies the only surface. Search can reveal its child rows.
    private Expander BuildExpander(SettingsShellGroup group, bool first, bool reserveChevron)
    {
        var content = new StackPanel
        {
            Spacing = (double)Application.Current.Resources["MpvShellCardGap"],
        };

        var expander = new Expander
        {
            Header = new TextBlock
            {
                Text = group.Caption,
                Style = (Style)Application.Current.Resources["MpvShellGroupCaptionStyle"],
                // The Expander owns the spacing; the caption style's own
                // 12/8 margins would indent it inside the row.
                Margin = new Thickness(0),
            },
            Content = content,
            IsExpanded = group.DefaultExpanded,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = first ? new Thickness(0, 12, 0, 0) : new Thickness(0, 24, 0, 0),
        };
        void Refresh() => expander.Visibility = content.Children.Any(child => child.Visibility == Visibility.Visible)
            ? Visibility.Visible : Visibility.Collapsed;
        foreach (var item in group.Items)
        {
            var row = BuildRow(item, reserveChevron);
            _rowExpanders[item.Key] = expander;
            content.Children.Add(row);
            row.ApplicabilityChanged += Refresh;
        }
        Refresh();
        expander.Resources["ExpanderContentPadding"] = new Thickness(0);
        expander.Resources["ExpanderHeaderPadding"] = new Thickness(0);
        return expander;
    }
}
