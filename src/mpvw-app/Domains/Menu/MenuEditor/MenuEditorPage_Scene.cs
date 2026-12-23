using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.Playback;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// The scene editor: pick one of the four scenes, reorder / hide / remove / add
/// entries, add a component switch or a raw mpv command, and save or restore
/// that scene's defaults.
///
/// <para><b>One window, four scenes, no cross-talk.</b> Switching the picker
/// loads the other scene from the same store, and saving writes only the scene
/// that is selected. The two halves are the same read-modify-write that
/// <see cref="SceneMenuStore"/> performs under one gate, so a second window
/// saving the other scene cannot drop this one's section.</para>
///
/// <para><b>Unsaved edits are protected.</b> The tree marks the page dirty on
/// every structural change; switching scene, reloading and closing all ask
/// before discarding. This is the one user action that could destroy work
/// silently, so it is not left to the close button.</para>
/// </summary>
public sealed partial class MenuEditorPage
{
    // --------------------------------------------------------------- strings

    /// <summary>
    /// Puts localized captions on the scene-mode chrome. Same rule as every
    /// other page: labels are set from AppLang at apply time, and the
    /// automation name and tooltip are set in the same pass so a control the
    /// user can see always has a name a screen reader can read.
    /// </summary>
    private void ApplySceneModeStrings()
    {
        var lang = AppContext.AppLang;

        ScenePicker.Header = lang.ScenePickerHeader;
        AddFeatureButton.Content = lang.SceneAddFeature;
        AddCommandButton.Content = lang.SceneAddCommand;
        RestoreDefaultButton.Content = lang.SceneRestoreDefault;
        HideToggle.Header = lang.SceneHide;
        SceneSaveButton.Label = lang.SceneSave;
        SceneReloadButton.Label = lang.SceneReload;

        ApplyTooltip(AddFeatureButton, lang.SceneAddFeature);
        ApplyTooltip(AddCommandButton, lang.SceneAddCommand);
        ApplyTooltip(RestoreDefaultButton, lang.SceneRestoreDefault);
        ApplyTooltip(SceneSaveButton, lang.SceneSave);
        ApplyTooltip(SceneReloadButton, lang.SceneReload);

        HideToggle.Header = lang.SceneHide;
        LabelKeyBox.Header = lang.SceneLabelKey;
        LabelKeyBox.PlaceholderText = lang.SceneLabelKeyHint;
        ActionBox.Header = lang.SceneAction;
        ActionBox.PlaceholderText = lang.SceneActionHint;
        CommandEditorBox.Header = lang.SceneCommand;
        CommandEditorBox.PlaceholderText = lang.SceneCommandHint;
        IdBox.Header = lang.SceneId;
        IconBox.Header = lang.SceneIcon;

        // The tree's own chrome. Named here rather than in XAML for the reason the
        // project's accessibility rule gives: UIA does not fold a child TextBlock's
        // text into the parent control's name, so "it has a visible caption" is
        // not the same as "it has a name". Every control an assistive technology
        // can reach gets both a name and a tooltip, in the same pass that sets the
        // visible text, so the three cannot drift.
        LabelBox.Header = lang.SceneCommandCaption;
        AutomationProperties.SetName(ScenePicker, lang.ScenePickerHeader);
        ToolTipService.SetToolTip(ScenePicker, lang.ScenePickerHeader);

        AutomationProperties.SetName(MoveUpButton, lang.SceneMoveUp);
        ToolTipService.SetToolTip(MoveUpButton, lang.SceneMoveUp);

        AutomationProperties.SetName(MoveDownButton, lang.SceneMoveDown);
        ToolTipService.SetToolTip(MoveDownButton, lang.SceneMoveDown);

        AutomationProperties.SetName(AddSubmenuButton, lang.SceneNewSubmenu);
        ToolTipService.SetToolTip(AddSubmenuButton, lang.SceneNewSubmenu);

        AutomationProperties.SetName(AddSeparatorButton, lang.SceneAddSeparator);
        ToolTipService.SetToolTip(AddSeparatorButton, lang.SceneAddSeparator);

        AutomationProperties.SetName(DeleteSceneItemButton, lang.SceneRemoveItem);
        ToolTipService.SetToolTip(DeleteSceneItemButton, lang.SceneRemoveItem);
    }

    private static void ApplyTooltip(DependencyObject control, string text)
    {
        ToolTipService.SetToolTip(control, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, text);
    }

    // ---------------------------------------------------------------- header

    private void UpdateSceneHeader()
    {
        if (_scene is not { } scene)
        {
            return;
        }

        var lang = AppContext.AppLang;
        SceneTitleText.Text = string.Format(lang.SceneEditingTitle, SceneKindLabel(scene));

        SceneStatusText.Text = SceneMenuStore.Instance.HasUserOverride(scene)
            ? lang.SceneStatusCustomized
            : lang.SceneStatusDefault;
    }

    /// <summary>
    /// "Restore this scene's defaults" is only meaningful once this scene has an
    /// override, and only while nothing is unsaved — restoring silently would
    /// throw away the edits the warning is there to protect.
    /// </summary>
    private void UpdateDefaultRestoreState()
    {
        if (_scene is not { } scene)
        {
            return;
        }

        RestoreDefaultButton.IsEnabled =
            !_dirty && SceneMenuStore.Instance.HasUserOverride(scene);
    }

    private void SetDirty(bool dirty)
    {
        _dirty = dirty;

        // SetDirty is called from handlers that can fire before the page has
        // finished loading (a picker selection during navigation, for one), so
        // the chrome is touched only once it exists.
        if (SceneStatusText is null)
        {
            return;
        }

        UpdateDefaultRestoreState();

        if (_dirty && _scene is { })
        {
            SceneStatusText.Text = AppContext.AppLang.SceneStatusUnsaved;
        }
        else
        {
            UpdateSceneHeader();
        }
    }

    // ------------------------------------------------------------- switching

    private async void ScenePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ScenePicker.SelectedItem is not ScenePickerItem choice || _scene == choice.Scene)
        {
            return;
        }

        if (!await ConfirmDiscardAsync(AppContext.AppLang.SceneDiscardSwitch))
        {
            // Put the picker back where it was without re-entering this handler.
            _suppressScenePicker = true;
            ScenePicker.SelectedItem = SceneChoices.FirstOrDefault(item => item.Scene == _scene);
            _suppressScenePicker = false;
            return;
        }

        if (_suppressScenePicker)
        {
            return;
        }

        await LoadSceneAsync(choice.Scene);
    }

    private bool _suppressScenePicker;

    /// <summary>
    /// Asks before throwing away unsaved edits. Returns true when it is safe to
    /// proceed — either there was nothing to lose, or the user said so.
    /// </summary>
    private async Task<bool> ConfirmDiscardAsync(string question)
    {
        if (!_dirty)
        {
            return true;
        }

        var dialog = new ContentDialog
        {
            Title = AppContext.AppLang.SceneUnsavedTitle,
            Content = question,
            PrimaryButtonText = AppContext.AppLang.SceneDiscard,
            CloseButtonText = AppContext.AppLang.Cancel,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // ----------------------------------------------------------------- tree

    private void SceneTree_SelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args) =>
        SelectSceneNode(sender.SelectedNode?.Content as SceneItemNode);

    private void SelectSceneNode(SceneItemNode? node)
    {
        _selectedSceneNode = node;
        _suppressSceneEditor = true;

        if (node is null)
        {
            LabelKeyBox.Text = string.Empty;
            LabelBox.Text = string.Empty;
            ActionBox.Text = string.Empty;
            CommandEditorBox.Text = string.Empty;
            IdBox.Text = string.Empty;
            IconBox.Text = string.Empty;
            HideToggle.IsOn = false;
            HideToggle.IsEnabled = false;
            DeleteSceneItemButton.IsEnabled = false;
        }
        else
        {
            LabelKeyBox.Text = node.LabelKey;
            LabelBox.Text = node.Label;
            ActionBox.Text = node.Action;
            CommandEditorBox.Text = node.Command;
            IdBox.Text = node.Id;
            IconBox.Text = node.Icon;
            HideToggle.IsOn = node.Hidden;

            // A separator has nothing to hide or delete individually beyond
            // removing it; hiding one would make the menu's spacing depend on
            // invisible state.
            HideToggle.IsEnabled = !node.IsSeparator;
            DeleteSceneItemButton.IsEnabled = true;
        }

        _suppressSceneEditor = false;
        UpdateSceneVisualState();
    }

    private void SceneEditorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressSceneEditor || _selectedSceneNode is not { } node)
        {
            return;
        }

        node.LabelKey = LabelKeyBox.Text.Trim();
        node.Label = LabelBox.Text;
        node.Action = ActionBox.Text.Trim();
        node.Command = CommandEditorBox.Text;
        node.Id = IdBox.Text.Trim();
        node.Icon = IconBox.Text.Trim();

        node.DisplayText = SceneCaption(node.LabelKey, node.Label, node.ComponentId, node.Dynamic);

        SetDirty(true);
    }

    private void HideToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressSceneEditor || _selectedSceneNode is not { } node)
        {
            return;
        }

        node.Hidden = HideToggle.IsOn;
        if (!node.Hidden)
        {
            node.DisplayText = SceneCaption(node.LabelKey, node.Label, node.ComponentId, node.Dynamic);
        }

        SetDirty(true);
    }

    /// <summary>
    /// The labelKey picker: an editable ComboBox over every AppLang property, so
    /// the common case is choosing a caption rather than typing a property name
    /// and hoping it exists. The text box beside it stays authoritative — the
    /// picker writes into it — which is what lets a user paste a key that the
    /// list does not show.
    /// </summary>
    private void LabelKeyPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSceneEditor || LabelKeyPicker.SelectedItem is not string key)
        {
            return;
        }

        LabelKeyBox.Text = key;

        if (_selectedSceneNode is { } node)
        {
            node.LabelKey = key;
            node.DisplayText = SceneCaption(node.LabelKey, node.Label, node.ComponentId, node.Dynamic);
            SetDirty(true);
        }
    }

    /// <summary>Fills the labelKey picker once, when the page enters scene mode.</summary>
    private void FillLabelKeyPicker()
    {
        LabelKeyPicker.ItemsSource = SceneLabelResolver.KnownKeys();
    }

    private void UpdateSceneVisualState()
    {
        var kind = _selectedSceneNode;

        if (kind is null)
        {
            VisualStateManager.GoToState(this, "SceneEditorNone", true);
        }
        else if (kind.IsSeparator)
        {
            VisualStateManager.GoToState(this, "SceneEditorSeparator", true);
        }
        else if (kind.IsSubmenu)
        {
            VisualStateManager.GoToState(this, "SceneEditorSubmenu", true);
        }
        else if (kind.IsComponentSwitch)
        {
            VisualStateManager.GoToState(this, "SceneEditorSwitch", true);
        }
        else if (!string.IsNullOrEmpty(kind.Dynamic))
        {
            VisualStateManager.GoToState(this, "SceneEditorDynamic", true);
        }
        else
        {
            VisualStateManager.GoToState(this, "SceneEditorCommand", true);
        }
    }

    // ------------------------------------------------------------- commands

    /// <summary>
    /// "Add feature": the picker of things the four scenes can run.
    ///
    /// <para>R03 asks for a chooser over the feature list rather than a blank
    /// text box, and R04 says not to lose the advanced path. So: the dialog
    /// lists every action the app's four scenes can run, grouped by scene, with
    /// the caption each one already has; a second tab lists installed components
    /// and shaders as live switches; and "Add command" beside it stays for
    /// anything the list does not cover.</para>
    /// </summary>
    private async void AddFeatureButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = AppContext.AppLang.SceneAddFeature,
            CloseButtonText = AppContext.AppLang.Cancel,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 420,
            MinWidth = 420,
        };

        // Action entries, in a fixed order so the list does not move around.
        var entries = SceneFeatureCatalog.All;
        foreach (var entry in entries)
        {
            list.Items.Add(new ListViewItem
            {
                Content = entry.Caption,
                Tag = entry,
            });
        }

        var (components, componentError) = await new SceneComponentSwitches().TryGetInstalledAsync();
        if (componentError is { } reason)
        {
            // A read failure and "nothing installed" would otherwise look
            // identical here, and the difference matters: the first means the
            // list is incomplete and the user should be told, the second is a
            // true answer.
            list.Items.Add(new ListViewHeaderItem
            {
                Content = AppContext.AppLang.SceneInstalledComponents,
            });
            list.Items.Add(new ListViewItem
            {
                Content = reason,
                IsEnabled = false,
            });
        }
        else if (components.Count > 0)
        {
            list.Items.Add(new ListViewHeaderItem
            {
                Content = AppContext.AppLang.SceneInstalledComponents,
            });
            foreach (var component in components)
            {
                var item = new ListViewItem
                {
                    Content = component.Name,
                    Tag = component,
                };
                if (!component.CanToggle)
                {
                    // Offered but unusable: adding it would put a dead switch in
                    // the menu, and the reason is what tells the user how to fix
                    // it.
                    item.IsEnabled = false;
                    ToolTipService.SetToolTip(item, component.UnavailableReason);
                }
                list.Items.Add(item);
            }
        }

        var hint = new TextBlock
        {
            Text = AppContext.AppLang.SceneAddFeatureHint,
            TextWrapping = TextWrapping.Wrap,
        };

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(list);
        panel.Children.Add(hint);
        dialog.Content = panel;

        dialog.PrimaryButtonText = AppContext.AppLang.Add;
        dialog.IsPrimaryButtonEnabled = false;
        list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is ListViewItem;

        if (await dialog.ShowAsync() != ContentDialogResult.Primary
            || list.SelectedItem is not ListViewItem { Tag: { } chosen })
        {
            return;
        }

        var node = chosen switch
        {
            SceneFeatureCatalog.Entry feature => NewActionNode(feature),
            SceneComponentState component => NewSwitchNode(component),
            _ => null,
        };

        if (node is not null)
        {
            InsertNode(node);
        }

        _ = entries;
    }

    private SceneItemNode NewActionNode(SceneFeatureCatalog.Entry feature)
    {
        // Two catalog rows place a live block rather than run something. They
        // have no action and no command, so they become a Dynamic row instead of
        // a Command row that would look like it does nothing.
        if (SceneFeatureCatalog.IsDynamicBlock(feature.Id))
        {
            return new SceneItemNode
            {
                Id = feature.Id,
                Dynamic = feature.Id,
                DisplayText = feature.Caption,
            };
        }

        return new SceneItemNode
        {
            Id = feature.Id,
            LabelKey = feature.LabelKey,
            Action = feature.Action ?? string.Empty,
            Command = feature.MpvCommand ?? string.Empty,
            DisplayText = feature.Caption,
        };
    }

    private static SceneItemNode NewSwitchNode(SceneComponentState component) => new()
    {
        Id = "switch-" + component.Id,
        ComponentId = component.Id,
        // The caption follows the component's own name, which is what the
        // catalog calls it in the settings window too.
        Label = component.Name,
        DisplayText = component.Name,
    };

    /// <summary>"Add command": the advanced path, kept from the old editor.</summary>
    private async void AddCommandButton_Click(object sender, RoutedEventArgs e)
    {
        var caption = new TextBox
        {
            Header = AppContext.AppLang.SceneCommandCaption,
            PlaceholderText = AppContext.AppLang.SceneLabelKeyHint,
            Text = AppContext.AppLang.SceneCustomCommand,
        };
        var command = new TextBox
        {
            Header = AppContext.AppLang.SceneCommand,
            PlaceholderText = AppContext.AppLang.SceneCommandHint,
            AcceptsReturn = false,
        };

        var panel = new StackPanel { Spacing = 8, MinWidth = 380 };
        panel.Children.Add(caption);
        panel.Children.Add(command);

        var dialog = new ContentDialog
        {
            Title = AppContext.AppLang.SceneAddCommand,
            Content = panel,
            PrimaryButtonText = AppContext.AppLang.Ok,
            CloseButtonText = AppContext.AppLang.Cancel,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary
            || string.IsNullOrWhiteSpace(command.Text))
        {
            return;
        }

        InsertNode(new SceneItemNode
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Label = string.IsNullOrWhiteSpace(caption.Text)
                ? AppContext.AppLang.SceneCustomCommand
                : caption.Text,
            Command = command.Text.Trim(),
            DisplayText = string.IsNullOrWhiteSpace(caption.Text)
                ? AppContext.AppLang.SceneCustomCommand
                : caption.Text,
        });
    }

    /// <summary>
    /// Adds a row at the end of the tree — or inside the selected submenu, which
    /// is what a user who just selected a submenu means by "add here".
    /// </summary>
    private void InsertNode(SceneItemNode node)
    {
        if (_selectedSceneNode is { IsSubmenu: true } parent)
        {
            node.Parent = parent;
            parent.Children.Add(node);
            ExpandSceneRow(parent);
        }
        else
        {
            node.Parent = null;
            SceneNodes.Add(node);
        }

        SetDirty(true);
        SelectSceneNode(node);
        SceneTree.SelectedItem = node;
    }

    private void AddSeparatorButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSceneNode is { IsSubmenu: true } parent)
        {
            var separator = new SceneItemNode
            {
                Id = "sep-" + Guid.NewGuid().ToString("N")[..8],
                IsSeparator = true,
                Parent = parent,
                DisplayText = "―――",
            };
            parent.Children.Add(separator);
        }
        else
        {
            SceneNodes.Add(new SceneItemNode
            {
                Id = "sep-" + Guid.NewGuid().ToString("N")[..8],
                IsSeparator = true,
                DisplayText = "―――",
            });
        }

        SetDirty(true);
    }

    private void AddSubmenuButton_Click(object sender, RoutedEventArgs e)
    {
        var submenu = new SceneItemNode
        {
            Id = "group-" + Guid.NewGuid().ToString("N")[..8],
            Label = AppContext.AppLang.SceneNewSubmenu,
            IsSubmenu = true,
            DisplayText = AppContext.AppLang.SceneNewSubmenu,
        };

        if (_selectedSceneNode is { IsSubmenu: true } parent)
        {
            submenu.Parent = parent;
            parent.Children.Add(submenu);
        }
        else
        {
            SceneNodes.Add(submenu);
        }

        SetDirty(true);
        SelectSceneNode(submenu);
        SceneTree.SelectedItem = submenu;
    }

    private void DeleteSceneItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSceneNode is not { } node)
        {
            return;
        }

        var siblings = node.Parent?.Children ?? SceneNodes;
        siblings.Remove(node);
        node.Parent = null;

        SetDirty(true);
        SelectSceneNode(null);
    }

    private void MoveSceneItemUp_Click(object sender, RoutedEventArgs e) => MoveSceneItem(-1);

    private void MoveSceneItemDown_Click(object sender, RoutedEventArgs e) => MoveSceneItem(1);

    /// <summary>
    /// Moves the selected row one place among its siblings.
    ///
    /// <para>Buttons rather than drag-to-reorder only: drag works for the mouse
    /// and not for the keyboard or a screen reader, and "support ordering" is a
    /// requirement rather than a gesture. The drag handlers are also wired (see
    /// the other partial), because dragging is what a mouse user will try
    /// first.</para>
    /// </summary>
    private void MoveSceneItem(int delta)
    {
        if (_selectedSceneNode is not { } node)
        {
            return;
        }

        var siblings = node.Parent?.Children ?? SceneNodes;
        var index = siblings.IndexOf(node);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= siblings.Count)
        {
            return;
        }

        siblings.RemoveAt(index);
        siblings.Insert(target, node);
        SetDirty(true);
        SceneTree.SelectedItem = node;
    }

    private void ExpandSceneRow(SceneItemNode item)
    {
        if (SceneTree.ContainerFromItem(item) is UIElement container
            && SceneTree.NodeFromContainer(container) is { } node)
        {
            node.IsExpanded = true;
        }
    }

    // ----------------------------------------------------------------- drag

    private SceneItemNode? _draggedSceneNode;

    private void SceneTree_DragItemsStarting(TreeView sender, TreeViewDragItemsStartingEventArgs args)
    {
        _draggedSceneNode = args.Items.FirstOrDefault() as SceneItemNode;
    }

    private void SceneTree_DragOver(object sender, DragEventArgs e) =>
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;

    private void SceneTree_Drop(object sender, DragEventArgs e)
    {
        if (_draggedSceneNode is not { } dragged
            || e.OriginalSource is not FrameworkElement { DataContext: SceneItemNode target }
            || ReferenceEquals(dragged, target)
            || IsSceneDescendant(target, dragged))
        {
            return;
        }

        if (ReferenceEquals(dragged.Parent, target.Parent))
        {
            var siblings = dragged.Parent?.Children ?? SceneNodes;
            var targetIndex = siblings.IndexOf(target);
            siblings.Remove(dragged);
            siblings.Insert(targetIndex > siblings.Count ? siblings.Count : targetIndex, dragged);
        }
        else
        {
            RemoveSceneNode(dragged);
            dragged.Parent = target;
            target.Children.Add(dragged);
            target.IsSubmenu = true;
            ExpandSceneRow(target);
        }

        SetDirty(true);
        SelectSceneNode(dragged);
        _draggedSceneNode = null;
    }

    private void RemoveSceneNode(SceneItemNode node)
    {
        var siblings = node.Parent?.Children ?? SceneNodes;
        siblings.Remove(node);
        node.Parent = null;
    }

    private static bool IsSceneDescendant(SceneItemNode node, SceneItemNode ancestor)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    // ----------------------------------------------------------------- save

    private async void SceneSaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_scene is not { } scene)
        {
            return;
        }

        SceneSaveButton.IsEnabled = false;
        try
        {
            var items = new List<SceneMenuItem>(SceneNodes.Count);
            foreach (var node in SceneNodes)
            {
                items.Add(node.ToModel());
            }

            await SceneMenuStore.Instance.SaveAsync(scene, items);

            SetDirty(false);
            UpdateSceneHeader();
            UpdateDefaultRestoreState();
            ShowMessage(string.Format(AppContext.AppLang.SceneSavedFormat, SceneKindLabel(scene)));
        }
        catch (Exception ex)
        {
            // A save that did not happen must say so. The store refuses rather
            // than overwriting a file it could not parse, and that refusal is
            // the message the user needs.
            _logger.Error(ex, "scene menu save failed, scene={0}", SceneKindNames.ToWire(scene));
            ShowMessage(string.Format(AppContext.AppLang.SceneSaveFailedFormat, ex.Message));
        }
        finally
        {
            SceneSaveButton.IsEnabled = true;
        }
    }

    private async void SceneReloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_scene is not { } scene)
        {
            return;
        }

        if (!await ConfirmDiscardAsync(AppContext.AppLang.SceneDiscardReload))
        {
            return;
        }

        await LoadSceneAsync(scene);
    }

    /// <summary>
    /// Drops this scene's override so it falls back to the bundled default —
    /// only this scene. The other three keep whatever the user had, which is
    /// what "restore this scene's defaults" has to mean for the four scenes to
    /// be independent.
    /// </summary>
    private async void RestoreDefaultButton_Click(object sender, RoutedEventArgs e)
    {
        if (_scene is not { } scene)
        {
            return;
        }

        var confirm = new ContentDialog
        {
            Title = AppContext.AppLang.SceneRestoreDefault,
            Content = string.Format(AppContext.AppLang.SceneRestoreConfirm, SceneKindLabel(scene)),
            PrimaryButtonText = AppContext.AppLang.SceneRestoreDefault,
            CloseButtonText = AppContext.AppLang.Cancel,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        if (await confirm.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        RestoreDefaultButton.IsEnabled = false;
        try
        {
            if (!await SceneMenuStore.Instance.ResetSceneAsync(scene))
            {
                ShowMessage(AppContext.AppLang.SceneRestoreFailed);
                return;
            }

            await LoadSceneAsync(scene);
            ShowMessage(string.Format(AppContext.AppLang.SceneRestoredFormat, SceneKindLabel(scene)));
        }
        finally
        {
            UpdateDefaultRestoreState();
        }
    }
}
