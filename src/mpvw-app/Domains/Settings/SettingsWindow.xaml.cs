using mpv_winui.Domains.MpvConf;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Windowing;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui;
using System;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsWindow : BaseWindow
{
    private Action<SettingsPage>? _showPageOnLoad;
    private bool _allowCloseFromCustomize;

    /// <summary>The currently open settings window (used to own folder/file pickers).</summary>
    public static SettingsWindow? Instance { get; private set; }

    public SettingsWindow()
    {
        Instance = this;
        InitializeComponent();
        SettingsTitleText.Text = AppContext.AppLang.SettingsTitle;
        RootGrid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(SearchFlyout_KeyDown), true);

        Closed += SettingsWindow_Closed;
        AppWindow.Closing += SettingsWindow_Closing;
        AppContext.LanguageChanged += SettingsWindow_LanguageChanged;
        // Switching the search control's shape is driven by this window's own
        // width, which is the only width that decides it: the top bar lives in
        // this window, and the page's pane threshold is fed the same number
        // through MpvNarrowLayoutThreshold. Wired here rather than in XAML
        // because the swap is a choice between two elements, not a layout rule
        // an AdaptiveTrigger can express as a property setter on one of them.
        RootGrid.SizeChanged += RootGrid_SizeChanged;
        // The window is the only UI that renders a settings row, so it is the
        // only thing that can act on a hand edit to mpv.conf. It subscribes on
        // construction and the watcher stops with it, because the reload writes
        // into settings the page owns and running it against a torn-down page
        // would refresh a tree nothing displays.
        MpvConfWatcher.Reloaded += SettingsWindow_ConfigReloaded;
        MpvConfWatcher.Start();

        AppWindow.Title = AppContext.AppLang.SettingsTitle;
        AppWindow.SetIcon("App.ico");
        AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;

        // The compact search button is a bare glyph, so its accessible name and
        // its tooltip are the only things that say what it does. Filled here and
        // from SettingsWindow_LanguageChanged, the same two places the pill's
        // own name is filled from.
        ApplySearchCompactLabels();

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // The floor is set here because this is the only window whose
            // content is a two-column list. Each row is a label and a
            // one-line description on the left, a control on the right, with a
            // 24 px gap between the columns; below roughly 640 logical px the
            // text column is narrower than the longest option label and every
            // description ends in an ellipsis a few characters in. The list
            // then reads as noise rather than as truncated text.
            //
            // 720 was already the width; the height is what moves, because
            // 480 leaves room for about six rows -- fewer than one category
            // holds, so the wheel becomes the only way to see a section.
            // 720 x 560 shows a full screen of rows at the default UI font.
            //
            // The width floor is deliberately BELOW MpvNarrowLayoutThreshold
            // (720), which is the width at which the top bar runs out of room
            // for the search pill and the layout is supposed to collapse to the
            // icon rail. With the floor at 720 the two were the same number, so
            // the window could never be dragged past the breakpoint and the
            // narrow layout was unreachable -- the setting existed, the code
            // existed, and no width could ever trigger it. The floor has to sit
            // far enough below to give the breakpoint somewhere to happen.
            //
            // 560: the collapsed rail is about 48 DIP, which leaves ~500 for the
            // content column -- still a readable card width, and it matches the
            // height floor so the window cannot be made a letterbox slit.
            presenter.PreferredMinimumWidth = 560;
            presenter.PreferredMinimumHeight = 560;
        }

        // WindowStyleManager and the theme/backdrop plumbing live on BaseWindow;
        // this window only has to opt in.
        SetupStyle();
    }

    internal void UpdateNavigationState(bool canGoBack) => BackButton.IsEnabled = canGoBack;

    private void BackButton_Click(object sender, RoutedEventArgs e)
        => (PageFrame.Content as SettingsPage)?.GoBack();

    private void BackAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (PageFrame.Content is SettingsPage page && page.CanGoBack)
        {
            page.GoBack();
            args.Handled = true;
        }
    }

    private void SettingsWindow_Closed(object sender, WindowEventArgs args)
    {
        if (ReferenceEquals(Instance, this))
        {
            Instance = null;
        }
        _searchFlyout?.Hide();
        // The hub is static: drop this page's handler before the window and its
        // visual tree go away, so a verdict that arrives later cannot refresh a
        // disposed page (round 17: 80004003 / E_POINTER).
        (PageFrame.Content as SettingsPage)?.DetachDlss5Hub();
        Closed -= SettingsWindow_Closed;
        AppWindow.Closing -= SettingsWindow_Closing;
        _allowCloseFromCustomize = false;
        AppContext.LanguageChanged -= SettingsWindow_LanguageChanged;
        RootGrid.SizeChanged -= RootGrid_SizeChanged;
        MpvConfWatcher.Reloaded -= SettingsWindow_ConfigReloaded;
        MpvConfWatcher.Stop();
        // The style manager is disposed by BaseWindow's own Closed handler.
    }

    private bool _narrow;
    private Flyout? _searchFlyout;
    private bool _compactPane;

    internal void UpdatePaneMode(bool compact)
    {
        _compactPane = compact;
        PaneToggleButton.Visibility = _narrow || compact ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateViewportWidth();

    internal void UpdateViewportWidth()
    {
        var width = RootGrid.ActualWidth;
        if (width <= 0) return;
        var narrow = width < (double)Application.Current.Resources["MpvNarrowLayoutThreshold"];
        (PageFrame.Content as SettingsPage)?.UpdateNarrowLayout(narrow);
        WideSearchHost.Width = Math.Min(420, Math.Max(280, width - 296));
        SearchPillHost.Width = narrow ? Math.Min(455, Math.Max(240, width - 40)) : double.NaN;
        if (narrow == _narrow) return;
        _narrow = narrow;
        _searchFlyout?.Hide();
        RestoreSearchHost();
        WideSearchHost.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        SearchCompactButton.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        UpdatePaneMode(_compactPane);
    }

    private void RestoreSearchHost()
    {
        if (_searchFlyout?.Content == SearchPillHost)
        {
            _searchFlyout.Content = null;
            WideSearchHost.Children.Add(SearchPillHost);
        }
    }

    private void PaneToggleButton_Click(object sender, RoutedEventArgs e)
        => (PageFrame.Content as SettingsPage)?.TogglePane();

    private void SearchCompactButton_Click(object sender, RoutedEventArgs e)
    {
        if (_searchFlyout?.IsOpen == true)
        {
            _searchFlyout.Hide();
            return;
        }
        _searchFlyout ??= CreateSearchFlyout();
        WideSearchHost.Children.Remove(SearchPillHost);
        _searchFlyout.Content = SearchPillHost;
        _searchFlyout.ShowAt(TopBarRoot, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
        {
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft,
            Position = new Windows.Foundation.Point(12, TopBarRoot.ActualHeight - 2),
        });
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void SearchFlyout_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape)
        {
            return;
        }

        if (_searchFlyout?.IsOpen == true)
        {
            _searchFlyout.Hide();
            e.Handled = true;
            return;
        }

        if (PageFrame.Content is SettingsPage page && page.TryHandleEscape())
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Keeps the window alive while customize mode has an unresolved draft.
    /// The page cancels this close, opens its one exit prompt, and closes the
    /// window explicitly only after Apply/Discard persistence succeeds.
    /// </summary>
    private void SettingsWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowCloseFromCustomize)
        {
            _allowCloseFromCustomize = false;
            return;
        }

        if (PageFrame.Content is SettingsPage page && page.HandleWindowClosing())
        {
            args.Cancel = true;
        }
    }

    /// <summary>Closes after a confirmed customize exit has already settled the page.</summary>
    internal void CloseAfterCustomizeExit()
    {
        _allowCloseFromCustomize = true;
        Close();
    }

    /// <summary>
    /// Called after the owner window has closed. A normal owner exit hands any
    /// unresolved customize work to the page's one exit flow instead of
    /// discarding it with this window. System shutdown is the exception: it
    /// must be able to close immediately and must never be held up by a prompt.
    /// </summary>
    internal void CloseForShutdown(bool systemShutdown)
    {
        if (!systemShutdown
            && PageFrame.Content is SettingsPage page
            && !page.PrepareForOwnerClose())
        {
            return;
        }

        _allowCloseFromCustomize = true;
        Close();
    }

    private Flyout CreateSearchFlyout()
    {
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(16)));
        var flyout = new Flyout { FlyoutPresenterStyle = style };
        flyout.Closed += (_, _) => RestoreSearchHost();
        return flyout;
    }

    /// <summary>Handles a hand edit to mpv.conf that the watcher has already
    /// read into the settings.
    ///
    /// Raised on a worker thread, so it marshals: touching the option tree or
    /// the list control from here would throw. The page is reached through the
    /// frame because the page is created by navigation, not held as a field.</summary>
    private void SettingsWindow_ConfigReloaded()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (PageFrame.Content is SettingsPage page)
            {
                page.OnExternalConfigChanged();
            }
        });
    }

    private void PageFrame_Loaded(object sender, RoutedEventArgs e)
    {
        // The search box lives in the window top bar; Frame can only build
        // pages by type, so the box travels as the navigation parameter and
        // the page picks it up in OnNavigatedTo.
        PageFrame.Navigate(typeof(SettingsPage), SearchBox);
        UpdateViewportWidth();
        if (_showPageOnLoad is { } showPage)
        {
            _showPageOnLoad = null;
            ShowPage(showPage);
        }
    }

    internal void ShowPlaybackDefaults() => ShowPage(page => page.ShowPlaybackDefaults());

    internal void ShowDlss5Detail() => ShowPage(page => page.ShowDlss5Detail());

    internal void ShowFilterShaders() => ShowPage(page => page.ShowFilterShaders());

    internal void ShowMusicSettings() => ShowPage(page => page.ShowMusicSettings());

    internal void ShowComponentCenter(bool focusDlss5 = false) =>
        ShowPage(page => page.ShowComponentCenter(focusDlss5));

    private void ShowPage(Action<SettingsPage> showPage)
    {
        if (PageFrame.Content is SettingsPage page)
        {
            showPage(page);
        }
        else
        {
            _showPageOnLoad = showPage;
        }
    }

    // The search box is owned by the window (top bar); behaviour stays on the
    // page and the events are simply forwarded.
    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        => (PageFrame.Content as SettingsPage)?.SearchBox_TextChanged(sender, args);

    private void SearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        => (PageFrame.Content as SettingsPage)?.SearchBox_SuggestionChosen(sender, args);

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        => (PageFrame.Content as SettingsPage)?.SearchBox_QuerySubmitted(sender, args);

    // MoveAndResize, UpdateTheme and UpdateBackdrop are BaseWindow's; this window
    // only adds the one refresh BaseWindow does not know about.
    public void UpdateUiFont()
    {
        _styleManager?.UpdateUiFont();
    }

    /// <summary>Accessible name and tooltip for the compact search button, which
    /// shows a glyph and no text of its own. Called on construction and on a
    /// language switch, so the two always agree with the current language.</summary>
    private void ApplySearchCompactLabels()
    {
        var backLabel = AppContext.AppLang.CommonBack;
        ToolTipService.SetToolTip(BackButton, backLabel);
        AutomationProperties.SetName(BackButton, backLabel);
        var label = AppContext.AppLang.Search;
        ToolTipService.SetToolTip(SearchCompactButton, label);
        AutomationProperties.SetName(SearchCompactButton, label);

        // Same reason: a glyph with no text has nowhere else to say what it does.
        // The settings title is the honest label here -- this button opens the
        // settings window's own navigation.
        var paneLabel = AppContext.AppLang.SettingsTitle;
        ToolTipService.SetToolTip(PaneToggleButton, paneLabel);
        AutomationProperties.SetName(PaneToggleButton, paneLabel);
    }

    private void SettingsWindow_LanguageChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            SettingsTitleText.Text = AppContext.AppLang.SettingsTitle;
            AppWindow.Title = AppContext.AppLang.SettingsTitle;
            ApplySearchCompactLabels();
            // Language switches refresh the existing page in place, keeping
            // the selected category, search text and scroll offset.
            if (PageFrame.Content is SettingsPage page)
            {
                page.OnLanguageChanged();
            }
        });
    }
}
