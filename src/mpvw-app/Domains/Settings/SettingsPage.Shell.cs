using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.Settings.Shell;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// Wires the designed pages into the settings page.
///
/// <para>The designed surfaces are not a second settings window. They are a
/// renderer for a handful of leaves and the video category's overview, selected
/// inside <see cref="UpdateBrowseNavigation"/> -- so the navigation pane, the
/// breadcrumb, the back stack, the search box, customize mode, the language
/// refresh and the page menu stay exactly the code that already worked. What
/// changes is how one page's rows are laid out, not how a page is reached.</para>
///
/// <para>Search deliberately falls through to the classic list. A search result
/// list is flat and ranked, and laying it out as designed groups would either
/// lose the ranking or invent a group for every hit.</para>
/// </summary>
public sealed partial class SettingsPage
{
    private const string AdvancedNavigationTag = "navigation:advanced";

    /// <summary>The page host, reused across visits so a rebuild does not churn the visual tree.</summary>
    private SettingsShellPageHost? _shellHost;

    /// <summary>The shader list, created once and re-bound: see <see cref="ShaderList"/>.</summary>
    private FiltersShellListControl? _shaderList;

    private bool _shaderDialogOpen;

    /// <summary>
    /// True when the current view is a designed page. The classic branches ask
    /// this so they do not also publish rows into a list nobody can see.
    /// </summary>
    private bool DesignedPageShowing => _shellHost is not null && ShellHost.Visibility == Visibility.Visible;

    private bool ShowDesignedPage(string design, SettingsBrowsePage? page)
    {
        var tree = Settings
            .GroupBy(option => option.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var leafRows = page is not null
            ? Settings.Where(option => page.Keys.Contains(option.Key)).ToList()
            : design switch
            {
                SettingsShellDesigns.NavigationHome => CurrentCategoryRows(),
                _ => [],
            };
        var navigation = design switch
        {
            SettingsShellDesigns.NavigationHome => BrowseNavTargets(),
            _ => [],
        };

        var model = SettingsShellDesigns.BuildProjected(
            design,
            tree,
            leafRows,
            navigation,
            CanResetOption,
            design == SettingsShellDesigns.FiltersPage ? ShaderList() : _shaderList,
            SourcePage, page?.Caption ?? CurrentCategory ?? string.Empty);

        if (model is null)
        {
            HideDesignedPage();
            return false;
        }

        if (_shellHost is null)
        {
            _shellHost = new SettingsShellPageHost();
            _shellHost.NavigationRequested += Shell_NavigationRequested;
            _shellHost.ResetRequested += Shell_ResetRequested;
            ShellHost.Content = _shellHost;
        }

        _shellHost.SetPage(model);
        ShellHost.Visibility = Visibility.Visible;
        OptionsControl.Visibility = Visibility.Collapsed;
        SectionsHost.Visibility = Visibility.Collapsed;
        OptionsControl.OptionList = [];
        SettingsEmpty.Visibility = Visibility.Collapsed;
        ResetButton.IsEnabled = leafRows.Any(CanResetOption);
        return true;
    }

    private void HideDesignedPage()
    {
        _shellHost?.DetachRows();
        ShellHost.Visibility = Visibility.Collapsed;
        ShellHost.Content = null;
        _shellHost = null;
    }

    /// <summary>
    /// The shader list, created on first use and handed to every rebuild.
    ///
    /// A control per page build was the previous shape, and it had two costs: the
    /// old instance stayed subscribed to the language change because it was
    /// replaced before it ever loaded, and a library read that started on one
    /// visit could finish into a control that was no longer on screen. One owned
    /// instance with an explicit <see cref="FiltersShellListControl.Detach"/>
    /// removes both.
    /// </summary>
    private FiltersShellListControl ShaderList()
    {
        if (_shaderList is null)
        {
            _shaderList = new FiltersShellListControl();
            _shaderList.AddFilterRequested += ShaderList_AddShaderRequested;
        }

        return _shaderList;
    }

    /// <summary>
    /// A navigation row was activated. The tag is a page address, and an address
    /// that resolves to nothing leaves the page where it is: falling back to the
    /// category overview is what made a click on the DLSS 5 row look like "go
    /// back to 视频".
    /// </summary>
    private void Shell_NavigationRequested(object? sender, SettingsShellItem item)
    {
        switch (item.NavigationTag)
        {
            case string tag when tag == AdvancedNavigationTag:
                _selectedSection = null;
                _browsingAdvanced = true;
                UpdateOptions();
                break;
            case string tag when tag == SettingsComponentCenter.NavigationTag:
                ShowComponentCenter(focusDlss5: true);
                break;
            case SettingsTopNavigation.MusicLibraryPage when CurrentCategoryKey == SettingsTopNavigation.MusicCategory:
                ShowBrowseLocation(SettingsTopNavigation.GeneralCategory, SettingsTopNavigation.MusicLibraryPage);
                break;
            case string tag:
                if (SettingsRouting.PageFor(BrowsePages(), tag) is not { } page)
                {
                    AppContext.AppLogger.Warn("settings navigation: no page for '{Tag}'", tag);
                    return;
                }

                if (page.Keys.Contains(SettingsComponentCenter.PageKey, StringComparer.Ordinal))
                {
                    ShowComponentCenter(focusDlss5: false);
                    return;
                }

                _selectedSection = page.Address;
                _browsingAdvanced = page.IsAdvanced;
                UpdateOptions();
                break;
        }
    }

    /// <summary>
    /// A row's own context menu asked to reset that row. One row, no
    /// confirmation: the page's menu is where a scope worth confirming lives.
    /// </summary>
    private async void Shell_ResetRequested(object? sender, SettingsShellItem item)
    {
        if (item.Setting is not { } option || !CanResetOption(option))
        {
            return;
        }

        // A row whose label is deliberately blank (the shader list) still has a
        // name in its option, and that is what the status line should say.
        var label = string.IsNullOrWhiteSpace(item.TitleText) ? option.Label : item.TitleText;
        await ResetOptionsAsync([option], label, confirm: false);
    }

    /// <summary>
    /// Every target of the shared category overview. BrowsePages already applies
    /// the category's stable semantic order and omits user-hidden rows; BrowseCard
    /// is the single metadata projection for designed, semantic and classic
    /// detail pages. Detail-only leaves stay reachable from their owning row.
    /// </summary>
    private List<ShellNavTarget> BrowseNavTargets()
    {
        var targets = new List<ShellNavTarget>();
        var pages = BrowsePages();
        foreach (var page in pages
                     .Where(page => page.IsAdvanced == _browsingAdvanced)
                     .Where(page => !SettingsBrowsePages.IsDetailGroup(page.GroupId)))
        {
            var card = BrowseCard(page);
            targets.Add(new ShellNavTarget(page.Address, card.Caption, card.Description, card.Icon));
        }

        if (!_browsingAdvanced)
        {
            var advanced = pages.Where(page => page.IsAdvanced).ToList();
            if (advanced.Count > 0)
            {
                targets.Add(new ShellNavTarget(
                    AdvancedNavigationTag,
                    AppContext.AppLang.AdvancedSettings,
                    string.Join(" · ", advanced.Select(page => page.Caption)),
                    "\uE713"));
            }
        }

        // A shortcut, never a second editor or reset scope. Respect hidden and custom destinations.
        if (!_browsingAdvanced && CurrentCategoryKey == SettingsTopNavigation.MusicCategory
            && _displayedCategoryKeys.Contains(SettingsTopNavigation.GeneralCategory)
            && BrowsePagesForCategory(SettingsTopNavigation.GeneralCategory).Any(p =>
                p.GroupId == SettingsTopNavigation.MusicLibraryPage && p.Keys.Contains("MusicLibraryFolders")))
        {
            var lang = AppContext.AppLang;
            targets.Add(new ShellNavTarget(SettingsTopNavigation.MusicLibraryPage,
                lang.SettingsMusicLibraryFolders, lang.ShellUi28CategoryGeneral + " › " + lang.SectionLibraryFolders, "\uE8B7"));
        }
        return targets;
    }

    /// <summary>
    /// The page's own menu, at the end of the breadcrumb row: 自定义布局, the
    /// reset scopes, and 重置所有设置.
    ///
    /// Everything the footer bar used to hold is here, plus the scopes the footer
    /// never offered outside 工具. The menu is rebuilt on open because its labels
    /// and its enabled scopes depend on the page and the language.
    /// </summary>
    private void PageMenu_Opening(object? sender, object e)
    {
        if (sender is not MenuFlyout menu)
        {
            return;
        }

        var lang = AppContext.AppLang;
        menu.Items.Clear();
        if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))
        {
            return;
        }

        var customize = new ToggleMenuFlyoutItem
        {
            Text = lang.ShellCustomizeLayout,
            IsChecked = _customizeMode,
        };
        customize.Click += (_, _) =>
        {
            CustomizeToggle.IsChecked = !_customizeMode;
            OnCustomizeToggleClick(CustomizeToggle, new RoutedEventArgs());
        };
        menu.Items.Add(customize);
        menu.Items.Add(new MenuFlyoutSeparator());

        var reset = new MenuFlyoutSubItem { Text = lang.ShellResetMenu };
        AddResetItems(reset.Items);
        if (reset.Items.Count > 0)
        {
            menu.Items.Add(reset);
        }

        var resetAll = new MenuFlyoutItem { Text = lang.ResetAllSettings };
        resetAll.Click += (item, _) => OnResetAllClick(item, new RoutedEventArgs());
        menu.Items.Add(resetAll);
    }

    /// <summary>
    /// Reports a failure on the page. The previous round wrote these to the log
    /// and nowhere else: a dialog that failed to open looked like a button that
    /// did nothing.
    /// </summary>
    private void ShowPageError(string message)
    {
        PageStatusBar.Severity = InfoBarSeverity.Error;
        PageStatusBar.Message = message;
        PageStatusBar.IsOpen = true;
    }

    /// <summary>
    /// Opens the add-shader dialog.
    ///
    /// <para>The previous round's dialog never appeared: its constructor assigned
    /// <c>Content</c> before the dialog had a <c>XamlRoot</c>, WinUI threw
    /// <c>0x80004002</c>, and the handler swallowed it into the log. The dialog is
    /// now built by a factory that roots it first, the exception is no longer the
    /// normal path, and anything that still fails is shown on the page instead of
    /// only written to a file.</para>
    /// </summary>
    private async void ShaderList_AddShaderRequested(object? sender, EventArgs e)
    {
        if (_shaderDialogOpen || _shaderList is not { } list)
        {
            return;
        }

        _shaderDialogOpen = true;
        try
        {
            var library = await FilterLibrary.CollectAsync();
            var root = list.XamlRoot ?? XamlRoot;
            if (root is null)
            {
                ShowPageError(AppContext.AppLang.ShellShaderDialogFailed);
                return;
            }

            var dialog = AddShaderDialog.Create(root, library, list.CurrentPaths, preset => list.AddPreset(preset));
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "add shader dialog failed");
            ShowPageError(AppContext.AppLang.ShellShaderDialogFailed);
        }
        finally
        {
            _shaderDialogOpen = false;
        }
    }
}
