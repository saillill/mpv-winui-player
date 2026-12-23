namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// One row of the filter list, as the list draws it.
///
/// A view model rather than the chain entry itself: the row shows a readable
/// name and a source that the stored string does not carry. Structural edits
/// rebuild the list. A switch edits its entry in place, including when the
/// same path occurs more than once.
/// </summary>
public sealed class FilterRowView
{
    internal FilterChainEntry Entry { get; }

    internal FilterRowView(FilterChainEntry entry, string name, string source, int index, int count)
    {
        Entry = entry;
        Path = entry.Path;
        Position = (index + 1).ToString();
        CanMoveUp = index > 0;
        CanMoveDown = index + 1 < count;
        Name = name;
        Source = source;

        var lang = mpv_winui.AppContext.AppLang;
        MoveUpCaption = lang.PanelMoveUp;
        MoveDownCaption = lang.PanelMoveDown;
        ResetCaption = lang.FiltersResetOrder;
        RemoveCaption = lang.Remove;
        ParametersCaption = lang.FiltersEntryParameters;
        MoreCaption = lang.MoreSettings;
    }

    /// <summary>The stored path (no '!' prefix).</summary>
    public string Path { get; }

    /// <summary>Library preset name, or the file name for a path no preset claims.</summary>
    public string Name { get; }
    public string Position { get; }
    public bool CanMoveUp { get; }
    public bool CanMoveDown { get; }

    /// <summary>The library the entry came from, or the fallback label.</summary>
    public string Source { get; }

    public bool Enabled => Entry.Enabled;

    public string ToggleLabel => Name;

    public string MoveUpCaption { get; }

    public string MoveDownCaption { get; }

    public string ResetCaption { get; }

    public string RemoveCaption { get; }

    public string ParametersCaption { get; }

    public string MoreCaption { get; }
}
