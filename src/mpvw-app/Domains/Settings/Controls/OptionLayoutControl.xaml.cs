using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Playback;
using mpv_winui.Infrastructure.Common.View;
using System;

namespace mpv_winui.Domains.Settings.Controls;

public sealed partial class OptionLayoutControl : OptionControlBase
{
    public OptionLayoutControl() => InitializeComponent();

    protected override void OnSettingChanged(Option? oldValue, Option? newValue)
    {
        if (newValue is not null) RefreshRows();
    }

    private void RefreshRows()
    {
        var lang = AppContext.AppLang;
        var profiles = ControlBarProfileStore.Load();
        StyleCards.Items.Clear();
        foreach (var mode in Enum.GetValues<BarMode>())
        {
            var title = mode switch
            {
                BarMode.Music => lang.BarMusic,
                BarMode.Fullscreen => lang.ControlBarIconFullScreen,
                _ => lang.BarVideo,
            };
            var summary = mode == BarMode.Fullscreen && profiles.Fullscreen is null ? lang.BarFollow
                : profiles.For(mode).Layout == "modernx" ? lang.OptionValueControlBarModernX : lang.OptionValueControlBarClassic;
            var row = new Grid { ColumnSpacing = 12, MinHeight = 44 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
            var state = new TextBlock
            {
                Text = summary, Foreground = ThemeResource.Brush(this, "TextFillColorSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(state, 1);
            row.Children.Add(state);
            var edit = new Button { Content = lang.SettingsControlBarCustomize, MinWidth = 108 };
            AutomationProperties.SetName(edit, $"{lang.SettingsControlBarCustomize} {title}");
            AutomationProperties.SetAutomationId(edit, $"EditBar{mode}");
            edit.Click += async (_, _) =>
            {
                try
                {
                    var original = ControlBarProfileStore.Load(forEdit: true);
                    var editor = new ControlBarCanvasControl();
                    editor.Open(original, mode);
                    var dialog = new ContentDialog
                    {
                        XamlRoot = XamlRoot, RequestedTheme = ActualTheme,
                        Title = title + " · " + lang.SettingsControlBarLayout,
                        Content = editor, PrimaryButtonText = lang.Apply, CloseButtonText = lang.Cancel,
                    };
                    dialog.Resources["ContentDialogMaxWidth"] = 660d;
                    dialog.PrimaryButtonClick += (_, args) =>
                    {
                        try
                        {
                            ControlBarProfileStore.Commit(original, editor.Result);
                        }
                        catch (Exception ex)
                        {
                            AppContext.AppLogger.Error(ex, "Cannot save control bar profile");
                            args.Cancel = true;
                            editor.ShowError();
                        }
                    };
                    if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                    {
                        RefreshRows();
                        if (StyleCards.Items[(int)mode] is Grid updated && updated.Children[2] is Button button)
                            button.Focus(FocusState.Programmatic);
                    }
                }
                catch (Exception ex)
                {
                    AppContext.AppLogger.Error(ex, "Cannot open control bar editor");
                    state.Text = lang.BarError;
                    state.TextWrapping = TextWrapping.Wrap;
                }
            };
            Grid.SetColumn(edit, 2);
            row.Children.Add(edit);
            StyleCards.Items.Add(row);
        }
    }
}
