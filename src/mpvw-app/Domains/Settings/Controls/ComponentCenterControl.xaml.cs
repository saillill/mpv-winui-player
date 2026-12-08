using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings.Controls;

public sealed partial class ComponentCenterControl : OptionControlBase
{
    private readonly ComponentRuntime _runtime = AppContext.Components;
    private readonly Dictionary<string, (TextBlock Status, ProgressBar Progress, Button Cancel)> _progress = new();
    private readonly Dictionary<string, SettingsExpander> _expanders = new();
    private readonly Dictionary<string, string> _draftMirrors = new();
    private bool _connected;
    private bool _refreshing;
    private bool _refreshAgain;

    public ComponentCenterControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_connected) return;
        _connected = true;
        _runtime.Changed += OnChanged;
        _runtime.ProgressChanged += OnProgress;
        AppContext.LanguageChanged += OnChanged;
        var lang = AppContext.AppLang;
        Intro.Text = lang.ComponentsCatalogHelp;
        TasksHint.Text = lang.ComponentsTasksContinue;
        ChainHint.Text = lang.ComponentsChainHelp;
        NameButton(RefreshCatalogButton, lang.ComponentsRefreshCatalog);
        NameButton(CheckButton, lang.ComponentsCheck);
        await RunAsync(RefreshAsync);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _connected = false;
        _runtime.Changed -= OnChanged;
        _runtime.ProgressChanged -= OnProgress;
        AppContext.LanguageChanged -= OnChanged;
    }

    private void OnChanged() => DispatcherQueue.TryEnqueue(async () =>
    {
        if (_connected)
        {
            foreach (var item in _progress) UpdateProgress(item.Key, item.Value.Status, item.Value.Progress);
            await RunAsync(RefreshAsync);
        }
    });

    private void OnProgress(ComponentProgress progress) => DispatcherQueue.TryEnqueue(() =>
    {
        if (_connected && _progress.TryGetValue(progress.ComponentId, out var controls))
            UpdateProgress(progress.ComponentId, controls.Status, controls.Progress);
    });

    private async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            Feedback.Message = ex.Message;
            Feedback.IsOpen = true;
            AppContext.AppLogger.Warn(ex, "Component center operation failed");
        }
    }

    private async Task RefreshAsync()
    {
        if (_refreshing) { _refreshAgain = true; return; }
        _refreshing = true;
        try
        {
            do
            {
                _refreshAgain = false;
                var rows = await _runtime.GetRowsAsync();
                if (!_connected) return;
                var expanded = _expanders.Where(item => item.Value.IsExpanded).Select(item => item.Key).ToHashSet();
                Cards.Children.Clear();
                _progress.Clear();
                _expanders.Clear();
                CatalogVersion.Text = AppContext.AppLang.ComponentsLatest + ": " + _runtime.Manager.Catalog.Revision;
                foreach (var row in rows) AddCard(row, expanded.Contains(row.Definition.Id));
            } while (_refreshAgain);
        }
        finally { _refreshing = false; }
    }

    private void AddCard(ComponentRow row, bool expanded)
    {
        var lang = AppContext.AppLang;
        var definition = row.Definition;
        var installed = row.Inspection.Status == ComponentInstallStatus.Installed;
        var installedDefinition = row.Inspection.Installation?.Definition ?? definition;
        var shader = ComponentAdapters.IsShader(installedDefinition);
        var job = _runtime.Job(definition.Id);
        var reason = _runtime.UnavailableReason(installedDefinition);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 240 };
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(progress, definition.Name);
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        headerActions.Children.Add(status);
        var cancel = Button(lang.Cancel, definition.Name, () => { _runtime.Cancel(definition.Id); return Task.CompletedTask; });
        cancel.Visibility = job.Running ? Visibility.Visible : Visibility.Collapsed;
        headerActions.Children.Add(cancel);
        var expander = new SettingsExpander
        {
            Header = definition.Name,
            Description = definition.Adapter switch
            {
                "anime4k" => lang.ComponentsAnime4K,
                "fsrcnnx" => lang.ComponentsFsrcnnx,
                _ => definition.Description
            },
            Content = headerActions,
            IsExpanded = expanded,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        expander.Resources["SettingsCardMinHeight"] = 64d;
        AutomationProperties.SetAutomationId(expander, "Component_" + definition.Id);
        _expanders[definition.Id] = expander;
        _progress[definition.Id] = (status, progress, cancel);
        UpdateProgress(definition.Id, status, progress, row);

        var body = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        var actualVersion = row.Inspection.Installation?.Definition.Version ?? "—";
        body.Children.Add(Text(lang.ComponentsVersion + ": " + actualVersion + "  ·  "
            + lang.ComponentsLatest + ": " + (row.InCatalog ? definition.Version : "—")
            + "  ·  " + lang.ComponentsSize + ": " + FormatBytes(definition.Payloads.Sum(item => item.Size))
            + "  ·  " + definition.License));
        body.Children.Add(Text(definition.Compatibility));
        if (Uri.TryCreate(installedDefinition.OfficialUrl, UriKind.Absolute, out var official) && official.Scheme == "https")
        {
            var link = new HyperlinkButton { Content = lang.ComponentsOfficial, NavigateUri = official,
                HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(link, definition.Name + " · " + lang.ComponentsOfficial);
            body.Children.Add(link);
        }
        if (reason is not null) body.Children.Add(Text(reason));
        if (row.Inspection.Status == ComponentInstallStatus.Damaged) body.Children.Add(Text(lang.ComponentsDamaged));
        if (!string.IsNullOrWhiteSpace(job.Message)) body.Children.Add(Text(job.Message));
        body.Children.Add(progress);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (row.InCatalog && ComponentAdapters.SupportsInstallation(definition) && !job.Running)
        {
            var label = installed && actualVersion != definition.Version ? lang.ComponentsUpdate
                : row.Inspection.Status == ComponentInstallStatus.Damaged ? lang.ComponentsRepair
                : installed ? lang.ComponentsRepair : job.NeedsRetry ? lang.ComponentsRetry : lang.ComponentsInstall;
            actions.Children.Add(Button(label, definition.Name, () => _runtime.InstallAsync(definition.Id),
                !ComponentAdapters.RequiresAppApproval(definition) || reason is null));
        }
        if (row.Inspection.Status != ComponentInstallStatus.NotInstalled)
            actions.Children.Add(Button(lang.ComponentsUninstall, definition.Name,
                () => _runtime.UninstallAsync(definition.Id), !job.Running));
        body.Children.Add(actions);

        if (shader)
        {
            var enabled = new ToggleSwitch { Header = lang.ComponentsEnable, IsOn = row.Preference.Enabled,
                IsEnabled = installed && reason is null && !job.Running };
            AutomationProperties.SetName(enabled, definition.Name + " · " + lang.ComponentsEnable);
            AutomationProperties.SetAutomationId(enabled, "ComponentEnable_" + definition.Id);
            enabled.Toggled += async (_, _) => await RunAsync(async () =>
            {
                var selected = enabled.IsOn;
                try { await _runtime.ChangePreferenceAsync(definition.Id, preference => preference.Enabled = selected); }
                finally { await RefreshAsync(); }
            });
            body.Children.Add(enabled);
        }
        var presets = ComponentAdapters.GetPresets(installedDefinition.Adapter);
        if (presets.Count > 0)
        {
            var combo = new ComboBox { Header = lang.ComponentsPreset,
                HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 360,
                IsEnabled = !job.Running, MinWidth = 180 };
            foreach (var preset in presets)
                combo.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Id });
            AutomationProperties.SetName(combo, definition.Name + " · " + lang.ComponentsPreset);
            AutomationProperties.SetAutomationId(combo, "ComponentPreset_" + definition.Id);
            combo.SelectedIndex = string.IsNullOrEmpty(row.Preference.Preset) ? 0
                : presets.ToList().FindIndex(item => item.Id == row.Preference.Preset);
            combo.SelectionChanged += async (_, _) =>
            {
                if (combo.SelectedItem is not ComboBoxItem { Tag: string presetId }) return;
                await RunAsync(async () =>
                {
                    await _runtime.ChangePreferenceAsync(definition.Id, preference => preference.Preset = presetId);
                });
            };
            body.Children.Add(combo);
        }
        if (shader)
        {
            var order = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            order.Children.Add(Button(lang.PanelMoveUp, definition.Name, () => _runtime.MoveAsync(definition.Id, -1), !job.Running));
            order.Children.Add(Button(lang.PanelMoveDown, definition.Name, () => _runtime.MoveAsync(definition.Id, 1), !job.Running));
            body.Children.Add(order);
        }
        var mirror = new TextBox { Header = lang.ComponentsMirror,
            Text = _draftMirrors.GetValueOrDefault(definition.Id) ?? row.Preference.MirrorUrl,
            IsEnabled = !job.Running, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(mirror, definition.Name + " · " + lang.ComponentsMirror);
        ToolTipService.SetToolTip(mirror, lang.ComponentsMirrorHelp);
        mirror.TextChanged += (_, _) => _draftMirrors[definition.Id] = mirror.Text;
        body.Children.Add(mirror);
        body.Children.Add(Text(lang.ComponentsMirrorHelp));
        body.Children.Add(Button(lang.ComponentsSaveSource, definition.Name, async () =>
        {
            await _runtime.SaveSourceAsync(definition.Id, mirror.Text);
            _draftMirrors.Remove(definition.Id);
        }, !job.Running));
        expander.Items.Add(new SettingsCard { Content = body, ContentAlignment = ContentAlignment.Vertical,
            HorizontalContentAlignment = HorizontalAlignment.Stretch });
        Cards.Children.Add(expander);
    }

    private void UpdateProgress(string id, TextBlock status, ProgressBar progress, ComponentRow? row = null)
    {
        var lang = AppContext.AppLang;
        var job = _runtime.Job(id);
        if (_progress.TryGetValue(id, out var controls))
            controls.Cancel.Visibility = job.Running ? Visibility.Visible : Visibility.Collapsed;
        if (job.Running)
        {
            var value = job.Progress;
            var label = value?.Stage switch
            {
                "Downloading" => lang.ComponentsDownloading,
                "Verifying" => lang.ComponentsVerifying,
                _ => lang.ComponentsInstalling
            };
            var percent = value is { TotalBytes: > 0 } ? 100d * value.ReceivedBytes / value.TotalBytes : 0;
            status.Text = label + (percent > 0 ? " " + Math.Min(100, percent).ToString("0") + "%" : "");
            progress.Visibility = Visibility.Visible;
            progress.IsIndeterminate = value is not { TotalBytes: > 0 };
            progress.Value = Math.Clamp(percent, 0, 100);
        }
        else if (row is not null)
        {
            status.Text = row.Inspection.Status switch
            {
                ComponentInstallStatus.Damaged => lang.ComponentsDamaged,
                ComponentInstallStatus.NotInstalled => lang.ComponentsNotInstalled,
                _ when ComponentAdapters.RequiresAppApproval(row.Definition) => lang.ComponentsInstalled,
                _ => _runtime.IsActive(id) ? lang.ComponentsActive : lang.ComponentsInstalled + " · " + lang.ComponentsInactive
            };
            progress.Visibility = Visibility.Collapsed;
        }
    }

    private Button Button(string text, string component, Func<Task> action, bool enabled = true)
    {
        var button = new Button { IsEnabled = enabled };
        NameButton(button, text);
        AutomationProperties.SetName(button, component + " · " + text);
        button.Click += async (_, _) => await RunAsync(async () =>
        {
            button.IsEnabled = false;
            try { await action(); }
            finally { if (_connected) await RefreshAsync(); }
        });
        return button;
    }

    private static void NameButton(Button button, string text)
    {
        button.Content = text;
        AutomationProperties.SetName(button, text);
        ToolTipService.SetToolTip(button, text);
    }

    private static TextBlock Text(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.Normal,
    };
    private static string FormatBytes(long bytes) => bytes >= 1048576 ? (bytes / 1048576d).ToString("0.0") + " MiB"
        : (bytes / 1024d).ToString("0.0") + " KiB";

    private async void RefreshCatalog_Click(object sender, RoutedEventArgs e)
    {
        RefreshCatalogButton.IsEnabled = false;
        await RunAsync(async () => { await _runtime.RefreshCatalogAsync(); await RefreshAsync(); });
        RefreshCatalogButton.IsEnabled = true;
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        await _runtime.ApplySavedAsync();
        await RefreshAsync();
    });
}
