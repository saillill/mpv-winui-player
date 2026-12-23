using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace mpv_winui.Infrastructure.Controls;

/// <summary>
/// A Slider that never consumes the mouse wheel. By not calling the base
/// OnPointerWheelChanged (which changes Value), the unhandled routed event
/// reaches the single parent ScrollViewer and scrolls the panel exactly once.
/// Keyboard arrows, typing in the sibling NumberBox and pointer dragging still
/// use the stock Slider behavior and template.
/// </summary>
public sealed partial class WheelSafeSlider : Slider
{
    public WheelSafeSlider()
    {
        DefaultStyleKey = typeof(WheelSafeSlider);
    }

    protected override void OnPointerWheelChanged(PointerRoutedEventArgs e)
    {
        // Intentionally do not call base and do not mark handled: the parent
        // PageScroll is the only scroll owner.
    }
}
