using System;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>
/// The stable address and the moved rows of the component centre.
///
/// <para>The page address is a projection id, not a localized caption. The
/// navigation row on the DLSS 5 detail uses <see cref="NavigationTag"/> and the
/// page's option key, so a language switch or a reordered layout cannot break
/// the route.</para>
///
/// <para><see cref="Dlss5MovedKeys"/> are the three rows that used to be stacked
/// on the DLSS 5 detail. They stay in the option tree - their keys, search hits
/// and user layout entries keep working - but the detail design no longer draws
/// them. Their capabilities live in the DLSS 5 entry of the component centre,
/// which uses <see cref="Dlss5PreviewHub"/> and the host folder directly. Keeping
/// the list here is what lets the shell checker prove that a moved row was not
/// silently dropped or rendered twice.</para>
/// </summary>
internal static class SettingsComponentCenter
{
    /// <summary>The option key and browse address of the existing component centre.</summary>
    internal const string PageKey = "ComponentCenter";

    /// <summary>The stable id of the DLSS 5 local component entry inside that page.</summary>
    internal const string Dlss5EntryId = "dlss5";

    /// <summary>Navigation tag used by the DLSS 5 detail's component-centre card.</summary>
    internal const string NavigationTag = "navigation:component-center";

    /// <summary>
    /// Rows whose capability moved into the DLSS 5 component entry. They remain
    /// option-tree keys (search, layout, diagnostics) but are not rendered by
    /// any designed page; the component centre owns the live controls.
    /// </summary>
    internal static readonly string[] Dlss5MovedKeys =
    [
        "ActionDlss5PickRuntime",
        "ActionDlss5Reprobe",
        "NvidiaDlss5Status",
    ];

    internal static bool IsDlss5Moved(string? key) =>
        key is not null && Array.IndexOf(Dlss5MovedKeys, key) >= 0;

    /// <summary>
    /// The focus request produced by a navigation. A normal open of the
    /// component centre produces null and must not expand or focus the DLSS 5
    /// entry; only the detail page's card asks for it.
    /// </summary>
    internal static string? FocusId(bool fromDlss5Detail) =>
        fromDlss5Detail ? Dlss5EntryId : null;

    /// <summary>
    /// Whether a browse selection still names the component centre. The
    /// projected page address (also the sidebar card's tag) is
    /// "SectionComponents", while the classic option row keeps the original
    /// "ComponentCenter" key. Both must survive the navigation pass so a
    /// one-shot DLSS 5 focus request is consumed by ApplyPendingFocus rather
    /// than cleared before the control has had a chance to read it.
    /// </summary>
    internal static bool IsPageSelection(string? sectionId) =>
        sectionId is PageKey or SettingsTopNavigation.ComponentsPage;
}
