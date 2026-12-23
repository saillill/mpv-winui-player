using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Components;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.Settings.Shell;
using Kind = mpv_winui.Domains.Settings.ComponentCenterUiModel.ActionKind;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// Management rows share the runtime with playback. Only the selected
/// component creates configuration controls, in a separate detail view.
/// </summary>
public sealed partial class ComponentCenterControl : OptionControlBase
{
    private readonly ComponentRuntime _runtime = AppContext.Components;
    private readonly Dictionary<string, ComponentCard> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _draftMirrors = new();
    private SettingsPage? _ownerPage;
    private readonly HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
    private string? _selectedId;
    private TextBox? _search;
    private Button? _return;
    private TextBlock? _noMatch;
    private TextBlock? _availableCaption;
    private SettingsFlowPanel? _toolbar;
    private ComponentCard? _dlss5Card;
    private Button? _refreshCatalogButton;
    private Button? _checkButton;
    private TextBlock? _catalogGroupCaption;
    private StackPanel? _cardsPanel;
    private StackPanel? _detailHost;
    private Dlss5ComponentPanel? _dlss5Panel;
    private bool _localInstalled;
    private IReadOnlyList<ComponentRow> _rows = [];
    private InfoBar? _feedback;
    private bool _layoutBuilt;
    private bool _pendingDlss5Focus;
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
        if (!_layoutBuilt)
        {
            BuildLayout();
            _layoutBuilt = true;
        }

        if (_connected)
        {
            return;
        }

        _connected = true;
        for (DependencyObject? parent = this; parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is SettingsPage page)
            {
                _ownerPage = page;
                break;
            }
        }
        ApplyPendingFocus();
        _runtime.Changed += OnChanged;
        Dlss5PreviewHub.Changed += OnLocalStatus;
        _runtime.ProgressChanged += OnProgress;
        AppContext.LanguageChanged += OnChanged;
        ApplyLocalStrings();
        await RunAsync(RefreshAsync);
        if (_connected && _selectedId is null)
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_connected && _selectedId is null) _ownerPage?.ComponentListReady();
            });
        }
        if (_pendingDlss5Focus)
        {
            ApplyPendingFocus();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _connected = false;
        _ownerPage?.ComponentDetailChanged(this, false);
        _ownerPage = null;
        _selectedId = null;
        _detailHost?.Children.Clear();
        OpenedFromDlss5 = false;
        Dlss5PreviewHub.Changed -= OnLocalStatus;
        _runtime.Changed -= OnChanged;
        _runtime.ProgressChanged -= OnProgress;
        AppContext.LanguageChanged -= OnChanged;
    }

    protected override void OnSettingChanged(Option? oldValue, Option? newValue)
    {
        if (IsLoaded)
        {
            ApplyPendingFocus();
        }
    }

    private void OnChanged() => DispatcherQueue.TryEnqueue(async () =>
    {
        if (_connected)
        {
            // InspectAsync shares the installer's lock. Render cancel immediately
            // from the current snapshot while a job owns that lock.
            if (_rows.Any(row => _runtime.Job(row.Definition.Id).Running))
                RenderRows();
            else
                await RunAsync(RefreshAsync);
        }
    });

    private void OnProgress(ComponentProgress progress) => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_connected)
        {
            return;
        }

        if (!_cards.TryGetValue(progress.ComponentId, out var card))
        {
            return;
        }

        if (!_runtime.Job(progress.ComponentId).Running)
        {
            return;
        }

        var lang = AppContext.AppLang;
        card.SetStatus(ComponentCenterUiModel.ProgressStatus(
            progress.Stage,
            progress.ReceivedBytes,
            progress.TotalBytes,
            lang.ComponentsDownloading,
            lang.ComponentsVerifying,
            lang.ComponentsInstalling));
        var hasTotal = progress.TotalBytes > 0;
        card.SetProgress(
            visible: true,
            indeterminate: !hasTotal,
            value: ComponentCenterUiModel.ProgressPercent(progress.ReceivedBytes, progress.TotalBytes));
    });

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            if (_feedback is not null)
            {
                _feedback.Message = ex.Message;
                _feedback.IsOpen = true;
                _feedback.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }

            AppContext.AppLogger.Warn(ex, "Component center operation failed");
        }
    }

    private void BuildLayout()
    {
        var lang = AppContext.AppLang;
        var resources = Application.Current.Resources;

        _feedback = new InfoBar
        {
            IsOpen = false,
            IsClosable = true,
            Severity = InfoBarSeverity.Error,
            Margin = new Thickness(0, 0, 0, 12),
        };
        RootStack.Children.Add(_feedback);

        _refreshCatalogButton = TopButton(RefreshCatalog_Click);
        _checkButton = TopButton(Check_Click);
        _return = new Button { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(_return, "ComponentListBack");
        _return.Click += (_, _) => ReturnToList();
        RootStack.Children.Add(_return);

        _search = new TextBox { Width = 220, MaxLength = 120 };
        AutomationProperties.SetAutomationId(_search, "ComponentSearch");
        _search.TextChanged += (_, _) => UpdateList();
        _toolbar = new SettingsFlowPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        _toolbar.Children.Add(_search);
        _toolbar.Children.Add(_refreshCatalogButton);
        _toolbar.Children.Add(_checkButton);
        RootStack.Children.Add(_toolbar);
        _noMatch = SecondaryText(lang.ComponentsNoMatch);
        _noMatch.Visibility = Visibility.Collapsed;
        RootStack.Children.Add(_noMatch);


        _dlss5Card = new ComponentCard("DLSS 5", lang.ComponentsDlss5Manage, "\uE7FC");
        _dlss5Panel = new Dlss5ComponentPanel();
        _dlss5Panel.StatusChanged += text => _dlss5Card?.SetStatus(text);
        UpdateDlss5HeaderStatus();

        _catalogGroupCaption = GroupCaption(lang.ComponentsInstalled);
        _availableCaption = GroupCaption(lang.ComponentsAvailableGroup);
        RootStack.Children.Add(_catalogGroupCaption);

        _cardsPanel = new StackPanel
        {
            Spacing = (double)resources["MpvShellCardGap"],
        };
        RootStack.Children.Add(_cardsPanel);

        _detailHost = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(_detailHost, "ComponentDetailHost");
        RootStack.Children.Add(_detailHost);
    }

    private static TextBlock GroupCaption(string text) => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources["MpvShellGroupCaptionStyle"],
        Margin = new Thickness(0, 24, 0, 8),
        TextWrapping = TextWrapping.Wrap,
    };

    private Button TopButton(RoutedEventHandler handler)
    {
        var button = new Button
        {
            MinWidth = 0,
            Style = (Style)Application.Current.Resources["MpvPageActionButtonStyle"],
        };
        button.Click += handler;
        return button;
    }

    private void ApplyLocalStrings()
    {
        var lang = AppContext.AppLang;
        NameTextButton(_refreshCatalogButton, lang.ComponentsRefreshCatalog);
        NameTextButton(_checkButton, lang.ComponentsCheck);
        NameTextButton(_return, lang.CommonBack + " · " + lang.SettingsComponentCenterTitle);
        if (_search is not null)
        {
            _search.PlaceholderText = lang.ComponentsFind;
            AutomationProperties.SetName(_search, lang.ComponentsFind);
        }
        if (_noMatch is not null) _noMatch.Text = lang.ComponentsNoMatch;
        if (_availableCaption is not null) _availableCaption.Text = lang.ComponentsAvailableGroup;

        if (_catalogGroupCaption is not null) _catalogGroupCaption.Text = lang.ComponentsInstalled;
        UpdateDlss5HeaderStatus();
    }

    private void OnLocalStatus() => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_connected) return;
        var installed = _localInstalled;
        UpdateDlss5HeaderStatus();
        if (installed != _localInstalled) RenderRows();
    });

    private void UpdateDlss5HeaderStatus()
    {
        if (_dlss5Card is null)
        {
            return;
        }

        var state = Dlss5ComponentInspector.Inspect(
            Dlss5PreviewHub.Settings.RuntimeFolder,
            Dlss5PreviewHub.Probe,
            Dlss5PreviewHub.Verification);
        _dlss5Card.SetStatus(Dlss5ComponentText.Status(state));
        _localInstalled = state.HasCompletePayload;
    }

    private async Task RefreshAsync()
    {
        if (_refreshing)
        {
            _refreshAgain = true;
            return;
        }

        _refreshing = true;
        try
        {
            do
            {
                _refreshAgain = false;
                var rows = await _runtime.GetRowsAsync();
                if (!_connected || _cardsPanel is null)
                {
                    return;
                }

                _rows = rows;
                RenderRows();
            } while (_refreshAgain);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private ComponentCard? SelectedCard() => _selectedId switch
    {
        null => null,
        SettingsComponentCenter.Dlss5EntryId => _dlss5Card,
        _ => _cards.GetValueOrDefault(_selectedId),
    };

    private void RenderRows()
    {
        if (_cardsPanel is null || _availableCaption is null || _dlss5Card is null) return;
        ApplyLocalStrings();
        _cardsPanel.Children.Clear();
        _cards.Clear();
        _installed.Clear();
        ConfigureLocal();
        if (_localInstalled) _cardsPanel.Children.Add(_dlss5Card);
        foreach (var row in _rows.Where(row => row.Inspection.Status != ComponentInstallStatus.NotInstalled))
        {
            _installed.Add(row.Definition.Id);
            AddCard(row);
        }
        _cardsPanel.Children.Add(_availableCaption);
        if (!_localInstalled) _cardsPanel.Children.Add(_dlss5Card);
        foreach (var row in _rows.Where(row => row.Inspection.Status == ComponentInstallStatus.NotInstalled))
            AddCard(row);

        if (SelectedCard() is null) _selectedId = null;
        UpdateList();
        _ownerPage?.ComponentDetailChanged(this, _selectedId is not null);
    }

    private void ShowDetails(string id)
    {
        if (_feedback is not null) _feedback.IsOpen = false;
        _selectedId = id;
        RenderRows();
        _return?.Focus(FocusState.Programmatic);
        _return?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }

    internal bool OpenedFromDlss5 { get; private set; }

    internal void ReturnToList()
    {
        OpenedFromDlss5 = false;
        var id = _selectedId;
        if (_feedback is not null) _feedback.IsOpen = false;
        _selectedId = null;
        RenderRows();
        var card = id == SettingsComponentCenter.Dlss5EntryId ? _dlss5Card
            : id is null ? null : _cards.GetValueOrDefault(id);
        card?.Primary?.Focus(FocusState.Programmatic);
        card?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }

    private void UpdateList()
    {
        if (_search is null || _toolbar is null || _return is null || _dlss5Card is null
            || _catalogGroupCaption is null || _availableCaption is null || _detailHost is null
            || _noMatch is null || _dlss5Panel is null) return;
        var selected = SelectedCard();
        var query = _search.Text.Trim();
        var list = selected is null;
        _toolbar.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        _return.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
        _detailHost.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
        _detailHost.Children.Clear();
        var showLocal = list && _dlss5Card.Matches(query);
        _dlss5Card.Visibility = showLocal || selected == _dlss5Card ? Visibility.Visible : Visibility.Collapsed;
        var installed = showLocal && _localInstalled;
        var available = showLocal && !_localInstalled;
        foreach (var (id, card) in _cards)
        {
            var match = list && card.Matches(query);
            card.Visibility = match || selected == card ? Visibility.Visible : Visibility.Collapsed;
            if (!match) continue;
            if (_installed.Contains(id)) installed = true;
            else available = true;
        }
        _catalogGroupCaption.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        _availableCaption.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        _noMatch.Visibility = list && !installed && !available ? Visibility.Visible : Visibility.Collapsed;
        if (selected is null) return;
        if (selected == _dlss5Card)
            _detailHost.Children.Add(_dlss5Panel);
        else
            BuildDetails(_rows.First(row => row.Definition.Id == _selectedId));
    }

    private void ConfigureLocal()
    {
        if (_dlss5Card is not { } card) return;
        var lang = AppContext.AppLang;
        const string id = SettingsComponentCenter.Dlss5EntryId;
        card.Actions.Children.Clear();
        var detail = _selectedId == id;
        card.ShowDescription(false);
        if (!detail)
        {
            if (_localInstalled)
                SettingsButton(card, id, "DLSS 5");
            else
                SetPrimary(card, id, ComponentButton(lang.ComponentsDlss5ChooseFolder, "DLSS 5",
                    SettingsDlss5Actions.PickFolderAsync));
            var menu = More(card, id, "DLSS 5");
            if (!_localInstalled) AddMenu(menu, lang.SettingsTitle, () => ShowDetails(id));
            AddMenu(menu, lang.ComponentsDlss5Reprobe, () => _ = RunAsync(SettingsDlss5Actions.ReprobeAsync));
        }
        card.RefreshActionsLayout();
    }

    private static void SetPrimary(ComponentCard card, string id, Button button)
    {
        card.Primary = button;
        AutomationProperties.SetAutomationId(button, "ComponentPrimary_" + id);
        card.Actions.Children.Add(button);
    }

    private void SettingsButton(ComponentCard card, string id, string title)
    {
        var button = new Button { Content = AppContext.AppLang.SettingsTitle };
        AutomationProperties.SetName(button, title + " · " + AppContext.AppLang.SettingsTitle);
        button.Click += (_, _) => ShowDetails(id);
        SetPrimary(card, id, button);
    }

    private static MenuFlyout More(ComponentCard card, string id, string title)
    {
        var menu = new MenuFlyout();
        var button = new Button
        {
            Content = new FontIcon { Glyph = "\uE712", FontSize = 16 },
            Width = 36, Height = 32, MinWidth = 0, Padding = new Thickness(0),
            Flyout = menu,
        };
        AutomationProperties.SetAutomationId(button, "ComponentMore_" + id);
        AutomationProperties.SetName(button, title + " · " + AppContext.AppLang.ShellMoreActions);
        ToolTipService.SetToolTip(button, AppContext.AppLang.ShellMoreActions);
        card.Actions.Children.Add(button);
        return menu;
    }

    private static void AddMenu(MenuFlyout menu, string label, Action action)
    {
        var item = new MenuFlyoutItem { Text = label };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void AddCard(ComponentRow row)
    {
        var lang = AppContext.AppLang;
        var definition = row.Definition;
        var installedDefinition = row.Inspection.Status == ComponentInstallStatus.Installed
            ? row.Inspection.Installation?.Definition ?? definition : definition;
        var shader = ComponentAdapters.IsShader(installedDefinition);
        var job = _runtime.Job(definition.Id);
        var reason = _runtime.UnavailableReason(installedDefinition);
        var description = definition.Adapter switch
        {
            "anime4k" => lang.ComponentsAnime4K,
            "fsrcnnx" => lang.ComponentsFsrcnnx,
            _ => definition.Description,
        };

        var card = new ComponentCard(definition.Name, description, shader ? "\uE790"
            : ComponentAdapters.IsLyricTranscription(definition) ? "\uE720" : "\uE896");
        _cards[definition.Id] = card;
        _cardsPanel!.Children.Add(card);
        var detail = _selectedId == definition.Id;
        card.ShowDescription(detail);
        UpdateCardStatus(card, row, job, reason);

        var actions = ComponentCenterUiModel.ActionsFor(row, job, _runtime.UnavailableReason(definition));
        string Label(Kind action) => action switch
        {
            Kind.Install => lang.ComponentsInstall,
            Kind.Update => lang.ComponentsUpdate,
            Kind.Repair => lang.ComponentsRepair,
            Kind.Retry => lang.ComponentsRetry,
            Kind.Cancel => lang.Cancel,
            _ => lang.SettingsTitle,
        };
        if (actions.Primary == Kind.Settings)
        {
            if (!detail) SettingsButton(card, definition.Id, definition.Name);
        }
        else if (actions.Primary == Kind.Cancel)
        {
            var cancel = new Button { Content = lang.Cancel };
            AutomationProperties.SetName(cancel, definition.Name + " · " + lang.Cancel);
            cancel.Click += (_, _) => _runtime.Cancel(definition.Id);
            SetPrimary(card, definition.Id, cancel);
        }
        else
        {
            SetPrimary(card, definition.Id, ComponentButton(Label(actions.Primary), definition.Name,
                () => _runtime.InstallAsync(definition.Id)));
        }

        if (!job.Running)
        {
            var menu = More(card, definition.Id, definition.Name);
            if (!detail && actions.Primary != Kind.Settings)
                AddMenu(menu, lang.SettingsTitle, () => ShowDetails(definition.Id));
            AddMenu(menu, lang.ComponentsCheck, () => _ = RunAsync(RefreshAsync));
            if (actions.Maintenance is { } maintenance)
                AddMenu(menu, Label(maintenance), () => _ = RunAsync(() => _runtime.InstallAsync(definition.Id)));
            if (row.Inspection.Status == ComponentInstallStatus.Installed
                && row.Inspection.Installation?.VersionPath is { Length: > 0 } path)
                AddMenu(menu, lang.OpenFolder, () => _ = RunAsync(async () =>
                {
                    if (!await Windows.System.Launcher.LaunchFolderPathAsync(path))
                        throw new InvalidOperationException(lang.ComponentsUnavailable);
                }));
            if (actions.CanRemove)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
                AddMenu(menu, lang.ComponentsUninstall, () => _ = RunAsync(async () =>
                {
                    var dialog = new ContentDialog
                    {
                        XamlRoot = XamlRoot,
                        RequestedTheme = ActualTheme,
                        Title = lang.ComponentsUninstall + " · " + definition.Name,
                        Content = lang.ComponentRemovePrompt,
                        PrimaryButtonText = lang.ComponentsUninstall,
                        CloseButtonText = lang.Cancel,
                        DefaultButton = ContentDialogButton.Close,
                    };
                    if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                        await _runtime.UninstallAsync(definition.Id);
                }));
            }
        }
        card.RefreshActionsLayout();
    }

    private void BuildDetails(ComponentRow row)
    {
        var lang = AppContext.AppLang;
        var definition = row.Definition;
        var installed = row.Inspection.Status == ComponentInstallStatus.Installed;
        var installedDefinition = row.Inspection.Status == ComponentInstallStatus.Installed
            ? row.Inspection.Installation?.Definition ?? definition : definition;
        var shader = ComponentAdapters.IsShader(installedDefinition);
        var job = _runtime.Job(definition.Id);
        var reason = _runtime.UnavailableReason(installedDefinition);
        var body = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var actualVersion = installed ? installedDefinition.Version : "—";
        body.Children.Add(SecondaryText(lang.ComponentsVersion + ": " + actualVersion + "  ·  "
            + lang.ComponentsLatest + ": " + (row.InCatalog ? definition.Version : "—")
            + "  ·  " + lang.ComponentsSize + ": " + FormatBytes(definition.Payloads.Sum(item => item.Size))
            + "  ·  " + definition.License));
        body.Children.Add(SecondaryText(definition.Compatibility));
        if (Uri.TryCreate(installedDefinition.OfficialUrl, UriKind.Absolute, out var official) && official.Scheme == "https")
        {
            var link = new HyperlinkButton
            {
                Content = lang.ComponentsOfficial,
                NavigateUri = official,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(0, 4, 0, 4),
            };
            AutomationProperties.SetName(link, definition.Name + " · " + lang.ComponentsOfficial);
            body.Children.Add(link);
        }

        if (shader)
        {
            var enabled = new ToggleSwitch
            {
                Style = (Style)Application.Current.Resources["LeftContentToggleSwitchStyle"],
                IsOn = row.Preference.Enabled,
                IsEnabled = installed && reason is null && !job.Running,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(enabled, definition.Name + " · " + lang.ComponentsEnable);
            AutomationProperties.SetAutomationId(enabled, "ComponentEnable_" + definition.Id);
            enabled.Toggled += async (_, _) => await RunAsync(async () =>
            {
                var selected = enabled.IsOn;
                try
                {
                    await _runtime.ChangePreferenceAsync(definition.Id,
                        preference => preference.Enabled = selected);
                }
                finally
                {
                    await RefreshAsync();
                }
            });
            body.Children.Add(DetailRow(lang.ComponentsEnable, enabled));
        }

        var presets = ComponentAdapters.GetPresets(installedDefinition.Adapter);
        if (presets.Count > 0)
        {
            var combo = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                MaxWidth = 360,
                IsEnabled = !job.Running,
                Width = 200,
            };
            foreach (var preset in presets)
            {
                combo.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Id });
            }

            AutomationProperties.SetName(combo, definition.Name + " · " + lang.ComponentsPreset);
            AutomationProperties.SetAutomationId(combo, "ComponentPreset_" + definition.Id);
            combo.SelectedIndex = string.IsNullOrEmpty(row.Preference.Preset) ? 0
                : presets.ToList().FindIndex(item => item.Id == row.Preference.Preset);
            combo.SelectionChanged += async (_, _) =>
            {
                if (combo.SelectedItem is not ComboBoxItem { Tag: string presetId })
                {
                    return;
                }

                await RunAsync(async () =>
                {
                    await _runtime.ChangePreferenceAsync(definition.Id,
                        preference => preference.Preset = presetId);
                });
            };
            body.Children.Add(DetailRow(lang.ComponentsPreset, combo));
        }

        if (shader && installed)
        {
            var order = new SettingsFlowPanel
            {
                HorizontalSpacing = 8,
                VerticalSpacing = 8,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            order.Children.Add(ComponentButton(lang.PanelMoveUp, definition.Name,
                () => _runtime.MoveAsync(definition.Id, -1), !job.Running));
            order.Children.Add(ComponentButton(lang.PanelMoveDown, definition.Name,
                () => _runtime.MoveAsync(definition.Id, 1), !job.Running));
            body.Children.Add(DetailRow(lang.ShellShaderChainTitle, order));
        }

        _detailHost!.Children.Add(new Border
        {
            Style = (Style)Application.Current.Resources["MpvShellCardStyle"],
            Padding = (Thickness)Application.Current.Resources["MpvShellRowPadding"],
            Child = body,
        });
        if (row.InCatalog && ComponentAdapters.SupportsInstallation(definition))
        {
            var mirror = new TextBox
            {
                Width = SettingsShellRowLayout.InlineEditorMaxWidth,
                Text = _draftMirrors.GetValueOrDefault(definition.Id) ?? row.Preference.MirrorUrl,
                IsEnabled = !job.Running,
            };
            AutomationProperties.SetName(mirror, definition.Name + " · " + lang.ComponentsMirror);
            AutomationProperties.SetAutomationId(mirror, "ComponentSource_" + definition.Id);
            ToolTipService.SetToolTip(mirror, lang.ComponentsMirrorHelp);
            var warning = SecondaryText(lang.ComponentSourceInvalid);
            warning.Style = (Style)Application.Current.Resources["MpvShellCriticalDescriptionStyle"];
            warning.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(warning, "ComponentSourceError_" + definition.Id);
            mirror.TextChanged += (_, _) =>
            {
                _draftMirrors[definition.Id] = mirror.Text;
                warning.Visibility = Visibility.Collapsed;
            };
            var save = new Button { Content = lang.ComponentsSaveSource, IsEnabled = !job.Running };
            AutomationProperties.SetName(save, definition.Name + " · " + lang.ComponentsSaveSource);
            save.Click += async (_, _) =>
            {
                if (!ComponentCenterUiModel.ValidSource(mirror.Text))
                {
                    warning.Visibility = Visibility.Visible;
                    mirror.Focus(FocusState.Programmatic);
                    return;
                }
                save.IsEnabled = false;
                try
                {
                    await RunAsync(async () =>
                    {
                        await _runtime.SaveSourceAsync(definition.Id, mirror.Text);
                        _draftMirrors.Remove(definition.Id);
                    });
                }
                finally
                {
                    save.IsEnabled = true;
                }
            };
            AutomationProperties.SetAutomationId(save, "ComponentSave_" + definition.Id);
            save.HorizontalAlignment = HorizontalAlignment.Right;
            var source = new StackPanel { Spacing = 8 };
            source.Children.Add(DetailRow(lang.ComponentsMirror, mirror, lang.ComponentsMirrorHelp));
            source.Children.Add(warning);
            source.Children.Add(save);
            _detailHost.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["MpvShellCardStyle"],
                Padding = (Thickness)Application.Current.Resources["MpvShellRowPadding"],
                Child = source,
            });
        }
        _detailHost.Children.Add(SecondaryText(lang.ComponentsCatalogHelp
            + (shader ? "\n" + lang.ComponentsChainHelp : string.Empty)));
    }

    // Share the ordinary settings row's width decision. Never reserve space for
    // an empty editor column when the controls need to move below the label.
    private static Grid DetailRow(string title, FrameworkElement editor, string? description = null)
    {
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        label.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(description)) label.Children.Add(SecondaryText(description));

        var grid = new Grid { MinHeight = 44, RowSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(label);
        grid.Children.Add(editor);
        editor.HorizontalAlignment = HorizontalAlignment.Right;
        editor.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(editor, 1);
        editor.Margin = new Thickness(SettingsShellRowLayout.Gap, 0, 0, 0);
        var stacked = false;
        grid.SizeChanged += (_, args) =>
        {
            var width = args.NewSize.Width;
            if (width <= 0) return;
            var needed = editor is TextBox ? SettingsShellRowLayout.InlineEditorMaxWidth
                : SettingsShellRowLayout.InlineEditorCap(editor.DesiredSize.Width);
            var stack = SettingsShellRowLayout.ShouldStack(stacked, width,
                needed, SettingsShellRowLayout.MinimumLabelWidth, 0);
            if (editor is TextBox)
            {
                editor.Width = stack ? width : SettingsShellRowLayout.InlineEditorMaxWidth;
            }
            else
            {
                editor.MaxWidth = Math.Min(width, SettingsShellRowLayout.InlineEditorMaxWidth);
            }
            if (stack == stacked) return;
            stacked = stack;
            Grid.SetRow(editor, stack ? 1 : 0);
            Grid.SetColumn(editor, stack ? 0 : 1);
            Grid.SetColumnSpan(editor, stack ? 2 : 1);
            editor.Margin = new Thickness(stack ? 0 : SettingsShellRowLayout.Gap, 0, 0, 0);
            editor.HorizontalAlignment = HorizontalAlignment.Right;
        };
        return grid;
    }

    private void UpdateCardStatus(ComponentCard card, ComponentRow row, ComponentJob job, string? reason)
    {
        var lang = AppContext.AppLang;
        if (job.Running)
        {
            var value = job.Progress;
            var received = value?.ReceivedBytes ?? 0;
            var total = value?.TotalBytes ?? 0;
            card.SetStatus(ComponentCenterUiModel.ProgressStatus(
                value?.Stage,
                received,
                total,
                lang.ComponentsDownloading,
                lang.ComponentsVerifying,
                lang.ComponentsInstalling));
            card.SetProgress(true, total <= 0, ComponentCenterUiModel.ProgressPercent(received, total));
        }
        else
        {
            var status = row.Inspection.Status switch
            {
                ComponentInstallStatus.Damaged => lang.ComponentsDamaged,
                ComponentInstallStatus.NotInstalled => lang.ComponentsNotInstalled,
                _ when ComponentAdapters.RequiresAppApproval(row.Definition) => lang.ComponentsInstalled,
                _ => _runtime.IsActive(row.Definition.Id)
                    ? lang.ComponentsActive
                    : lang.ComponentsInstalled + " · " + lang.ComponentsInactive,
            };
            if (row.Inspection.Status == ComponentInstallStatus.Installed
                && row.Inspection.Installation is { } installation)
                status = installation.Definition.Version + " · " + status;
            if (row.Inspection.Status == ComponentInstallStatus.NotInstalled)
                status = reason is not null ? lang.ComponentsUnavailable
                    : lang.ComponentsNotInstalled + " · " + row.Definition.Version;
            card.SetStatus(status, critical: row.Inspection.Status == ComponentInstallStatus.Damaged);
            card.SetProgress(false, false, 0);
        }

        var notes = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(reason))
        {
            notes.Add(reason);
        }

        var message = ComponentCenterUiModel.VisibleJobMessage(job.Message, job.NeedsRetry);
        if (message is not null)
        {
            notes.Add(message);
        }

        card.SetNote(notes.Count == 0 ? null : string.Join("\n", notes),
            critical: message is not null && message != lang.ComponentsCancelled);
    }

    private Button ComponentButton(string text, string component, Func<Task> action, bool enabled = true)
    {
        var button = new Button
        {
            IsEnabled = enabled,
            MinWidth = 0,
            Style = (Style)Application.Current.Resources["MpvPageActionButtonStyle"],
        };
        AutomationProperties.SetName(button, component + " · " + text);
        ToolTipService.SetToolTip(button, text);
        button.Content = text;
        button.Click += async (_, _) => await RunAsync(async () =>
        {
            button.IsEnabled = false;
            try
            {
                await action();
            }
            finally
            {
                if (_connected)
                {
                    await RefreshAsync();
                }
            }
        });
        return button;
    }

    private static void NameTextButton(Button? button, string text)
    {
        if (button is null)
        {
            return;
        }

        button.Content = text;
        AutomationProperties.SetName(button, text);
        ToolTipService.SetToolTip(button, text);
    }

    private static TextBlock SecondaryText(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = Microsoft.UI.Text.FontWeights.Normal,
        Style = (Style)Application.Current.Resources["MpvShellRowDescriptionStyle"],
    };

    private static string FormatBytes(long bytes) => bytes >= 1048576 ? (bytes / 1048576d).ToString("0.0") + " MiB"
        : (bytes / 1024d).ToString("0.0") + " KiB";

    private async void RefreshCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (_refreshCatalogButton is not null)
        {
            _refreshCatalogButton.IsEnabled = false;
        }

        await RunAsync(async () =>
        {
            await _runtime.RefreshCatalogAsync();
            await RefreshAsync();
        });
        if (_refreshCatalogButton is not null)
        {
            _refreshCatalogButton.IsEnabled = true;
        }
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        await _runtime.ApplySavedAsync();
        await RefreshAsync();
    });

    /// <summary>
    /// Consumes the focus request the DLSS 5 detail's navigation card wrote into
    /// the component-centre option. A normal open leaves it null, so the entry
    /// stays collapsed exactly as the user left it.
    /// </summary>
    internal void ApplyPendingFocus()
    {
        if (Setting?.PendingComponentCenterFocus == SettingsComponentCenter.Dlss5EntryId)
        {
            Setting.PendingComponentCenterFocus = null;
            _pendingDlss5Focus = true;
        }

        if (!_pendingDlss5Focus)
        {
            return;
        }

        if (!_connected || _dlss5Card is null) return;

        _pendingDlss5Focus = false;
        OpenedFromDlss5 = true;
        ShowDetails(SettingsComponentCenter.Dlss5EntryId);
    }
}
