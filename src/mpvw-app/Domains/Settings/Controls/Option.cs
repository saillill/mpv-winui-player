using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// A selectable option value: <see cref="Value"/> is the value stored/sent to mpv,
/// <see cref="Label"/> is the localized text shown in the settings UI.
/// </summary>
public sealed class OptionChoice
{
    public OptionChoice(string value, string label)
    {
        Value = value;
        Label = label;
    }

    public string Value { get; }
    public string Label { get; }
}

public enum OptionActionKind
{
    None,
    Button,
}

/// <summary>A checkbox entry used by <see cref="OptionType.CheckList"/> options.</summary>
public sealed class OptionCheckItem
{
    public OptionCheckItem(string value, string label, bool isChecked, string? glyph = null, string? group = null, string? target = null)
    {
        Value = value;
        Label = label;
        IsChecked = isChecked;
        Glyph = glyph;
        Group = group;
        Target = target;
    }

    public string Value { get; }
    public string Label { get; }
    public bool IsChecked { get; set; }
    public string? Glyph { get; }

    /// <summary>Optional localized caption shown above the first item of a group.</summary>
    public string? Group { get; }

    /// <summary>Optional secondary line shown under the checkbox label (e.g. profile-desc).</summary>
    public string? Description { get; set; }

    /// <summary>Optional target key the item writes to (e.g. a per-style setting).</summary>
    public string? Target { get; set; }
}

/// <summary>A selectable layout preview shown by <see cref="OptionType.Layout"/> options.</summary>
public sealed class OptionLayoutChoice
{
    public OptionLayoutChoice(string value, string label, string? description = null)
    {
        Value = value;
        Label = label;
        Description = description;
    }

    public string Value { get; }
    public string Label { get; }
    public string? Description { get; }
}

public sealed class Option : INotifyPropertyChanged
{
    public const string GroupOtherKey = "other";
    public string Key { get; set; } = string.Empty;
    internal SettingDescriptor? Descriptor { get; set; }

    /// <summary>
    /// Row title. Notifies, because the settings rows now bind it directly.
    ///
    /// It used to be a bare auto-property: the renderers copied it into their
    /// own TextBlocks from a DependencyProperty callback, so nothing needed a
    /// notification. A `{x:Bind ... Mode=OneWay}` in the row template does --
    /// on a language switch the text has to change without rebuilding the tree,
    /// and an auto-property raises nothing.
    /// </summary>
    public string Label
    {
        get => _label;
        set => Set(ref _label, value);
    }
    private string _label = string.Empty;

    public string GroupKey
    {
        get; set;
    } = GroupOtherKey;

    public string GroupLabel
    {
        get; set;
    } = string.Empty;

    /// <summary>
    /// Category caption, and the string rows are filtered by.
    ///
    /// It is both a display string and a key: the sidebar, the per-category
    /// reset and the row filter all compare against it. A language switch
    /// changes it, which is why it notifies -- and why an in-place refresh has
    /// to re-caption every row before anything reads it again.
    /// </summary>
    public string Category
    {
        get => _category;
        set => Set(ref _category, value);
    }
    private string _category = "General";

    /// <summary>
    /// True when the option's section is an advanced/complex one that stays
    /// behind a section entry card; false (common) options are laid out
    /// directly on the category overview page.
    /// </summary>
    public bool AdvancedSection
    {
        get; set;
    }

    /// <summary>Placeholder text shown when the value is empty (e.g. the built-in default path).</summary>
    public string? Placeholder
    {
        get; set;
    }

    /// <summary>Returns an error message when a free-text value cannot be committed.</summary>
    public Func<string, string?>? TextValidation { get; set; }

    /// <summary>Explanatory text, shown as the row's second line.</summary>
    public string? Description
    {
        get => _description;
        set => Set(ref _description, value);
    }
    private string? _description;

    public string? CardDescription => (Warning, Description) switch
    {
        (null, var description) => description,
        (var warning, null or "") => warning,
        (var warning, var description) => $"{warning}\n{description}",
    };

    /// <summary>Localized display choices. When set, takes precedence over <see cref="Options"/>.</summary>
    public IList<OptionChoice>? Choices
    {
        get; set;
    }

    /// <summary>Lazily builds localized choices (e.g. runtime audio devices). Called when the control is (re)bound.</summary>
    public Func<IList<OptionChoice>>? ChoicesProvider
    {
        get; set;
    }

    /// <summary>Whether the list control adds a "Custom" entry for arbitrary values. Disabled when the presets cover every legal value.</summary>
    public bool AllowCustom
    {
        get; set;
    } = true;

    /// <summary>Show a "Browse..." button that opens the system folder picker.</summary>
    public bool PickFolder
    {
        get; set;
    }

    /// <summary>Show a "Browse..." button that opens the system file picker (fonts, etc.).</summary>
    public bool PickFile
    {
        get; set;
    }

    /// <summary>Show an "Open" button that opens the folder in File Explorer.</summary>
    public bool OpenFolder
    {
        get; set;
    }

    /// <summary>File extensions offered by the picker when <see cref="PickFile"/> is true.</summary>
    public string[]? FileTypeFilter
    {
        get; set;
    }

    /// <summary>Relative local-data folder opened by "Open" when the input is empty.</summary>
    public string? FallbackOpenFolder
    {
        get; set;
    }

    /// <summary>Separator used to join multi-entry list values (";" by default).</summary>
    public char ListSeparator
    {
        get; set;
    } = ';';

    /// <summary>
    /// Optional section caption used to split a category into topic groups.
    ///
    /// Notifies because it is also the string rows are grouped by, and a
    /// language switch changes it on every row. Two comparisons read it
    /// (`SettingsPage.Options.cs`), and both run against rows that have already
    /// been re-captioned, so they see consistent values either way.
    /// </summary>
    public string? Section
    {
        get => _section;
        set => Set(ref _section, value);
    }
    private string? _section;

    /// <summary>Marks the first option of a section; the list renders a separate section caption row above it.</summary>
    public bool ShowSectionHeader
    {
        get; set;
    }

    /// <summary>Localized explanation when another setting or mpv.conf affects this option.</summary>
    public string? Warning
    {
        get => _warning;
        set => Set(ref _warning, value);
    }
    private string? _warning;

    /// <summary>Whether the option can be changed in the current state (mutually exclusive options).</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set => Set(ref _isEnabled, value);
    }
    private bool _isEnabled = true;

    /// <summary>Whether the option is shown at all (ineffective options are hidden, not just disabled).</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => Set(ref _isVisible, value);
    }
    private bool _isVisible = true;

    /// <summary>
    /// True when <see cref="IsVisible"/> is false because the *user* hid this
    /// row in the customize mode, rather than because the app judged it
    /// ineffective. Only the user's own hide is reversible from the UI, so the
    /// two reasons cannot share one flag: offering "show again" on a row the
    /// app hid would promise something the app would immediately undo.
    /// </summary>
    public bool IsHiddenByUser
    {
        get => _isHiddenByUser;
        set
        {
            Set(ref _isHiddenByUser, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CardOpacity)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HiddenBadgeVisibility)));
        }
    }
    private bool _isHiddenByUser;

    /// <summary>
    /// True when this row is hidden because its *folder* was hidden, rather than
    /// by a hide on the row itself.
    ///
    /// The two states behave identically for the card (both are set aside), but
    /// the folder's own header has to know whether it is offering "hide" or
    /// "show again", and one flag cannot answer that for a whole folder.
    /// </summary>
    public bool IsHiddenSection { get; set; }

    /// <summary>
    /// Row opacity while customize mode is listing hidden rows: a hidden card
    /// stays readable but visibly set aside, so "this is hidden" is legible
    /// without a badge. WinUI x:Bind cannot apply a converter here, hence the
    /// computed property.
    /// </summary>
    public double CardOpacity => _isHiddenByUser ? 0.45 : 1.0;

    /// <summary>
    /// Visibility of the "Hidden" badge on the customize card. Opacity alone
    /// made a hidden row only paler, which is easy to read as disabled rather
    /// than set aside; the badge names the state and stays outside the dimmed
    /// content so it is never faded with the text it explains.
    /// </summary>
    public Microsoft.UI.Xaml.Visibility HiddenBadgeVisibility =>
        _isHiddenByUser ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>Read-only display (e.g. shortcut bindings); the value can still be selected and copied.</summary>
    public bool ReadOnly
    {
        get; set;
    }

    /// <summary>Clicking the read-only value starts key capture and rebinds the shortcut.</summary>
    public bool KeyCaptureEditable
    {
        get; set;
    }

    /// <summary>Default key from the bundled input.conf, used by the per-row reset.</summary>
    public string? KeyCaptureDefault
    {
        get; set;
    }

    /// <summary>Called after a new key is captured (option, new key).</summary>
    public Action<Option, string>? KeyCaptureReplaced
    {
        get; set;
    }

    /// <summary>Restores this binding to its default key.</summary>
    public Action<Option>? KeyCaptureReset
    {
        get; set;
    }

    /// <summary>Extra row behavior for <see cref="OptionType.Action"/> options.</summary>
    public OptionActionKind ActionKind
    {
        get; set;
    }

    /// <summary>Localized text for the action button.</summary>
    public string? ActionLabel
    {
        get; set;
    }

    /// <summary>Invoked when the action button is pressed.</summary>
    public Action<Option>? ActionHandler
    {
        get; set;
    }

    /// <summary>Live status text for the action row (captured key, operation result).</summary>
    public Func<string>? ActionStatus
    {
        get; set;
    }

    /// <summary>
    /// Localized text for a second action button, for a row that offers the same
    /// job two ways. Null on every row that has only one.
    ///
    /// <para>A second handler rather than a list: the rows that need this need
    /// exactly two, and the button pair sits in one grid column beside the
    /// description, so the control only has to know about "one more".</para>
    /// </summary>
    public string? SecondaryActionLabel
    {
        get; set;
    }

    /// <summary>Invoked when the row's second action button is pressed.</summary>
    public Action<Option>? SecondaryActionHandler
    {
        get; set;
    }

    /// <summary>Checkbox entries for <see cref="OptionType.CheckList"/> options.</summary>
    public IList<OptionCheckItem>? CheckItems
    {
        get; set;
    }

    /// <summary>Lazily rebuilds checklist entries (e.g. per selected layout style).</summary>
    public Func<IList<OptionCheckItem>>? CheckItemsProvider
    {
        get; set;
    }

    /// <summary>Rebuilds checklist entries for an explicitly named variant
    /// (layout cards pass the selected style so each card edits its own data).</summary>
    public Func<string, IList<OptionCheckItem>>? CheckItemsProviderForStyle
    {
        get; set;
    }

    /// <summary>Layout presets for <see cref="OptionType.Layout"/> options.</summary>
    public IList<OptionLayoutChoice>? LayoutChoices
    {
        get; set;
    }

    /// <summary>Raised when a checklist entry is toggled (option, value, checked, target key).</summary>
    public Action<Option, string, bool, string?>? CheckChanged
    {
        get; set;
    }

    /// <summary>Localized text for the optional Apply button shown inside the expanded panel.</summary>
    public string? CheckApplyLabel
    {
        get; set;
    }

    /// <summary>Invoked when the expanded panel's Apply button is pressed.</summary>
    public Action<Option>? CheckApplyHandler
    {
        get; set;
    }

    /// <summary>Localized expand/collapse button text for checklist rows.</summary>
    public string? CheckExpandLabel
    {
        get; set;
    }

    public string? CheckCollapseLabel
    {
        get; set;
    }

    public OptionType Type
    {
        get; set;
    }

    public double? Min
    {
        get; set;
    }
    public double? Max
    {
        get; set;
    }
    public double? Step
    {
        get; set;
    }

    /// <summary>
    /// True while the row's own action is running and the value cannot be
    /// changed yet (the DLSS 5 switch while one frame is being verified).
    ///
    /// <para>A separate flag from <see cref="IsEnabled"/> instead of a disable
    /// with no explanation: a disabled switch and a finished-looking switch look
    /// the same, and the busy row has to say "something is happening" -- a
    /// spinner, not a control that silently refuses. Notifies because the row
    /// swaps its editor for the spinner on this flag.</para>
    /// </summary>
    public bool Busy
    {
        get => _busy;
        set => Set(ref _busy, value);
    }
    private bool _busy;

    /// <summary>
    /// A one-shot request for the component centre to expand and focus one local
    /// entry after it opens. It is set by the DLSS 5 detail's navigation card,
    /// consumed by <c>ComponentCenterControl</c>, and cleared by the page when
    /// the user leaves the component centre before it loads. It is deliberately
    /// not persisted and raises no notification: it describes the next view, not
    /// the option's value.
    /// </summary>
    public string? PendingComponentCenterFocus { get; set; }

    /// <summary>
    /// Draw the numeric range as a slider beside the number box, instead of the
    /// number box alone.
    ///
    /// <para>Opt in, not the default: most numeric rows here are precise values
    /// (a gain, a crop offset, a cache size) where a slider would only add an
    /// imprecise way to set them. A bounded scale with round steps -- the DLSS 5
    /// strength is 0 to 100 in fives -- is the case a slider is for.</para>
    /// </summary>
    public bool RangeSlider
    {
        get; set;
    }

    public IList<string>? Options
    {
        get; set;
    }

    /// <summary>Localized captions used by the inline customize-mode row.</summary>
    public OptionEditText Edit { get; } = new();

    /// <summary>
    /// Stable id of the section (2nd-level folder) this row sits in. Section
    /// captions are localized, so ordering and "move into folder" key on this
    /// instead of on <see cref="Section"/>.
    /// </summary>
    public string? SectionId { get; set; }

    /// <summary>
    /// Purpose group of a runtime shortcut row (playback, navigation, volume,
    /// speed, video, audio, subtitle, filters, tools, view, screenshot or other).
    /// Presentation only: it is derived from the live input.conf comment and
    /// never changes the row's key, command or rebinding identity.
    /// </summary>
    public string? ShortcutGroupKey { get; set; }

    /// <summary>
    /// True when <see cref="Section"/> is a folder the user created rather than
    /// one the app defines.
    ///
    /// It is a flag rather than something callers work out from the caption,
    /// because a built-in folder's caption is renamable: once it is renamed it
    /// no longer matches anything in AppLang, and a caption test would then
    /// offer to *delete* a folder the app owns. The page knows which folders are
    /// its own, so it says so here once.
    /// </summary>
    public bool IsCustomSection { get; set; }

    public bool AllowEmpty
    {
        get; set;
    }

    public Func<object>? Getter
    {
        get; set;
    }

    public Action<object>? Setter
    {
        get; set;
    }

    /// <summary>Single-value reset for settings whose backing store is not an AppSettings property.</summary>
    public Action? ResetAction
    {
        get; set;
    }

    /// <summary>
    /// Name of the notification raised when a row's action result line is
    /// ready. It is not a property: the text itself lives in the page's
    /// per-row dictionary and is pulled through <see cref="ActionStatus"/>.
    /// The event exists so the one row that produced a result can re-read it,
    /// instead of the page rebuilding every card in the list to publish one
    /// line — and instead of the line surviving on whichever container the
    /// list happened to recycle next.
    /// </summary>
    public const string ActionStatusChanged = nameof(ActionStatusChanged);

    /// <summary>
    /// Name of the notification that says the row's VALUE changed outside its
    /// own editor.
    ///
    /// <para>Separate from the ordinary property notifications on purpose. An
    /// editor owns its value while the user is using it; the only thing that
    /// should make it re-read is a writer the user cannot see -- the DLSS 5 hub
    /// switching the enhancement off when the preview loop falls back. Firing
    /// this on every change would make a slider reload itself mid-drag.</para>
    /// </summary>
    public const string ValueChanged = nameof(ValueChanged);

    /// <summary>Tells the row's control to re-read its value from the getter.</summary>
    public void NotifyValueChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(ValueChanged));

    /// <summary>Tells the row's own control to re-read its result line.</summary>
    public void NotifyActionStatusChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(ActionStatusChanged));

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            if (name is nameof(Warning) or nameof(Description))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CardDescription)));
            }
        }
    }

    /// <summary>
    /// The caption, matching what the row shows.
    ///
    /// UIA falls back to ToString() for a list row that sets no accessible name,
    /// and the default is the type name -- so option rows were announced as
    /// "mpv_winui.Domains.Settings.Controls.Option".
    /// </summary>
    public override string ToString() => Label;
}
