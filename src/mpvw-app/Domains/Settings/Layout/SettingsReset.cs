using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings.Layout;

internal enum SettingsResetScopeKind
{
    Page,
    Category,
    Section,
    Advanced,
}

internal enum SettingsResetOutcome
{
    Cancelled,
    Applied,
    Failed,
}

internal sealed record SettingsResetScope<T>(
    SettingsResetScopeKind Kind,
    string Caption,
    string Label,
    IReadOnlyList<T> Targets);

internal sealed record SettingsResetDecision(
    string Key,
    bool IsAction,
    bool IsStoredProperty,
    bool IsOverriddenByConfigFile,
    bool IsKeyCaptureEditable,
    bool HasKeyCaptureReset,
    bool HasKeyCaptureDefault);

internal static class SettingsResetPolicy
{
    internal static bool CanReset(SettingsResetDecision decision) =>
        !decision.IsAction
        && ((decision.IsStoredProperty && !decision.IsOverriddenByConfigFile)
            || (decision.IsKeyCaptureEditable && decision.HasKeyCaptureReset
                && decision.HasKeyCaptureDefault));

    internal static IReadOnlyList<string> StoredKeys(
        IEnumerable<SettingsResetDecision> decisions) =>
        decisions
            .Where(CanReset)
            .Where(decision => !decision.IsKeyCaptureEditable)
            .Select(decision => decision.Key)
            .Distinct(StringComparer.Ordinal)
            .ToList();
}

internal static class SettingsResetScopes
{
    internal static List<SettingsResetScope<T>> Build<T>(
        IReadOnlyList<T> rows,
        IReadOnlyList<SettingsBrowsePage> pages,
        string? selectedSection,
        bool browsingAdvanced,
        string? currentCategoryCaption,
        Func<T, string> keyOf,
        Func<T, string?> sectionCaptionOf,
        Func<T, bool> isAdvanced,
        bool blockedBySearchOrCustomize,
        string resetCaption,
        string resetCurrentCategoryCaption,
        string advancedSettingsCaption,
        Func<T, bool> canReset)
    {
        var scopes = new List<SettingsResetScope<T>>();
        if (blockedBySearchOrCustomize)
        {
            return scopes;
        }

        void Add(SettingsResetScopeKind kind, string caption, IEnumerable<T> scope, string label)
        {
            var targets = scope.Where(canReset).ToList();
            if (targets.Count == 0)
            {
                return;
            }

            scopes.Add(new SettingsResetScope<T>(kind, caption, label, targets));
        }

        if (SettingsBrowsePages.Find(pages, selectedSection) is { } page)
        {
            Add(
                SettingsResetScopeKind.Page,
                $"{resetCaption} {page.Caption}",
                rows.Where(o => page.Keys.Contains(keyOf(o), StringComparer.Ordinal)),
                page.Caption);
        }
        else if (browsingAdvanced)
        {
            Add(
                SettingsResetScopeKind.Advanced,
                $"{resetCaption} {advancedSettingsCaption}",
                rows.Where(isAdvanced),
                advancedSettingsCaption);
        }
        else
        {
            Add(
                SettingsResetScopeKind.Category,
                resetCurrentCategoryCaption,
                rows,
                currentCategoryCaption ?? string.Empty);
            foreach (var group in rows.GroupBy(sectionCaptionOf)
                         .Where(group => !string.IsNullOrWhiteSpace(group.Key)))
            {
                Add(
                    SettingsResetScopeKind.Section,
                    $"{resetCaption} {group.Key}",
                    group,
                    group.Key!);
            }
        }

        return scopes;
    }
}

internal static class SettingsResetRunner
{
    internal static async Task<SettingsResetOutcome> RunAsync(
        Func<Task<bool>>? confirm,
        Action apply,
        Action? afterApply,
        Func<Task>? persist,
        Action success,
        Action<Exception> failure)
    {
        try
        {
            if (confirm is not null && !await confirm())
            {
                return SettingsResetOutcome.Cancelled;
            }

            apply();
            afterApply?.Invoke();
            if (persist is not null)
            {
                await persist();
            }

            success();
            return SettingsResetOutcome.Applied;
        }
        catch (Exception ex)
        {
            failure(ex);
            return SettingsResetOutcome.Failed;
        }
    }
}
