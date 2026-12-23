using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The customize mode's shell: the collapsible sidebar, its "add" menu, the
/// scope notice and the apply / undo / redo / discard / exit footer.
///
/// The mode deliberately has its own footer. Browsing and customizing are two
/// different jobs: browsing wants "reset this category / reset everything",
/// while customizing wants a draft boundary (apply or throw the session away)
/// plus step-by-step undo. Sharing one row of buttons served neither.
/// </summary>
public sealed partial class SettingsPage
{
    /// <summary>Draft/undo stack for the customize session.</summary>
    private readonly LayoutDraft _draft = new();

    /// <summary>Re-entry gate shared by toggle, Esc, exit button and window close.</summary>
    private readonly CustomizeExitFlow _exitFlow = new();

    /// <summary>Whether the folder-tree sidebar is collapsed to its arrow rail.</summary>
    private bool _sidebarCollapsed;

    /// <summary>
    /// True after a live write failed. The draft is still in memory, so the
    /// exit paths must keep the session alive and let the user retry.
    /// </summary>
    private bool _customizeSaveFailed;

    /// <summary>One customize edit dialog at a time, so close/Esc cannot stack another.</summary>
    private bool _customizeDialogOpen;

    /// <summary>Add-category menu is transient; Esc should dismiss it before leaving the mode.</summary>
    private bool _customizeAddMenuOpen;
    private MenuFlyout? _addCategoryFlyout;

    /// <summary>Tree-node action menus currently open; Esc only dismisses them.</summary>
    private int _openTreeNodeMenus;

    /// <summary>True while a card or folder-heading flyout in the customize list is open.</summary>
    private bool _optionListMenuOpen;

    private bool HasPendingCustomizeState => _draft.IsDirty || _customizeSaveFailed;

    /// <summary>What the footer status line is currently reporting.</summary>
    private enum CustomizeStatus
    {
        None,
        Dirty,
        Applied,
        Discarded,
    }

    /// <summary>
    /// Opens the customize session: snapshots the layout as the discard point
    /// and switches the footer over to the draft action group.
    /// </summary>
    private void BeginCustomizeSession()
    {
        _customizeSaveFailed = false;
        _exitFlow.Reset();
        _draft.Begin(_layout);
        BrowseActions.Visibility = Visibility.Collapsed;
        CustomizeActions.Visibility = Visibility.Visible;
        UpdateCustomizeFooter();
    }

    /// <summary>Closes the session and returns the footer to the browsing actions.</summary>
    private void EndCustomizeSession()
    {
        _draft.Reset();
        _exitFlow.Reset();
        _customizeSaveFailed = false;
        _customizeDialogOpen = false;
        _customizeAddMenuOpen = false;
        _addCategoryFlyout?.Hide();
        _addCategoryFlyout = null;
        // Tree selection is session-local context. Leaving it behind makes the
        // next customize entry resolve CurrentCategoryKey from the stale tree
        // node while it rebuilds navigation, which changes the selected browse
        // category and makes the clean exit land somewhere else.
        FolderTree.SelectedNode = null;
        _treeSelectedKey = null;
        _treeSelectedIsSection = false;
        BrowseActions.Visibility = Visibility.Visible;
        CustomizeActions.Visibility = Visibility.Collapsed;
        SaveStatusText.Text = string.Empty;
    }

    /// <summary>
    /// Records one edit for undo. Call immediately before mutating
    /// <see cref="_layout"/>; pair it with <see cref="CommitCustomizeEdit"/>.
    /// </summary>
    private void PushCustomizeEdit() => _draft.Push(_layout);

    /// <summary>Records the post-edit state and refreshes the footer.</summary>
    private void CommitCustomizeEdit()
    {
        _draft.Commit(_layout);
        UpdateCustomizeFooter();
    }

    /// <summary>Refreshes the footer captions and the undo/redo enabled state.</summary>
    private void UpdateCustomizeFooter()
    {
        var lang = AppContext.AppLang;
        CustomizeApplyButtonText.Text = lang.ApplyAndExit;
        CustomizeExitButton.Content = lang.Close;
        ToolTipService.SetToolTip(CustomizeApplyButton, lang.ApplyAndExit);

        // Undo/redo keep their XAML FontIcon: their Content is never assigned,
        // because assigning it is what replaces the icon with text.
        ToolTipService.SetToolTip(CustomizeUndoButton, lang.CustomizeUndoTip);
        ToolTipService.SetToolTip(CustomizeRedoButton, lang.CustomizeRedoTip);

        // An icon-only button has no text for a screen reader to fall back on,
        // so the tooltip is not a convenience here, it is the only label these
        // two buttons have. Naming them is what keeps "show undo/redo as icons"
        // from meaning "show them as two anonymous buttons".
        AutomationProperties.SetName(CustomizeUndoButton, lang.CustomizeUndoTip);
        AutomationProperties.SetName(CustomizeRedoButton, lang.CustomizeRedoTip);

        // Same reason, one row over: apply is a glyph plus a TextBlock, so it
        // is named from the caption it shows rather than from its children.
        AutomationProperties.SetName(CustomizeApplyButton, lang.ApplyAndExit);

        CustomizeUndoButton.IsEnabled = _draft.CanUndo;
        CustomizeRedoButton.IsEnabled = _draft.CanRedo;
    }

    /// <summary>Shows (or clears) the unsaved-changes line in the footer.</summary>
    private void ShowCustomizeStatus(CustomizeStatus status)
    {
        var lang = AppContext.AppLang;
        switch (status)
        {
            case CustomizeStatus.Dirty:
                SaveStatusText.Text = lang.CustomizeDirtyNotice;
                break;
            case CustomizeStatus.Applied:
                SaveStatusText.Text = lang.CustomizeSavedNotice;
                break;
            case CustomizeStatus.Discarded:
                SaveStatusText.Text = lang.CustomizeDiscardedNotice;
                break;
            default:
                SaveStatusText.Text = string.Empty;
                return;
        }

        SaveStatusText.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[
            status == CustomizeStatus.Dirty
                ? "SystemFillColorCautionBrush"
                : "SystemFillColorSuccessBrush"];
    }

    /// <summary>Reports a failed layout write in the customize footer until a retry succeeds.</summary>
    private void ShowCustomizeSaveFailed()
    {
        SaveStatusText.Text = AppContext.AppLang.CustomizeSaveFailedNotice;
        SaveStatusText.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[
            "SystemFillColorCriticalBrush"];
    }

    /// <summary>Keeps a save failure visible across rebuilds without dropping the draft.</summary>
    private void RefreshCustomizeStatus()
    {
        if (_customizeSaveFailed)
        {
            ShowCustomizeSaveFailed();
            return;
        }

        ShowCustomizeStatus(_draft.IsDirty ? CustomizeStatus.Dirty : CustomizeStatus.None);
    }

    /// <summary>
    /// One guarded entry point for every customize edit dialog. A second
    /// dialog (or an exit prompt) while one is active is ignored rather than
    /// calling ContentDialog.ShowAsync twice and throwing.
    /// </summary>
    private async Task<ContentDialogResult> ShowCustomizeDialogAsync(ContentDialog dialog)
    {
        if (_customizeDialogOpen || _exitFlow.IsBusy)
        {
            return ContentDialogResult.None;
        }

        _customizeDialogOpen = true;
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            _customizeDialogOpen = false;
        }
    }

    // ===== footer actions =====

    /// <summary>
    /// Re-renders both customize hosts after the undo stack rewrote the layout.
    ///
    /// Undo/redo restore the whole <see cref="SettingsLayout"/> in place, so
    /// everything that renders from it is stale: the tree's node set and
    /// labels, the pane's cards, the sidebar, the search index. A full
    /// <see cref="RebuildLocalizedContent"/> is therefore the only honest
    /// response — but it is also the expensive one, because the card list is a
    /// non-virtualized ~550-row ListView and every rebuild re-creates it.
    ///
    /// The list is put under a bulk update for the duration so the rebuild
    /// happens once, at the end, instead of once per assignment inside it.
    /// </summary>
    private void RefreshCustomizeSurface()
    {
        using (OptionsControl.BeginBulkUpdate())
        using (CustomizeOptionsControl.BeginBulkUpdate())
        {
            RebuildLocalizedContent();
        }
    }

    private void CustomizeUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_exitFlow.IsBusy)
        {
            return;
        }

        if (!_draft.Undo(_layout))
        {
            return;
        }

        var saved = SaveLayout();
        RefreshCustomizeSurface();
        UpdateCustomizeFooter();
        if (saved)
        {
            ShowCustomizeStatus(_draft.IsDirty ? CustomizeStatus.Dirty : CustomizeStatus.None);
        }
    }

    private void CustomizeRedo_Click(object sender, RoutedEventArgs e)
    {
        if (_exitFlow.IsBusy)
        {
            return;
        }

        if (!_draft.Redo(_layout))
        {
            return;
        }

        var saved = SaveLayout();
        RefreshCustomizeSurface();
        UpdateCustomizeFooter();
        if (saved)
        {
            ShowCustomizeStatus(_draft.IsDirty ? CustomizeStatus.Dirty : CustomizeStatus.None);
        }
    }

    private void CustomizeApply_Click(object sender, RoutedEventArgs e)
    {
        if (!_exitFlow.BeginDirectApply(_customizeMode))
        {
            return;
        }

        ApplyCustomizeExit();
    }

    /// <summary>
    /// Leaves the mode. With unsaved changes this asks first and offers to
    /// apply them, discard them, or stay; the dialog is the "save?" card the
    /// exit path needs.
    ///
    /// This dialog is also why the footer has no separate "don't save" button:
    /// closing is the only gesture that needs a decision, so it is the only
    /// place the decision is asked. A third button in the footer that did the
    /// same thing as this dialog's middle option just made the footer longer.
    /// </summary>
    private async void CustomizeExit_Click(object sender, RoutedEventArgs e)
    {
        if (!_customizeMode || _customizeDialogOpen)
        {
            return;
        }

        await RequestCustomizeExitAsync(CustomizeExitTrigger.ExitButton);
    }

    /// <summary>
    /// The one exit path for toggle, footer exit, Esc and window close.
    /// Clean drafts leave without a prompt; dirty drafts get the native
    /// Apply / Discard / Cancel dialog. Persistence failures keep the session
    /// alive and retryable instead of tearing down the draft.
    /// </summary>
    private async Task RequestCustomizeExitAsync(CustomizeExitTrigger trigger)
    {
        if (!_customizeMode || _customizeDialogOpen)
        {
            return;
        }

        var decision = _exitFlow.Request(trigger, active: true, dirty: HasPendingCustomizeState);
        if (decision == CustomizeExitDecision.ExitImmediately)
        {
            CompleteCustomizeExit();
            return;
        }

        if (decision == CustomizeExitDecision.Prompt)
        {
            await ShowExitPromptAsync();
        }
    }

    private async Task ShowExitPromptAsync()
    {
        var lang = AppContext.AppLang;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = lang.CustomizeExitTitle,
            Content = new TextBlock { Text = lang.CustomizeExitBody, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = lang.CustomizeExitApply,
            SecondaryButtonText = lang.CustomizeExitDiscard,
            CloseButtonText = lang.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };

        CustomizePromptResult result;
        try
        {
            result = (await dialog.ShowAsync()) switch
            {
                ContentDialogResult.Primary => CustomizePromptResult.Apply,
                ContentDialogResult.Secondary => CustomizePromptResult.Discard,
                _ => CustomizePromptResult.Cancel,
            };
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "settings customize exit dialog failed");
            result = CustomizePromptResult.Cancel;
        }

        switch (_exitFlow.CompletePrompt(result))
        {
            case CustomizeExitCommit.Apply:
                ApplyCustomizeExit();
                break;
            case CustomizeExitCommit.Discard:
                DiscardCustomizeExit();
                break;
        }
    }

    private void ApplyCustomizeExit()
    {
        if (HasPendingCustomizeState)
        {
            if (!SaveLayout())
            {
                _exitFlow.CommitFailed();
                return;
            }

            _draft.AcceptBaseline();
        }

        CompleteCustomizeExit();
    }

    private void DiscardCustomizeExit()
    {
        var baseline = _draft.CreateBaselineCopy();
        string? error = null;
        if (baseline is null || !SettingsLayoutStore.TrySave(baseline, out error))
        {
            _customizeSaveFailed = true;
            AppContext.AppLogger.Warn(
                "settings customize discard could not be saved: {0}",
                baseline is null ? "no session baseline" : error ?? "unknown error");
            _exitFlow.CommitFailed();
            ShowCustomizeSaveFailed();
            return;
        }

        LayoutDraft.CopyInto(_layout, baseline);
        _customizeSaveFailed = false;
        CompleteCustomizeExit();
    }

    private void CompleteCustomizeExit()
    {
        var closeWindow = _exitFlow.CommitSucceeded();
        ExitCustomizeMode();
        if (closeWindow)
        {
            SettingsWindow.Instance?.CloseAfterCustomizeExit();
        }
    }

    /// <summary>Esc leaves with the same rules; it never opts out of confirmation.</summary>
    internal bool TryHandleEscape()
    {
        if (!_customizeMode || _customizeDialogOpen || _customizeAddMenuOpen)
        {
            return false;
        }

        // This handler is registered handledEventsToo, so it also receives the Escape
        // that an open customize flyout has already consumed. While a menu is open
        // that key only dismisses it; it must not also start the exit flow (a clean
        // exit, or the save/discard/cancel prompt on a dirty or failed draft).
        if (_openTreeNodeMenus > 0 || _optionListMenuOpen)
        {
            return true;
        }

        if (_exitFlow.IsBusy)
        {
            return true;
        }

        _ = RequestCustomizeExitAsync(CustomizeExitTrigger.Escape);
        return true;
    }

    /// <summary>
    /// Window close arrives before the window can disappear. Returning true
    /// cancels this close; a dirty draft then opens the one exit prompt. A
    /// clean draft lets the original close proceed.
    /// </summary>
    internal bool HandleWindowClosing()
    {
        if (!_customizeMode)
        {
            return false;
        }

        if (_customizeDialogOpen)
        {
            return true;
        }

        if (_exitFlow.IsBusy)
        {
            _exitFlow.NoteCloseRequest();
            return true;
        }

        var decision = _exitFlow.Request(
            CustomizeExitTrigger.WindowClose, active: true, dirty: HasPendingCustomizeState);
        if (decision == CustomizeExitDecision.Prompt)
        {
            if (!DispatcherQueue.TryEnqueue(() => _ = ShowExitPromptAsync()))
            {
                _exitFlow.CompletePrompt(CustomizePromptResult.Cancel);
            }

            return true;
        }

        if (decision == CustomizeExitDecision.ExitImmediately)
        {
            _exitFlow.Reset();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Called after the owner window has closed. Unresolved customize work
    /// stays on this window and resumes the same exit flow: a dirty or failed
    /// draft gets the existing prompt, and an edit dialog or prompt already on
    /// screen is left in place. Nothing is saved, discarded or reset here.
    /// Returns true only when this window has no customize state to hand off.
    /// </summary>
    internal bool PrepareForOwnerClose()
    {
        if (!_customizeMode)
        {
            return true;
        }

        if (_customizeDialogOpen)
        {
            return false;
        }

        if (_exitFlow.IsBusy)
        {
            _exitFlow.NoteCloseRequest();
            return false;
        }

        if (!HasPendingCustomizeState)
        {
            return true;
        }

        _ = RequestCustomizeExitAsync(CustomizeExitTrigger.WindowClose);
        return false;
    }

    /// <summary>Flips the page back to browsing and re-renders it.</summary>
    private void ExitCustomizeMode()
    {
        _customizeMode = false;
        CustomizeToggle.IsChecked = false;
        OptionsControl.CustomizeMode = false;
        CustomizeOptionsControl.CustomizeMode = false;
        CustomizeRoot.Visibility = Visibility.Collapsed;
        BrowseHost.Visibility = Visibility.Visible;
        CategoryNav.IsPaneVisible = true;
        EndCustomizeSession();
        RestoreBrowseChrome();
        RebuildLocalizedContent();
        UpdateCustomizeToggleText();
    }

    // ===== fixed pane bar (UI26) =====

    /// <summary>
    /// Below this pane width the three captioned bar buttons drop their
    /// captions and keep their glyph, tooltip and UIA name. At the 560 DIP
    /// window minimum with the sidebar expanded the pane is about 276 DIP
    /// wide, so a permanently captioned row would push the title and the last
    /// button out of the pane.
    /// </summary>
    private const double CustomizePaneCompactThreshold = 560;

    private void CustomizePane_SizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateCustomizePaneBarLayout();

    /// <summary>Swaps the pane bar between captioned and icon-only layouts.</summary>
    private void UpdateCustomizePaneBarLayout()
    {
        var width = CustomizePane.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        var visibility = width < CustomizePaneCompactThreshold ? Visibility.Collapsed : Visibility.Visible;
        if (CustomizeShowHiddenText.Visibility == visibility
            && CustomizeNewColumnText.Visibility == visibility
            && CustomizeNewSectionText.Visibility == visibility)
        {
            return;
        }

        CustomizeShowHiddenText.Visibility = visibility;
        CustomizeNewColumnText.Visibility = visibility;
        CustomizeNewSectionText.Visibility = visibility;
    }

    private void CustomizeShowHiddenToggle_Click(object sender, RoutedEventArgs e)
        => CustomizeOptionsControl.SetShowHidden(CustomizeShowHiddenToggle.IsChecked == true);

    private void CustomizeRestoreHidden_Click(object sender, RoutedEventArgs e)
    {
        EditLayout(RestoreHiddenLayout, RebuildLocalizedContent);
    }

    private async void CustomizeNewColumn_Click(object sender, RoutedEventArgs e)
        => await CreatePaneColumnInteractiveAsync();

    private async void CustomizeNewSection_Click(object sender, RoutedEventArgs e)
        => await CreateSectionInteractiveAsync();

    /// <summary>
    /// Opens a tree node's action menu from its trailing ⋯ button. The same
    /// MenuFlyout is already the row's ContextFlyout, so right-click and the
    /// button share one code path.
    /// </summary>
    /// <summary>Counts tree-node action menus that are open (trailing button or right-click).</summary>
    private void TrackTreeNodeMenu(MenuFlyout menu)
    {
        menu.Opening += (_, _) => _openTreeNodeMenus++;
        menu.Closed += (_, _) => { if (_openTreeNodeMenus > 0) _openTreeNodeMenus--; };
    }

    private void TreeNodeMore_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TreeViewNode { Content: TreeViewNodeContent content } } anchor)
        {
            content.Edit.Menu.ShowAt(anchor);
        }
    }

    // ===== sidebar collapse =====

    private void CollapseSidebar_Click(object sender, RoutedEventArgs e)
    {
        SetSidebarCollapsed(true);
        // The clicked button is now collapsed. Hand keyboard focus to the
        // control that reverses the gesture instead of letting the framework
        // fall through to the next focusable control in the right-hand pane.
        ExpandSidebarButton.Focus(FocusState.Programmatic);
    }

    private void ExpandSidebar_Click(object sender, RoutedEventArgs e)
    {
        SetSidebarCollapsed(false);
        // The rail button disappears here too; keep focus in the revealed
        // sidebar on its reciprocal collapse control, before the tree.
        CollapseSidebarButton.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// Collapses the tree to the arrow rail on the far left. The column keeps
    /// its width so the cards on the right do not reflow on every toggle.
    /// </summary>
    private void SetSidebarCollapsed(bool collapsed)
    {
        _sidebarCollapsed = collapsed;
        SidebarPanel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        ExpandSidebarButton.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.Width = collapsed
            ? new GridLength(44)
            : new GridLength(272);
    }

    // ===== sidebar "add" menu =====

    /// <summary>
    /// The sidebar's add button: a menu rather than one action, because what a
    /// user can add here is a folder or a whole top-level category.
    ///
    /// Adding a single option is deliberately not on the menu — customizing
    /// arranges the options the app ships, it does not author new ones.
    /// </summary>
    private void AddCategoryButton_Click(object sender, RoutedEventArgs e)
    {
        var lang = AppContext.AppLang;
        var flyout = new MenuFlyout();

        var addFolder = new MenuFlyoutItem
        {
            Text = lang.CustomizeAddFolderOption,
            Icon = new FontIcon { Glyph = "\uE8F4" },
        };
        addFolder.Click += async (_, _) => await CreateSectionInteractiveAsync();
        flyout.Items.Add(addFolder);

        flyout.Items.Add(new MenuFlyoutSeparator());

        var addCategory = new MenuFlyoutItem
        {
            Text = lang.CustomizeAddCategoryOption,
            Icon = new FontIcon { Glyph = "\uE8B7" },
        };
        addCategory.Click += async (_, _) => await CreateCategoryInteractiveAsync();
        flyout.Items.Add(addCategory);

        // Anchored to the button rather than opened contextually, so the menu
        // appears where the click was.
        _addCategoryFlyout = flyout;
        _customizeAddMenuOpen = true;
        flyout.Closed += (_, _) =>
        {
            _customizeAddMenuOpen = false;
            if (ReferenceEquals(_addCategoryFlyout, flyout))
            {
                _addCategoryFlyout = null;
            }
        };
        flyout.ShowAt(AddCategoryButton);
    }

    /// <summary>
    /// Asks for a name and creates a top-level sidebar category the user can
    /// then fill with folders and cards.
    /// </summary>
    private async Task CreateCategoryInteractiveAsync()
    {
        var lang = AppContext.AppLang;
        var nameBox = new TextBox
        {
            Header = lang.CustomizeNewCategory,
            PlaceholderText = lang.CustomizeNewCategory,
        };

        // The icon is picked from the same Fluent set the built-in categories
        // use, so a custom category does not look like a foreign object.
        var iconChoices = new ComboBox
        {
            Header = lang.CustomizeNewCategoryIcon,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        foreach (var (iconGlyph, iconName) in CategoryIconChoices())
        {
            iconChoices.Items.Add(new ComboBoxItem
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new FontIcon { Glyph = iconGlyph, FontSize = 14 },
                        new TextBlock { Text = iconName, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                Tag = iconGlyph,
            });
        }
        iconChoices.SelectedIndex = 0;

        var errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = lang.CustomizeNewCategory,
            Content = new StackPanel
            {
                Spacing = 12,
                MinWidth = 360,
                Children =
                {
                    nameBox,
                    iconChoices,
                    new TextBlock
                    {
                        Text = lang.CustomizeNewCategoryHint,
                        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                        TextWrapping = TextWrapping.Wrap,
                    },
                    errorText,
                },
            },
            PrimaryButtonText = lang.CustomizeAddTopLevel,
            CloseButtonText = lang.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };

        // Same clash rule the rename dialog uses: a new category must not wear
        // a caption an existing category already shows. Re-adding the exact
        // id of an existing user category is an update, not a clash.
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var typed = nameBox.Text.Trim();
            if (typed.Length == 0)
            {
                args.Cancel = true;
                return;
            }

            var updatingExisting = _layout.FindCategory("cat:" + typed) is not null;
            var taken = Categories.Any(shown => string.Equals(shown, typed, StringComparison.Ordinal))
                || _layout.CustomCategories.Any(category =>
                    string.Equals(category.DisplayFor(ActiveLanguageKey), typed, StringComparison.Ordinal));
            if (!updatingExisting && taken)
            {
                errorText.Text = string.Format(lang.CustomizeErrorNameTaken, typed);
                errorText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        if (await ShowCustomizeDialogAsync(dialog) != ContentDialogResult.Primary)
        {
            return;
        }

        var name = nameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        var glyph = (iconChoices.SelectedItem as ComboBoxItem)?.Tag as string ?? "\uE8B7";
        EditLayout(() => CreateCategory(name, glyph), RequestDeferredRebuild);
    }

    /// <summary>
    /// The icons a custom category can take. Kept to the Fluent glyphs that
    /// render correctly in Segoe Fluent Icons, the font the built-in sidebar
    /// categories already use.
    /// </summary>
    private static List<(string Glyph, string Name)> CategoryIconChoices() =>
    [
        ("\uE8B7", "Folder"),
        ("\uE713", "Settings"),
        ("\uE714", "Video"),
        ("\uE767", "Audio"),
        ("\uED1F", "Subtitles"),
        ("\uE774", "Network"),
        ("\uE765", "Keyboard"),
        ("\uE722", "Camera"),
        ("\uE946", "Info"),
        ("\uE8A4", "Library"),
        ("\uE7C3", "Page"),
        ("\uE787", "Calendar"),
    ];

}
