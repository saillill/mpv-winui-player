using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using Windows.System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The panel's press-and-hold "original" button. It temporarily bypasses every
/// effect that can be put back without losing its owner state, shows the
/// untouched picture while held, and restores on release, focus loss, window
/// deactivation, page teardown or a pointer/touch cancel. A file change drops
/// the saved current-file chain instead of replaying it on the next file.
/// </summary>
public sealed partial class QuickControlPanel
{
    private readonly PlaybackCompare _compare = new();
    private bool _compareActive;
    private bool _compareKeyHeld;
    private string? _compareFooterBefore;

    private Button PanelCompareButton()
    {
        var lang = AppContext.AppLang;
        var button = new Button
        {
            Content = new TextBlock { Text = lang.QuickCompareHold, TextWrapping = TextWrapping.Wrap },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 40,
            Padding = new Thickness(10, 4, 10, 4),
        };
        DescribeField(button, lang.QuickCompareHold, false);
        AutomationProperties.SetAutomationId(button, "PlaybackCompareHold");
        ToolTipService.SetToolTip(button, lang.QuickCompareHoldHint);
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (_compareActive || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (BeginCompare())
            {
                button.CapturePointer(e.Pointer);
                e.Handled = true;
            }
        }), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            if (!_compareActive)
            {
                return;
            }

            button.ReleasePointerCapture(e.Pointer);
            EndCompare();
            e.Handled = true;
        }), true);
        button.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler((_, _) => EndCompare()), true);
        button.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) =>
        {
            if (!_compareKeyHeld) EndCompare();
        }), true);
        button.LostFocus += (_, _) => EndCompare();
        button.KeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Space or VirtualKey.Enter && !_compareKeyHeld)
            {
                if (BeginCompare())
                {
                    _compareKeyHeld = true;
                    e.Handled = true;
                }
            }
        };
        button.KeyUp += (_, e) =>
        {
            if (e.Key is VirtualKey.Space or VirtualKey.Enter && _compareKeyHeld)
            {
                _compareKeyHeld = false;
                EndCompare();
                e.Handled = true;
            }
        };
        return button;
    }

    private bool BeginCompare()
    {
        if (_compareActive || MediaPlayer is not { } player)
        {
            return false;
        }

        _compareFooterBefore = FooterRow.Text;
        _compareActive = true;
        _ = _compare.TryBegin(player);
        FooterRow.Text = AppContext.AppLang.QuickCompareHolding;
        if (App.Window is { } window)
        {
            window.Activated -= OnCompareWindowActivated;
            window.Activated += OnCompareWindowActivated;
        }

        return true;
    }

    private void OnCompareWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            EndCompare();
        }
    }

    /// <summary>Releases the hold and restores effects that are still in bypass state.</summary>
    internal void EndCompare()
    {
        _compareKeyHeld = false;
        if (!_compareActive)
        {
            return;
        }

        _compareActive = false;
        _compare.End();
        if (App.Window is { } window)
        {
            window.Activated -= OnCompareWindowActivated;
        }

        if (IsLoaded)
        {
            FooterRow.Text = _compareFooterBefore ?? FilterScopeText;
        }

        _compareFooterBefore = null;
    }

    /// <summary>
    /// A different file is starting. Drop the saved current-file filter chain
    /// without writing it over the next file; session switches still restore.
    /// </summary>
    internal void ForgetCompareForFileChange()
    {
        _compareKeyHeld = false;
        _compareActive = false;
        _compare.EndFile();
        if (App.Window is { } window)
        {
            window.Activated -= OnCompareWindowActivated;
        }

        _compareFooterBefore = null;
    }
}
