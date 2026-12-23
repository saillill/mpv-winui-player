using System;

namespace mpv_winui.Domains.Playback;

/// <summary>What the A-B entry will do next for mpv's live point readback.</summary>
internal enum AbLoopNextAction
{
    Unknown,
    SetStart,
    SetEnd,
    Clear,
}

/// <summary>
/// One rule for both the A-B command and its feedback. The shipped libmpv
/// rejects bare ab-loop-a/ab-loop-b property names as commands; the player
/// sends the explicit <c>set</c> form. Its native getter returns -1 when a
/// point is not set, while a stored zero is a real point and stays zero.
/// Negative finite values follow the existing command branches (treated as
/// not set); non-finite values are unknown and fall back to the static label.
/// </summary>
internal static class AbLoopActionState
{
    public const string PropertyA = "ab-loop-a";
    public const string PropertyB = "ab-loop-b";
    public const string ClearValue = "no";

    public static AbLoopNextAction Classify(double a, double b)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b))
        {
            return AbLoopNextAction.Unknown;
        }

        if (a < 0 && b < 0)
        {
            return AbLoopNextAction.SetStart;
        }

        if (a >= 0 && b < 0)
        {
            return AbLoopNextAction.SetEnd;
        }

        return AbLoopNextAction.Clear;
    }

    public static bool HasActionLabels(string? language) =>
        string.Equals(language, "zh-CN", StringComparison.OrdinalIgnoreCase)
        || string.Equals(language, "en-US", StringComparison.OrdinalIgnoreCase);

    public static string SelectLabel(
        AbLoopNextAction action,
        string? language,
        string original,
        string setStart,
        string setEnd,
        string clear)
    {
        if (!HasActionLabels(language))
        {
            return original;
        }

        var label = action switch
        {
            AbLoopNextAction.SetStart => setStart,
            AbLoopNextAction.SetEnd => setEnd,
            AbLoopNextAction.Clear => clear,
            _ => original,
        };
        return string.IsNullOrWhiteSpace(label) ? original : label;
    }
}
