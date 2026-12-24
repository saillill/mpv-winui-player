using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.SettingsModel;
using mpv_winui.Lexicon.Language;
using mpv_winui.Platform.AppModel;
using mpv_winui.Platform.FileSystem;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// B01 editor body. It owns only the preference JSON; all filtering and
/// normalization decisions stay in <see cref="HomeNavigationPreferences"/>.
/// </summary>
internal sealed class HomeNavigationControl
{
    private readonly StackPanel _sections = new() { Spacing = 12 };
    private readonly StackPanel _quickActions = new() { Spacing = 12 };
    private readonly StackPanel _navigation = new() { Spacing = 12 };
    private readonly StackPanel _footer = new() { Spacing = 8 };
    private readonly Dictionary<string, Control> _controls = new(StringComparer.Ordinal);
    private IReadOnlyList<RemoteMediaSource> _remoteSources = [];
    private HomeNavigationPreferences _value = HomeNavigationPreferences.CreateDefault();
    private bool _rendering;

    internal HomeNavigationControl()
    {
        Render();
        _ = LoadRemoteSourcesAsync();
    }

    internal UIElement SectionsView => _sections;

    internal UIElement QuickActionsView => _quickActions;

    internal UIElement NavigationView => _navigation;

    internal UIElement FooterView => _footer;

    private async Task LoadRemoteSourcesAsync()
    {
        try
        {
            var store = RemoteMediaSourceStore.At(
                AppData.Current.ResolveLocalData("remote-media-sources.json"));
            var load = await store.LoadAsync();
            _remoteSources = load.IsDamaged ? [] : load.Sources;
        }
        catch
        {
            _remoteSources = [];
        }

        Render();
    }

    private void Render(string? focusId = null)
    {
        _rendering = true;
        try
        {
            _value = HomeNavigationPreferences
                .Read(AppContext.AppSetting.HomeNavigationPreferences)
                .Normalize();
            _controls.Clear();
            _sections.Children.Clear();
            _quickActions.Children.Clear();
            _navigation.Children.Clear();
            _footer.Children.Clear();

            var lang = AppContext.AppLang;
            foreach (var item in _value.HomeSections
                .Where(item => HomeNavigationIds.HomeSections.Contains(item.Id, StringComparer.Ordinal)))
            {
                _sections.Children.Add(BuildHomeSectionRow(item, lang));
            }

            foreach (var item in _value.QuickActions
                .Where(item => HomeNavigationIds.QuickActions.Contains(item.Id, StringComparer.Ordinal)))
            {
                _quickActions.Children.Add(BuildSimpleRow(
                    item.Id,
                    HomeQuickActionLabel(item.Id, lang),
                    item.Visible,
                    isRequiredHome: false,
                    moveDelta => _value.MoveQuickAction(item.Id, moveDelta),
                    HomeNavigationIds.QuickActions,
                    _value.QuickActions.Select(row => row.Id),
                    lang));
            }

            foreach (var item in _value.NavigationItems
                .Where(item => HomeNavigationIds.NavigationItems.Contains(item.Id, StringComparer.Ordinal)))
            {
                _navigation.Children.Add(BuildSimpleRow(
                    item.Id,
                    NavigationLabel(item.Id, lang),
                    item.Visible,
                    string.Equals(item.Id, HomeNavigationIds.Home, StringComparison.Ordinal),
                    moveDelta => _value.MoveNavigationItem(item.Id, moveDelta),
                    HomeNavigationIds.NavigationItems,
                    _value.NavigationItems.Select(row => row.Id),
                    lang));
            }

            var reset = new Button
            {
                Content = lang.HomeSettingsRestoreDefaults,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 140,
            };
            AutomationProperties.SetAutomationId(reset, "HomeNavigationRestoreDefaults");
            AutomationProperties.SetName(reset, lang.HomeSettingsRestoreDefaults);
            ToolTipService.SetToolTip(reset, lang.HomeSettingsRestoreDefaults);
            reset.Click += (_, _) => Commit(HomeNavigationPreferences.CreateDefault(), "HomeNavigationRestoreDefaults");
            _footer.Children.Add(reset);
            _controls["HomeNavigationRestoreDefaults"] = reset;
        }
        finally
        {
            _rendering = false;
        }

        if (focusId is not null && _controls.TryGetValue(focusId, out var target))
        {
            _sections.DispatcherQueue.TryEnqueue(() => target.Focus(FocusState.Programmatic));
        }
    }

    private Grid BuildHomeSectionRow(HomeSectionPreference item, AppLang lang)
    {
        var label = SectionLabel(item.Id, lang);
        var known = _value.HomeSections
            .Where(row => HomeNavigationIds.HomeSections.Contains(row.Id, StringComparer.Ordinal))
            .Select(row => row.Id)
            .ToList();
        var index = known.IndexOf(item.Id);

        var root = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        root.Children.Add(title);

        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(top, 1);
        root.Children.Add(top);

        var visible = new CheckBox
        {
            Content = lang.HomeSettingsVisible,
            IsChecked = item.Visible,
            MinWidth = 0,
        };
        AutomationProperties.SetAutomationId(visible, "HomeSettings_" + item.Id + "_Visible");
        AutomationProperties.SetName(visible, label + ": " + lang.HomeSettingsVisible);
        AutomationProperties.SetHelpText(visible, lang.HomeSettingsVisible);
        visible.Click += (_, _) => Commit(
            _value.SetHomeSectionVisible(item.Id, visible.IsChecked == true),
            "HomeSettings_" + item.Id + "_Visible");
        _controls["HomeSettings_" + item.Id + "_Visible"] = visible;
        top.Children.Add(visible);

        AddOrderButtons(
            top,
            "HomeSettings_" + item.Id,
            lang,
            item.Id,
            index,
            known.Count,
            delta => _value.MoveHomeSection(item.Id, delta),
            next => next.HomeSections
                .Where(row => HomeNavigationIds.HomeSections.Contains(row.Id, StringComparer.Ordinal))
                .Select(row => row.Id)
                .ToList()
                .IndexOf(item.Id));

        var details = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
        };
        Grid.SetRow(details, 1);
        Grid.SetColumnSpan(details, 2);
        root.Children.Add(details);

        details.Children.Add(new TextBlock
        {
            Text = lang.HomeSettingsSource,
            VerticalAlignment = VerticalAlignment.Center,
        });
        details.Children.Add(BuildSourceCombo(item, label, lang));

        details.Children.Add(new TextBlock
        {
            Text = lang.HomeSettingsRows,
            VerticalAlignment = VerticalAlignment.Center,
        });
        details.Children.Add(BuildRowsCombo(item, label, lang));
        return root;
    }

    private Grid BuildSimpleRow(
        string id,
        string label,
        bool visible,
        bool isRequiredHome,
        Func<int, HomeNavigationPreferences> move,
        string[] knownIds,
        IEnumerable<string> storedIds,
        AppLang lang)
    {
        var known = storedIds.Where(stored => knownIds.Contains(stored, StringComparer.Ordinal)).ToList();
        var index = known.IndexOf(id);

        var root = new Grid
        {
            ColumnSpacing = 8,
        };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        root.Children.Add(title);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(actions, 1);
        root.Children.Add(actions);

        var check = new CheckBox
        {
            Content = lang.HomeSettingsVisible,
            IsChecked = visible,
            IsEnabled = !isRequiredHome,
            MinWidth = 0,
        };
        var isNavigation = HomeNavigationIds.NavigationItems.Contains(id, StringComparer.Ordinal);
        var prefix = isNavigation ? "HomeNavigation_" : "HomeQuickAction_";
        AutomationProperties.SetAutomationId(check, prefix + id + "_Visible");
        AutomationProperties.SetName(check, label + ": " + lang.HomeSettingsVisible);
        AutomationProperties.SetHelpText(
            check, isRequiredHome ? lang.HomeSettingsHomeRequired : lang.HomeSettingsVisible);
        if (isRequiredHome)
        {
            ToolTipService.SetToolTip(check, lang.HomeSettingsHomeRequired);
        }

        check.Click += (_, _) =>
        {
            if (isRequiredHome)
            {
                return;
            }

            Commit(CheckQuickOrNavigation(id, check.IsChecked == true), prefix + id + "_Visible");
        };
        _controls[prefix + id + "_Visible"] = check;
        actions.Children.Add(check);

        AddOrderButtons(
            actions,
            prefix + id,
            lang,
            id,
            index,
            known.Count,
            move,
            next => NextKnownIndex(next, id, knownIds));
        return root;
    }

    private HomeNavigationPreferences CheckQuickOrNavigation(string id, bool visible)
    {
        if (HomeNavigationIds.QuickActions.Contains(id, StringComparer.Ordinal))
        {
            return _value.SetQuickActionVisible(id, visible);
        }

        return _value.SetNavigationVisible(id, visible);
    }

    private static int NextKnownIndex(
        HomeNavigationPreferences next,
        string id,
        string[] knownIds)
    {
        var values = HomeNavigationIds.QuickActions.Contains(id, StringComparer.Ordinal)
            ? next.QuickActions.Select(row => row.Id)
            : next.NavigationItems.Select(row => row.Id);
        return values
            .Where(stored => knownIds.Contains(stored, StringComparer.Ordinal))
            .ToList()
            .IndexOf(id);
    }

    private void AddOrderButtons(
        StackPanel host,
        string automationPrefix,
        AppLang lang,
        string id,
        int index,
        int count,
        Func<int, HomeNavigationPreferences> move,
        Func<HomeNavigationPreferences, int> indexAfter)
    {
        var upId = automationPrefix + "_Up";
        var downId = automationPrefix + "_Down";

        var up = MakeOrderButton("\uE70E", lang.HomeSettingsMoveUp, upId, index > 0);
        up.Click += (_, _) =>
        {
            var next = move(-1).Normalize();
            var nextIndex = indexAfter(next);
            Commit(next, nextIndex <= 0 ? downId : upId);
        };

        var down = MakeOrderButton("\uE70D", lang.HomeSettingsMoveDown, downId, index >= 0 && index < count - 1);
        down.Click += (_, _) =>
        {
            var next = move(1).Normalize();
            var nextIndex = indexAfter(next);
            Commit(next, nextIndex >= count - 1 ? upId : downId);
        };

        _controls[upId] = up;
        _controls[downId] = down;
        host.Children.Add(up);
        host.Children.Add(down);
    }

    private Button MakeOrderButton(string glyph, string label, string automationId, bool enabled)
    {
        var button = new Button
        {
            Content = new FontIcon
            {
                Glyph = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 12,
            },
            MinWidth = 32,
            MinHeight = 32,
            Padding = new Thickness(4),
            IsEnabled = enabled,
        };
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        return button;
    }

    private ComboBox BuildSourceCombo(HomeSectionPreference item, string itemLabel, AppLang lang)
    {
        var combo = new ComboBox { MinWidth = 180 };
        AutomationProperties.SetAutomationId(combo, "HomeSettings_" + item.Id + "_Source");
        AutomationProperties.SetName(combo, itemLabel + ": " + lang.HomeSettingsSource);
        ToolTipService.SetToolTip(combo, lang.HomeSettingsSource);

        var choices = new List<(string Value, string Label)>
        {
            (HomeNavigationPreferences.LocalSource, lang.HomeSettingsSourceLocal),
            (HomeNavigationPreferences.AllSources, lang.HomeSettingsSourceAll),
        };

        foreach (var source in _remoteSources)
        {
            choices.Add((HomeNavigationPolicy.SourceForRemote(source.Id), source.Name));
        }

        var current = HomeNavigationPolicy.NormalizeSource(item.Source);
        if (choices.All(choice => !string.Equals(choice.Value, current, StringComparison.OrdinalIgnoreCase)))
        {
            choices.Add((current, lang.HomeSettingsSourceMissing));
        }

        ComboBoxItem? selected = null;
        foreach (var choice in choices)
        {
            var choiceItem = new ComboBoxItem
            {
                Content = choice.Label,
                Tag = choice.Value,
            };
            combo.Items.Add(choiceItem);
            if (string.Equals(choice.Value, current, StringComparison.OrdinalIgnoreCase))
            {
                selected = choiceItem;
            }
        }

        combo.SelectedItem = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (_rendering || combo.SelectedItem is not ComboBoxItem { Tag: string source })
            {
                return;
            }

            var normalized = HomeNavigationPolicy.NormalizeSource(source);
            if (string.Equals(normalized, item.Source, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Commit(_value.SetHomeSectionSource(item.Id, normalized), "HomeSettings_" + item.Id + "_Source");
        };
        return combo;
    }

    private ComboBox BuildRowsCombo(HomeSectionPreference item, string itemLabel, AppLang lang)
    {
        var combo = new ComboBox { MinWidth = 110 };
        AutomationProperties.SetAutomationId(combo, "HomeSettings_" + item.Id + "_Rows");
        AutomationProperties.SetName(combo, itemLabel + ": " + lang.HomeSettingsRows);
        ToolTipService.SetToolTip(combo, lang.HomeSettingsRows);

        ComboBoxItem? selected = null;
        for (var count = 0; count <= HomeNavigationPreferences.MaxSectionRows; count++)
        {
            var caption = count == 0
                ? lang.HomeSettingsRowsAll
                : string.Format(count == 1 ? lang.HomeSettingsRowFormat : lang.HomeSettingsRowsFormat, count);
            var choice = new ComboBoxItem
            {
                Content = caption,
                Tag = count,
            };
            combo.Items.Add(choice);
            if (count == item.Rows)
            {
                selected = choice;
            }
        }

        combo.SelectedItem = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (_rendering || combo.SelectedItem is not ComboBoxItem { Tag: int rows } || rows == item.Rows)
            {
                return;
            }

            Commit(_value.SetHomeSectionRows(item.Id, rows), "HomeSettings_" + item.Id + "_Rows");
        };
        return combo;
    }

    private void Commit(HomeNavigationPreferences next, string? focusId)
    {
        var normalized = next.Normalize();
        var json = normalized.Serialize();
        AppContext.AppSetting.HomeNavigationPreferences = json;
        AppContext.AppSetting.Flush();
        var readBack = HomeNavigationPreferences.Read(AppContext.AppSetting.HomeNavigationPreferences);
        _value = readBack;
        AppContext.NotifySettingChanged(nameof(AppSettings.HomeNavigationPreferences), readBack.Serialize());
        Render(focusId);
    }

    private static string SectionLabel(string id, AppLang lang) =>
        id switch
        {
            HomeNavigationIds.Watched => lang.LibraryHomeRecentWatched,
            HomeNavigationIds.Listened => lang.LibraryHomeRecentListened,
            _ => id,
        };

    private static string HomeQuickActionLabel(string id, AppLang lang) =>
        id switch
        {
            HomeNavigationIds.OpenFile => lang.LibraryOpenFile,
            HomeNavigationIds.OpenFolder => lang.FileOpenFolder,
            HomeNavigationIds.OpenUrl => lang.FileOpenUrl,
            _ => id,
        };

    private static string NavigationLabel(string id, AppLang lang) =>
        id switch
        {
            HomeNavigationIds.Home => lang.ShellNavHome,
            HomeNavigationIds.Music => lang.ShellNavMusic,
            HomeNavigationIds.Videos => lang.ShellNavVideos,
            HomeNavigationIds.Queue => lang.ShellNavQueue,
            HomeNavigationIds.Playlists => lang.ShellNavPlaylists,
            _ => id,
        };
}