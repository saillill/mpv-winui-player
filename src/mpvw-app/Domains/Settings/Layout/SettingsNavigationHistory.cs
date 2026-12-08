using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Layout;

internal sealed record SettingsLocation(string Category, string? Anchor, bool Advanced, string Query, double Offset = 0)
{
    internal bool SamePage(SettingsLocation other) => Category == other.Category && Anchor == other.Anchor
        && Advanced == other.Advanced && Query == other.Query;
}

internal sealed class SettingsNavigationHistory
{
    private readonly Stack<SettingsLocation> _back = new();
    internal SettingsLocation? Current { get; private set; }
    internal bool CanGoBack => _back.Count > 0;

    internal void Visit(SettingsLocation next, double previousOffset)
    {
        if (Current is { } current && !current.SamePage(next))
        {
            // Editing a query is one search operation, not a Back step per keystroke.
            if (!(current.Query.Length > 0 && next.Query.Length > 0 && current.Category == next.Category))
            {
                if (_back.Count >= 100)
                {
                    var keep = _back.ToArray();
                    _back.Clear();
                    for (var i = 98; i >= 0; i--) _back.Push(keep[i]);
                }
                _back.Push(current with { Offset = previousOffset });
            }
        }
        Current = next;
    }

    internal SettingsLocation? Back()
    {
        if (!_back.TryPop(out var previous)) return null;
        return Current = previous;
    }
}
