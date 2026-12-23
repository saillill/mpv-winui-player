using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>What a click on a breadcrumb segment asks the page to do.</summary>
internal enum SettingsBreadcrumbTarget
{
    /// <summary>The segment is the page itself; nothing to do.</summary>
    None,

    /// <summary>The category's overview (clears the leaf and the advanced branch).</summary>
    Root,

    /// <summary>The parent page of a detail page.</summary>
    Parent,
}

/// <summary>
/// The rules that turn a name into a page, and a page into a trail.
///
/// <para>Three surfaces have to agree about where a click lands: the design's
/// navigation rows, the breadcrumb, and the back stack. The previous round had
/// each of them compare a different string -- a row key in one place, a leaf id
/// in another -- and the DLSS 5 row resolved to no page at all, so the click fell
/// through to the category overview. Keeping the rules here, without a visual
/// tree, is what lets them be tested.</para>
///
/// <para>A page is addressed by its <see cref="SettingsBrowsePage.Address"/>
/// (its browse group id when it has one). A row key is accepted only as a
/// fallback, so a location stored by the previous round still resolves.</para>
/// </summary>
internal static class SettingsRouting
{
    /// <summary>The page a navigation tag names, or null when nothing matches.</summary>
    internal static SettingsBrowsePage? PageFor(IReadOnlyList<SettingsBrowsePage> pages, string? tag) =>
        SettingsBrowsePages.Find(pages, tag);

    /// <summary>
    /// The page a detail page was opened from, or null.
    ///
    /// A detail page (DLSS 5, shader settings) has no card on the overview, so
    /// without this the breadcrumb would show 视频 · DLSS 5 and the parent would
    /// be unreachable except by going back.
    /// </summary>
    internal static SettingsBrowsePage? ParentOf(IReadOnlyList<SettingsBrowsePage> pages, SettingsBrowsePage? page)
    {
        if (page is null || SettingsBrowsePages.DetailParent(page.GroupId) is not { } parent)
        {
            return null;
        }

        return SettingsBrowsePages.Find(pages, parent);
    }

    /// <summary>The breadcrumb trail for a location: category, branch, parent, leaf.</summary>
    internal static List<string> Trail(
        string categoryCaption,
        string? pageCaption,
        string? parentCaption,
        bool advanced,
        string advancedCaption)
    {
        var trail = new List<string> { categoryCaption };
        if (advanced)
        {
            trail.Add(advancedCaption);
        }

        if (!string.IsNullOrEmpty(parentCaption))
        {
            trail.Add(parentCaption);
        }

        if (!string.IsNullOrEmpty(pageCaption))
        {
            trail.Add(pageCaption);
        }

        return trail;
    }

    /// <summary>
    /// What a breadcrumb click means. A segment that names the current page is
    /// inert: re-entering the same page would push a duplicate back step.
    /// </summary>
    internal static SettingsBreadcrumbTarget BreadcrumbTarget(
        SettingsBrowsePage? page, bool advanced, int index)
    {
        if (index == 0)
        {
            return SettingsBreadcrumbTarget.Root;
        }

        if (index != 1)
        {
            return SettingsBreadcrumbTarget.None;
        }

        if (advanced)
        {
            return SettingsBreadcrumbTarget.Root;
        }

        return page is not null && SettingsBrowsePages.DetailParent(page.GroupId) is not null
            ? SettingsBreadcrumbTarget.Parent
            : SettingsBreadcrumbTarget.None;
    }

    /// <summary>
    /// The location a back step returns to when the stack has nothing recorded
    /// for it: a detail page's parent, else the category overview. Used only as a
    /// guard; the history stack is the real source.
    /// </summary>
    internal static string? FallbackAddress(IReadOnlyList<SettingsBrowsePage> pages, SettingsBrowsePage? page) =>
        ParentOf(pages, page)?.Address;
}
