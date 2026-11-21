using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace mpv_winui.Infrastructure.Common.View;

/// <summary>
/// Resolves theme resources for elements whose effective theme differs from the
/// application theme.
///
/// <para><c>Application.Current.Resources[key]</c> answers for the APPLICATION
/// theme. The shell puts <c>RequestedTheme</c> on the window's content root, so a
/// window on Light under a Dark system has two themes in play at once, and every
/// code-side brush lookup was taking the system one. Two visible failures came
/// from that: white card titles on a near-white light-theme card, and the dark
/// pane painted under a light-theme shell.</para>
///
/// <para>Markup never had this problem - <c>{ThemeResource}</c> resolves against
/// the element - which is why the same screenshot showed dark titles on that dark
/// pane: those follow the element theme and were correct.</para>
/// </summary>
public static class ThemeResource
{
    private static AccessibilitySettings? _accessibility;

    /// <summary>
    /// True while a contrast theme is in force.
    ///
    /// The element theme cannot answer this: a contrast scheme reports itself as
    /// Light or Dark, never as a third value, so without this check every brush
    /// resolved here would come from a normal dictionary. A contrast user would get
    /// the shell's own grey surfaces instead of the Window colour they chose.
    /// </summary>
    internal static bool HighContrast
    {
        get
        {
            _accessibility ??= new AccessibilitySettings();
            return _accessibility.HighContrast;
        }
    }

    /// <summary>The brush for the element's own effective theme.</summary>
    public static Brush Brush(FrameworkElement element, string key)
        => Lookup(element.ActualTheme, key, HighContrast);

    /// <summary>
    /// The brush for a theme named outright, for callers that resolved Auto to an
    /// effective Light or Dark themselves and have no element to ask.
    ///
    /// <para>Contrast is checked here as well, and for the same reason the element
    /// overload checks it: a contrast scheme reports itself as Light or Dark, so a
    /// caller that resolved the theme itself would otherwise paint the shell's own
    /// greys over the Window colour the user chose. Callers of this overload are
    /// shell surfaces - the pane, the window background, the search field - and all
    /// three are exactly the surfaces a contrast theme is meant to replace.</para>
    /// </summary>
    public static Brush Brush(ElementTheme theme, string key)
        => Lookup(theme, key, HighContrast);

    private static Brush Lookup(ElementTheme theme, string key, bool highContrast)
    {
        // Contrast first, and allowed to miss: its dictionary is the only one that
        // knows the Window colour the user picked.
        if (highContrast && TryDictionary("HighContrast", key, out var contrast))
        {
            return contrast!;
        }

        // Two names for dark, because the two dictionary families disagree on it:
        // Styles.xaml declares "Dark", while the framework's own XamlControlsResources
        // declares "Default" for the same case. Missing the framework one would quietly
        // hand back the application-theme brush and undo the fix for every framework
        // key - TextFillColorPrimaryBrush among them.
        if (TryDictionary(theme == ElementTheme.Dark ? "Dark" : "Light", key, out var brush)
            || (theme == ElementTheme.Dark && TryDictionary("Default", key, out brush)))
        {
            return brush!;
        }

        return (Brush)Application.Current.Resources[key];
    }

    private static bool TryDictionary(string name, string key, out Brush? brush)
    {
        brush = Find(Application.Current.Resources, name, key, 0);
        return brush is not null;
    }

    /// <summary>
    /// Theme dictionaries are searched across MERGED dictionaries, not only across
    /// the ones the application's root declares.
    ///
    /// <para>Every theme dictionary this app has lives inside <c>Styles.xaml</c>,
    /// which is merged into <c>App.Resources</c>. <c>ResourceDictionary.
    /// ThemeDictionaries</c> is per-instance: the root dictionary declares none of
    /// its own, so a non-recursive lookup finds nothing, falls through to the
    /// application-theme brush and reinstates the exact bug this class exists to
    /// prevent - while looking like it works.</para>
    /// </summary>
    private static Brush? Find(ResourceDictionary dictionary, string name, string key, int depth)
    {
        if (depth > 8)
        {
            return null;
        }

        if (dictionary.ThemeDictionaries.TryGetValue(name, out var themed)
            && themed is ResourceDictionary themeDictionary
            && themeDictionary.TryGetValue(key, out var value)
            && value is Brush found)
        {
            return found;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (Find(merged, name, key, depth + 1) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
