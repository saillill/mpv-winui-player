using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Controls;

public sealed partial class OptionListControl : UserControl
{
    private readonly HashSet<OptionEditText> _trackedEditMenus = new();
    private int _openCustomizeMenus;

    public OptionListControl()
    {
        InitializeComponent();

        // The control sits inside the page's ScrollViewer, so it is a
        // non-virtualized ListView: every row is realized and every edit
        // rebuilds all ~550 of them. That is affordable on a structural change
        // -- a drag, a mode switch, a language swap -- and it is what those
        // paths do today.
        //
        // It is not affordable on every customize-mode undo step, though, or on
        // every keystroke of a row search: 13 edit entry points now mark the
        // draft dirty once each, and each of them used to drag a full rebuild
        // behind it. For those paths the refresh is deferred to the dispatcher
        // and coalesced, so a burst of edits costs one rebuild instead of N.
        this.Loaded += (_, _) => ApplyItemsSource();

        // One-shot row entrance, waiting for the rows to exist. See
        // PlayRowEntrance.
        LayoutUpdated += OptionListControl_LayoutUpdated;
    }

    /// <summary>
    /// Set when the browse list was rebuilt and its rows have not had their
    /// entrance yet.
    ///
    /// A flag rather than an event subscription per rebuild: LayoutUpdated
    /// fires after every layout pass anywhere in the tree, so the handler has to
    /// be cheap enough to ignore, and the flag is what makes it cheap.
    /// </summary>
    private bool _entrancePending;

    /// <summary>
    /// Plays the row entrance once the rows are actually on screen.
    ///
    /// ContainerContentChanging would be the obvious hook and is the wrong one:
    /// it fires again for every row scrolled back into view, so the list would
    /// re-animate as the user scrolls. Waiting for the layout pass that follows
    /// a rebuild keeps it to one entrance per section change, which is the
    /// trigger the library grid uses too.
    /// </summary>
    private void OptionListControl_LayoutUpdated(object? sender, object e)
    {
        if (!_entrancePending)
        {
            return;
        }

        if (PlayRowEntrance())
        {
            _entrancePending = false;
        }
    }

    /// <summary>
    /// Returns true once the rows have been animated - or once there are none
    /// to animate, so an empty section does not leave the flag set forever.
    /// </summary>
    private bool PlayRowEntrance()
    {
        var count = OptionListView.Items.Count;
        if (count == 0)
        {
            return true;
        }

        var animated = false;
        for (var i = 0; i < count; i++)
        {
            if (OptionListView.ContainerFromIndex(i) is not FrameworkElement container)
            {
                // Not realised yet; the next layout pass will find it.
                continue;
            }

            // The library grid's behaviour, distance, curve, duration - and its
            // rhythm: the same 20 ms step and the same cap of eight, so the two
            // surfaces do not merely move alike but arrive alike.
            var delay = TimeSpan.FromMilliseconds(Math.Min(i, 8) * 20);
            MotionBehaviors.PosterEnter(container, delay: delay);
            animated = true;
        }

        return animated;
    }

    /// <summary>
    /// Set while <see cref="OptionList"/> is being replaced wholesale. The
    /// property setter rebuilds immediately in normal use, which is what makes
    /// a language switch or a mode toggle show the new rows right away; this
    /// flag lets the customize-mode undo path hand over the list without a
    /// rebuild per assignment and re-render once at the end instead.
    /// </summary>
    private bool _suspendRebuild;

    private bool _refreshQueued;

    /// <summary>
    /// Replaces the whole list with <paramref name="list"/> without rebuilding
    /// the items source. The caller must end the block with
    /// <see cref="ResumeAndRefresh"/>; the list is not rendered until it runs.
    /// </summary>
    internal IDisposable BeginBulkUpdate()
    {
        _suspendRebuild = true;
        return new BulkUpdateScope(this);
    }

    /// <summary>
    /// Ends a <see cref="BeginBulkUpdate"/> block and rebuilds the list once,
    /// immediately rather than through the dispatcher: the caller has just
    /// finished a user gesture and the rows are expected to be correct before
    /// the handler returns (a drag's own reorder, for instance, reads back what
    /// the mouse did).
    /// </summary>
    internal void ResumeAndRefresh()
    {
        _suspendRebuild = false;
        _refreshQueued = false;
        ApplyItemsSource();
    }

    /// <summary>
    /// Rebuilds the list once, on the next dispatcher turn. Repeated calls
    /// while one is already queued are dropped, so a burst of edits -- and the
    /// rebuild each one would otherwise trigger -- collapses into one pass.
    /// </summary>
    internal void RequestRefresh()
    {
        if (_suspendRebuild || _refreshQueued)
        {
            return;
        }

        _refreshQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _refreshQueued = false;
            if (!_suspendRebuild)
            {
                // Offset is captured here rather than at request time: by the
                // turn this runs the user may have scrolled, and the offset
                // worth restoring is the one they left the list at.
                var offset = GetScrollOffset();
                ApplyItemsSource();
                if (offset > 0)
                {
                    SetScrollOffset(offset);
                }
            }
        });
    }

    private sealed class BulkUpdateScope : IDisposable
    {
        private readonly OptionListControl _owner;
        private bool _disposed;

        internal BulkUpdateScope(OptionListControl owner) => _owner = owner;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _owner.ResumeAndRefresh();
            }
        }
    }

    public bool ShowHeaders
    {
        get => (bool)GetValue(ShowHeadersProperty);
        set => SetValue(ShowHeadersProperty, value);
    }

    public static readonly DependencyProperty ShowHeadersProperty = DependencyProperty.Register(
        nameof(ShowHeaders),
        typeof(bool),
        typeof(OptionListControl),
        new PropertyMetadata(true, (d, e) =>
        {
            if (d is OptionListControl self)
            {
                self.ApplyItemsSource();
            }
        }));

    /// <summary>
    /// Sections rendered as a single drill-in card instead of all their rows.
    /// Keyed by stable section id.
    ///
    /// Set by the category overview, which knows which sections a category
    /// keeps folded. Empty everywhere else, where rows are what you want.
    /// </summary>
    /// <summary>
    /// True while the list is rendering the inside of one folded section, where
    /// the advanced rows ARE the content rather than something behind a card.
    ///
    /// <see cref="Option.AdvancedSection"/> means "behind the card", and it is a
    /// property of the ROW, not of the page. Clearing the fold set on the way
    /// into a section was therefore not enough: the rows stayed flagged, were
    /// still skipped as "behind the card", and the page rendered nothing at all.
    /// Every drill-in lands on a section whose rows are flagged -- that is what
    /// put a card there in the first place -- so every drill-in was blank.
    ///
    /// Set this before assigning <see cref="OptionList"/>; nothing raises a
    /// change notification for it.
    /// </summary>
    public bool ShowAdvancedRows { get; set; }

    /// <summary>
    /// True only for the flat global search result list. The component centre
    /// is still one existing option (and one hit), but in this mode its row is
    /// rendered as a navigation card: search must not instantiate the live
    /// component centre or run any of its controls before the user opens it.
    /// </summary>
    public bool IsSearchResultList { get; set; }

    /// <summary>
    /// Ranked search hits already grouped by their real rendered path. Set by
    /// the page immediately before <see cref="OptionList"/> while searching.
    /// Empty keeps the legacy flat-list path as a safe fallback.
    /// </summary>
    internal IReadOnlyList<SettingsSearchResultGroup> SearchGroups { get; set; } = [];

    /// <summary>A clickable search path was activated: navigate the page to
    /// this real target. The handler re-resolves the path before moving.</summary>
    internal event Action<SettingsSearchPath, string>? SearchPathRequested;

    /// <summary>
    /// Caption of the category these options belong to, when the list is one
    /// category's page.
    ///
    /// Used for exactly one thing: a section whose caption is the same string
    /// as its category renders "播放" under a "播放" heading, which reads as a
    /// submenu of itself. The general bucket of a category is not a subtopic,
    /// so its header is dropped.
    /// </summary>
    public string? CategoryCaption
    {
        get => (string?)GetValue(CategoryCaptionProperty);
        set => SetValue(CategoryCaptionProperty, value);
    }

    public static readonly DependencyProperty CategoryCaptionProperty =
        DependencyProperty.Register(
            nameof(CategoryCaption),
            typeof(string),
            typeof(OptionListControl),
            new PropertyMetadata(null, (d, e) =>
            {
                if (d is OptionListControl self)
                {
                    self.ApplyItemsSource();
                }
            }));

    /// <summary>Raised when a collapsed section's card is opened, carrying the
    /// stable section id. Navigation belongs to the page, not this control.</summary>
    public event Action<string>? SectionCardClicked;

    /// <summary>Card models by section id, so A+B navigation has something to
    /// open without the control knowing what a "section" means.</summary>
    private readonly Dictionary<string, SectionCardItem> _sectionCards =
        new(StringComparer.Ordinal);

    /// <summary>Registers the card models for the current list. Called by the
    /// page right before assigning <see cref="OptionList"/>.</summary>
    public void SetSectionCards(IEnumerable<SectionCardItem> cards)
    {
        _sectionCards.Clear();
        foreach (var card in cards)
        {
            if (card.SectionId is { } id)
            {
                _sectionCards[id] = card;
            }
        }

        ApplyItemsSource();
    }

    private void SectionCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id } && !string.IsNullOrEmpty(id))
        {
            SectionCardClicked?.Invoke(id);
        }
    }

    private void SearchPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SearchPathHeaderItem { CanNavigate: true } header })
        {
            SearchPathRequested?.Invoke(header.Path, header.TargetKey);
        }
    }

    public List<Option> OptionList
    {
        get => (List<Option>)GetValue(SettingProperty);
        set => SetValue(SettingProperty, value);
    }

    public static readonly DependencyProperty SettingProperty = DependencyProperty.Register(
            nameof(OptionList),
            typeof(List<Option>),
            typeof(OptionListControl),
            new PropertyMetadata((List<Option>)[], OnOptionListChanged)
            );

    private static void OnOptionListChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is OptionListControl self && !self._suspendRebuild)
        {
            self.ApplyItemsSource();
        }
    }

    internal bool ShowSectionDescriptions { get; set; } = true;
    internal Func<Option, string?>? SectionCaptionSelector { get; set; }

    private void ApplyItemsSource()
    {
        // Every option renders through the same common templates (the
        // OptionTemplateSelector below); no tier filtering. Group headers
        // appear only when the page actually spans two or more sections —
        // a single-section page repeating its own name is pure noise.
        //
        // The inline customize mode is the exception: it renders one edit
        // template for every row and keeps hidden rows on screen (flagged), so
        // the user has something to drag, rename and bring back.
        // Inline customize mode is the exception: with its "show hidden" switch
        // on it lists the rows the user hid too, so there is something to bring
        // back. Those rows render faded — see Option.CardOpacity.
        var showHidden = CustomizeMode && ShowHidden;
        var visible = new List<Option>(OptionList.Count);
        foreach (var option in OptionList)
        {
            if (option.IsVisible || showHidden)
            {
                visible.Add(option);
            }
        }

        // Search keeps one option/hit and its real editor card; only the
        // ordering and the compact path headers above groups differ. Empty path
        // groups fall back to the legacy section/header path untouched.
        var searchGroups = IsSearchResultList && !CustomizeMode && SearchGroups.Count > 0;
        var searchHeaders = new Dictionary<string, SearchPathHeaderItem>(StringComparer.Ordinal);
        if (searchGroups)
        {
            var visibleByKey = visible
                .GroupBy(option => option.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var ordered = new List<Option>(visible.Count);
            var placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in SearchGroups)
            {
                var groupOptions = new List<Option>();
                foreach (var option in group.Options)
                {
                    if (!visibleByKey.TryGetValue(option.Key, out var live)
                        || !placed.Add(option.Key))
                    {
                        continue;
                    }

                    groupOptions.Add(live);
                }

                if (groupOptions.Count == 0)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(group.Path.DisplayText))
                {
                    searchHeaders[groupOptions[0].Key] = SearchPathHeaderItem.From(
                        group.Path, groupOptions[0].Key, AppContext.AppLang.ShellOpenDetails);
                }
                ordered.AddRange(groupOptions);
            }

            // A row missing from the grouped projection (a rebuild raced the
            // query) stays visible at the end instead of being dropped silently.
            foreach (var option in visible)
            {
                if (placed.Add(option.Key))
                {
                    ordered.Add(option);
                }
            }
            visible = ordered;
        }

        if (CustomizeMode)
        {
            // Sections stay visible as their own rows so the 2nd level is
            // editable too; each header carries its own move/hide menu.
            var selector = (OptionTemplateSelector)Resources["TemplateSelector"];
            selector.CustomizeMode = true;
            OptionListView.ItemTemplate = null;
            OptionListView.ItemTemplateSelector = selector;

            var editable = new System.Collections.ObjectModel.ObservableCollection<object>();
            string? editLastSection = null;

            // User-created folders have no AppLang caption, so a drop onto one
            // has to resolve by name: record the names currently on screen.
            SetCustomSections(visible
                .Where(o => o.IsCustomSection && !string.IsNullOrEmpty(o.Section))
                .Select(o => (o.SectionId!, o.Section ?? string.Empty))
                .Distinct());

            // The pane stands for one folder: its members come first, then the
            // cards that are in no folder. Without a break between the two runs
            // the user cannot tell filed cards from un-filed ones, so a bare
            // separator row marks the boundary.
            var filed = new List<Option>();
            var unfiled = new List<Option>();
            foreach (var option in visible)
            {
                if (!string.IsNullOrEmpty(option.Section))
                {
                    filed.Add(option);
                }
                else
                {
                    unfiled.Add(option);
                }
            }

            var splitLabel = AppContext.AppLang.CustomizeUnfiledHeader;
            var ordered = new List<Option>(visible.Count);
            ordered.AddRange(filed);
            if (filed.Count > 0 && unfiled.Count > 0)
            {
                editable.Add(new SectionHeaderItem { Caption = splitLabel, IsSplitter = true });
            }
            ordered.AddRange(unfiled);

            foreach (var option in ordered)
            {
                if (!string.IsNullOrEmpty(option.Section) && option.SectionId != editLastSection)
                {
                    editLastSection = option.SectionId;

                    // The page's pane is already titled with the selected
                    // folder, so repeating that same caption as a group heading
                    // directly below it is duplicate copy, not orientation.
                    // Other sections (in a category view or the "Unfiled"
                    // splitter) keep their heading.
                    if (!string.Equals(option.SectionId, SuppressSectionHeaderId, StringComparison.Ordinal))
                    {
                        var header = new SectionHeaderItem
                        {
                            Caption = option.Section,
                            SectionId = option.SectionId,
                            // A folder with no AppLang caption is one the user
                            // made, and only those may be deleted. Read off the
                            // row rather than re-derived from the caption, which
                            // a rename would no longer match.
                            IsCustom = option.IsCustomSection,
                            // A folder is only listed here while hidden when the
                            // "show hidden" switch is on, and then it has to
                            // offer the way back rather than a second hide.
                            IsHidden = option.IsHiddenSection,
                        };
                        header.Edit.Refresh();
                        editable.Add(header);
                    }
                }

                // The card's context menu lives on the row model, so the row
                // needs a way back into this control for its handlers.
                TrackEditMenu(option.Edit);
                option.Edit.RowAction = InvokeRowAction;
                editable.Add(option);
            }

            OptionListView.ItemsSource = editable;
            return;
        }

        var defaultSelector = (OptionTemplateSelector)Resources["TemplateSelector"];
        defaultSelector.CustomizeMode = false;
        OptionListView.ItemTemplate = null;
        OptionListView.ItemTemplateSelector = defaultSelector;

        string? Caption(Option option) => SectionCaptionSelector?.Invoke(option) ?? option.Section;
        var sectionCount = visible
            .Select(Caption)
            .Where(caption => !string.IsNullOrEmpty(caption))
            .Distinct(StringComparer.Ordinal)
            .Count();
        var showHeaders = !searchGroups && sectionCount >= 2;

        var items = new List<object>(visible.Count + 8);
        // A section gets its card (or its header) once, at the first row of that
        // section, tracked by identity rather than by comparing against the
        // previous row. The comparison was only ever correct while sections
        // arrived contiguous, and one of the ways the list can be ordered --
        // the flat drag order out of customize mode -- does not guarantee that.
        // When it did not hold, the same card was emitted again at each re-entry
        // into the section, which is what put three copies of one card at
        // unrelated places in the page. Counting per section makes a duplicate
        // card unrepresentable no matter how the list is ordered.
        var introduced = new HashSet<string>(StringComparer.Ordinal);
        // Sections that become an in-place expander. Their rows are collected
        // here instead of being emitted, because the expander draws them: a row
        // emitted as well would appear twice, once inside the expander and once
        // after it.
        //
        // Collection has to finish before the card joins the list, because
        // SectionCardItem.Rows is bound OneTime.
        var gathered = new HashSet<string>(StringComparer.Ordinal);
        var rowsBySection = new Dictionary<string, List<Option>>(StringComparer.Ordinal);
        var componentSearchResults = IsSearchResultList && !CustomizeMode;

        foreach (var option in visible)
        {
            if (searchHeaders.TryGetValue(option.Key, out var pathHeader))
            {
                items.Add(pathHeader);
            }

            var componentNavigation = componentSearchResults
                && string.Equals(option.Key, SettingsComponentCenter.PageKey, StringComparison.Ordinal);
            // The header and the card are per section, so a row with no section
            // has neither and simply renders. The condition is written out here
            // rather than cached in a bool so the compiler can still see that
            // the caption is non-null where the header is built.
            var section = Caption(option);
            if (!componentNavigation && !string.IsNullOrEmpty(section) && introduced.Add(section))
            {
                // The general bucket of a category is not a subtopic; a header
                // repeating the category name only makes it look like one.
                var repeatsCategory = !string.IsNullOrEmpty(CategoryCaption)
                    && string.Equals(section, CategoryCaption, StringComparison.Ordinal);

                // A folded section contributes exactly one item: its card,
                // right here, at the position its options would have filled.
                //
                // Whether a section folds used to live in a CollapsedSectionIds
                // dependency property, pushed down from the page at four
                // separate call sites and sticky across reassignments -- the
                // page had to remember to clear it on every branch that set
                // OptionList. It is now a fact on the card model itself, which
                // is where the data comes from anyway: the page builds one
                // SectionCardItem per folded section and nothing downstream
                // can be out of step with it.
                SectionCardItem? card = null;
                var folded = option.SectionId is { } sectionId
                    && _sectionCards.TryGetValue(sectionId, out card)
                    && card.IsFolded;

                if (folded)
                {
                    // An in-place section owns its rows and collects them as the
                    // loop passes over them; the rows themselves are skipped
                    // below so they are not also emitted as list items.
                    if (card!.ExpandsInline)
                    {
                        gathered.Add(section);
                        rowsBySection[section] = new List<Option>();
                    }
                    items.Add(card);
                }
                else if (showHeaders && !repeatsCategory)
                {
                    var margin = (Thickness)Application.Current.Resources["MpvSettingsSectionHeadingMargin"];
                    items.Add(new SectionHeaderItem
                    {
                        Caption = section,
                        HeaderMargin = items.Count == 0
                            ? new Thickness(margin.Left, 0, margin.Right, margin.Bottom) : margin,
                        SectionId = option.SectionId,
                        Description = ShowSectionDescriptions ? SettingsSections.MetaFor(section).Description : string.Empty,
                    });
                }
            }

            // A row of an in-place section belongs to that section's expander.
            // It is collected rather than emitted, and it is collected even when
            // AdvancedSection is true -- the expander is open, so the row is
            // meant to be visible; the flag describes where it lives, not
            // whether it shows, once the expander holds it.
            if (section is not null && gathered.Contains(section))
            {
                rowsBySection[section].Add(option);
                continue;
            }

            // Whether this row renders is the row's own answer, not its
            // section's. AdvancedSection means "behind the card", and a pinned
            // row is false even inside a folded section, so pins stay on the
            // overview instead of vanishing with the rows they exist to survive.
            //
            // This used to be a `collapsing` flag computed once at a run's first
            // row and then carried across the rest: it decided a per-row
            // question from a per-section answer, and because it was never
            // recomputed for a row with no Section, such a row following a
            // folded one was dropped from the list outright.
            if (componentNavigation)
            {
                var lang = AppContext.AppLang;
                items.Add(new SectionCardItem
                {
                    SectionId = ComponentCenterSearch.ResultAddress,
                    Caption = ComponentCenterSearch.ResultTitle(lang),
                    Description = ComponentCenterSearch.ResultDescription(lang),
                    Icon = ComponentCenterSearch.ResultGlyph,
                });
                continue;
            }

            if (ShowAdvancedRows || !option.AdvancedSection)
            {
                items.Add(option);
            }
        }

        // Hand each in-place section its rows. This has to happen before the
        // list is bound: SectionCardItem.Rows is a OneTime binding, so a card
        // that reached the list with an empty list would render an empty
        // expander and never revisit the decision.
        if (rowsBySection.Count > 0)
        {
            foreach (var pair in rowsBySection)
            {
                if (_sectionCards.Values.FirstOrDefault(
                        c => c.ExpandsInline
                            && string.Equals(c.Caption, pair.Key, StringComparison.Ordinal))
                    is { } owner)
                {
                    owner.Rows = pair.Value;
                }
            }
        }

        OptionListView.ItemsSource = items;

        // The rows for this section arrive the same way the library's cards do;
        // the animation itself waits for the next layout pass, when the
        // containers exist.
        _entrancePending = true;
    }

    /// <summary>
    /// Inline customize mode: drag to reorder, edit text, override the raw mpv
    /// value, hide or restore each row. The page owns the persisted layout and
    /// subscribes to these notifications.
    /// </summary>
    public bool CustomizeMode
    {
        get => (bool)GetValue(CustomizeModeProperty);
        set => SetValue(CustomizeModeProperty, value);
    }

    public static readonly DependencyProperty CustomizeModeProperty = DependencyProperty.Register(
        nameof(CustomizeMode),
        typeof(bool),
        typeof(OptionListControl),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is OptionListControl self)
            {
                // Reorder only makes sense while the edit template is showing.
                self.OptionListView.CanReorderItems = (bool)e.NewValue;
                self.OptionListView.AllowDrop = (bool)e.NewValue;
                self.ApplyItemsSource();
            }
        }));

    /// <summary>
    /// Section id whose own group heading the pane should not repeat.
    ///
    /// The page titles the pane after the selected tree node; when that node
    /// is a folder, the first group heading inside the list would carry the
    /// same caption one line below the title. Set before assigning
    /// <see cref="OptionList"/>; a category view leaves it null so every
    /// section keeps its heading.
    /// </summary>
    public string? SuppressSectionHeaderId { get; set; }

    /// <summary>Raised when the customize card or heading flyouts open or close.</summary>
    public event Action<bool>? CustomizeMenuOpenChanged;

    private void TrackEditMenu(OptionEditText edit)
    {
        if (_trackedEditMenus.Add(edit))
        {
            edit.MenuOpenChanged += NoteEditMenuState;
        }
    }

    private void NoteEditMenuState(bool open) => NoteCustomizeMenuState(open);

    private void CustomizeInlineMenu_Opening(object? sender, object e) => NoteCustomizeMenuState(true);

    private void CustomizeInlineMenu_Closed(object? sender, object e) => NoteCustomizeMenuState(false);

    private void NoteCustomizeMenuState(bool open)
    {
        var wasOpen = _openCustomizeMenus > 0;
        _openCustomizeMenus = Math.Max(0, _openCustomizeMenus + (open ? 1 : -1));
        var isOpen = _openCustomizeMenus > 0;
        if (wasOpen != isOpen)
        {
            CustomizeMenuOpenChanged?.Invoke(isOpen);
        }
    }

    /// <summary>Raised when the user picks "hide" on a row.</summary>
    public event Action<Option>? HideRequested;

    /// <summary>
    /// Raised when the user picks "show this row again" on a row that is
    /// currently hidden. A separate event rather than a flag on
    /// <see cref="HideRequested"/> because hiding and restoring are different
    /// intents on the page side, and a bool-carrying event invites callers to
    /// forget which way it points.
    /// </summary>
    public event Action<Option>? UnhideRequested;

    /// <summary>
    /// Whether the pane is listing rows the user hid. Off by default: a hidden
    /// row is meant to be out of the way, and only someone tidying up wants to
    /// see them. While on, hidden rows render faded, so "listed" and "shown"
    /// stay distinguishable.
    /// </summary>
    public bool ShowHidden { get; private set; }

    /// <summary>
    /// Sets the pane's "show hidden" filter and re-renders. The page's fixed
    /// pane toolbar owns the toggle; the state stays on the control because it
    /// survives rebuilds and mode switches, and it is what the template pass
    /// reads to decide whether hidden rows join the list.
    /// </summary>
    public void SetShowHidden(bool showHidden)
    {
        if (ShowHidden == showHidden)
        {
            return;
        }

        ShowHidden = showHidden;
        Refresh();
    }

    /// <summary>Raised after a drag-reorder, with the new key order.</summary>
    public event Action<IReadOnlyList<string>>? OrderChanged;

    /// <summary>
    /// Raised when the user moves a folder; the stable section id identifies it.
    ///
    /// The id travels, not the caption, because a built-in folder's caption is
    /// renamable: once the user renames it, the caption no longer maps back to
    /// the id, and every command that reported a caption would silently stop
    /// finding its folder.
    /// </summary>
    public event Action<string, int>? SectionMoveRequested;

    /// <summary>
    /// Raised when the user flips a folder between hidden and shown, by stable
    /// section id. Carries the state the folder should end up in, so the one
    /// menu slot serves both directions and the page never has to work out which
    /// way the click pointed.
    /// </summary>
    public event Action<string, bool>? SectionHiddenChanged;

    /// <summary>Raised when the user deletes a folder they created.</summary>
    public event Action<string>? SectionDeleteRequested;

    // ===== drag a card into a 2nd-level folder =====

    private const string RowDragFormat = "mpvwinui.settings.row";

    /// <summary>Row being dragged, so the drop knows what to reassign.</summary>
    private string? _draggedRowKey;

    /// <summary>Section id the dragged row came from, so "back out" is possible.</summary>
    private string? _draggedRowSectionId;

    private void OptionListView_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (!CustomizeMode)
        {
            return;
        }

        _folderJoinHandled = false;

        foreach (var item in e.Items)
        {
            // Only option rows define the payload: a section header can also be
            // dragged (ListView reorder), and that gesture stores the new run
            // order through OrderChanged instead of moving anything.
            if (item is Option option)
            {
                e.Data.SetText(RowDragFormat + "\n" + option.Key);
                _draggedRowKey = option.Key;
                _draggedRowSectionId = option.SectionId;
            }
            else if (item is SectionHeaderItem)
            {
                // A section header is dragged too (to reorder its folder). It
                // carries no payload of its own: the drop handler sees the new
                // run order in the ListView and stores it through OrderChanged.
                _draggedRowKey = null;
                _draggedRowSectionId = null;
            }
        }

        e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    private void OptionListView_DragOver(object sender, DragEventArgs e)
    {
        if (!CustomizeMode)
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
            return;
        }

        // Always accept the move. Declining here (the old None branch for a
        // header drag) also vetoes the ListView's own reorder commit, which is
        // why dragging a row or a folder header never changed the order: the
        // drop was rejected before CanReorderItems could act on it.
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;

        // The "move into folder" caption only applies while a card is being
        // carried; a plain reorder drag needs no extra chrome.
        if (_draggedRowKey is not null)
        {
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.Caption = AppContext.AppLang.CustomizeMoveToSection;
            e.DragUIOverride.IsGlyphVisible = true;
        }
    }

    private void OptionListView_Drop(object sender, DragEventArgs e)
    {
        var optionKey = _draggedRowKey;
        var fromSectionId = _draggedRowSectionId;
        _draggedRowKey = null;
        _draggedRowSectionId = null;

        if (!CustomizeMode || optionKey is null)
        {
            // A header drag (or a drag that carried no card) is a pure reorder:
            // DragItemsCompleted commits it, so there is nothing to do here.
            return;
        }

        // Mark the gesture so DragItemsCompleted knows a folder-join was
        // already handled and must not also write the run order on top of it.
        _folderJoinHandled = true;

        if (_paneDrop)
        {
            // No pane folder: a defensive caller that passed a null target
            // still means "join nothing" and must fall through to a reorder,
            // not ask the page to clear the row's folder.
            if (_paneSectionId is null)
            {
                _folderJoinHandled = false;
                return;
            }

            // The pane *is* the folder, so the drop position carries no
            // meaning: whatever was dragged in joins the folder on display.
            if (string.Equals(_paneSectionId, fromSectionId, StringComparison.Ordinal))
            {
                _folderJoinHandled = false;
                return;
            }

            PaneJoinRequested?.Invoke(optionKey, _paneSectionId);
            return;
        }

        // The drop lands on whatever row is under the pointer: another card
        // (join its folder) or a folder header (join that folder). Dropping on
        // empty space means "no folder".
        //
        // A header answers with the id it already carries; the caption lookups
        // are the fallback for a header built without one, and cannot resolve a
        // renamed built-in folder — hence the id first.
        var target = (e.OriginalSource as FrameworkElement)?.DataContext;
        var targetSectionId = target switch
        {
            Option targetOption => targetOption.SectionId,
            SectionHeaderItem header => header.SectionId
                ?? SettingsSections.IdFor(header.Caption)
                ?? _customSectionIdsByCaption.GetValueOrDefault(header.Caption),
            _ => null,
        };

        if (string.Equals(targetSectionId, fromSectionId, StringComparison.Ordinal))
        {
            // Dropped back where it started: still a no-op for the folder, but
            // the reorder that came with it must stand.
            _folderJoinHandled = false;
            return;
        }

        MoveRowRequested?.Invoke(optionKey, targetSectionId);
    }

    /// <summary>
    /// Set while a drop is being handled as a folder-join, so the reorder
    /// commit that follows does not overwrite it. Cleared on the next
    /// DragItemsStarting.
    /// </summary>
    private bool _folderJoinHandled;

    /// <summary>
    /// Caption -> id for the folders this list was built from, so a drop onto a
    /// user-created folder resolves without the page having to be consulted.
    /// </summary>
    private readonly Dictionary<string, string> _customSectionIdsByCaption = new(StringComparer.Ordinal);

    /// <summary>Registers the user-created folders currently on screen.</summary>
    public void SetCustomSections(IEnumerable<(string Id, string Name)> sections)
    {
        _customSectionIdsByCaption.Clear();
        foreach (var (id, name) in sections)
        {
            _customSectionIdsByCaption[name] = id;
        }
    }

    /// <summary>
    /// Raised when a row is dropped onto another row or a folder header:
    /// the key of the moved row and the section it should join (null = out of
    /// every folder).
    /// </summary>
    public event Action<string, string?>? MoveRowRequested;

    /// <summary>
    /// Raised when the user renames a row. The page owns the dialog and the
    /// override store; the control only reports which row and its current
    /// visible label so the dialog can be pre-filled.
    /// </summary>
    public event Action<string, string>? RenameRowRequested;

    /// <summary>Raised when the user renames a folder (option key, current label).</summary>
    public event Action<string, string>? RenameSectionRequested;

    // ===== the bookmark-manager right pane =====

    /// <summary>
    /// In the two-pane view the list no longer owns a drop target of its own:
    /// the pane it sits in is the folder, so a card dropped anywhere in the
    /// list joins the folder currently open instead of whichever row happens
    /// to be under the pointer.
    /// </summary>
    private string? _paneSectionId;

    /// <summary>Whether the list is the bookmark-manager's right pane.</summary>
    private bool _paneDrop;

    /// <summary>
    /// Points the list at a folder: cards dropped in it join that folder.
    /// Pass null for a category page, where dropping re-files nothing.
    /// </summary>
    public void SetPaneDropTarget(string? sectionId)
    {
        _paneSectionId = sectionId;
        _paneDrop = true;
    }

    /// <summary>Raised when a card is dropped into the pane's folder.</summary>
    public event Action<string, string?>? PaneJoinRequested;

    /// <summary>Reverts the list to owning its own per-row drop targets.</summary>
    public void ClearPaneDropTarget() => _paneDrop = false;

    private void RenameRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowOption(sender) is { } option)
        {
            RenameRowRequested?.Invoke(option.Key, option.Label);
        }
    }

    /// <summary>Renames a folder. The header carries its stable id, not just its caption.</summary>
    private void RenameSection_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SectionHeaderItem header
            && header.SectionId is { } id)
        {
            RenameSectionRequested?.Invoke(id, header.Caption);
        }
    }

    private void SectionDelete_Click(object sender, RoutedEventArgs e)
    {
        if (SectionIdOf(sender) is { } id)
        {
            SectionDeleteRequested?.Invoke(id);
        }
    }

    /// <summary>
    /// Stable section id behind a folder-row menu item. Read off the header's
    /// own id rather than resolved from its caption, which a rename breaks.
    /// </summary>
    private static string? SectionIdOf(object sender) =>
        ((sender as FrameworkElement)?.DataContext as SectionHeaderItem)?.SectionId;

    private void SectionMoveUp_Click(object sender, RoutedEventArgs e)
    {
        if (SectionIdOf(sender) is { } id)
        {
            SectionMoveRequested?.Invoke(id, -1);
        }
    }

    private void SectionMoveDown_Click(object sender, RoutedEventArgs e)
    {
        if (SectionIdOf(sender) is { } id)
        {
            SectionMoveRequested?.Invoke(id, 1);
        }
    }

    private void SectionHide_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SectionHeaderItem { SectionId: { } id } header)
        {
            return;
        }

        // The direction is read off the header rather than off the caption, so
        // the action is right even if the caption lagged a rebuild behind.
        SectionHiddenChanged?.Invoke(id, !header.IsHidden);
    }

    private static Option? RowOption(object sender) =>
        (sender as FrameworkElement)?.DataContext as Option;

    private void ToggleRowHidden_Click(object sender, RoutedEventArgs e)
    {
        if (RowOption(sender) is not { } option)
        {
            return;
        }

        // The menu carries one entry for both directions, so the direction is
        // read off the row rather than off the caption. That keeps the action
        // correct even if the caption lagged a rebuild behind the state.
        if (option.IsHiddenByUser)
        {
            UnhideRequested?.Invoke(option);
        }
        else
        {
            HideRequested?.Invoke(option);
        }
    }

    /// <summary>The card's inline pencil: same destination as "rename".</summary>
    private void EditRowInline_Click(object sender, RoutedEventArgs e) => RenameRow_Click(sender, e);

    /// <summary>
    /// Runs one of the card's own menu actions from a context-menu item.
    ///
    /// The context menu is built on the row's model (a DataTemplate cannot
    /// reach the control), so it calls back in here by name instead of
    /// duplicating the handlers. Invoked on the control instance the row
    /// belongs to, via <see cref="OptionEditText.RowAction"/>.
    /// </summary>
    internal void InvokeRowAction(object sender, string action)
    {
        if (RowOption(sender) is null)
        {
            return;
        }

        // The handler names are the same as the ⋯ menu's click handlers, so
        // there is exactly one implementation per action.
        switch (action)
        {
            case nameof(RenameRow_Click):
                RenameRow_Click(sender, new RoutedEventArgs());
                break;
            case nameof(ToggleRowHidden_Click):
                ToggleRowHidden_Click(sender, new RoutedEventArgs());
                break;
        }
    }

    private void OptionListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (!CustomizeMode)
        {
            return;
        }

        // A folder-join already reassigned the row; writing the run order on
        // top of it would immediately undo the move (the row would be ranked
        // back into the run it just left).
        if (_folderJoinHandled)
        {
            _folderJoinHandled = false;
            return;
        }

        var order = new List<string>(sender.Items.Count);
        foreach (var item in sender.Items)
        {
            if (item is Option option)
            {
                order.Add(option.Key);
            }
        }

        if (order.Count > 0)
        {
            OrderChanged?.Invoke(order);
        }
    }

    /// <summary>Rebuilds the list (e.g. after an option becomes visible/hidden).</summary>
    public void Refresh()
    {
        var offset = GetScrollOffset();
        ApplyItemsSource();
        if (offset > 0)
        {
            DispatcherQueue.TryEnqueue(() => SetScrollOffset(offset));
        }
    }

    /// <summary>Returns the current vertical offset of the settings content.
    ///
    /// The walk starts at <c>this</c>, not at OptionListView, so it finds the
    /// first scrolling ancestor. The list itself has scrolling turned off (the
    /// page's ScrollViewer is the one scrolling surface), so asking the list
    /// would report a viewer that never moves.
    /// </summary>
    public double GetScrollOffset()
    {
        return FindScrollViewer(this)?.VerticalOffset ?? 0;
    }

    /// <summary>Restores the vertical offset after the list is rebuilt.</summary>
    public void SetScrollOffset(double offset)
    {
        var viewer = FindScrollViewer(this);
        if (viewer is not null && offset > 0)
        {
            viewer.ChangeView(null, offset, null, disableAnimation: true);
        }
    }

    /// <summary>Brings the search match into the containing settings page's viewport.</summary>
    public void ScrollToOption(string key)
    {
        if (OptionList.FirstOrDefault(option => option.Key == key) is not { } row
            || !OptionListView.Items.Any(item => ReferenceEquals(item, row)))
        {
            return;
        }

        void Reveal(FrameworkElement container)
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (ReferenceEquals(OptionListView.ContainerFromItem(row), container))
                {
                    container.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                    if (!IsSearchResultList && container is ListViewItem item
                        && Application.Current.Resources["SubtleFillColorSecondaryBrush"] is Brush highlight)
                    {
                        var previous = item.ReadLocalValue(Control.BackgroundProperty);
                        item.Background = highlight;
                        var timer = DispatcherQueue.CreateTimer();
                        timer.Interval = TimeSpan.FromMilliseconds(1600);
                        timer.IsRepeating = false;
                        timer.Tick += (_, _) =>
                        {
                            if (item.Background != highlight) return;
                            if (previous == DependencyProperty.UnsetValue) item.ClearValue(Control.BackgroundProperty);
                            else item.SetValue(Control.BackgroundProperty, previous);
                        };
                        timer.Start();
                    }
                }
            });
        }

        if (OptionListView.ContainerFromItem(row) is FrameworkElement existing)
        {
            Reveal(existing);
            return;
        }

        void WaitForContainer(object? sender, object args)
        {
            if (!OptionList.Contains(row))
            {
                OptionListView.LayoutUpdated -= WaitForContainer;
            }
            else if (OptionListView.ContainerFromItem(row) is FrameworkElement container)
            {
                OptionListView.LayoutUpdated -= WaitForContainer;
                Reveal(container);
            }
        }

        OptionListView.LayoutUpdated += WaitForContainer;
    }

    /// <summary>
    /// Runs <paramref name="action"/> with a row's inner control once the row's
    /// container has been realised. The settings list is non-virtualized, but a
    /// page change still rebuilds it on the next layout pass; the component
    /// centre uses this to hand a focus request to a control that did not exist
    /// when the navigation started.
    /// </summary>
    public void WithRowControl<T>(string key, Action<T> action) where T : DependencyObject
    {
        ArgumentNullException.ThrowIfNull(action);
        var row = OptionList.FirstOrDefault(option =>
            string.Equals(option.Key, key, StringComparison.Ordinal));
        if (row is null)
        {
            return;
        }

        void Wait(object? sender, object args) => Try();
        void Try()
        {
            if (!OptionList.Contains(row))
            {
                OptionListView.LayoutUpdated -= Wait;
                return;
            }

            if (OptionListView.ContainerFromItem(row) is not DependencyObject container
                || FindDescendant<T>(container) is not { } control)
            {
                return;
            }

            OptionListView.LayoutUpdated -= Wait;
            action(control);
        }

        if (OptionListView.ContainerFromItem(row) is DependencyObject existing
            && FindDescendant<T>(existing) is { } found)
        {
            action(found);
            return;
        }

        OptionListView.LayoutUpdated += Wait;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Try);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer)
            {
                return viewer;
            }
            if (FindScrollViewer(child) is { } nested)
            {
                return nested;
            }
        }
        return null;
    }
}
