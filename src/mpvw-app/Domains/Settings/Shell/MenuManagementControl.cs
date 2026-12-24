using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Menu.MenuEditor;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Domains.Menu.Service;
using mpv_winui.Domains.SettingsModel;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// A11: the advanced home of the menu editors. It lives on the Input page of
/// Shortcuts &amp; actions; the right-click scenes no longer append an editor
/// item unless the user turns that preference on.
/// </summary>
internal static class MenuManagementControl
{
    public static UIElement Build()
    {
        var lang = AppContext.AppLang;
        var panel = new StackPanel { Spacing = 10 };

        var editToggle = new ToggleSwitch
        {
            IsOn = AppContext.AppSetting.ShowSceneMenuEditEntry,
            Header = lang.SceneMenuEditEntryLabel,
            OnContent = string.Empty,
            OffContent = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(editToggle, "MenuManagementShowEditEntry");
        AutomationProperties.SetName(editToggle, lang.SceneMenuEditEntryLabel);
        AutomationProperties.SetHelpText(editToggle, lang.SceneMenuEditEntryHelp);
        ToolTipService.SetToolTip(editToggle, lang.SceneMenuEditEntryHelp);
        editToggle.Toggled += (sender, _) =>
        {
            if (sender is not ToggleSwitch toggle)
            {
                return;
            }
            var value = toggle.IsOn;
            AppContext.AppSetting.ShowSceneMenuEditEntry = value;
            AppContext.AppSetting.Flush();
            AppContext.NotifySettingChanged(nameof(AppSettings.ShowSceneMenuEditEntry), value);
        };
        panel.Children.Add(editToggle);
        panel.Children.Add(new TextBlock
        {
            Text = lang.SceneMenuEditEntryHelp,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.78,
        });

        panel.Children.Add(new TextBlock
        {
            Text = lang.SceneMenuEditorsHelp,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        });

        var buttons = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
        buttons.Children.Add(MakeButton(lang.ScenePlayerView, "MenuManagementEditPlayerView",
            () => OpenSceneMenu(SceneKind.PlayerView)));
        buttons.Children.Add(MakeButton(lang.SceneLibraryCard, "MenuManagementEditLibraryCard",
            () => OpenSceneMenu(SceneKind.LibraryCard)));
        buttons.Children.Add(MakeButton(lang.SceneMusicPage, "MenuManagementEditMusicPage",
            () => OpenSceneMenu(SceneKind.MusicPage)));
        buttons.Children.Add(MakeButton(lang.SceneQueue, "MenuManagementEditQueue",
            () => OpenSceneMenu(SceneKind.Queue)));
        buttons.Children.Add(MakeButton(lang.SceneMenuEditMenuBar, "MenuManagementEditMenuBar", () =>
        {
            if (App.Window is MainWindow window)
            {
                window.OpenMenuEditorWindow(MenuBarService.Instance.FilePath, MenuType.Menubar);
            }
        }));
        panel.Children.Add(buttons);

        return panel;
    }

    private static Button MakeButton(string caption, string automationId, Action click)
    {
        var button = new Button
        {
            Content = caption,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 220,
        };
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, caption);
        button.Click += (_, _) => click();
        return button;
    }

    private static void OpenSceneMenu(SceneKind scene)
    {
        if (App.Window is MainWindow window)
        {
            window.OpenSceneMenuEditorWindow(scene);
        }
    }
}