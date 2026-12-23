using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using mpv_winui.Domains.Menu.Scene;
using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// What the editor window was opened for.
///
/// <para><see cref="Scene"/> is the new mode: one window, four scenes, and a
/// picker at the top to move between them. When it is null the page behaves
/// exactly as it did — a <c>menu.conf</c> or <c>menus.json</c> editor for
/// <paramref name="FilePath"/> — because those two editors are a different file
/// format with a different consumer and folding them in would have meant
/// guessing which scene an mpv-menu entry belonged to.</para>
/// </summary>
/// <param name="FilePath">The conf file, in the legacy modes.</param>
/// <param name="Type">Which legacy editor, in the legacy modes.</param>
/// <param name="Scene">The scene to edit, in scene mode. Overrides the other two.</param>
public sealed record MenuEditorParam(string FilePath, MenuType Type, SceneKind? Scene = null)
{
    public static MenuEditorParam ForScene(SceneKind scene) =>
        new(string.Empty, MenuType.ContextMenu, scene);
}

public sealed partial class MenuEditorPage : Page
{
    private static readonly Logger _logger = LogManager.GetLogger("MenuEditor");

    private string _filePath = string.Empty;
    private MenuType _type = MenuType.Menubar;

    /// <summary>Non-null when this window is editing the per-scene menus.</summary>
    private SceneKind? _scene;

    /// <summary>Set when the tree has unsaved edits; switching scene or closing
    /// asks before discarding them.</summary>
    private bool _dirty;

    public ObservableCollection<MenuTreeItem> Nodes { get; } = [];
    public ObservableCollection<string> BreadcrumbItems { get; } = [];

    // ------------------------------------------------------------ scene mode

    /// <summary>The scene tree, in scene mode.</summary>
    public ObservableCollection<SceneItemNode> SceneNodes { get; } = [];

    /// <summary>The scene picker's items, so it can be filled from code.</summary>
    public ObservableCollection<ScenePickerItem> SceneChoices { get; } = [];

    private SceneItemNode? _selectedSceneNode;
    private bool _suppressSceneEditor;

    private MenuTreeItem? _selected;
    private bool _suppressEditor;

    public MenuEditorPage()
    {
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (e.Parameter is not MenuEditorParam param)
        {
            return;
        }

        if (param.Scene is { } scene)
        {
            _scene = scene;
            EnterSceneMode();
            await LoadSceneAsync(scene);
            return;
        }

        if (string.IsNullOrEmpty(param.FilePath))
        {
            return;
        }

        _filePath = param.FilePath;
        _type = param.Type;
        VisualStateManager.GoToState(this, "ModeLegacy", true);
        await LoadAsync();
    }

    // -------------------------------------------------------- scene loading

    /// <summary>The one place the scene picker is filled and the page switches
    /// to the scene layout.</summary>
    private void EnterSceneMode()
    {
        VisualStateManager.GoToState(this, "ModeScene", true);

        SceneChoices.Clear();
        foreach (var kind in SceneKindNames.All)
        {
            SceneChoices.Add(new ScenePickerItem(kind, SceneKindLabel(kind)));
        }

        ScenePicker.ItemsSource = SceneChoices;
        ScenePicker.SelectedIndex = 0;

        FillLabelKeyPicker();
        ApplySceneModeStrings();
    }

    /// <summary>Caption for a scene in the picker. From AppLang, so the picker
    /// follows the application language like every other label.</summary>
    private static string SceneKindLabel(SceneKind scene)
    {
        var lang = AppContext.AppLang;
        return scene switch
        {
            SceneKind.PlayerView => lang.ScenePlayerView,
            SceneKind.LibraryCard => lang.SceneLibraryCard,
            SceneKind.MusicPage => lang.SceneMusicPage,
            SceneKind.Queue => lang.SceneQueue,
            _ => SceneKindNames.ToWire(scene),
        };
    }

    private async Task LoadSceneAsync(SceneKind scene)
    {
        _scene = scene;

        var items = SceneMenuStore.Instance.Load(scene);
        SceneNodes.Clear();
        foreach (var item in items)
        {
            SceneNodes.Add(SceneItemNode.FromModel(item, null, ResolveCaption(item)));
        }
        LocalizeTree(SceneNodes);

        _selectedSceneNode = null;
        SelectSceneNode(null);
        UpdateSceneHeader();
        UpdateDefaultRestoreState();
        SetDirty(false);
        ShowMessage(string.Format(SceneSummaryFormatLoaded(), SceneNodes.Count));
    }

    /// <summary>
    /// Localizes a freshly built tree. The model has no access to AppLang, so
    /// captions are resolved here, after every model→node conversion.
    /// </summary>
    private void LocalizeTree(IEnumerable<SceneItemNode> nodes)
    {
        foreach (var node in nodes)
        {
            node.DisplayText = node.IsSeparator
                ? "―――"
                : SceneCaption(node.LabelKey, node.Label, node.ComponentId, node.Dynamic);
            LocalizeTree(node.Children);
        }
    }

    private static string ResolveCaption(SceneMenuItem item) =>
        SceneCaption(item.LabelKey, item.Label, item.ComponentId, item.Dynamic);

    /// <summary>
    /// A row's caption: the AppLang string named by <c>labelKey</c>, else the
    /// literal label, else the component's own name, else the block's name.
    /// Every one of those is a real way an entry can name itself; the fallbacks
    /// are ordered by how specific they are.
    /// </summary>
    private static string SceneCaption(
        string? labelKey, string? label, string? componentId, string? dynamic)
    {
        if (!string.IsNullOrWhiteSpace(labelKey) && SceneLabelResolver.Resolve(labelKey) is { } text)
        {
            return text;
        }
        if (!string.IsNullOrWhiteSpace(label))
        {
            return label;
        }
        if (!string.IsNullOrWhiteSpace(componentId))
        {
            return componentId;
        }
        return dynamic switch
        {
            SceneDynamicBlocks.MpvMenu => AppContext.AppLang.SceneBlockMpvMenu,
            SceneDynamicBlocks.DiscMenu => AppContext.AppLang.SceneBlockDiscMenu,
            _ => string.Empty,
        };
    }

    private string SceneSummaryFormatLoaded() => "{0} " + AppContext.AppLang.SceneEntryCount;

    // ------------------------------------------------------ legacy conf mode

    /// <summary>
    /// Selects a node in the conf editor's tree and loads it into the fields.
    ///
    /// <para>Unchanged from before scene mode existed: the conf editor's three
    /// kinds (submenu / command / separator) and its expression-valued
    /// hidden/disabled/checked are a different model, and the two editors share
    /// this page rather than this state.</para>
    /// </summary>
    private void SelectNode(MenuTreeItem? node)
    {
        _selected = node;
        _suppressEditor = true;

        if (node is not null)
        {
            KindMenuItemRadio.IsChecked = node.Kind == MenuTreeItemKind.CmdMenu;
            KindSubmenuRadio.IsChecked = node.Kind == MenuTreeItemKind.Menu;
            KindSeparatorRadio.IsChecked = node.Kind == MenuTreeItemKind.Separator;

            NameBox.Text = node.Name;
            CommandBox.Text = node.Command;
            HiddenBox.Text = node.Hidden ?? string.Empty;
            DisabledBox.Text = node.Disabled ?? string.Empty;
            CheckedBox.Text = node.Checked ?? string.Empty;
        }
        else
        {
            KindSubmenuRadio.IsChecked = true;

            NameBox.Text = string.Empty;
            CommandBox.Text = string.Empty;
            HiddenBox.Text = string.Empty;
            DisabledBox.Text = string.Empty;
            CheckedBox.Text = string.Empty;
        }

        _suppressEditor = false;
        UpdateVisualState();
        UpdateBreadcrumb();
    }

    private void KindRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppressEditor)
        {
            return;
        }

        if (_selected is { } node)
        {
            if (KindSeparatorRadio.IsChecked == true)
            {
                node.Kind = MenuTreeItemKind.Separator;
                node.IsSeparator = true;
            }
            else if (KindSubmenuRadio.IsChecked == true)
            {
                node.Kind = MenuTreeItemKind.Menu;
                node.IsSeparator = false;
            }
            else
            {
                node.Kind = MenuTreeItemKind.CmdMenu;
                node.IsSeparator = false;
            }
        }

        UpdateVisualState();
        UpdateBreadcrumb();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditor || _selected is null)
        {
            return;
        }

        _selected.Name = NameBox.Text;
        UpdateBreadcrumb();
    }

    private void CommandBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditor || _selected is null)
        {
            return;
        }

        _selected.Command = CommandBox.Text;
    }

    private void StateBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditor || _selected is null)
        {
            return;
        }

        _selected.Hidden = HiddenBox.Text;
        _selected.Disabled = DisabledBox.Text;
        _selected.Checked = CheckedBox.Text;
    }

    private void UpdateVisualState()
    {
        var kind = _selected?.Kind ?? MenuTreeItemKind.Menu;

        if (_type == MenuType.Menubar)
        {
            VisualStateManager.GoToState(this, "PreviewMenubar", true);
            if (_selected is null)
            {
                VisualStateManager.GoToState(this, "EditorNone", true);
            }
            else if (kind == MenuTreeItemKind.Separator)
            {
                VisualStateManager.GoToState(this, "EditorSeparator", true);
            }
            else if (kind == MenuTreeItemKind.Menu)
            {
                VisualStateManager.GoToState(this, "EditorSubmenu", true);
            }
            else
            {
                VisualStateManager.GoToState(this, "EditorMenuItemMenubar", true);
            }
        }
        else
        {
            VisualStateManager.GoToState(this, "PreviewMpvMenu", true);
            if (_selected is null)
            {
                VisualStateManager.GoToState(this, "EditorNone", true);
            }
            else if (kind == MenuTreeItemKind.Separator)
            {
                VisualStateManager.GoToState(this, "EditorSeparator", true);
            }
            else if (kind == MenuTreeItemKind.Menu)
            {
                VisualStateManager.GoToState(this, "EditorSubmenu", true);
            }
            else
            {
                VisualStateManager.GoToState(this, "EditorMenuItemMpv", true);
            }
        }
    }

    private void UpdateBreadcrumb()
    {
        BreadcrumbItems.Clear();
        var chain = new List<MenuTreeItem>();
        for (var n = _selected; n is not null; n = n.Parent)
        {
            chain.Insert(0, n);
        }

        foreach (var n in chain)
        {
            BreadcrumbItems.Add(n.DisplayName);
        }
    }

    private void ShowMessage(string message)
    {
        MessageBar.Text = message;
    }
}
