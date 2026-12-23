using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Playback;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Infrastructure.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using Windows.Foundation;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>One isolated draft per dialog. Only the owner's Apply action commits it.</summary>
public sealed partial class ControlBarCanvasControl : OptionControlBase
{
    private readonly PlayerControl _preview = PlayerControl.CreateAppearancePreview();
    private BarProfiles _original = null!;
    private BarProfile _draft = BarProfile.Default;
    private BarMode _mode;
    private bool _updating;
    private bool Inherited => _mode == BarMode.Fullscreen && Inherit.IsChecked == true;
    internal BarProfiles Result => _original.Replace(_mode, _draft, Inherited);

    public ControlBarCanvasControl() => InitializeComponent();

    internal void Open(BarProfiles original, BarMode mode)
    {
        var lang = AppContext.AppLang;
        _mode = mode;
        _original = original;
        _draft = original.For(mode);
        BarPreview.Child = _preview;
        Label(LayoutPicker, lang.BarStyle);
        AutomationProperties.SetName(WidthPicker, lang.BarWidth);
        ToolTipService.SetToolTip(WidthPicker, lang.BarWidth);
        Label(Section, lang.SettingsControlBarLayout);
        LayoutPicker.ItemsSource = new[] { lang.OptionValueControlBarClassic, lang.OptionValueControlBarModernX };
        WidthPicker.ItemsSource = new[] { lang.BarNormal, lang.BarNarrow };
        WidthPicker.SelectedIndex = 0;
        Section.ItemsSource = new[] { lang.BarLayout, lang.BarDisplay };
        Section.SelectedIndex = 0;
        ResetButton.Content = lang.BarDefault;
        Hint.Text = lang.SettingsControlBarCanvasHint;
        Inherit.Content = lang.BarFollowVideo;
        Inherit.Visibility = mode == BarMode.Fullscreen ? Visibility.Visible : Visibility.Collapsed;
        Inherit.IsChecked = mode == BarMode.Fullscreen && original.Fullscreen is null;
        Inherit.Click += (_, _) => Render();
        Section.SelectionChanged += (_, _) => ShowSection();
        WidthPicker.SelectionChanged += (_, _) => RefreshPreview();
        LayoutPicker.SelectionChanged += (_, _) =>
        {
            if (_updating || LayoutPicker.SelectedIndex < 0) return;
            _draft = _draft with { Layout = LayoutPicker.SelectedIndex == 1 ? "modernx" : "classic" };
            Render();
        };
        ResetButton.Click += (_, _) =>
        {
            _draft = _mode == BarMode.Fullscreen ? original.Video : BarProfile.Default;
            Inherit.IsChecked = _mode == BarMode.Fullscreen;
            Render();
        };
        Render();
    }

    internal void ShowError()
    {
        Status.Text = AppContext.AppLang.BarError;
        Status.Visibility = Visibility.Visible;
    }

    private static void Label(FrameworkElement element, string text, string? id = null)
    {
        AutomationProperties.SetName(element, text);
        if (id != null) AutomationProperties.SetAutomationId(element, id);
        ToolTipService.SetToolTip(element, text);
    }

    private void ShowSection()
    {
        Buttons.Visibility = Section.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        Display.Visibility = Section.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshPreview()
    {
        var commands = _preview.PreviewProfile(_mode, Inherited ? _original.Video : _draft, WidthPicker.SelectedIndex == 1 ? 500 : 1120);
        OverflowSummary.Text = AppContext.AppLang.ControlBarIconMore + "  " + commands;
        OverflowSummary.Visibility = commands.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Render()
    {
        _updating = true;
        try
        {
            var effective = Inherited ? _original.Video : _draft;
            LayoutPicker.SelectedIndex = effective.Layout == "modernx" ? 1 : 0;
            LayoutPicker.IsEnabled = !Inherited;
            Buttons.IsHitTestVisible = !Inherited;
            RenderRows(effective);
            RenderDisplay(effective.Options);
            RefreshPreview();
        }
        finally { _updating = false; }
    }

    private static Grid Row()
    {
        var grid = new Grid { ColumnSpacing = 6, MinHeight = 40 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return grid;
    }

    private void RenderRows(BarProfile profile)
    {
        Rows.Children.Clear();
        var lang = AppContext.AppLang;
        var kind = _mode == BarMode.Music ? ControlBarMediaKind.Audio : ControlBarMediaKind.Video;
        var layout = profile.Active;
        var order = ControlBarLayoutGrammar.ParseCustomOrder(layout.Order);
        var hidden = ControlBarLayoutGrammar.ParseHiddenIcons(layout.Hidden);
        var zones = ControlBarLayoutGrammar.ParseZones(layout.Zones);
        int Rank(BarRow row)
        {
            int index = order.FindIndex(id => StringComparer.OrdinalIgnoreCase.Equals(id, row.Id));
            return index < 0 ? int.MaxValue : index;
        }
        var rows = ControlBarIconCatalog.MovableButtons
            .Where(item => ControlBarButtonPolicy.IsAvailable(item.Id, kind, 1))
            .Select(item => new BarRow(item.Id, zones.GetValueOrDefault(item.Id,
                ControlBarIconCatalog.DefaultZone(profile.Layout, item.Id)), hidden.Contains(item.Id)))
            .OrderBy(row => row.Hidden ? 3 : row.Zone)
            .ThenBy(Rank)
            .ToList();
        foreach (var row in rows)
        {
            var (_, title, glyph) = ControlBarIconCatalog.Find(row.Id);
            var index = rows.IndexOf(row);
            var grid = Row();
            var left = new Grid { ColumnSpacing = 8 };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition());
            var grip = new Border
            {
                Width = 32, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Child = new FontIcon { Glyph = "\uE700", FontSize = 14 },
            };
            Label(grip, lang.BarDrag + " · " + title, "Drag_" + row.Id);
            if (!Inherited && !row.Hidden) BindDrag(grip, rows, index);
            else grip.Opacity = 0.25;
            left.Children.Add(grip);
            var icon = ControlBarIconCatalog.ApplyGlyphFont(new FontIcon { Glyph = glyph, FontSize = 16 }, row.Id);
            Grid.SetColumn(icon, 1);
            left.Children.Add(icon);
            var text = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTipService.SetToolTip(text, title);
            Grid.SetColumn(text, 2);
            left.Children.Add(text);
            grid.Children.Add(left);
            var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            Grid.SetColumn(controls, 1);
            grid.Children.Add(controls);
            foreach (int delta in new[] { -1, 1 })
            {
                int destination = index + delta;
                var move = new Button
                {
                    Content = new FontIcon { Glyph = delta < 0 ? "\uE70E" : "\uE70D", FontSize = 12 },
                    Width = 32, Height = 32, Padding = new Thickness(0),
                    IsEnabled = !Inherited && !row.Hidden && destination >= 0 && destination < rows.Count
                        && !rows[destination].Hidden && rows[destination].Zone == row.Zone,
                };
                Label(move, (delta < 0 ? lang.BarUp : lang.BarDown) + " · " + title,
                    (delta < 0 ? "Up_" : "Down_") + row.Id);
                move.Click += (_, _) => Move(rows, index, destination);
                controls.Children.Add(move);
            }
            var zone = new ComboBox
            {
                ItemsSource = new[] { lang.BarLeft, lang.BarRight, lang.BarHidden },
                SelectedIndex = row.Hidden ? 2 : row.Zone == 0 ? 0 : 1, Width = 104,
                IsEnabled = !Inherited,
            };
            Label(zone, title, "Zone_" + row.Id);
            zone.SelectionChanged += (_, _) =>
            {
                if (_updating || zone.SelectedIndex < 0 || Inherited) return;
                rows.RemoveAt(index);
                var next = row with { Hidden = zone.SelectedIndex == 2, Zone = zone.SelectedIndex switch
                    { 0 => 0, 1 => 2, _ => row.Zone } };
                rows.Add(next);
                SaveRows(rows, next.Id);
            };
            controls.Children.Add(zone);
            Rows.Children.Add(grid);
        }
    }

    private void SaveRows(List<BarRow> rows, string focusId)
    {
        _draft = _draft.WithActive(_draft.Active.WithRows(rows));
        _updating = true;
        try { RenderRows(_draft); }
        finally { _updating = false; }
        RefreshPreview();
        foreach (Grid row in Rows.Children)
        {
            var selector = (ComboBox)((StackPanel)row.Children[1]).Children[2];
            if (AutomationProperties.GetAutomationId(selector) == "Zone_" + focusId)
                selector.Focus(FocusState.Programmatic);
        }
    }

    private void Move(List<BarRow> rows, int source, int target)
    {
        if (source == target || target < 0 || rows[target].Hidden) return;
        var moved = rows[source] with { Zone = rows[target].Zone };
        rows.RemoveAt(source);
        rows.Insert(target, moved);
        SaveRows(rows, moved.Id);
    }

    private void BindDrag(Border grip, List<BarRow> rows, int source)
    {
        uint? pointer = null;
        int target = -1;
        void Highlight(int index)
        {
            if (target == index) return;
            if (target >= 0) ((Grid)Rows.Children[target]).Background = null;
            target = index;
            if (index >= 0) ((Grid)Rows.Children[index]).Background = ThemeResource.Brush(this, "SubtleFillColorSecondaryBrush");
        }
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed || !grip.CapturePointer(e.Pointer)) return;
            pointer = e.Pointer.PointerId;
            e.Handled = true;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (pointer != e.Pointer.PointerId) return;
            var p = e.GetCurrentPoint(Rows).Position;
            var hit = -1;
            if (p.X >= 0 && p.X <= Rows.ActualWidth)
                for (int i = 0; i < rows.Count && !rows[i].Hidden; i++)
                {
                    var row = (Grid)Rows.Children[i];
                    var top = row.TransformToVisual(Rows).TransformPoint(new Point()).Y;
                    if (p.Y >= top && p.Y <= top + row.ActualHeight) { hit = i; break; }
                }
            Highlight(hit);
            e.Handled = true;
        };
        grip.PointerCaptureLost += (_, _) => { pointer = null; Highlight(-1); };
        grip.PointerReleased += (_, e) =>
        {
            if (pointer != e.Pointer.PointerId) return;
            var destination = target;
            grip.ReleasePointerCapture(e.Pointer);
            Move(rows, source, destination);
            e.Handled = true;
        };
    }

    private void RenderDisplay(BarOptions options)
    {
        Display.Children.Clear();
        var lang = AppContext.AppLang;
        void Change(Func<BarOptions, BarOptions> update)
        {
            if (_updating || Inherited) return;
            _draft = _draft with { Options = update(_draft.Options) };
            RefreshPreview();
        }
        void Add(string name, Control control, string id)
        {
            var line = Row();
            line.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center });
            Label(control, name, id);
            Grid.SetColumn(control, 1);
            control.IsEnabled &= !Inherited;
            line.Children.Add(control);
            Display.Children.Add(line);
        }
        ToggleSwitch Toggle(string name, string id, bool value, Func<BarOptions, bool, BarOptions> update)
        {
            var toggle = new ToggleSwitch { IsOn = value, OnContent = "", OffContent = "", MinWidth = 0, Width = 52 };
            toggle.Toggled += (_, _) => Change(o => update(o, toggle.IsOn));
            Add(name, toggle, id);
            return toggle;
        }
        if (_mode != BarMode.Music)
        {
            var auto = Toggle(lang.BarAutoHide, "BarAutoHide", options.AutoHide, (o, v) => o with { AutoHide = v });
            var delay = new NumberBox { Minimum = 0.5, Maximum = 10, SmallChange = 0.5, LargeChange = 1,
                Value = options.DelayMs / 1000d, Width = 148, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
                IsEnabled = auto.IsOn };
            delay.ValueChanged += (_, e) =>
            {
                if (double.IsFinite(e.NewValue)) Change(o => o with { DelayMs = (int)Math.Round(e.NewValue * 1000) });
            };
            auto.Toggled += (_, _) => delay.IsEnabled = auto.IsOn && !Inherited;
            Add(lang.BarDelay, delay, "BarDelay");
        }
        Toggle(lang.BarRemaining, "BarRemaining", options.Remaining, (o, v) => o with { Remaining = v });
        if (_mode != BarMode.Music)
        {
            var preview = Toggle(lang.BarPreview, "BarPreview", options.Preview, (o, v) => o with { Preview = v });
            if (!AppContext.AppSetting.EnableVideoPreview && !AppContext.AppSetting.EnableVideoBuiltInPreview)
            {
                preview.IsEnabled = false;
                Display.Children.Add(new TextBlock { Text = lang.BarPreviewOff, TextWrapping = TextWrapping.Wrap });
            }
        }
        Toggle(lang.BarChapters, "BarChapters", options.Chapters, (o, v) => o with { Chapters = v });
        Toggle(lang.BarBuffer, "BarBuffer", options.Buffering, (o, v) => o with { Buffering = v });
        Toggle(lang.BarAB, "BarAB", options.AbLoop, (o, v) => o with { AbLoop = v });
        var background = new ComboBox { Width = 148, ItemsSource = new[] { lang.BarAutomatic, lang.BarSolid, lang.BarGradient },
            SelectedIndex = (int)options.Background };
        background.SelectionChanged += (_, _) =>
        {
            if (background.SelectedIndex >= 0)
                Change(o => o with { Background = (BarBackground)background.SelectedIndex });
        };
        Add(lang.BarBackground, background, "BarBackground");
        var opacity = new Slider { Width = 148, Minimum = 0, Maximum = 100, StepFrequency = 1, Value = options.Opacity };
        opacity.ValueChanged += (_, e) => Change(o => o with { Opacity = (int)e.NewValue });
        Add(lang.BarOpacity + " (%)", opacity, "BarOpacity");
    }
}
