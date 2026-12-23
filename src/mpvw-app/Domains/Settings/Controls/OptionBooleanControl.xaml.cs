using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

namespace mpv_winui.Domains.Settings.Controls;

public sealed partial class OptionBooleanControl : OptionControlBase
{
    private bool _loading;

    public OptionBooleanControl()
    {
        InitializeComponent();
    }

    protected override void OnSettingChanged(Option? oldValue, Option? newValue)
    {
        if (newValue is not null)
        {
            // Bare Windows-settings switch: the control carries no on/off
            // captions at all — the track alone, right-aligned, does the job.
            ToggleSwitch.IsEnabled = newValue.IsEnabled;

            _loading = true;
            try
            {
                if (newValue.Getter is Func<object?> func)
                {
                    ToggleSwitch.IsOn = func() is bool value && value;
                }
            }
            finally
            {
                _loading = false;
            }
        }
    }
    /// <summary>
    /// Puts the state word beside the track, the way Windows Settings does.
    ///
    /// <para>Only the designed pages ask for this: a paragraph of switches in the
    /// classic list is denser without the caption, and the row's own label
    /// already says what is being switched. The fixed minimum width is what makes
    /// every switch on a page start at the same x -- the track is right-aligned,
    /// so the caption grows to the left of a stationary control instead of
    /// shifting it.</para>
    /// </summary>
    internal void ShowStateCaption(string on, string off)
    {
        // Default WinUI orders [switch][caption], which puts "开/关" after the
        // pill. The designed pages want Windows Settings' [开/关][switch], and
        // the track must stay on the row's right edge however wide the word is.
        // Applied here rather than in the control's XAML so the classic dense
        // list keeps the stock template.
        ToggleSwitch.Style = (Style)Application.Current.Resources["LeftContentToggleSwitchStyle"];
        ToggleSwitch.OnContent = on;
        ToggleSwitch.OffContent = off;
        ToggleSwitch.MinWidth = 96;
    }

    internal void NameSwitch(string caption, string key)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ToggleSwitch, caption);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(ToggleSwitch, "Switch_" + key);
        ToolTipService.SetToolTip(ToggleSwitch, caption);
    }

    public override (bool IsValid, string? ErrorMessage) Validate() => (true, null);

    protected override void OnOptionStateChanged()
    {
        ToggleSwitch.IsEnabled = Setting?.IsEnabled ?? true;
    }

    private void OnToggled(object sender, RoutedEventArgs e)
    {
        if (!_loading && Setting?.Setter is not null)
        {
            Setting?.Setter?.Invoke(ToggleSwitch.IsOn);
        }
    }
}
