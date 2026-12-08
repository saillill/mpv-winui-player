using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.View;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Controls;

public sealed partial class OptionCheckListControl : OptionControlBase
{

    public OptionCheckListControl()
    {
        InitializeComponent();
    }

    protected override void OnSettingChanged(Option? oldValue, Option? newValue)
    {
        if (newValue is null)
        {
            return;
        }

        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CardExpander, newValue.Label);
        ToolTipService.SetToolTip(CardExpander, newValue.Label);
        HeaderIcon.Glyph = newValue.Key is "VideoLibraryFolders" or "MusicLibraryFolders" ? "\uE8B7" : "\uE8E5";
        CardExpander.Header = newValue.Label;
        CardExpander.Description = newValue.CardDescription ?? string.Empty;
        ApplyButton.Content = newValue.CheckApplyLabel ?? mpv_winui.AppContext.AppLang.Apply;
        ApplyButton.Visibility = newValue.CheckApplyHandler is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateStatus();
        BuildCheckList();
        ApplyEnabledState();
    }

    protected override void OnOptionStateChanged()
    {
        ApplyEnabledState();
    }

    private void ApplyEnabledState()
    {
        CardExpander.IsEnabled = Setting?.IsEnabled ?? true;
    }

    /// <summary>The boxes currently on screen, so their enabled state can be set
    /// as a group without walking the visual tree (the ItemsControls hold their
    /// items as plain objects until they are realized).</summary>
    private readonly List<CheckBox> _boxes = [];

    protected override void OnOptionActionStatusChanged() => UpdateStatus();

    /// <summary>
    /// Pulls the apply result from the option and shows or hides the line.
    ///
    /// <para>Called both on change and after Apply, because the handler runs on
    /// the apply click and the result only exists once it has returned.</para>
    /// </summary>
    private void UpdateStatus()
    {
        StatusText.Text = Setting?.ActionStatus?.Invoke() ?? string.Empty;
        StatusText.Visibility = string.IsNullOrEmpty(StatusText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void BuildCheckList()
    {
        CheckItemsControl.Children.Clear();
        _boxes.Clear();
        var items = Setting?.CheckItemsProvider?.Invoke()
            ?? Setting?.CheckItems
            ?? [];
        if (Setting?.Key is "VideoLibraryFolders" or "MusicLibraryFolders")
        {
            BuildFolderList(items);
            return;
        }
        if (items.Count == 0)
        {
            return;
        }

        // Rows with a secondary description need full width; plain short
        // checkboxes keep the compact wrap layout used by file associations.
        var panelTemplate = items.Any(i => !string.IsNullOrEmpty(i.Description))
            ? TryGetResource<ItemsPanelTemplate>("CheckListPanel", Resources)
            : TryGetResource<ItemsPanelTemplate>("CheckWrapPanel", Resources);

        string? lastGroup = null;
        ItemsControl? groupWrap = null;
        foreach (var item in items)
        {
            if (groupWrap is null || !string.Equals(item.Group, lastGroup, StringComparison.Ordinal))
            {
                lastGroup = item.Group;
                if (!string.IsNullOrEmpty(item.Group))
                {
                    CheckItemsControl.Children.Add(new TextBlock
                    {
                        Text = item.Group,
                        Style = TryGetResource<Style>("CaptionTextBlockStyle", Application.Current.Resources),
                        Foreground = ThemeResource.Brush(this, "TextFillColorSecondaryBrush"),
                        Margin = new Thickness(0, 6, 0, 2),
                    });
                }
                groupWrap = new ItemsControl
                {
                    ItemsPanel = panelTemplate ?? TryGetResource<ItemsPanelTemplate>("CheckWrapPanel", Resources),
                };
                CheckItemsControl.Children.Add(groupWrap);
            }

            var box = new CheckBox
            {
                IsChecked = item.IsChecked,
                Tag = item,
                MinWidth = 132,
            };
            box.Content = BuildCheckContent(item);
            box.Checked += OnItemChecked;
            box.Unchecked += OnItemChecked;
            groupWrap.Items.Add(box);
            _boxes.Add(box);
        }
    }

    private void BuildFolderList(IList<OptionCheckItem> items)
    {
        if (items.Count == 0)
        {
            CheckItemsControl.Children.Add(new TextBlock
            {
                Text = AppContext.AppLang.SettingsLibraryFoldersNone,
                TextWrapping = TextWrapping.Wrap,
            });
        }
        foreach (var item in items)
        {
            var row = new Grid { ColumnSpacing = 16, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = item.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var remove = new Button
            {
                Content = new FontIcon { Glyph = "\uE711", FontSize = 14 },
                VerticalAlignment = VerticalAlignment.Center,
            };
            var name = $"{AppContext.AppLang.SettingsRemoveFolder}: {item.Label}";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, name);
            ToolTipService.SetToolTip(remove, AppContext.AppLang.SettingsRemoveFolder);
            Grid.SetColumn(remove, 1);
            remove.Click += (_, _) =>
            {
                Setting?.CheckChanged?.Invoke(Setting, item.Value, false, item.Target);
                BuildCheckList();
            };
            row.Children.Add(remove);
            CheckItemsControl.Children.Add(row);
        }
    }

    private static object BuildCheckContent(OptionCheckItem item)
    {
        if (!string.IsNullOrEmpty(item.Description))
        {
            var panel = new StackPanel { Spacing = 2 };
            panel.Children.Add(new TextBlock
            {
                Text = item.Label,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            });
            panel.Children.Add(new TextBlock
            {
                Text = item.Description,
                Style = TryGetResource<Style>("CaptionTextBlockStyle", Application.Current.Resources),
                Foreground = ThemeResource.Brush(panel, "TextFillColorSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            return panel;
        }

        if (string.IsNullOrEmpty(item.Glyph))
        {
            return item.Label;
        }

        var glyphPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        glyphPanel.Children.Add(item.Glyph.StartsWith("F1 ", StringComparison.Ordinal)
            ? new Viewbox
            {
                Width = 14,
                Height = 14,
                // A fresh geometry per row: one instance can belong to a
                // single PathIcon only (see FluentIcons for the lifetime
                // rule), so neither a stored geometry nor a second
                // ConvertValue-produced one is safe to hand out here.
                Child = new PathIcon
                {
                    Data = FluentIcons.Geometry(item.Glyph),
                },
            }
            : new FontIcon { Glyph = item.Glyph, FontSize = 14 });
        glyphPanel.Children.Add(new TextBlock { Text = item.Label, VerticalAlignment = VerticalAlignment.Center });
        return glyphPanel;
    }

    /// <summary>
    /// Safely resolves a resource used by the checklist. Under Release/AOT the
    /// framework resource lookup can surface an unexpected type; a missing or
    /// mistyped resource must not crash the settings page (fall back to a
    /// neutral value and log).
    /// </summary>
    private static T? TryGetResource<T>(string key, ResourceDictionary source) where T : class
    {
        try
        {
            return source[key] as T;
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "option checklist resource missing, key={}", key);
            return null;
        }
    }

    private void OnItemChecked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && Setting is { } option && box.Tag is OptionCheckItem item)
        {
            item.IsChecked = box.IsChecked == true;
            option.CheckChanged?.Invoke(option, item.Value, item.IsChecked, item.Target);
        }
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        Setting?.CheckApplyHandler?.Invoke(Setting);
        UpdateStatus();
    }
}
