using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Settings.Controls;
using System;
using System.ComponentModel;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// One row: text on the left, its editor on the right, a chevron when the row
/// opens a page.
///
/// <para>The build is code-driven because the row has three shapes and twelve
/// editors, and the shape is decided by the editor (see
/// <see cref="OptionEditorFactory.RowShape"/>). A row that navigates gets a
/// transparent button UNDER its content instead of being a button itself: the
/// text column is not hit-testable and the chevron is not either, so clicking
/// the label or the arrow opens the page while clicking the toggle beside it
/// only toggles.</para>
///
/// <para>Action rows are built here rather than hosted from
/// <see cref="OptionActionControl"/>. That control paints every result line in
/// the success colour, which is exactly the "green sentence instead of a
/// control" this redesign removes: a button row's line is a state ("24 fps"),
/// not a success message. The handler that the button calls is still the
/// option's own, so nothing about the behaviour is re-implemented.</para>
/// </summary>
public sealed partial class SettingsShellRowControl : UserControl
{
    internal void HighlightSearchMatch()
    {
        SearchHighlight.Visibility = Visibility.Visible;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(1600);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => SearchHighlight.Visibility = Visibility.Collapsed;
        timer.Start();
    }

    private Option? _subscribed;
    private TextBlock? _actionStatusText;
    private Button? _actionButton;
    private Button? _secondaryActionButton;
    private StackPanel? _actionPanel;
    private SettingsFlowPanel? _actionButtonsPanel;
    private bool _adaptiveInline;
    private bool _stackedInline;
    private double _inlineEditorWidth;

    public SettingsShellRowControl()
    {
        InitializeComponent();
        ContentGrid.SizeChanged += (_, _) => UpdateAdaptiveLayout();
    }

    internal SettingsShellItem? Item { get; private set; }

    /// <summary>
    /// Reserves the chevron's 20 DIP column even on rows that do not navigate.
    /// A page with one navigation row sets this for every row, so the switch,
    /// combo box and arrow do not produce two different right edges.
    /// </summary>
    internal bool ReserveChevronColumn { get; set; }

    /// <summary>The editor instance, so the host can re-read a value the model changed underneath it.</summary>
    internal OptionControlBase? Editor { get; private set; }

    /// <summary>
    /// Releases the editor and subscriptions before the host discards this row.
    /// The shader list is one page-owned instance reused across visits; clearing
    /// the old row's content is what allows that instance to be parented again
    /// when navigating back from shader settings to the filters page.
    /// </summary>
    internal void Detach()
    {
        ApplicabilityChanged = null;
        if (_subscribed is not null)
        {
            _subscribed.PropertyChanged -= OnSettingPropertyChanged;
            _subscribed = null;
        }

        if (Editor is OptionCheckListControl)
        {
            Editor.Setting = null;
        }
        EditorHost.Content = null;
        Editor = null;
    }

    /// <summary>Raised when a navigation row is activated by click or by the keyboard.</summary>
    internal event EventHandler<SettingsShellItem>? NavigationRequested;

    /// <summary>Raised by the row's context menu when it asks to reset its own value.</summary>
    internal event EventHandler<SettingsShellItem>? ResetRequested;

    internal void Build(SettingsShellItem item)
    {
        Item = item;
        _adaptiveInline = false;
        _stackedInline = false;
        _inlineEditorWidth = 0;
        _actionButton = null;
        _secondaryActionButton = null;
        _actionPanel = null;
        _actionButtonsPanel = null;
        _actionStatusText = null;
        // Applicability is separate from the user's hide flag: ComputeVisible
        // keeps e.g. PiP size out of the page while PiP is off and AccentColor
        // out while its mode is not custom. The classic list filters on this
        // flag; a designed row has to do the same or those options reappear.
        Visibility = item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible;

        if (ReserveChevronColumn)
        {
            ChevronColumn.Width = new GridLength(
                (double)Application.Current.Resources["MpvShellChevronColumnWidth"]);
        }

        if (OptionEditorFactory.OwnsSurface(item.Setting))
        {
            RowGrid.MinHeight = 0;
            ContentGrid.Padding = new Thickness(0);
        }

        RowLabel.Text = item.TitleText;
        var hasTitle = !string.IsNullOrWhiteSpace(item.TitleText);
        TextColumn.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;
        var description = item.DescriptionText;
        RowDescription.Text = description ?? string.Empty;
        RowDescription.Visibility = string.IsNullOrWhiteSpace(description)
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (item.Glyph is { Length: > 0 } glyph)
        {
            RowGlyph.Glyph = glyph;
            RowGlyph.Visibility = Visibility.Visible;
        }

        if (item.CustomContent is { } custom)
        {
            // A page-drawn body (the shader chain list): it needs the card's full
            // width. When the body draws its own title and actions -- the list
            // does -- the row adds no label, so the title is not printed twice.
            EditorHost.Content = custom();
            EditorHost.Visibility = Visibility.Visible;
            if (hasTitle)
            {
                Grid.SetRow(EditorHost, 1);
                Grid.SetColumn(EditorHost, 1);
                Grid.SetColumnSpan(EditorHost, 2);
                EditorHost.Margin = new Thickness(0, 8, 0, 0);
            }
            else
            {
                Grid.SetRow(EditorHost, 0);
                Grid.SetColumn(EditorHost, 0);
                Grid.SetColumnSpan(EditorHost, 4);
                EditorHost.Margin = new Thickness(0);
            }

            EditorHost.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        else if (item.Setting is { } setting)
        {
            AddEditor(setting, item.Wide);
            ApplyBusy(setting.Busy);
        }
        else
        {
            // A row with neither an editor nor custom content is text only:
            // leaving the empty editor host visible would still reserve its 12
            // DIP leading margin and shrink the label column for nothing.
            EditorHost.Content = null;
            EditorHost.Visibility = Visibility.Collapsed;
        }

        var navigates = item.NavigationTag is not null;
        if (navigates)
        {
            _adaptiveInline = false;
        }
        if (navigates)
        {
            if (item.Setting?.Type == OptionType.Boolean)
            {
                // Keep the switch and the details action separate, including keyboard focus.
                // The button is behind the non-hit-testable glyph, outside the switch column.
                RowButton.HorizontalAlignment = HorizontalAlignment.Right;
                RowButton.Width = 38;
                AutomationProperties.SetAutomationId(RowButton, "Details_" + item.Key);
                ToolTipService.SetToolTip(RowButton, AppContext.AppLang.ShellOpenDetails);
            }
            RowButton.Tag = item;
            RowButton.Visibility = Visibility.Visible;
            // The chevron is always drawn on a row that opens a page, including
            // a row that also carries a switch: the arrow is what says "there is
            // more behind this", and it is a separate element from the switch so
            // the two gestures never fight (Q10).
            RowChevron.Visibility = Visibility.Visible;
            AutomationProperties.SetName(RowButton, item.TitleText);
            AutomationProperties.SetHelpText(RowButton, string.IsNullOrWhiteSpace(description)
                ? AppContext.AppLang.ShellOpenDetails
                : $"{description} · {AppContext.AppLang.ShellOpenDetails}");
        }
        else
        {
            RowChevron.Visibility = Visibility.Collapsed;
        }

        ApplyContextMenu(item, navigates);
        UpdateAdaptiveLayout();
    }

    /// <summary>
    /// The row's context menu. One command, and only where it can act: putting
    /// a row back to its default. The page and the whole store are reset from
    /// the page's own menu, where the confirmation belongs.
    /// </summary>
    private void ApplyContextMenu(SettingsShellItem item, bool navigates)
    {
        if (!item.CanReset)
        {
            return;
        }

        var menu = new MenuFlyout();
        var reset = new MenuFlyoutItem { Text = AppContext.AppLang.ShellResetItem };
        AutomationProperties.SetName(reset, AppContext.AppLang.ShellResetItem);
        reset.Click += (_, _) => ResetRequested?.Invoke(this, item);
        menu.Items.Add(reset);

        RowGrid.ContextFlyout = menu;
        RowButton.ContextFlyout = menu;
        // A row that does not navigate has no focusable element of its own; the
        // context menu is still reachable from the keyboard (Shift+F10) when the
        // row itself can take focus.
        if (!navigates)
        {
            IsTabStop = true;
            AutomationProperties.SetName(this, item.TitleText);
        }
    }

    private void AddEditor(Option setting, bool wide)
    {
        _subscribed = setting;
        setting.PropertyChanged += OnSettingPropertyChanged;

        if (setting.Type == OptionType.Action)
        {
            AddActionEditor(setting);
            return;
        }

        var shape = wide ? OptionEditorFactory.RowShape.Wide : OptionEditorFactory.ShapeFor(setting);
        _adaptiveInline = shape == OptionEditorFactory.RowShape.Inline
            && setting.Type is not OptionType.Boolean;
        var editor = OptionEditorFactory.Create(setting);
        Editor = editor;
        EditorHost.Content = editor;
        EditorHost.Visibility = Visibility.Visible;
        if (_adaptiveInline)
        {
            EditorHost.MaxWidth = SettingsShellRowLayout.InlineEditorMaxWidth;
        }
        if (editor is SettingsShellSliderNumberBoxControl range)
        {
            range.SetResetAvailable(Item?.CanReset == true || setting.ResetAction is not null);
            range.ResetRequested += (_, _) =>
            {
                if (setting.ResetAction is { } reset)
                {
                    reset();
                    setting.NotifyValueChanged();
                }
                else if (Item is { CanReset: true } rowItem)
                {
                    ResetRequested?.Invoke(this, rowItem);
                }
            };
        }

        // Windows Settings puts the state word to the LEFT of the switch, and
        // every switch on a page starts at the same x. The classic list keeps
        // the bare track, which is right for a dense card; a designed page has
        // room for the caption that makes "off" readable at a glance.
        if (editor is OptionBooleanControl boolean)
        {
            if (Item?.NavigationTag is not null)
            {
                boolean.NameSwitch(Item.TitleText, setting.Key);
            }
            boolean.ShowStateCaption(AppContext.AppLang.ShellSwitchOn, AppContext.AppLang.ShellSwitchOff);
        }

        switch (shape)
        {
            case OptionEditorFactory.RowShape.FullRow:
                // The control carries its own title and description.
                TextColumn.Visibility = Visibility.Collapsed;
                RowGlyph.Visibility = Visibility.Collapsed;
                Grid.SetColumn(EditorHost, 1);
                Grid.SetColumnSpan(EditorHost, 3);
                EditorHost.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                EditorHost.Margin = new Thickness(0);
                break;

            case OptionEditorFactory.RowShape.Wide:
                // Under the label, across the card: a style picker or a list of
                // paths is unreadable squeezed into the right-hand column.
                Grid.SetRow(EditorHost, 1);
                Grid.SetColumn(EditorHost, 1);
                Grid.SetColumnSpan(EditorHost, 2);
                EditorHost.Margin = new Thickness(0, 8, 0, 0);
                EditorHost.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                break;

            default:
                EditorHost.HorizontalContentAlignment = HorizontalAlignment.Right;
                break;
        }
    }

    internal event Action? ApplicabilityChanged;

    private void UpdateAdaptiveLayout()
    {
        if (!_adaptiveInline)
        {
            return;
        }
        var available = ContentGrid.ActualWidth - 36;
        var glyph = RowGlyph.Visibility == Visibility.Visible
            ? RowGlyph.ActualWidth + 22
            : 0;
        var chevron = ReserveChevronColumn ? 20 : 0;
        if (!_stackedInline)
        {
            var desired = _actionButtonsPanel?.DesiredSize.Width ?? 0;
            if (desired <= 0)
            {
                desired = EditorHost.DesiredSize.Width;
            }
            if (desired > 0)
            {
                _inlineEditorWidth = SettingsShellRowLayout.InlineEditorCap(desired);
            }
        }
        if (_inlineEditorWidth <= 0)
        {
            return;
        }
        var stack = SettingsShellRowLayout.ShouldStack(
            _stackedInline, available, _inlineEditorWidth, RowLabel.DesiredSize.Width, glyph + chevron);
        if (stack == _stackedInline)
        {
            return;
        }
        _stackedInline = stack;
        if (stack)
        {
            Grid.SetRow(EditorHost, 1);
            Grid.SetColumn(EditorHost, 1);
            Grid.SetColumnSpan(EditorHost, 2);
            EditorHost.Margin = new Thickness(0, 8, 0, 0);
            EditorHost.HorizontalContentAlignment = _actionPanel is null
                ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            EditorHost.MaxWidth = double.PositiveInfinity;
            if (_actionPanel is not null)
            {
                _actionPanel.HorizontalAlignment = HorizontalAlignment.Left;
                _actionButtonsPanel!.HorizontalAlignment = HorizontalAlignment.Left;
                if (_actionStatusText is not null)
                {
                    _actionStatusText.HorizontalAlignment = HorizontalAlignment.Left;
                }
            }
        }
        else
        {
            Grid.SetRow(EditorHost, 0);
            Grid.SetColumn(EditorHost, 2);
            Grid.SetColumnSpan(EditorHost, 1);
            EditorHost.Margin = (Thickness)Application.Current.Resources["MpvShellRowControlMargin"];
            EditorHost.HorizontalContentAlignment = HorizontalAlignment.Right;
            EditorHost.MaxWidth = SettingsShellRowLayout.InlineEditorMaxWidth;
            if (_actionPanel is not null)
            {
                _actionPanel.HorizontalAlignment = HorizontalAlignment.Right;
                _actionButtonsPanel!.HorizontalAlignment = HorizontalAlignment.Right;
                if (_actionStatusText is not null)
                {
                    _actionStatusText.HorizontalAlignment = HorizontalAlignment.Right;
                }
            }
        }
    }

    /// <summary>
    /// A row whose right-hand control is an action: a button, its current state
    /// beneath it, and nothing else. <see cref="OptionActionKind.None"/> means
    /// the row only reports (the NVIDIA and DLSS 5 status rows), so it gets no
    /// button at all and its text is the live line the page refreshes.
    /// </summary>
    private void AddActionEditor(Option setting)
    {
        EditorHost.Visibility = Visibility.Visible;
        if (setting.ActionKind == OptionActionKind.Button)
        {
            _actionPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = (double)Application.Current.Resources["MpvSpaceCompact"],
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            _actionButtonsPanel = new SettingsFlowPanel
            {
                HorizontalSpacing = (double)Application.Current.Resources["MpvSpaceS"],
                VerticalSpacing = (double)Application.Current.Resources["MpvSpaceS"],
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            _actionButton = CreateActionButton(setting.ActionLabel, () =>
            {
                setting.ActionHandler?.Invoke(setting);
            });
            _actionButtonsPanel.Children.Add(_actionButton);

            if (setting.SecondaryActionLabel is { Length: > 0 } secondaryLabel)
            {
                _secondaryActionButton = CreateActionButton(secondaryLabel, () =>
                {
                    setting.SecondaryActionHandler?.Invoke(setting);
                });
                _actionButtonsPanel.Children.Add(_secondaryActionButton);
            }

            _actionPanel.Children.Add(_actionButtonsPanel);

            _actionStatusText = new TextBlock
            {
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Right,
                Text = setting.ActionStatus?.Invoke() ?? string.Empty,
            };
            _actionStatusText.Visibility = string.IsNullOrEmpty(_actionStatusText.Text)
                ? Visibility.Collapsed
                : Visibility.Visible;
            _actionPanel.Children.Add(_actionStatusText);

            EditorHost.Content = _actionPanel;
            EditorHost.HorizontalContentAlignment = HorizontalAlignment.Right;
            EditorHost.MaxWidth = SettingsShellRowLayout.InlineEditorMaxWidth;
            _adaptiveInline = true;
            ApplyActionEnabled(setting);
            return;
        }

        // Report-only row: the description IS the reading, and the page keeps it
        // current. Nothing to draw on the right, and no empty host either.
        EditorHost.Content = null;
        EditorHost.Visibility = Visibility.Collapsed;
    }

    private Button CreateActionButton(string? label, Action onClick)
    {
        var button = new Button
        {
            Content = label,
            MinWidth = 120,
            Style = (Style)Application.Current.Resources["MpvPageActionButtonStyle"],
        };
        if (label is { Length: > 0 })
        {
            AutomationProperties.SetName(button, label);
        }
        button.Click += (_, _) =>
        {
            onClick();
            RefreshActionStatus();
        };
        return button;
    }

    private void ApplyActionEnabled(Option setting)
    {
        if (_actionButton is not null)
        {
            _actionButton.IsEnabled = setting.IsEnabled;
        }
        if (_secondaryActionButton is not null)
        {
            _secondaryActionButton.IsEnabled = setting.IsEnabled;
        }
    }

    private void RefreshActionStatus()
    {
        if (_actionStatusText is not null && Item?.Setting is { } setting)
        {
            var text = setting.ActionStatus?.Invoke() ?? string.Empty;
            _actionStatusText.Text = text;
            _actionStatusText.Visibility = string.IsNullOrEmpty(text)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    /// <summary>
    /// Re-reads the value after something other than this editor wrote it (the
    /// DLSS 5 hub turning the switch off when the enhancement falls back), and
    /// refreshes an action row's state line. Only explicit notifications are
    /// honoured: re-reading on every property change would fight a slider that
    /// is being dragged.
    /// </summary>
    private void OnSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == Option.ValueChanged)
        {
            RefreshDescription();
            Editor?.ReloadValue();
        }
        else if (e.PropertyName is nameof(Option.Description) or nameof(Option.CardDescription) or nameof(Option.Label))
        {
            // The NVIDIA and DLSS 5 status rows publish their reading through
            // Description, which notifies: the row re-reads it here so the
            // sentence on screen is the current one, not the one it was built
            // with.
            RefreshDescription();
        }
        else if (e.PropertyName == Option.ActionStatusChanged)
        {
            RefreshActionStatus();
        }
        else if (e.PropertyName == nameof(Option.Busy))
        {
            ApplyBusy((sender as Option)?.Busy is true);
        }
        else if (e.PropertyName == nameof(Option.IsEnabled))
        {
            if (sender is Option setting)
            {
                ApplyActionEnabled(setting);
            }
        }
        else if (e.PropertyName == nameof(Option.IsVisible))
        {
            Visibility = (sender as Option)?.IsVisible is false
                ? Visibility.Collapsed : Visibility.Visible;
            ApplicabilityChanged?.Invoke();
        }
    }

    /// <summary>
    /// Swaps the editor for a spinner while the row's own action is running. The
    /// editor is collapsed rather than disabled: a disabled switch reads as "this
    /// value is unavailable", which is the wrong sentence halfway through a
    /// verification the user just asked for.
    /// </summary>
    private void ApplyBusy(bool busy)
    {
        BusyRing.IsActive = busy;
        BusyRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        // A text-only row has no editor to bring back: visible here would be an
        // empty 12 DIP host that shrinks the label column for nothing.
        EditorHost.Visibility = busy || EditorHost.Content is null
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    /// <summary>
    /// Re-reads the label and the description from the option.
    ///
    /// The NVIDIA status rows publish their reading through
    /// <see cref="Option.Description"/>, which notifies; without this the row
    /// would keep the sentence it was built with, which is how a status card
    /// starts reporting the past.
    /// </summary>
    internal void RefreshDescription()
    {
        if (Item is not { } item)
        {
            return;
        }

        RowLabel.Text = item.TitleText;
        var description = item.DescriptionText;
        RowDescription.Text = description ?? string.Empty;
        RowDescription.Visibility = string.IsNullOrWhiteSpace(description)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void RowButton_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
        {
            NavigationRequested?.Invoke(this, item);
        }
    }
}
