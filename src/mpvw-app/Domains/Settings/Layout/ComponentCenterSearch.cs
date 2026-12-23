using mpv_winui.Lexicon.Language;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>
/// Search vocabulary for the real page-level labels and controls of the
/// component centre. These are search-only aliases: they do not add options,
/// settings or actions. Every hit resolves to one navigation card, and that
/// card opens the ordinary component centre without running any of the page's
/// controls (re-check, catalog refresh, install, and so on).
/// </summary>
internal static class ComponentCenterSearch
{
    private static readonly AppLang EnglishDefaults = new();

    /// <summary>Stable address consumed by the page's card-click router.</summary>
    internal const string ResultAddress = "search:component-center";

    /// <summary>The tools category glyph already used for components.</summary>
    internal const string ResultGlyph = "\uE943";

    internal static string ResultTitle(AppLang lang) => lang.SettingsComponentCenterTitle;

    internal static string ResultDescription(AppLang lang) => lang.SectionDescComponents;

    /// <summary>
    /// Existing copy for the component page's title, section captions and
    /// page-level controls. No new localized key is introduced. The caller
    /// supplies the other authored language (zh-CN) and the English defaults
    /// are always included, so Chinese and English names both work regardless
    /// of the current UI language. The English spelling variant is derived so
    /// both "centre" and "center" queries reach the same destination.
    /// </summary>
    internal static IReadOnlyList<string> Keywords(AppLang lang, params AppLang[] extraLanguages)
    {
        ArgumentNullException.ThrowIfNull(lang);
        var languages = new List<AppLang> { lang, EnglishDefaults };
        languages.AddRange(extraLanguages.Where(extra => extra is not null));

        var terms = new List<string>();
        foreach (var source in languages)
        {
            terms.AddRange(new[]
            {
                source.SettingsComponentCenterTitle,
                source.SectionComponents,
                source.SectionDescComponents,
                source.FiltersOpenComponentCenter,
                source.ShellUi19CatalogTitle,
                source.ComponentsRefreshCatalog,
                source.ComponentsCheck,
                source.ComponentsDlss5LocalGroup,
                source.ComponentsDlss5Manage,
                source.ComponentsDlss5Reprobe,
                source.ShellUi19GroupComponents,
                source.ShellUi19Notes,
            });
        }

        foreach (var term in terms.ToArray())
        {
            var alternate = SpellingVariant(term);
            if (!string.IsNullOrWhiteSpace(alternate))
            {
                terms.Add(alternate);
            }
        }

        return terms
            .Where(term => !string.IsNullOrWhiteSpace(term))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal static string SearchText(AppLang lang, params AppLang[] extraLanguages) =>
        string.Join("\n", Keywords(lang, extraLanguages));

    private static string SpellingVariant(string text)
    {
        if (text.Contains("centre", StringComparison.OrdinalIgnoreCase))
        {
            return text.Replace("centre", "center", StringComparison.OrdinalIgnoreCase);
        }

        if (text.Contains("center", StringComparison.OrdinalIgnoreCase))
        {
            return text.Replace("center", "centre", StringComparison.OrdinalIgnoreCase);
        }

        return string.Empty;
    }
}
