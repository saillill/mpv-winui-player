using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Width-adaptive control-bar tiers: which control-bar buttons survive at which
/// window width. Pure data/logic (no WinUI types) so the exact source shipped
/// with the app can be linked into unit tests, the same way
/// <see cref="ControlBarLayoutGrammar"/> is.
///
/// Before this module existed the tiers lived in four XAML
/// VisualStates (Wide/Medium/Compact/Narrow ≥700/≥500/≥280). That had three
/// problems:
///   1. it was cumulative - every state only *added* Collapsed setters, and the
///      "Wide" state was empty, so showing a control again depended entirely on
///      the framework restoring a value the state never set back;
///   2. it fought the settings channel: `ApplyControlBarStyle` sets Visibility
///      directly, and a later width change only re-applied its own setters, so
///      the two writers could disagree;
///   3. several buttons were never covered at all (tracks / panel / PiP stayed
///      visible at every width), so the narrowest window still overflowed.
///
/// Here every control has an explicit "hidden from tier N" entry, and the
/// resolved visibility is a single function of (tier, user-hidden set), so both
/// writers produce the same answer.
/// </summary>
internal enum ControlBarTier
{
    /// <summary>Everything visible; the overflow button is hidden.</summary>
    Wide = 0,

    /// <summary>Secondary transport (seek-by-step, playback mode, rate) drops.</summary>
    Standard = 1,

    /// <summary>The full-window toggle drops.</summary>
    Compact = 2,

    /// <summary>The volume strip drops; the bar starts tightening its button pitch.</summary>
    Narrow = 3,

    /// <summary>
    /// Portrait, or narrower than <see cref="ControlBarAdaptiveLayout.NarrowWidth"/>.
    /// The bar keeps a nine-slot grid: previous + play + next in the middle,
    /// three on the left, and on the right the overflow button plus two icons.
    /// Nothing else is dropped -- at this tier the pitch is what gives way, not
    /// the controls (see <c>IsTight</c>).
    /// </summary>
    Minimal = 4,
}

internal static class ControlBarAdaptiveLayout
{
    /// <summary>
    /// Width thresholds in logical pixels. Each value is the width at which the
    /// tier starts (tiers are inclusive lower bounds, so
    /// <c>width &gt;= StandardWidth</c> is the Standard tier).
    /// </summary>
    public const double WideWidth = 820;
    public const double StandardWidth = 620;
    public const double CompactWidth = 460;
    public const double NarrowWidth = 340;

    /// <summary>
    /// The control id is hidden at this tier **and every narrower tier**.
    ///
    /// Only four things drop, in this order, and nothing else does: the
    /// secondary transport, the full-window toggle, the volume strip, and then
    /// aspect (the right group's least-used icon, and the one that lets the
    /// right region be exactly three slots in portrait).
    /// Everything else a portrait window still needs -- previous/next, the track
    /// selector, the panel, PiP and full screen -- survives to the narrowest
    /// tier, because the tier answers "does it fit", not "is this window small".
    /// The previous table hid previous/next, tracks, aspect, fullscreen, panel
    /// and PiP all the way down, which left portrait with a bare play button and
    /// pushed seven reachable actions into the menu.
    ///
    /// The controls on each side of a portrait bar fall out of this table rather
    /// than being counted: the middle is built from the transport ids, and each
    /// side loses the icons this table takes.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ControlBarTier> HiddenFromTier =
        new Dictionary<string, ControlBarTier>(StringComparer.OrdinalIgnoreCase)
        {
            // --- Standard and below: secondary transport / rarely used ---
            ["skip-back"] = ControlBarTier.Standard,
            ["skip-forward"] = ControlBarTier.Standard,
            ["random"] = ControlBarTier.Standard,
            ["rate"] = ControlBarTier.Standard,

            // --- Compact and below: the secondary window mode ---
            ["fullwindow"] = ControlBarTier.Compact,

            // --- Narrow and below: the widest non-essential element ---
            ["volume-slider"] = ControlBarTier.Narrow,

            // --- Minimal only: the right group gives up its least-used icons
            // so that More plus two icons is the whole right region. ---
            ["aspect"] = ControlBarTier.Minimal,
            ["music-lyrics"] = ControlBarTier.Minimal,
        };

    /// <summary>
    /// The bottom-bar More menu's command catalogue, in menu order. The bool is
    /// true when an explicit user-hide preference suppresses the entry.
    ///
    /// The legacy width tiers (kept for the audio and compact branches) read the
    /// subset they can hide. The video P0 resolver can demote every entry here
    /// as a width falls, and it uses the same flags, so a player who hid a
    /// movable icon is never offered it again by More. Fixed transport and
    /// video-tool entries ignore that preference because those controls have no
    /// user-hide switch. The slider is intentionally absent: the mute button is
    /// the menu command and a second volume row would duplicate it.
    /// </summary>
    public static readonly (string Id, bool RespectsUserHide)[] OverflowEntries =
    [
        ("skip-back", false),
        ("skip-forward", false),
        ("random", true),
        ("rate", false),
        ("aspect", true),
        ("previous", false),
        ("next", false),
        ("fullwindow", true),
        ("tracks", true),
        ("panel", true),
        ("pip", true),
        ("fullscreen", true),
        ("equalizer", false),
        ("delay", false),
        ("ab-loop", false),
        ("music-queue", true),
        ("music-lyrics", true),
    ];

    /// <summary>Every control id the adaptive layout can hide (used by the overflow menu).</summary>
    public static IEnumerable<string> AllAdaptiveIds => HiddenFromTier.Keys;

    /// <summary>Tier for a control-bar width in logical pixels, ignoring orientation.</summary>
    public static ControlBarTier TierFor(double width) => TierFor(width, 0);

    /// <summary>
    /// Tier for a window of this logical size.
    ///
    /// Orientation is part of the answer. The previous version claimed a
    /// portrait window "is narrow by definition, so its width already selects a
    /// low tier", and that is false at the size people actually use: a
    /// 384x744 portrait window is above <see cref="NarrowWidth"/> and landed in
    /// <see cref="ControlBarTier.Narrow"/>, so the portrait rules never ran and
    /// the bar fell back to whatever the width tiers happened to leave. A
    /// window that is taller than it is wide is portrait whatever its width.
    /// </summary>
    public static ControlBarTier TierFor(double width, double height)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            // Not measured yet: assume the roomiest layout rather than hiding
            // controls that would fit.
            return ControlBarTier.Wide;
        }

        if (IsPortrait(width, height))
        {
            return ControlBarTier.Minimal;
        }

        if (width >= WideWidth)
        {
            return ControlBarTier.Wide;
        }
        if (width >= StandardWidth)
        {
            return ControlBarTier.Standard;
        }
        if (width >= CompactWidth)
        {
            return ControlBarTier.Compact;
        }
        if (width >= NarrowWidth)
        {
            return ControlBarTier.Narrow;
        }

        return ControlBarTier.Minimal;
    }

    /// <summary>
    /// True when the window is taller than it is wide. Unmeasured sizes are not
    /// portrait, so a not-yet-laid-out bar is never mistaken for one.
    /// </summary>
    public static bool IsPortrait(double width, double height) =>
        width > 0 && height > 0 && height > width;

    /// <summary>
    /// True when the bar should tighten its button pitch. The narrow tiers keep
    /// three controls on each side plus three in the middle, and at the default
    /// 40px pitch that is 400px of buttons in a 340px window -- the row would
    /// clip. The pitch gives way before the controls do.
    /// </summary>
    public static bool IsTight(ControlBarTier tier) => tier >= ControlBarTier.Narrow;

    /// <summary>
    /// True when the overflow menu would offer at least one control right now.
    ///
    /// This is the More button's visibility rule, and it is deliberately the
    /// same question the menu answers. It used to be
    /// <c>tier != Wide || userHidden.Count &gt; 0</c>, which is a different
    /// question twice over: a tier below Wide can still have every control it
    /// keeps on the bar, and a control the user hid on purpose is never offered
    /// back by the menu. Either way the button appeared with nothing behind it.
    /// </summary>
    public static bool HasOverflowContent(
        ControlBarTier tier,
        IReadOnlySet<string> userHidden,
        Func<string, bool>? isAvailable = null)
    {
        foreach (var (id, respectsUserHide) in OverflowEntries)
        {
            if (isAvailable is not null && !isAvailable(id))
            {
                continue;
            }

            // Already on the bar: the menu does not repeat it.
            if (IsVisible(id, tier, userHidden))
            {
                continue;
            }
            // Hidden on purpose: the menu does not undo that.
            if (respectsUserHide && userHidden is not null && userHidden.Contains(id))
            {
                continue;
            }
            return true;
        }
        return false;
    }

    /// <summary>True when the tier alone keeps the control visible.</summary>
    public static bool VisibleAtTier(string id, ControlBarTier tier)
    {
        return !HiddenFromTier.TryGetValue(id, out var from) || tier < from;
    }

    /// <summary>
    /// Final visibility: the user's "hidden icons" preference wins over the
    /// tier, and the tier wins over the default. A control the user hid is never
    /// shown back by widening the window.
    /// </summary>
    public static bool IsVisible(string id, ControlBarTier tier, IReadOnlySet<string> userHidden)
    {
        return userHidden is null || !userHidden.Contains(id) ? VisibleAtTier(id, tier) : false;
    }

    /// <summary>
    /// The settings channel only knows the "volume" id (one toggle for the
    /// mute button and its slider). The tier treats the slider separately
    /// because the slider is the widest non-essential element in the bar.
    /// </summary>
    public const string VolumeId = "volume";
    public const string VolumeSliderId = "volume-slider";
    /// <summary>
    /// True when the chosen player skin removes this control from the bar.
    ///
    /// This is the whole of what `PlayerStyle` does to the control bar, and it exists
    /// because the setting previously did nothing: it reached only
    /// <c>PlayerControl.ApplyPlayerStyle</c>, which assigns a <c>Style</c> whose single setter
    /// is <c>Template</c> -- and WinUI never applies a Template setter to a
    /// <c>UserControl</c>, which is what <c>PlayerControl</c> is. Measured: the Style was
    /// assigned while <c>Control.Template</c> stayed null, so all three skins rendered the
    /// same inline tree.
    ///
    /// The rule is taken from the setting's own description
    /// (<c>Languages/en-US.json:1470</c>): "Compact narrows the bar and drops the volume
    /// slider". That is the only part of the promise that names a control, so it is the only
    /// part encoded here; Centre's promise is positional and is not a hide rule.
    ///
    /// Pure and side-effect free so <c>mpv-conf-test</c> can assert it without a window.
    /// </summary>
    public static bool SkinHides(string playerStyle, string id)
    {
        if (string.IsNullOrEmpty(playerStyle) || string.IsNullOrEmpty(id))
        {
            return false;
        }

        return string.Equals(playerStyle, "Compact", StringComparison.OrdinalIgnoreCase)
            && string.Equals(id, VolumeSliderId, StringComparison.OrdinalIgnoreCase);
    }

    // ===== Video P0: slot-based width solver =====

    /// <summary>Root Grid horizontal padding in PlayerControl.xaml (4 DIP each side).</summary>
    public const double VideoHorizontalInset = 8;
    public const double VideoButtonWidth = 44;
    public const double VideoPlayButtonWidth = 56;
    public const double VideoVolumeSliderWidth = 88;
    public const double VideoGutter = 12;
    public const double VideoTightGutter = 6;

    /// <summary>
    /// Least-essential first. Only slots that are actually present in the
    /// current custom order are removed, and <c>previous</c>/<c>next</c> leave
    /// as a pair so the main play button does not drift off-centre. <c>play</c>
    /// and <c>volume</c> are never width-demoted; the final fallback below the
    /// main window's minimum width moves <c>panel</c> to More rather than
    /// dropping it. User-hidden ids never enter this loop at all.
    /// </summary>
    public static readonly string[] VideoDemotionOrder =
    [
        "delay",
        "equalizer",
        "ab-loop",
        "music-queue",
        "aspect",
        "rate",
        "pip",
        "random",
        "fullwindow",
        VolumeSliderId,
        "tracks",
        "skip-forward",
        "skip-back",
        "previous",
        "next",
        "fullscreen",
        "panel",
    ];

    /// <summary>
    /// Secondary video tools that are reachable but not resident on the normal
    /// bar. They stay in More even when a wide desktop has room for every icon.
    /// Exposing all of them at once is an explicit geometry-stress mode, not
    /// the production presentation; normal playback would otherwise put 19
    /// controls beside More on a 1132 DIP window.
    /// </summary>
    public static readonly string[] VideoMoreFirstIds =
    [
        "rate",
        "equalizer",
        "delay",
        "ab-loop",
    ];

    /// <summary>Width of one visible slot at the fixed 44 DIP P0 hit target.</summary>
    public static double VideoSlotWidth(string id) => id switch
    {
        "play" => VideoPlayButtonWidth,
        VolumeSliderId => VideoVolumeSliderWidth,
        _ => VideoButtonWidth,
    };

    /// <summary>
    /// True when a more-menu row should exist for this id under the user's
    /// explicit hide list. Non-movable fixed tools ignore that list.
    /// </summary>
    public static bool OffersInOverflow(string id, IReadOnlySet<string> userHidden)
    {
        foreach (var (entryId, respectsUserHide) in OverflowEntries)
        {
            if (!string.Equals(entryId, id, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            return !respectsUserHide || userHidden is null || !userHidden.Contains(id);
        }
        return false;
    }

    /// <summary>
    /// Resolve one width for the normal video bar. The caller passes the ids in
    /// the live CommandBars (so custom order and zone overrides are facts, not
    /// assumptions). The result is deterministic at a width and only removes
    /// items as the bar narrows, which is the boundary-round-trip contract.
    /// </summary>
    public static ControlBarVideoPlan ResolveVideo(
        double width,
        bool centered,
        IReadOnlyList<string> leftIds,
        IReadOnlyList<string> centerIds,
        IReadOnlyList<string> rightIds,
        IReadOnlySet<string>? userHidden = null,
        bool showVideoTools = false,
        string? playerStyle = null,
        Func<string, bool>? isAvailable = null,
        bool exposeAllVideoTools = false)
    {
        userHidden ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = leftIds.Concat(centerIds).Concat(rightIds);
        var initiallyVisible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in all)
        {
            if (IsInitiallyAvailable(id, userHidden, playerStyle, isAvailable))
            {
                initiallyVisible.Add(id);
            }
        }

        // Normal video playback progressively discloses the four secondary
        // video tools through More. They are seeded as already overflowed, so
        // the same fit solver still decides their reachability and the menu
        // cannot lose them. Tests/probes may ask for the dense all-on plan.
        var initiallyOverflowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (showVideoTools && !exposeAllVideoTools)
        {
            foreach (var id in VideoMoreFirstIds)
            {
                if (initiallyVisible.Remove(id))
                {
                    initiallyOverflowed.Add(id);
                }
            }
        }

        if (double.IsNaN(width) || double.IsPositiveInfinity(width) || width <= 0)
        {
            var initialOverflow = OverflowIdsFor(initiallyOverflowed);
            return BuildPlan(centered, leftIds, centerIds, rightIds, initiallyVisible,
                initialOverflow, showVideoTools || initialOverflow.Count > 0, VideoGutter, true);
        }

        var roomy = TryResolve(width, centered, leftIds, centerIds, rightIds,
            initiallyVisible, initiallyOverflowed, showVideoTools, VideoGutter);
        var tight = TryResolve(width, centered, leftIds, centerIds, rightIds,
            initiallyVisible, initiallyOverflowed, showVideoTools, VideoTightGutter);

        // Prefer full-size spacing unless giving up 6 DIP of outer inset keeps a
        // control on the bar (or is the only plan that fits).
        return tight.Fits && (!roomy.Fits || tight.VisibleIds.Count > roomy.VisibleIds.Count)
            ? tight
            : roomy;
    }

    private static bool IsInitiallyAvailable(
        string id,
        IReadOnlySet<string> userHidden,
        string? playerStyle,
        Func<string, bool>? isAvailable)
    {
        if (userHidden.Contains(id))
        {
            return false;
        }
        if (string.Equals(id, VolumeSliderId, StringComparison.OrdinalIgnoreCase)
            && (userHidden.Contains(VolumeId) || SkinHides(playerStyle ?? string.Empty, id)))
        {
            return false;
        }
        return isAvailable is null || isAvailable(id);
    }

    private static ControlBarVideoPlan TryResolve(
        double width,
        bool centered,
        IReadOnlyList<string> leftIds,
        IReadOnlyList<string> centerIds,
        IReadOnlyList<string> rightIds,
        IReadOnlySet<string> initiallyVisible,
        IReadOnlySet<string> initiallyOverflowed,
        bool showVideoTools,
        double gutter)
    {
        var visible = new HashSet<string>(initiallyVisible, StringComparer.OrdinalIgnoreCase);
        var demoted = new HashSet<string>(initiallyOverflowed, StringComparer.OrdinalIgnoreCase);

        while (true)
        {
            var overflow = OverflowIdsFor(demoted);
            var showMore = showVideoTools || overflow.Count > 0;
            var leftWidth = WidthOf(leftIds, visible);
            var rightWidth = WidthOf(rightIds, visible) + (showMore ? VideoButtonWidth : 0);
            var centerWidth = WidthOf(centerIds, visible);
            var fits = Fits(width, centered, leftWidth, rightWidth, centerWidth, gutter);

            if (fits || !DemoteOne(visible, demoted, centered))
            {
                return BuildPlan(centered, leftIds, centerIds, rightIds, visible,
                    overflow, showMore, gutter, fits);
            }
        }
    }

    private static List<string> OverflowIdsFor(IReadOnlySet<string> demoted)
    {
        var result = new List<string>();
        foreach (var (id, _) in OverflowEntries)
        {
            if (demoted.Contains(id))
            {
                result.Add(id);
            }
        }
        return result;
    }

    private static double WidthOf(IReadOnlyList<string> ids, IReadOnlySet<string> visible)
    {
        double total = 0;
        foreach (var id in ids)
        {
            if (visible.Contains(id))
            {
                total += VideoSlotWidth(id);
            }
        }
        return total;
    }

    /// <summary>
    /// Geometry shared by the resolver and its boundary tests. For the centred
    /// layout the two star columns are equal, so the auto-width middle is on
    /// <c>width / 2</c>; both outer groups (including their outer gutter) must
    /// fit that half after the middle takes its width. Classic puts fixed
    /// groups at both edges with one star spacer between them.
    /// </summary>
    public static bool Fits(
        double width,
        bool centered,
        double leftWidth,
        double rightWidth,
        double centerWidth,
        double gutter)
    {
        var inner = width - VideoHorizontalInset;
        if (centered)
        {
            var sideBudget = (inner - centerWidth) / 2;
            return centerWidth >= 0
                && leftWidth + gutter <= sideBudget + 1e-9
                && rightWidth + gutter <= sideBudget + 1e-9;
        }
        return leftWidth + rightWidth + centerWidth + 2 * gutter <= inner + 1e-9;
    }

    private static bool DemoteOne(HashSet<string> visible, HashSet<string> demoted, bool centered)
    {
        foreach (var id in VideoDemotionOrder)
        {
            if (!visible.Contains(id))
            {
                continue;
            }

            if (centered && id is ("skip-back" or "skip-forward"))
            {
                // Secondary seek buttons bracket the primary CTA just like
                // previous/next. Removing only one of them shifts the play
                // button off the geometric midline (observed at 384-427 DIP).
                var removed = visible.Remove("skip-back");
                if (removed)
                {
                    demoted.Add("skip-back");
                }
                if (visible.Remove("skip-forward"))
                {
                    demoted.Add("skip-forward");
                    removed = true;
                }
                if (removed)
                {
                    return true;
                }
                continue;
            }

            if (id is "previous" or "next")
            {
                var removed = visible.Remove("previous");
                if (removed)
                {
                    demoted.Add("previous");
                }
                if (visible.Remove("next"))
                {
                    demoted.Add("next");
                    removed = true;
                }
                if (removed)
                {
                    return true;
                }
                continue;
            }

            visible.Remove(id);
            demoted.Add(id);
            return true;
        }
        return false;
    }

    private static ControlBarVideoPlan BuildPlan(
        bool centered,
        IReadOnlyList<string> leftIds,
        IReadOnlyList<string> centerIds,
        IReadOnlyList<string> rightIds,
        IReadOnlySet<string> visible,
        IReadOnlyList<string> overflow,
        bool showMore,
        double gutter,
        bool fits)
    {
        var visibleCopy = new HashSet<string>(visible, StringComparer.OrdinalIgnoreCase);
        var overflowCopy = overflow.ToArray();
        var leftWidth = WidthOf(leftIds, visibleCopy);
        var centerWidth = WidthOf(centerIds, visibleCopy);
        var rightWidth = WidthOf(rightIds, visibleCopy) + (showMore ? VideoButtonWidth : 0);
        return new ControlBarVideoPlan(
            centered, gutter, fits, showMore,
            visibleCopy, overflowCopy, leftWidth, rightWidth, centerWidth);
    }

}

/// <summary>Result of resolving one video bottom-bar width.</summary>
internal sealed class ControlBarVideoPlan
{
    internal ControlBarVideoPlan(
        bool centered,
        double gutter,
        bool fits,
        bool showMore,
        IReadOnlySet<string> visibleIds,
        IReadOnlyList<string> overflowIds,
        double leftWidth,
        double rightWidth,
        double centerWidth)
    {
        Centered = centered;
        Gutter = gutter;
        Fits = fits;
        ShowMore = showMore;
        VisibleIds = visibleIds;
        OverflowIds = overflowIds;
        LeftWidth = leftWidth;
        RightWidth = rightWidth;
        CenterWidth = centerWidth;
    }

    public bool Centered { get; }
    public double Gutter { get; }
    public bool Fits { get; }
    public bool ShowMore { get; }
    public IReadOnlySet<string> VisibleIds { get; }
    public IReadOnlyList<string> OverflowIds { get; }
    public double LeftWidth { get; }
    public double RightWidth { get; }
    public double CenterWidth { get; }
}

/// <summary>Pure marker clamping used by the progress-track overlays.</summary>
internal static class ControlBarTimelineGeometry
{
    public static double MarkerLeft(double fraction, double trackWidth, double markerWidth)
    {
        if (double.IsNaN(fraction) || double.IsNaN(trackWidth) || double.IsNaN(markerWidth)
            || trackWidth <= 0 || markerWidth <= 0)
        {
            return 0;
        }
        fraction = Math.Clamp(fraction, 0, 1);
        var center = fraction * trackWidth;
        return Math.Clamp(center - markerWidth / 2, 0, Math.Max(0, trackWidth - markerWidth));
    }

    public static double CenterTop(double canvasHeight, double markerHeight)
    {
        if (double.IsNaN(canvasHeight) || double.IsNaN(markerHeight) || canvasHeight <= markerHeight)
        {
            return 0;
        }
        return (canvasHeight - markerHeight) / 2;
    }
}
