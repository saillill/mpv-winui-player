using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Infrastructure.Common.View;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// The menu editor window: one shell, three modes.
///
/// <para><b>Conf modes</b> — <c>menu.conf</c> and <c>mpvw-menu.conf</c> — take a
/// file path, as they always have. <b>Scene mode</b> takes a
/// <see cref="SceneKind"/> and edits the four per-scene right-click menus
/// through the same page: one window, a picker at the top, and the tree below
/// it. Sharing the window is what keeps the two editors from looking like two
/// products; sharing the *page* is what lets the scene mode reuse the tree,
/// drag-reorder and command box instead of reimplementing them.</para>
/// </summary>
public sealed partial class MenuEditorWindow : BaseWindow
{
    private readonly MenuEditorParam _param;

    public MenuEditorParam Param => _param;

    /// <summary>The conf editor's construction: a file and a menu type.</summary>
    public MenuEditorWindow(string filePath, MenuType type)
        : this(new MenuEditorParam(filePath, type))
    {
    }

    /// <summary>The scene editor's construction, and the one above's target.</summary>
    public MenuEditorWindow(MenuEditorParam param)
    {
        InitializeComponent();

        _param = param;

        AppWindow.Title = "Menu Editor";
        AppWindow.SetIcon("App.ico");
        AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;

        SetupStyle();
    }

    private void PageFrame_Loaded(object sender, RoutedEventArgs e)
    {
        if (_param.Scene is { } scene)
        {
            TitleText.Text = string.Format(AppContext.AppLang.SceneEditingTitle, SceneKindTitle(scene));
            // The scene file is one document shared by four scenes; naming the
            // store's user path is what tells a user where the edit lands.
            SubTitleText.Text = SceneMenuStore.Instance.UserPath;
        }
        else
        {
            TitleText.Text = _param.Type == MenuType.ContextMenu ? "Mpv Context Menu" : "Menu Bar";
            SubTitleText.Text = _param.FilePath;
        }

        ToolTipService.SetToolTip(SubTitleText, SubTitleText.Text);

        PageFrame.Navigate(typeof(MenuEditorPage), _param);
    }

    private static string SceneKindTitle(SceneKind scene) => scene switch
    {
        SceneKind.PlayerView => AppContext.AppLang.ScenePlayerView,
        SceneKind.LibraryCard => AppContext.AppLang.SceneLibraryCard,
        SceneKind.MusicPage => AppContext.AppLang.SceneMusicPage,
        SceneKind.Queue => AppContext.AppLang.SceneQueue,
        _ => SceneKindNames.ToWire(scene),
    };
}
