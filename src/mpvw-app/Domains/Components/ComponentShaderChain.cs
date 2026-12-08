using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Components;

public sealed record ComponentShaderPlan(IReadOnlyList<string> Paths, IReadOnlyList<string> OwnedPaths);

/// <summary>Reconciles only owned shader references without interpreting mpv aliases or URLs.</summary>
public static class ComponentShaderChain
{
    public static IReadOnlyList<string> Compose(
        IEnumerable<string> currentPaths,
        IEnumerable<string> previousOwnedPaths,
        IEnumerable<string> targetOwnedPaths) => Plan(currentPaths, previousOwnedPaths, targetOwnedPaths).Paths;

    public static ComponentShaderPlan Plan(
        IEnumerable<string> currentPaths,
        IEnumerable<string> previousOwnedPaths,
        IEnumerable<string> targetOwnedPaths)
    {
        ArgumentNullException.ThrowIfNull(currentPaths);
        ArgumentNullException.ThrowIfNull(previousOwnedPaths);
        ArgumentNullException.ThrowIfNull(targetOwnedPaths);
        var current = ReadPaths(currentPaths, nameof(currentPaths));
        var previous = ReadPaths(previousOwnedPaths, nameof(previousOwnedPaths));
        var target = ReadPaths(targetOwnedPaths, nameof(targetOwnedPaths));

        var remaining = new Dictionary<string, int>(ShaderPathComparer.Instance);
        foreach (var path in previous) remaining[path] = remaining.GetValueOrDefault(path) + 1;
        var result = current.ToList();
        // Components append passes. Remove only the recorded number of owned
        // occurrences, preserving the user's original or subsequently repeated passes.
        for (var i = result.Count - 1; i >= 0; i--)
        {
            if (!remaining.TryGetValue(result[i], out var count) || count == 0) continue;
            remaining[result[i]] = count - 1;
            result.RemoveAt(i);
        }
        // Existing duplicates can be intentional repeated passes. Deduplicate
        // only additions; do not rewrite the user's unowned processing chain.
        var present = new HashSet<string>(result, ShaderPathComparer.Instance);
        var added = new List<string>();
        foreach (var path in target)
        {
            if (present.Add(path))
            {
                result.Add(path);
                added.Add(path);
            }
        }
        return new(result.AsReadOnly(), added.AsReadOnly());
    }

    private static string[] ReadPaths(IEnumerable<string> paths, string argument)
    {
        var result = paths.ToArray();
        if (result.Any(path => string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['\0', '\r', '\n']) >= 0))
            throw new ArgumentException("Shader paths must be nonempty and contain no NUL or line breaks.", argument);
        return result;
    }

    private sealed class ShaderPathComparer : IEqualityComparer<string>
    {
        internal static readonly ShaderPathComparer Instance = new();

        public bool Equals(string? first, string? second)
        {
            if (first is null || second is null)
                return first == second;
            if (IsWindowsAbsolute(first) && IsWindowsAbsolute(second))
                return StringComparer.OrdinalIgnoreCase.Equals(NormalizeSlashes(first), NormalizeSlashes(second));
            return StringComparer.Ordinal.Equals(first, second);
        }

        public int GetHashCode(string value) => IsWindowsAbsolute(value)
            ? StringComparer.OrdinalIgnoreCase.GetHashCode(NormalizeSlashes(value))
            : StringComparer.Ordinal.GetHashCode(value);

        private static string NormalizeSlashes(string value) => value.Replace('/', '\\');

        private static bool IsWindowsAbsolute(string value) =>
            value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && IsSlash(value[2])
            || value.Length >= 5 && IsSlash(value[0]) && IsSlash(value[1]);

        private static bool IsSlash(char value) => value is '/' or '\\';
    }
}
