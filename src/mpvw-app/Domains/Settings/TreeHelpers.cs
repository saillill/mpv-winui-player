using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace mpv_winui.Domains.Settings
{
    /// <summary>
    /// Binding helpers for the folder tree's item template.
    ///
    /// A TreeView over RootNodes hands its template a TreeViewNode, so every
    /// accessor here takes the node's Content as <see cref="object"/> and
    /// pattern-matches with <c>as</c>/<c>is</c>. That matters: these run from
    /// generated binding code, and a hard cast to the payload type is exactly
    /// what took the settings page down (NavigationView's MenuItems.Clear()
    /// re-enters the binding component with objects that are not the payload).
    /// </summary>
    public static class TreeHelpers
    {
        public static string TextFor(object? content) =>
            content switch
            {
                TreeViewNodeContent node => node.Text,
                string s => s,
                null => string.Empty,
                _ => content.ToString() ?? string.Empty,
            };

        public static string GlyphFor(object? content) =>
            content is TreeViewNodeContent node ? node.Glyph : "\uE8A5";

        public static MenuFlyout? MenuFor(object? content) =>
            content is TreeViewNodeContent node ? node.Edit.Menu : null;

        /// <summary>Tooltip for the drag handle, localized per node kind.</summary>
        public static string DragTip(object? content) =>
            content is TreeViewNodeContent node ? node.Edit.DragHandleTip : string.Empty;

        /// <summary>Accessible name and tooltip of the node's trailing ⋯ button.</summary>
        public static string MoreNameFor(object? content) =>
            content is TreeViewNodeContent node ? node.Edit.MoreAutomationName : string.Empty;

        /// <summary>Whether the node shows the "Hidden" badge.</summary>
        public static Visibility HiddenVisibility(object? content) =>
            content is TreeViewNodeContent { IsHidden: true }
                ? Visibility.Visible
                : Visibility.Collapsed;

        /// <summary>Text of the "Hidden" badge; empty when the node is visible.</summary>
        public static string HiddenBadgeText(object? content) =>
            content is TreeViewNodeContent { IsHidden: true }
                ? AppContext.AppLang.CustomizeHiddenBadge
                : string.Empty;

        /// <summary>
        /// Dimming for a hidden folder's glyph and label. A hidden folder stays
        /// listed (so it can be brought back) and its text recedes, while the
        /// "Hidden" badge names the state and the row's selection highlight,
        /// drag handle and ⋯ button keep their normal contrast.
        /// </summary>
        public static double OpacityFor(object? content) =>
            content is TreeViewNodeContent { IsHidden: true } ? 0.6 : 1.0;
    }
}
