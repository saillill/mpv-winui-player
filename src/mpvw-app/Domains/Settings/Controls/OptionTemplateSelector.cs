using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace mpv_winui.Domains.Settings.Controls;

public partial class OptionTemplateSelector : DataTemplateSelector
{
    public DataTemplate SectionHeaderTemplate { get; set; } = null!;

    /// <summary>Renders a collapsed section as a drill-in card inline in the
    /// list, at the position the section occupies.</summary>
    public DataTemplate? SectionCardTemplate { get; set; }

    /// <summary>Renders a folded section that opens in place, with its rows
    /// inside it, instead of navigating to a page.</summary>
    public DataTemplate? SectionExpanderTemplate { get; set; }

    /// <summary>Search-only path caption. A clickable path opens its real
    /// detail page; a plain one marks matches that stay editable in place.</summary>
    public DataTemplate? SearchPathTemplate { get; set; }

    public DataTemplate BooleanTemplate { get; set; } = null!;
    public DataTemplate TextTemplate { get; set; } = null!;
    public DataTemplate IntegerTemplate { get; set; } = null!;
    public DataTemplate DoubleTemplate { get; set; } = null!;
    public DataTemplate TextListTemplate { get; set; } = null!;
    public DataTemplate ColorTemplate { get; set; } = null!;
    public DataTemplate ActionTemplate { get; set; } = null!;
    public DataTemplate CheckListTemplate { get; set; } = null!;
    public DataTemplate LayoutTemplate { get; set; } = null!;
    public DataTemplate MultiListTemplate { get; set; } = null!;
    public DataTemplate ShaderListTemplate { get; set; } = null!;
    public DataTemplate ComponentsTemplate { get; set; } = null!;

    /// <summary>
    /// While the inline customize mode is on, every row renders through the
    /// edit templates instead of its value control, so the mode covers sections
    /// (2nd level) and options alike with one selector.
    /// </summary>
    public bool CustomizeMode { get; set; }

    public DataTemplate? CustomizeOptionTemplate { get; set; }
    public DataTemplate? CustomizeSectionTemplate { get; set; }

    /// <summary>The bare separator between a folder's members and the un-filed cards.</summary>
    public DataTemplate? CustomizeSplitterTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item)
    {
        if (CustomizeMode)
        {
            // The splitter must be checked before the generic section case: it
            // is a SectionHeaderItem too, just one with no folder behind it.
            if (item is SectionHeaderItem { IsSplitter: true } && CustomizeSplitterTemplate is not null)
            {
                return CustomizeSplitterTemplate;
            }
            if (item is SectionHeaderItem && CustomizeSectionTemplate is not null)
            {
                return CustomizeSectionTemplate;
            }
            if (item is Option && CustomizeOptionTemplate is not null)
            {
                return CustomizeOptionTemplate;
            }
        }

        if (item is SectionHeaderItem)
        {
            return SectionHeaderTemplate;
        }

        if (item is SearchPathHeaderItem && SearchPathTemplate is not null)
        {
            return SearchPathTemplate;
        }

        // Before the generic Option case: a folded section arrives as its own
        // list item so the card can sit where its options would have. Both
        // templates are optional because they live in OptionListControl's
        // resources; another host may not define either.
        //
        // Two shapes, decided by the section itself. A subdivision expands here
        // and carries its own rows; a parallel feature block keeps the card and
        // navigates. The distinction is semantic -- see SectionShapes.
        if (item is SectionCardItem card)
        {
            if (card.ExpandsInline && SectionExpanderTemplate is not null)
            {
                return SectionExpanderTemplate;
            }
            if (SectionCardTemplate is not null)
            {
                return SectionCardTemplate;
            }
        }

        if (item is Option option)
        {
            return option.Type switch
            {
                OptionType.Boolean => BooleanTemplate,
                OptionType.String => TextTemplate,
                OptionType.Integer => IntegerTemplate,
                OptionType.Double => DoubleTemplate,
                OptionType.StringList => TextListTemplate,
                OptionType.Color => ColorTemplate,
                OptionType.Action => ActionTemplate,
                OptionType.CheckList => CheckListTemplate,
                OptionType.Layout => LayoutTemplate,
                OptionType.MultiList => MultiListTemplate,
                OptionType.ShaderList => ShaderListTemplate,
                OptionType.Components => ComponentsTemplate,
                _ => base.SelectTemplateCore(item)
            };
        }
        return base.SelectTemplateCore(item);
    }
}
