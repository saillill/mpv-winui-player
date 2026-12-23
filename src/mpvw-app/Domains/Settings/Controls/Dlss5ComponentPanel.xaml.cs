using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Settings.Shell;
using System;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// The DLSS 5 entry's body inside the component centre.
///
/// <para>It reads the same two sources as the settings card -- the resolved host
/// folder and the last probe -- and it never starts an enhancement. The
/// buttons are the moved abilities: choose a folder, restore the default, and
/// probe again. A probe is a load check, not a frame, so the status line keeps
/// "loaded" and "verified in playback" separate.</para>
///
/// <para>UI19: this panel no longer draws its own status line or a card. The
/// status lives in the ComponentCard header directly above it (raised through
/// <see cref="StatusChanged"/>); the path, actions, help and the folded
/// diagnostics are the body. The diagnostics block is collapsed by default so
/// the four technical lines do not compete with the status and the actions.</para>
/// </summary>
public sealed partial class Dlss5ComponentPanel : UserControl
{
    private readonly TextBlock _locationText;
    private readonly TextBlock _helpText;
    private readonly SettingsFlowPanel _actionsFlow;
    private readonly Button _chooseFolderButton;
    private readonly Button _useDefaultButton;
    private readonly Button _reprobeButton;
    private readonly ToggleButton _diagnosticsToggle;
    private readonly TextBlock _diagnosticsToggleText;
    private readonly TextBlock _diagnosticsText;
    private bool _connected;
    private bool _busy;

    internal event Action<string>? StatusChanged;

    public Dlss5ComponentPanel()
    {
        InitializeComponent();
        var resources = Application.Current.Resources;

        _locationText = new TextBlock
        {
            Style = (Style)resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        _actionsFlow = new SettingsFlowPanel
        {
            HorizontalSpacing = (double)resources["MpvSpaceS"],
            VerticalSpacing = (double)resources["MpvSpaceS"],
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _chooseFolderButton = CreateButton("Dlss5ChooseFolder", ChooseFolder_Click);
        _useDefaultButton = CreateButton("Dlss5UseDefault", UseDefault_Click);
        _useDefaultButton.Visibility = Visibility.Collapsed;
        _reprobeButton = CreateButton("Dlss5Reprobe", Reprobe_Click);
        _actionsFlow.Children.Add(_chooseFolderButton);
        _actionsFlow.Children.Add(_useDefaultButton);
        _actionsFlow.Children.Add(_reprobeButton);

        _helpText = new TextBlock
        {
            Style = (Style)resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        _diagnosticsToggle = new ToggleButton
        {
            MinWidth = 0,
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _diagnosticsToggleText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _diagnosticsToggle.Content = _diagnosticsToggleText;
        _diagnosticsToggle.Checked += (_, _) => ApplyDiagnosticsVisibility();
        _diagnosticsToggle.Unchecked += (_, _) => ApplyDiagnosticsVisibility();
        _diagnosticsText = new TextBlock
        {
            Style = (Style)resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        RootStack.Children.Add(_locationText);
        RootStack.Children.Add(_actionsFlow);
        RootStack.Children.Add(_helpText);
        RootStack.Children.Add(_diagnosticsToggle);
        RootStack.Children.Add(_diagnosticsText);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private Button CreateButton(string automationId, RoutedEventHandler handler)
    {
        var button = new Button { MinWidth = 0 };
        button.Click += handler;
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_connected)
        {
            return;
        }

        _connected = true;
        Dlss5PreviewHub.Changed += OnHubChanged;
        AppContext.LanguageChanged += OnLanguageChanged;
        ApplyStrings();
        Refresh();
        if (string.IsNullOrWhiteSpace(Dlss5PreviewHub.Probe.Runtime.RequestedPath)
            && !SettingsDlss5Actions.ProbeRunning)
        {
            // The settings page starts this probe when it is built; this covers
            // a visit that reaches the component centre before that task lands,
            // and a session whose first probe failed. It starts the host's
            // loader check only -- no picture is requested.
            _ = SettingsDlss5Actions.ReprobeAsync();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _connected = false;
        Dlss5PreviewHub.Changed -= OnHubChanged;
        AppContext.LanguageChanged -= OnLanguageChanged;
    }

    private void OnHubChanged() => DispatcherQueue.TryEnqueue(Refresh);

    private void OnLanguageChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyStrings();
        Refresh();
    });

    internal void ApplyStrings()
    {
        var lang = AppContext.AppLang;
        NameButton(_chooseFolderButton, lang.ComponentsDlss5ChooseFolder, "Dlss5ChooseFolder");
        NameButton(_useDefaultButton, lang.ComponentsDlss5UseDefault, "Dlss5UseDefault");
        NameButton(_reprobeButton, lang.ComponentsDlss5Reprobe, "Dlss5Reprobe");
        _diagnosticsToggleText.Text = lang.ComponentsDlss5Diagnostics;
        AutomationProperties.SetName(_diagnosticsToggle, lang.ComponentsDlss5Diagnostics);
        ToolTipService.SetToolTip(_diagnosticsToggle, lang.ComponentsDlss5Diagnostics);
        _helpText.Text = lang.ComponentsDlss5ChooseFolderHelp;
    }

    private void Refresh()
    {
        if (!_connected)
        {
            return;
        }

        var state = Dlss5ComponentInspector.Inspect(
            Dlss5PreviewHub.Settings.RuntimeFolder,
            Dlss5PreviewHub.Probe,
            Dlss5PreviewHub.Verification);

        StatusChanged?.Invoke(Dlss5ComponentText.Status(state));
        _locationText.Text = Dlss5ComponentText.Location(state);
        _diagnosticsText.Text = Dlss5ComponentText.Diagnostics(state);
        _helpText.Text = state.IsCustomFolder
            ? string.Join("\n",
                AppContext.AppLang.ComponentsDlss5ChooseFolderHelp,
                AppContext.AppLang.ComponentsDlss5UseDefaultHelp)
            : AppContext.AppLang.ComponentsDlss5ChooseFolderHelp;
        _useDefaultButton.Visibility = state.IsCustomFolder ? Visibility.Visible : Visibility.Collapsed;
        SetBusy(_busy);
    }

    private void ApplyDiagnosticsVisibility()
    {
        _diagnosticsText.Visibility = _diagnosticsToggle.IsChecked == true
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        var running = busy || SettingsDlss5Actions.ProbeRunning;
        _chooseFolderButton.IsEnabled = !running;
        _useDefaultButton.IsEnabled = !running;
        _reprobeButton.IsEnabled = !running;
    }

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            await SettingsDlss5Actions.PickFolderAsync();
        }
        finally
        {
            SetBusy(false);
            Refresh();
        }
    }

    private async void UseDefault_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            await SettingsDlss5Actions.UseDefaultFolderAsync();
        }
        finally
        {
            SetBusy(false);
            Refresh();
        }
    }

    private async void Reprobe_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            await SettingsDlss5Actions.ReprobeAsync();
        }
        finally
        {
            SetBusy(false);
            Refresh();
        }
    }

    private static void NameButton(Button button, string text, string automationId)
    {
        button.Content = text;
        AutomationProperties.SetName(button, text);
        AutomationProperties.SetAutomationId(button, automationId);
        ToolTipService.SetToolTip(button, text);
    }
}
