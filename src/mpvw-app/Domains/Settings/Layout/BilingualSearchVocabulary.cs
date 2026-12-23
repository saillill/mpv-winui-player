using mpv_winui.Lexicon.Language;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>
/// Authored bilingual aliases for search, built only from the public string
/// properties of AppLang. A Chinese/English label, description, page/group
/// caption or static choice label is mapped to its counterparts by property
/// name; no option getter, stored setting, runtime provider or credential is
/// read. This keeps the existing zh-CN/en-US authoring model untouched while
/// making either authored name findable from either UI language.
/// </summary>
internal sealed class BilingualSearchVocabulary
{
    private static readonly PropertyInfo[] StringProperties = typeof(AppLang)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.PropertyType == typeof(string)
            && property.CanRead && property.GetIndexParameters().Length == 0)
        .OrderBy(property => property.Name, StringComparer.Ordinal)
        .ToArray();

    private readonly Dictionary<string, string[]> _alternatives;

    internal BilingualSearchVocabulary(AppLang current, params AppLang[] others)
    {
        ArgumentNullException.ThrowIfNull(current);
        var languages = (others ?? [])
            .Where(language => language is not null)
            .ToArray();
        var collected = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in StringProperties)
        {
            var currentValue = Normalize(property.GetValue(current) as string);
            if (currentValue.Length == 0)
            {
                continue;
            }

            foreach (var other in languages)
            {
                var alternate = Normalize(property.GetValue(other) as string);
                if (alternate.Length == 0
                    || string.Equals(alternate, currentValue, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!collected.TryGetValue(currentValue, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    collected[currentValue] = set;
                }
                set.Add(alternate);
            }
        }

        _alternatives = collected.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray(),
            StringComparer.OrdinalIgnoreCase);
    }

    internal IReadOnlyList<string> AlternativesFor(string? value)
    {
        var key = Normalize(value);
        return key.Length > 0 && _alternatives.TryGetValue(key, out var alternatives)
            ? alternatives
            : Array.Empty<string>();
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
}
