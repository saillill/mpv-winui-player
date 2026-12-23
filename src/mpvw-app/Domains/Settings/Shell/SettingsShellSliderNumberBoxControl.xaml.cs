using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using mpv_winui.Domains.Settings.Controls;
using System;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// Slider plus number box over one option value.
///
/// <para>Both directions are live: dragging the slider moves the number, typing a
/// number moves the slider, and either one writes the option. Writes are throttled
/// while the thumb is being dragged -- the DLSS 5 strength setter rewrites a
/// preference file, and a drag produces dozens of values per second -- and
/// flushed when the thumb is released, so the value mpv gets is the one the user
/// stopped on and not one from the middle of the gesture.</para>
/// </summary>
public sealed partial class SettingsShellSliderNumberBoxControl : OptionControlBase
{
    private readonly DispatcherTimer _writeTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private bool _loading;
    private bool _dirty;
    private double _pending;
    private bool _canReset;

    internal event EventHandler? ResetRequested;

    internal void SetResetAvailable(bool available)
    {
        _canReset = available;
        ResetButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        ResetButton.IsEnabled = available;
    }

    public SettingsShellSliderNumberBoxControl()
    {
        InitializeComponent();

        Slider.ValueChanged += (_, args) =>
        {
            if (_loading)
            {
                return;
            }

            SetNumber(args.NewValue);
            _pending = args.NewValue;
            _dirty = true;
            _writeTimer.Stop();
            _writeTimer.Start();
        };

        NumberBox.ValueChanged += (_, args) =>
        {
            if (_loading || double.IsNaN(args.NewValue))
            {
                return;
            }

            SetSlider(args.NewValue);
            // A typed or stepped value is a decision, not a gesture in progress:
            // write it now rather than on the next tick.
            Write(args.NewValue);
        };

        Slider.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => Flush()), true);
        Slider.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => Flush()), true);
        _writeTimer.Tick += (_, _) => Flush();
        ResetButton.Click += (_, _) =>
        {
            if (_canReset)
            {
                ResetRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    protected override void OnSettingChanged(Option? oldValue, Option? newValue)
    {
        if (newValue is null)
        {
            return;
        }

        IsEnabled = newValue.IsEnabled;
        LabelText.Text = newValue.Label;
        DescriptionText.Text = newValue.Description ?? string.Empty;
        DescriptionText.Visibility = string.IsNullOrWhiteSpace(newValue.Description)
            ? Visibility.Collapsed : Visibility.Visible;
        var resetLabel = string.Format(AppContext.AppLang.ResetFieldFormat, newValue.Label);
        AutomationProperties.SetName(ResetButton, resetLabel);
        ToolTipService.SetToolTip(ResetButton, resetLabel);
        // The number box is a focusable control with no text of its own; without
        // a name a screen reader reaches it and announces "0" with no context.
        AutomationProperties.SetName(NumberBox, newValue.Label);
        ToolTipService.SetToolTip(NumberBox, newValue.Label);

        _loading = true;
        try
        {
            var min = newValue.Min ?? 0;
            var max = newValue.Max ?? 100;
            var step = newValue.Step ?? 1;

            Slider.Minimum = min;
            Slider.Maximum = max;
            Slider.StepFrequency = step;
            Slider.SmallChange = step * 4;
            Slider.LargeChange = step * 10;

            NumberBox.Minimum = min;
            NumberBox.Maximum = max;
            NumberBox.SmallChange = step;

            var current = newValue.Getter?.Invoke();
            var value = current switch
            {
                double d => d,
                int i => i,
                _ => min,
            };
            Slider.Value = value;
            NumberBox.Value = value;
        }
        finally
        {
            _loading = false;
        }
    }

    protected override void OnOptionStateChanged() => IsEnabled = Setting?.IsEnabled ?? true;

    private void SetNumber(double value)
    {
        _loading = true;
        try
        {
            NumberBox.Value = value;
        }
        finally
        {
            _loading = false;
        }
    }

    private void SetSlider(double value)
    {
        _loading = true;
        try
        {
            Slider.Value = value;
        }
        finally
        {
            _loading = false;
        }
    }

    private void Write(double value)
    {
        _dirty = false;
        ErrorText.Visibility = Visibility.Collapsed;
        Setting?.Setter?.Invoke(value);
    }

    private void Flush()
    {
        _writeTimer.Stop();
        if (!_dirty)
        {
            return;
        }

        Write(_pending);
    }

    public override (bool IsValid, string? ErrorMessage) Validate()
    {
        var value = Slider.Value;
        if (Setting?.Min is { } min && value < min)
        {
            return (false, string.Format(AppContext.AppLang.ValidationMinValue, min));
        }
        if (Setting?.Max is { } max && value > max)
        {
            return (false, string.Format(AppContext.AppLang.ValidationMaxValue, max));
        }
        return (true, null);
    }
}
