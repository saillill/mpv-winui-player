using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Settings.Shell;
using mpv_winui.Infrastructure.Common.View;
using System;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// One single-layer card of the component centre, built to the same visual
/// vocabulary as the shared settings shell: the 4 DIP-radius card surface, the
/// 18/10 inner padding, a wrapping title/description stack, a status line and a
/// consistent right-hand action rail. The action rail moves under the text when
/// the card is narrow; a long progress or error message wraps inside the card.
/// </summary>
internal sealed partial class ComponentCard : UserControl
{
    private const double NarrowHeaderWidth = 490;

    private readonly Grid _header;
    private readonly StackPanel _textPanel;
    private readonly TextBlock _titleText;
    private readonly TextBlock _descriptionText;
    private readonly TextBlock _statusText;
    private readonly TextBlock _noteText;
    private readonly SettingsFlowPanel _actionsPanel;
    private readonly ProgressBar _progress;
    private bool _narrow;
    internal Button? Primary { get; set; }
    internal string Description { get; }

    internal ComponentCard(string title, string description, string glyph)
    {
        Description = description;
        var resources = Application.Current.Resources;
        _titleText = new TextBlock
        {
            Text = title,
            Style = (Style)resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        _descriptionText = new TextBlock
        {
            Text = description,
            Style = (Style)resources["MpvShellRowDescriptionStyle"],
            Visibility = string.IsNullOrWhiteSpace(description) ? Visibility.Collapsed : Visibility.Visible,
        };
        _statusText = new TextBlock
        {
            Style = (Style)resources["MpvShellRowDescriptionStyle"],
            Visibility = Visibility.Collapsed,
        };
        _noteText = new TextBlock
        {
            Style = (Style)resources["MpvShellRowDescriptionStyle"],
            Visibility = Visibility.Collapsed,
        };

        _textPanel = new StackPanel
        {
            Spacing = (double)resources["MpvSpaceXxs"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        var icon = new FontIcon { Glyph = glyph, FontSize = 20, VerticalAlignment = VerticalAlignment.Center };
        _textPanel.Children.Add(_titleText);
        _descriptionText.Visibility = Visibility.Collapsed;
        _textPanel.Children.Add(_descriptionText);
        _textPanel.Children.Add(_statusText);
        _textPanel.Children.Add(_noteText);

        _actionsPanel = new SettingsFlowPanel
        {
            HorizontalSpacing = (double)resources["MpvSpaceS"],
            VerticalSpacing = (double)resources["MpvSpaceS"],
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Visibility = Visibility.Collapsed,
        };

        _progress = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(18, 0, 18, 8),
        };
        AutomationProperties.SetName(_progress, title);

        _header = new Grid
        {
            Padding = (Thickness)resources["MpvShellRowPadding"],
            ColumnSpacing = 12,
        };
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _header.Children.Add(icon);
        _header.Children.Add(_textPanel);
        Grid.SetColumn(_textPanel, 1);
        Grid.SetRow(_textPanel, 0);
        _header.Children.Add(_actionsPanel);
        Grid.SetColumn(_actionsPanel, 2);
        Grid.SetRow(_actionsPanel, 0);

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.Children.Add(_header);
        Grid.SetRow(_header, 0);
        content.Children.Add(_progress);
        Grid.SetRow(_progress, 1);
        Content = new Border
        {
            Style = (Style)resources["MpvShellCardStyle"],
            Child = content,
        };
        AutomationProperties.SetName(this, title);
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    internal SettingsFlowPanel Actions => _actionsPanel;

    internal bool Matches(string query) =>
        _titleText.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || _descriptionText.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    internal void ShowDescription(bool visible) =>
        _descriptionText.Visibility = visible && Description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    internal void SetStatus(string? status, bool critical = false)
    {
        _statusText.Text = status ?? string.Empty;
        _statusText.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
        _statusText.Style = (Style)Application.Current.Resources[
            critical ? "MpvShellCriticalDescriptionStyle" : "MpvShellRowDescriptionStyle"];
    }

    internal void SetNote(string? note, bool critical = false)
    {
        _noteText.Text = note ?? string.Empty;
        _noteText.Visibility = string.IsNullOrWhiteSpace(note) ? Visibility.Collapsed : Visibility.Visible;
        _noteText.Style = (Style)Application.Current.Resources[
            critical ? "MpvShellCriticalDescriptionStyle" : "MpvShellRowDescriptionStyle"];
    }

    internal void SetProgress(bool visible, bool indeterminate, double value)
    {
        _progress.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _progress.IsIndeterminate = visible && indeterminate;
        if (!indeterminate)
        {
            _progress.Value = Math.Clamp(value, 0, 100);
        }
    }

    internal void RefreshActionsLayout()
    {
        var hasActions = _actionsPanel.Children.Count > 0;
        _actionsPanel.Visibility = hasActions ? Visibility.Visible : Visibility.Collapsed;
        UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        var narrow = ActualWidth > 0 && ActualWidth < NarrowHeaderWidth;
        if (narrow == _narrow)
        {
            return;
        }

        _narrow = narrow;
        if (narrow)
        {
            // Below the threshold the action rail drops under the text so a
            // button label is never clipped by the title column and the
            // SettingsFlowPanel can keep any further actions on another line.
            Grid.SetRow(_actionsPanel, 1);
            Grid.SetColumn(_actionsPanel, 1);
            Grid.SetColumnSpan(_actionsPanel, 2);
            _actionsPanel.HorizontalAlignment = HorizontalAlignment.Left;
            _actionsPanel.Margin = new Thickness(0, 10, 0, 0);
        }
        else
        {
            Grid.SetRow(_actionsPanel, 0);
            Grid.SetColumn(_actionsPanel, 2);
            Grid.SetColumnSpan(_actionsPanel, 1);
            _actionsPanel.HorizontalAlignment = HorizontalAlignment.Right;
            _actionsPanel.Margin = new Thickness(0);
        }
    }
}
