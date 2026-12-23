using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// The add-shader dialog: search, the real library grouped by the component it
/// comes from, one line per preset with an add button, and no closing on add.
///
/// <para>It stays open after an add because adding shaders is a sequence: a
/// preset is several files and a chain is several presets. Closing on every add
/// would make the user re-open the dialog for each step and lose their search
/// text each time.</para>
///
/// <para>A preset whose component is not installed is listed and disabled with
/// the reason, plus the way to fix it (the component centre this app already
/// has). Offering a download here would be inventing an install path the
/// project does not own.</para>
///
/// <para><b>Why a factory instead of a ContentDialog subclass.</b> The previous
/// round built a subclass and assigned <c>Content</c> inside its constructor,
/// before the dialog had a <c>XamlRoot</c>; WinUI threw
/// <c>InvalidCastException 0x80004002</c> from <c>ContentControl.set_Content</c>
/// every time, the handler logged it, and no dialog ever appeared. Setting
/// <c>XamlRoot</c> first and assigning the body afterwards is the shape the rest
/// of this app already uses, and it is why the caller now gets a dialog it can
/// show rather than an object that failed while being built.</para>
/// </summary>
internal static class AddShaderDialog
{
    internal static ContentDialog Create(
        XamlRoot root,
        IReadOnlyList<FilterCatalogEntry> library,
        Func<IReadOnlyList<string>> existing,
        Action<FilterCatalogEntry> add)
    {
        var lang = AppContext.AppLang;

        var search = new TextBox
        {
            PlaceholderText = lang.ShellShaderSearch,
            TextWrapping = TextWrapping.NoWrap,
        };
        AutomationProperties.SetName(search, lang.ShellShaderSearch);

        var hint = new TextBlock
        {
            Text = lang.ShellShaderDialogHint,
            Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
        };

        var list = new StackPanel { Spacing = 0 };
        AutomationProperties.SetName(list, lang.ShellShaderLibrary);

        var empty = new TextBlock
        {
            Text = lang.FiltersNoMatch,
            Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
            Visibility = Visibility.Collapsed,
        };

        var scroll = new ScrollViewer
        {
            Height = 360,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        scroll.Content = list;

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(search);
        body.Children.Add(hint);
        body.Children.Add(scroll);
        body.Children.Add(empty);

        var dialog = new ContentDialog
        {
            // Root first: the body is attached to a dialog that already knows
            // which visual tree it belongs to.
            XamlRoot = root,
            Title = lang.ShellShaderAdd,
            CloseButtonText = lang.FiltersDone,
            DefaultButton = ContentDialogButton.Close,
        };

        void Fill()
        {
            var query = search.Text.Trim();
            list.Children.Clear();
            var groups = library
                .Where(entry => query.Length == 0
                    || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || entry.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || entry.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
                .GroupBy(entry => entry.Category);

            var chain = existing();
            var count = 0;
            foreach (var group in groups)
            {
                list.Children.Add(new TextBlock
                {
                    Text = group.Key,
                    Style = (Style)Application.Current.Resources["MpvShellGroupCaptionStyle"],
                    Margin = new Thickness(0, count == 0 ? 4 : 16, 0, 4),
                });

                foreach (var entry in group)
                {
                    list.Children.Add(BuildRow(entry, chain, add, Fill, () => dialog.Hide()));
                    count++;
                }
            }

            empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        search.TextChanged += (_, _) => Fill();

        dialog.Content = body;
        Fill();
        return dialog;
    }

    private static FrameworkElement BuildRow(
        FilterCatalogEntry entry,
        IReadOnlyList<string> chain,
        Action<FilterCatalogEntry> add,
        Action refresh,
        Action closeDialog)
    {
        var lang = AppContext.AppLang;
        var text = new StackPanel
        {
            Spacing = (double)Application.Current.Resources["MpvSpaceXxs"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        text.Children.Add(new TextBlock
        {
            Text = entry.Name,
            Style = (Style)Application.Current.Resources["MpvShellRowLabelStyle"],
        });
        text.Children.Add(new TextBlock
        {
            Text = entry.Available ? entry.Description : entry.UnavailableReason ?? entry.Description,
            Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
        });

        var added = entry.IsAdded(chain);
        FrameworkElement action;
        if (added)
        {
            action = new TextBlock
            {
                Text = lang.FiltersAlreadyAdded,
                Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        else if (!entry.Available)
        {
            var open = new Button
            {
                Content = lang.FiltersOpenComponentCenter,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center,
            };
            open.Click += (_, _) =>
            {
                // The component centre is a page of this window, so it has to be
                // reached with the modal dialog out of the way.
                closeDialog();
                SettingsWindow.Instance?.ShowComponentCenter();
            };
            action = open;
        }
        else
        {
            var button = new Button
            {
                Content = lang.Add,
                VerticalAlignment = VerticalAlignment.Center,
            };
            button.Click += (_, _) =>
            {
                add(entry);
                refresh();
            };
            action = button;
        }

        var row = new Grid
        {
            ColumnSpacing = (double)Application.Current.Resources["MpvSpaceM"],
            Padding = new Thickness(0, 8, 0, 8),
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(text);
        Grid.SetColumn(action, 1);
        row.Children.Add(action);
        return row;
    }
}
