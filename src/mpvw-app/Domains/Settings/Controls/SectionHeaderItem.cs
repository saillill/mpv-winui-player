namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// A settings category section caption rendered as its own list row,
/// separate from the option cards below it.
/// </summary>
public sealed class SectionHeaderItem
{
    public string Caption { get; set; } = string.Empty;

    public Microsoft.UI.Xaml.Thickness HeaderMargin { get; set; }

    /// <summary>
    /// One line saying what the section is for, shown under the caption.
    ///
    /// The section table has carried a description per section all along - the
    /// settings search reads it - and the browse list never showed it, so the
    /// only place it appeared was in a search result. The motion bench renders
    /// it, which is where the row design was agreed, and a caption on its own
    /// leaves a reader guessing what "Demuxer" or "Tone mapping" covers.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Bound by the header template; a section with no description
    /// collapses the line rather than reserving an empty one.</summary>
    public Microsoft.UI.Xaml.Visibility DescriptionVisibility =>
        string.IsNullOrEmpty(Description)
            ? Microsoft.UI.Xaml.Visibility.Collapsed
            : Microsoft.UI.Xaml.Visibility.Visible;

    /// <summary>
    /// Stable id of the folder this header opens (built-in section id, or the
    /// id of a folder the user created). Carried on the header so a rename or
    /// delete resolves to a stored id instead of the localized caption, which
    /// would orphan the change on the next language switch.
    /// </summary>
    public string? SectionId { get; set; }

    /// <summary>
    /// True for a folder the user created (and can therefore delete). Built-in
    /// sections are only movable, renamable and hideable.
    /// </summary>
    public bool IsCustom { get; set; }

    /// <summary>
    /// True when the folder is hidden: its cards are set aside and the header is
    /// only on screen because the customize pane is listing hidden things. The
    /// header then offers to bring the folder back instead of hiding it again.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Caption of the folder's hide entry. One menu slot covers both
    /// directions, so a hidden folder offers a way back rather than offering to
    /// hide itself a second time.
    /// </summary>
    public string HideToggleCaption =>
        IsHidden ? AppContext.AppLang.CustomizeUnhideSection : AppContext.AppLang.CustomizeHideSection;

    /// <summary>
    /// Visibility of the "Hidden" badge on the pane's folder heading. Same
    /// explicit state the tree node and the option card show; a faded heading
    /// alone was too easy to read as merely disabled.
    /// </summary>
    public Microsoft.UI.Xaml.Visibility HiddenBadgeVisibility =>
        IsHidden ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>Localized badge caption, rebuilt with the header on every language pass.</summary>
    public string HiddenBadgeText => AppContext.AppLang.CustomizeHiddenBadge;

    /// <summary>
    /// True for the bare separator that marks where the folder's own cards end
    /// and the cards outside every folder begin. A splitter carries no folder,
    /// so it gets no edit affordances.
    /// </summary>
    public bool IsSplitter { get; set; }

    /// <summary>
    /// <see cref="IsCustom"/> as a Visibility, so the XAML can bind the delete
    /// entry directly. WinUI has no built-in bool-to-Visibility converter here
    /// and x:Bind cannot apply one implicitly.
    /// </summary>
    public Microsoft.UI.Xaml.Visibility DeleteVisibility =>
        IsCustom ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>
    /// Localized captions for the customize-mode section row. Sections reuse the
    /// same edit-card strings as option rows, so they share this holder.
    /// </summary>
    public OptionEditText Edit { get; } = new();
    /// <summary>
    /// The caption, so a list row that sets no accessible name of its own still
    /// reports something a reader can use.
    ///
    /// UIA falls back to the item's ToString() when no AutomationProperties.Name
    /// is set, and the default is the type name -- so every section header was
    /// announced as "mpv_winui.Domains.Settings.Controls.SectionHeaderItem". The
    /// caption is what the row shows, so it is what the row should say.
    /// </summary>
    public override string ToString() => Caption;
}
