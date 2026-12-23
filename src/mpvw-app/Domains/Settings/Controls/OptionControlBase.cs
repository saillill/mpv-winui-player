using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;

namespace mpv_winui.Domains.Settings.Controls;

public abstract class OptionControlBase : UserControl
{
    /// <summary>Called when the option's Warning or IsEnabled changes; derived controls refresh their state.</summary>
    protected virtual void OnOptionStateChanged()
    {
    }

    public Option? Setting
    {
        get => (Option?)GetValue(SettingProperty);
        set => SetValue(SettingProperty, value);
    }

    public static readonly DependencyProperty SettingProperty =
        DependencyProperty.Register(nameof(Setting), typeof(Option),
            typeof(OptionControlBase), new PropertyMetadata(null, OnSettingChanged));

    private static void OnSettingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is OptionControlBase control)
        {
            control.DetachOption((Option?)e.OldValue);
            control.AttachOption((Option?)e.NewValue);
            control.OnSettingChanged((Option?)e.OldValue, (Option?)e.NewValue);
            control.OnOptionStateChanged();
        }
    }

    protected virtual void OnSettingChanged(Option? oldValue, Option? newValue)
    {
    }

    private void AttachOption(Option? option)
    {
        if (option is not null)
        {
            option.PropertyChanged += OnOptionPropertyChanged;
        }
    }

    private void DetachOption(Option? option)
    {
        if (option is not null)
        {
            option.PropertyChanged -= OnOptionPropertyChanged;
        }
    }

    private void OnOptionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Option.Warning) || e.PropertyName == nameof(Option.IsEnabled))
        {
            OnOptionStateChanged();
        }
        else if (e.PropertyName == Option.ActionStatusChanged)
        {
            // The row's own action finished and wrote its result. Only the row
            // that raised this re-reads it, so one action's line cannot appear
            // on any other card.
            OnOptionActionStatusChanged();
        }
    }

    /// <summary>
    /// Called when this row's action result has changed. The controls that can
    /// display one override it; the rest ignore it.
    /// </summary>
    protected virtual void OnOptionActionStatusChanged()
    {
    }

    public virtual (bool IsValid, string? ErrorMessage) Validate() => (true, null);

    /// <summary>
    /// Re-reads the value from the option without changing which option is
    /// bound.
    ///
    /// <para>The editor normally owns its value: it writes on every gesture and
    /// reads once, when it is attached. That is wrong for the few rows whose
    /// value can be changed by something else while the row is on screen -- the
    /// DLSS 5 switch is turned off by the preview loop when the enhancement falls
    /// back, and a switch left drawn as "on" would report a request as a result.
    /// The host calls this when the option raises
    /// <see cref="Option.ValueChanged"/>; the option raises it deliberately and
    /// not on every change, so a slider being dragged is never fought.</para>
    /// </summary>
    public void ReloadValue()
    {
        OnSettingChanged(null, Setting);
        OnOptionStateChanged();
    }

    protected static void ApplyText(TextBlock label, TextBlock description, Option option)
    {
        label.Text = option.Label;

        if (string.IsNullOrEmpty(option.Description))
        {
            description.Visibility = Visibility.Collapsed;
        }
        else
        {
            description.Text = option.Description;
            description.Visibility = Visibility.Visible;
        }
    }

}
