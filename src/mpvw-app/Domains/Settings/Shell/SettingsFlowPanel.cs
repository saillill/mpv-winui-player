using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using Windows.Foundation;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// A left-aligned wrapping row for compact actions. WinUI's StackPanel does not
/// wrap, and an action row that clips its last button in a narrow window is a
/// real regression; this panel delegates the placement arithmetic to the pure
/// <see cref="FlowLayout"/> helper so that behaviour is tested without XAML.
/// </summary>
public sealed partial class SettingsFlowPanel : Panel
{
    public static readonly DependencyProperty HorizontalSpacingProperty = DependencyProperty.Register(
        nameof(HorizontalSpacing), typeof(double), typeof(SettingsFlowPanel),
        new PropertyMetadata(8d, OnSpacingChanged));

    public static readonly DependencyProperty VerticalSpacingProperty = DependencyProperty.Register(
        nameof(VerticalSpacing), typeof(double), typeof(SettingsFlowPanel),
        new PropertyMetadata(8d, OnSpacingChanged));

    public double HorizontalSpacing
    {
        get => (double)GetValue(HorizontalSpacingProperty);
        set => SetValue(HorizontalSpacingProperty, value);
    }

    public double VerticalSpacing
    {
        get => (double)GetValue(VerticalSpacingProperty);
        set => SetValue(VerticalSpacingProperty, value);
    }

    private static void OnSpacingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SettingsFlowPanel)d).InvalidateMeasure();

    private List<UIElement> VisibleChildren()
    {
        var visible = new List<UIElement>();
        foreach (var child in Children)
        {
            if (child.Visibility != Visibility.Collapsed)
            {
                visible.Add(child);
            }
        }

        return visible;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = VisibleChildren();
        var sizes = new List<FlowSize>(children.Count);
        foreach (var child in children)
        {
            var width = double.IsInfinity(availableSize.Width)
                ? double.PositiveInfinity
                : Math.Max(0, availableSize.Width);
            child.Measure(new Size(width, double.PositiveInfinity));
            sizes.Add(new FlowSize(child.DesiredSize.Width, child.DesiredSize.Height));
        }

        var result = FlowLayout.Arrange(sizes, availableSize.Width, HorizontalSpacing, VerticalSpacing);
        return new Size(result.Width, result.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = VisibleChildren();
        var sizes = new List<FlowSize>(children.Count);
        foreach (var child in children)
        {
            sizes.Add(new FlowSize(child.DesiredSize.Width, child.DesiredSize.Height));
        }

        var result = FlowLayout.Arrange(sizes, finalSize.Width, HorizontalSpacing, VerticalSpacing);
        for (var index = 0; index < children.Count && index < result.Rects.Count; index++)
        {
            var rect = result.Rects[index];
            children[index].Arrange(new Rect(rect.X, rect.Y, rect.Width, rect.Height));
        }

        return finalSize;
    }
}
