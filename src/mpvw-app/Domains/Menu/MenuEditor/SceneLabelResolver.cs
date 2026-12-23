using mpv_winui.Lexicon.Language;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace mpv_winui.Domains.Menu.MenuEditor;

/// <summary>
/// Resolves an AppLang property by name, for the editor.
///
/// <para>Lives beside the page rather than in the Menu domain because the player
/// page has its own resolver for its own rows; this one serves the editor's tree
/// and picker, which run in a window with no player page at all.</para>
///
/// <para><b>Typed access, not <c>Assembly.GetType("…AppLang")</c>.</b> Looking the
/// type up by string is invisible to the trimmer and the AOT analyzer, which
/// said so (IL2026 / IL2080) when this file was first written that way. Naming
/// the type directly removes both warnings and makes a rename a compile error
/// rather than a silently empty menu caption. <see cref="AppLang"/> already
/// carries <c>DynamicallyAccessedMembers(PublicProperties)</c> for exactly this
/// reason — see the note on <c>MenuBarBuilder.ResolveAppLang</c>, which is the
/// same lookup done from the player side.</para>
/// </summary>
internal static class SceneLabelResolver
{
    public static string? Resolve(string key) =>
        typeof(AppLang).GetProperty(key, BindingFlags.Public | BindingFlags.Instance)?
            .GetValue(AppContext.AppLang) as string;

    /// <summary>Every <c>labelKey</c> the app knows, for the editor's picker.</summary>
    public static string[] KnownKeys()
    {
        var names = new List<string>();
        foreach (var property in typeof(AppLang).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType == typeof(string) && property.CanRead)
            {
                names.Add(property.Name);
            }
        }
        names.Sort(StringComparer.Ordinal);
        return [.. names];
    }
}
