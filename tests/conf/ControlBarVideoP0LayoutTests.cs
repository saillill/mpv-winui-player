using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// Player bottom-bar P0 layout contract. These tests run against the same pure
/// resolver the WinUI control calls; no window or XAML host is constructed.
/// </summary>
[TestFixture]
public sealed class ControlBarVideoP0LayoutTests
{
    private static readonly string[] ModernLeft =
        ["volume", "volume-slider", "tracks", "random", "panel"];

    private static readonly string[] ModernCenter =
        ["previous", "skip-back", "play", "skip-forward", "next"];

    private static readonly string[] ModernRight =
        ["aspect", "pip", "fullwindow", "fullscreen", "rate", "equalizer", "delay", "ab-loop", "music-queue"];

    private static readonly string[] ClassicLeft =
        ["play", "previous", "next", "skip-back", "skip-forward", "random", "panel"];

    private static readonly string[] ClassicRight =
        ["volume", "volume-slider", "tracks", "aspect", "pip", "fullwindow", "fullscreen", "rate", "equalizer", "delay", "ab-loop", "music-queue"];

    private static readonly string[] MovableUserHideable =
        ["volume", "tracks", "random", "panel", "aspect", "pip", "fullwindow", "fullscreen", "music-queue"];

    private static IReadOnlySet<string> NothingHidden() =>
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlySet<string> Hidden(params string[] ids) =>
        new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);

    private static ControlBarVideoPlan ResolveModern(
        double width,
        IReadOnlySet<string>? hidden = null,
        bool showVideoTools = true,
        string? playerStyle = null,
        IReadOnlyList<string>? left = null,
        IReadOnlyList<string>? center = null,
        IReadOnlyList<string>? right = null,
        bool exposeAllVideoTools = true) =>
        ControlBarAdaptiveLayout.ResolveVideo(
            width,
            centered: true,
            left ?? ModernLeft,
            center ?? ModernCenter,
            right ?? ModernRight,
            hidden ?? NothingHidden(),
            showVideoTools,
            playerStyle,
            exposeAllVideoTools: exposeAllVideoTools);

    // Production presentation: the default solver behavior used by PlayerControl.
    private static ControlBarVideoPlan ResolvePublishedModern(
        double width,
        IReadOnlySet<string>? hidden = null,
        bool showVideoTools = true,
        string? playerStyle = null) =>
        ResolveModern(width, hidden, showVideoTools, playerStyle, exposeAllVideoTools: false);

    private static ControlBarVideoPlan ResolveClassic(
        double width,
        IReadOnlySet<string>? hidden = null,
        bool showVideoTools = true,
        string? playerStyle = null,
        bool exposeAllVideoTools = true) =>
        ControlBarAdaptiveLayout.ResolveVideo(
            width,
            centered: false,
            ClassicLeft,
            Array.Empty<string>(),
            ClassicRight,
            hidden ?? NothingHidden(),
            showVideoTools,
            playerStyle,
            exposeAllVideoTools: exposeAllVideoTools);

    private static string Shape(ControlBarVideoPlan plan) =>
        $"g={plan.Gutter}|m={plan.ShowMore}|v={string.Join(',', plan.VisibleIds.OrderBy(x => x, StringComparer.Ordinal))}|o={string.Join(',', plan.OverflowIds)}";

    [Test]
    public void ExplicitDenseGeometryStressKeepsAllNineteenControlsAndCentresTheTransport()
    {
        var plan = ResolveModern(1366);

        Assert.Multiple(() =>
        {
            Assert.That(plan.Fits, Is.True);
            Assert.That(plan.Centered, Is.True);
            Assert.That(plan.Gutter, Is.EqualTo(ControlBarAdaptiveLayout.VideoGutter));
            Assert.That(plan.ShowMore, Is.True, "video tools always have a More route");
            Assert.That(plan.OverflowIds, Is.Empty);
            Assert.That(plan.VisibleIds, Is.SupersetOf(ModernLeft.Concat(ModernCenter).Concat(ModernRight)));
            Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds), Is.Empty);
            Assert.That(plan.LeftWidth, Is.EqualTo(264));
            Assert.That(plan.CenterWidth, Is.EqualTo(232));
            Assert.That(plan.RightWidth, Is.EqualTo(440), "nine right controls plus More");
        });

        var inner = 1366 - ControlBarAdaptiveLayout.VideoHorizontalInset;
        var sideBudget = (inner - plan.CenterWidth) / 2;
        Assert.That(4 + sideBudget + plan.CenterWidth / 2, Is.EqualTo(1366 / 2.0).Within(1e-9),
            "equal star columns put the auto-width centre group on the bar's geometric centre");
        Assert.That(plan.LeftWidth + plan.Gutter, Is.LessThanOrEqualTo(sideBudget));
        Assert.That(plan.RightWidth + plan.Gutter, Is.LessThanOrEqualTo(sideBudget));
    }

    [TestCase(170)]
    [TestCase(200)]
    [TestCase(260)]
    [TestCase(320)]
    [TestCase(340)]
    [TestCase(420)]
    [TestCase(500)]
    [TestCase(620)]
    [TestCase(820)]
    [TestCase(1024)]
    [TestCase(1366)]
    [TestCase(1920)]
    public void VideoPlanFitsAndNeverLosesThePanel(int width)
    {
        var plan = ResolveModern(width);

        Assert.That(plan.Fits, Is.True, $"{width} DIP");
        Assert.That(
            plan.VisibleIds.Contains("panel") || plan.OverflowIds.Contains("panel"),
            Is.True,
            $"{width} DIP lost the control-panel entry");
    }

    [Test]
    public void NarrowDefaultKeepsPlaybackAndPanelOnTheBar()
    {
        var plan = ResolveModern(340);

        Assert.Multiple(() =>
        {
            Assert.That(plan.Fits, Is.True);
            Assert.That(plan.VisibleIds, Is.SupersetOf(new[] { "play", "previous", "next", "volume", "panel", "fullscreen" }));
            Assert.That(plan.OverflowIds, Does.Contain("tracks"));
            Assert.That(plan.OverflowIds, Does.Contain("pip"));
            Assert.That(plan.OverflowIds, Does.Not.Contain("panel"), "panel stays on the narrow bar before it falls back to More");
            Assert.That(plan.Gutter, Is.EqualTo(ControlBarAdaptiveLayout.VideoTightGutter));
        });
    }

    [Test]
    public void MidWidthKeepsTransportAndMovesSecondaryToolsToMore()
    {
        var plan = ResolveModern(500);

        Assert.That(plan.VisibleIds, Is.SupersetOf(new[]
        {
            "play", "previous", "next", "skip-back", "skip-forward",
            "volume", "panel", "fullscreen",
        }));
        Assert.That(plan.OverflowIds, Is.SupersetOf(new[] { "tracks", "pip", "equalizer", "delay", "ab-loop" }));
        Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds), Is.Empty);
    }

    [Test]
    public void EveryWidthFrom170Through1600FitsWithoutDuplicateEntries()
    {
        for (var width = 170; width <= 1600; width++)
        {
            var plan = ResolveModern(width);
            Assert.That(plan.Fits, Is.True, $"{width} DIP does not fit");
            Assert.That(plan.VisibleIds.Count, Is.EqualTo(plan.VisibleIds.Distinct(StringComparer.OrdinalIgnoreCase).Count()), $"{width}: duplicate visible id");
            Assert.That(plan.OverflowIds.Count, Is.EqualTo(plan.OverflowIds.Distinct(StringComparer.OrdinalIgnoreCase).Count()), $"{width}: duplicate overflow id");
            Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds, StringComparer.OrdinalIgnoreCase), Is.Empty, $"{width}: an entry is both on the bar and in More");
            Assert.That(plan.ShowMore, Is.True, $"{width}: video tools require More");
        }
    }

    [Test]
    public void CentredPlansNeverCollideAndAlwaysKeepTheirCentreOnTheMidline()
    {
        for (var width = 170; width <= 1600; width++)
        {
            var plan = ResolveModern(width);
            var inner = width - ControlBarAdaptiveLayout.VideoHorizontalInset;
            var sideBudget = (inner - plan.CenterWidth) / 2;

            Assert.That(plan.Fits, Is.True, $"{width} DIP");
            Assert.That(plan.LeftWidth + plan.Gutter, Is.LessThanOrEqualTo(sideBudget + 1e-9), $"{width} DIP left collision");
            Assert.That(plan.RightWidth + plan.Gutter, Is.LessThanOrEqualTo(sideBudget + 1e-9), $"{width} DIP right collision");
            Assert.That(
                4 + sideBudget + plan.CenterWidth / 2,
                Is.EqualTo(width / 2.0).Within(1e-9),
                $"{width} DIP centre drift");
        }
    }

    [Test]
    public void WideningNeverRemovesAVisibleControl()
    {
        var previous = ResolveModern(170);
        for (var width = 171; width <= 1600; width++)
        {
            var current = ResolveModern(width);
            Assert.That(current.VisibleIds, Is.SupersetOf(previous.VisibleIds),
                $"{width} DIP hid a control that was visible at {width - 1}");
            previous = current;
        }
    }

    [Test]
    public void WidthBoundaryRoundTripIsStable()
    {
        var leftShape = Shape(ResolveModern(339));
        var rightShape = Shape(ResolveModern(340));
        for (var i = 0; i < 3; i++)
        {
            Assert.That(Shape(ResolveModern(339)), Is.EqualTo(leftShape));
            Assert.That(Shape(ResolveModern(340)), Is.EqualTo(rightShape));
        }
        Assert.That(leftShape, Is.Not.EqualTo(rightShape), "threshold sample must actually cross a layout change");

        var changes = 0;
        var previous = Shape(ResolveModern(170));
        for (var width = 171; width <= 1400; width++)
        {
            var current = Shape(ResolveModern(width));
            if (current == previous)
            {
                continue;
            }

            changes++;
            Assert.That(Shape(ResolveModern(width - 0.01)), Is.EqualTo(previous), $"below boundary {width}");
            Assert.That(Shape(ResolveModern(width + 0.01)), Is.EqualTo(current), $"above boundary {width}");
            Assert.That(Shape(ResolveModern(width - 0.01)), Is.EqualTo(previous), $"round-trip below {width}");
            Assert.That(Shape(ResolveModern(width)), Is.EqualTo(current), $"round-trip at {width}");
            previous = current;
        }

        Assert.That(changes, Is.GreaterThanOrEqualTo(4), "the sweep must exercise multiple real breakpoints");
    }

    [TestCaseSource(nameof(MovableUserHideable))]
    public void UserHiddenMovableControlsAreNeverReinsertedIntoTheBarOrMore(string id)
    {
        foreach (var width in new[] { 170, 340, 500, 900, 1600 })
        {
            var plan = ResolveModern(width, Hidden(id));
            Assert.That(plan.VisibleIds.Contains(id), Is.False, $"{id} visible at {width}");
            Assert.That(plan.OverflowIds.Contains(id), Is.False, $"{id} offered in More at {width}");
            if (id == "volume")
            {
                Assert.That(plan.VisibleIds.Contains("volume-slider"), Is.False, $"volume slider visible while volume hidden at {width}");
            }
        }
    }

    [Test]
    public void AllMovableControlsHiddenLeavesOnlyFixedTransportAndTools()
    {
        var hidden = Hidden(MovableUserHideable);
        var plan = ResolveModern(1366, hidden);

        Assert.That(plan.VisibleIds, Does.Contain("play"));
        foreach (var id in MovableUserHideable)
        {
            Assert.That(plan.VisibleIds.Contains(id), Is.False, id);
            Assert.That(plan.OverflowIds.Contains(id), Is.False, id);
        }
    }

    [Test]
    public void CompactSkinDropsOnlyTheVolumeSliderAndDoesNotOfferItInMore()
    {
        var plan = ResolveModern(1366, playerStyle: "Compact");

        Assert.That(plan.VisibleIds.Contains("volume"), Is.True);
        Assert.That(plan.VisibleIds.Contains("volume-slider"), Is.False);
        Assert.That(plan.OverflowIds, Does.Not.Contain("volume-slider"));
    }

    [Test]
    public void MoreIsHiddenWhenThereIsNeitherVideoToolsNorOverflow()
    {
        var wide = ResolveModern(1366, showVideoTools: false);
        Assert.That(wide.ShowMore, Is.False);
        Assert.That(wide.OverflowIds, Is.Empty);

        var narrow = ResolveModern(340, showVideoTools: false);
        Assert.That(narrow.OverflowIds, Is.Not.Empty);
        Assert.That(narrow.ShowMore, Is.True);
    }

    [Test]
    public void OverflowOrderIsTheMenuTableOrder()
    {
        var tableOrder = ControlBarAdaptiveLayout.OverflowEntries.Select(e => e.Id).ToArray();
        foreach (var width in new[] { 170, 340, 500, 900 })
        {
            var plan = ResolveModern(width);
            var expected = tableOrder.Where(plan.OverflowIds.Contains).ToArray();
            Assert.That(plan.OverflowIds, Is.EqualTo(expected), $"{width} DIP");
        }
    }

    [Test]
    public void OverflowContractCoversEverySecondaryEntryAndHonoursUserHide()
    {
        var table = ControlBarAdaptiveLayout.OverflowEntries.ToDictionary(e => e.Id, e => e.RespectsUserHide, StringComparer.OrdinalIgnoreCase);
        foreach (var id in new[]
        {
            "tracks", "random", "panel", "aspect", "pip", "fullwindow", "fullscreen",
            "skip-back", "skip-forward", "rate", "previous", "next",
            "equalizer", "delay", "ab-loop", "music-queue",
        })
        {
            Assert.That(table.ContainsKey(id), Is.True, $"{id} has no More command contract");
        }

        foreach (var id in MovableUserHideable.Where(id => id != "volume"))
        {
            Assert.That(table[id], Is.True, $"{id} is user-hideable but More would undo the choice");
        }
        foreach (var id in new[] { "skip-back", "skip-forward", "rate", "previous", "next", "equalizer", "delay", "ab-loop" })
        {
            Assert.That(table[id], Is.False, $"{id} cannot be hidden by the user");
        }
        Assert.That(table, Does.Not.ContainKey("volume-slider"), "the slider is not a duplicate More command");
    }

    [Test]
    public void OffersInOverflowUsesTheSameUserHideFlagAsTheSolver()
    {
        Assert.That(ControlBarAdaptiveLayout.OffersInOverflow("panel", NothingHidden()), Is.True);
        Assert.That(ControlBarAdaptiveLayout.OffersInOverflow("panel", Hidden("panel")), Is.False);
        Assert.That(ControlBarAdaptiveLayout.OffersInOverflow("rate", Hidden("rate")), Is.True,
            "rate has no user-hide switch, so an unrelated hidden list cannot silence it");
        Assert.That(ControlBarAdaptiveLayout.OffersInOverflow("not-a-command", NothingHidden()), Is.False);
    }

    [Test]
    public void VeryNarrowPlanMovesPanelToMoreInsteadOfDroppingIt()
    {
        var plan = ResolveModern(170);

        Assert.That(plan.VisibleIds.Contains("panel"), Is.False);
        Assert.That(plan.OverflowIds, Does.Contain("panel"));
        Assert.That(plan.VisibleIds, Does.Contain("play"));
        Assert.That(plan.Fits, Is.True);
    }

    [Test]
    public void ClassicLayoutFitsWithoutPretendingToBeCentred()
    {
        for (var width = 170; width <= 1600; width++)
        {
            var plan = ResolveClassic(width);
            Assert.That(plan.Centered, Is.False);
            Assert.That(plan.Fits, Is.True, $"{width} DIP");
            Assert.That(plan.CenterWidth, Is.Zero);
            Assert.That(plan.LeftWidth + plan.RightWidth + 2 * plan.Gutter,
                Is.LessThanOrEqualTo(width - ControlBarAdaptiveLayout.VideoHorizontalInset + 1e-9),
                $"{width} DIP classic overflow");
            Assert.That(plan.VisibleIds.Contains("panel") || plan.OverflowIds.Contains("panel"), Is.True);
        }
    }

    [Test]
    public void PublishedWideVideoUsesProgressiveDisclosureInsteadOfNineteenControls()
    {
        foreach (var width in new[] { 1132, 1366, 1920 })
        {
            var plan = ResolvePublishedModern(width);
            Assert.Multiple(() =>
            {
                Assert.That(plan.Fits, Is.True, $"{width} DIP");
                Assert.That(plan.VisibleIds.Count, Is.EqualTo(15), $"{width} DIP");
                foreach (var id in ControlBarAdaptiveLayout.VideoMoreFirstIds)
                {
                    Assert.That(plan.VisibleIds.Contains(id), Is.False, $"{width} DIP left {id} on the bar");
                    Assert.That(plan.OverflowIds.Contains(id), Is.True, $"{width} DIP lost {id}");
                }
                Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds).Any(), Is.False);
                Assert.That(plan.ShowMore, Is.True);
            });
        }

        var classic = ResolveClassic(1366, exposeAllVideoTools: false);
        Assert.That(classic.VisibleIds.Count, Is.EqualTo(15));
        foreach (var id in ControlBarAdaptiveLayout.VideoMoreFirstIds)
        {
            Assert.That(classic.VisibleIds.Contains(id), Is.False, $"classic left {id} on the bar");
            Assert.That(classic.OverflowIds.Contains(id), Is.True, $"classic lost {id}");
        }

        var dense = ResolveModern(1366);
        Assert.That(dense.VisibleIds.Count, Is.EqualTo(19), "the explicit stress mode must remain available");
    }

    [Test]
    public void PublishedVideoNeverExceedsFifteenVisibleControlsAndKeepsSecondaryToolsInMore()
    {
        for (var width = 170; width <= 1600; width++)
        {
            var plan = ResolvePublishedModern(width);
            Assert.That(plan.Fits, Is.True, $"{width} DIP");
            Assert.That(plan.VisibleIds.Count, Is.LessThanOrEqualTo(15), $"{width} DIP is too dense");
            foreach (var id in ControlBarAdaptiveLayout.VideoMoreFirstIds)
            {
                Assert.That(plan.VisibleIds.Contains(id), Is.False, $"{width} DIP exposed {id}");
                Assert.That(plan.OverflowIds.Contains(id), Is.True, $"{width} DIP lost {id}");
            }
            Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds).Any(), Is.False, $"{width} DIP duplicate entry");
        }
    }

    [Test]
    public void PublishedCentredPlayCtaStaysOnTheGeometricMidlineAtEveryWidth()
    {
        for (var width = 170; width <= 1600; width++)
        {
            var plan = ResolvePublishedModern(width);
            Assert.That(plan.Fits, Is.True, $"{width} DIP");
            Assert.That(plan.VisibleIds.Contains("play"), Is.True, $"{width} DIP lost the CTA");
            Assert.That(plan.VisibleIds.Contains("skip-back"), Is.EqualTo(plan.VisibleIds.Contains("skip-forward")),
                $"{width} DIP demoted only one secondary seek button");
            Assert.That(plan.VisibleIds.Contains("previous"), Is.EqualTo(plan.VisibleIds.Contains("next")),
                $"{width} DIP demoted only one previous/next button");

            var clusterLeft = 4 + (width - 8 - plan.CenterWidth) / 2;
            var beforePlay = 0.0;
            foreach (var id in ModernCenter)
            {
                if (!plan.VisibleIds.Contains(id)) continue;
                if (id == "play") break;
                beforePlay += ControlBarAdaptiveLayout.VideoSlotWidth(id);
            }
            var playCentre = clusterLeft + beforePlay + ControlBarAdaptiveLayout.VideoPlayButtonWidth / 2;
            Assert.That(playCentre, Is.EqualTo(width / 2.0).Within(1e-9), $"{width} DIP play CTA drift");
        }
    }

    [Test]
    public void CustomZoneOrderFeedsTheSameSolverWithoutInventingOrLosingControls()
    {
        string[] left = ["panel", "volume", "volume-slider", "tracks"];
        string[] center = ["next", "play", "previous"];
        string[] right = ["fullscreen", "ab-loop", "rate", "pip"];

        foreach (var width in new[] { 200, 340, 500, 900, 1366 })
        {
            var plan = ControlBarAdaptiveLayout.ResolveVideo(
                width, true, left, center, right, NothingHidden(), showVideoTools: false);
            Assert.That(plan.Fits, Is.True, $"{width} DIP");
            Assert.That(plan.VisibleIds, Is.SubsetOf(left.Concat(center).Concat(right)),
                $"{width}: solver invented a control outside the custom order");
            Assert.That(plan.VisibleIds.Contains("play"), Is.True);
            Assert.That(plan.VisibleIds.Contains("panel") || plan.OverflowIds.Contains("panel"), Is.True);
            Assert.That(plan.OverflowIds.Intersect(plan.VisibleIds), Is.Empty);
        }
    }

    [Test]
    public void UnmeasuredWidthShowsEverythingInsteadOfHidingControls()
    {
        foreach (var width in new[] { double.NaN, 0, -1, double.PositiveInfinity })
        {
            var plan = ResolveModern(width, showVideoTools: false);
            Assert.That(plan.Fits, Is.True);
            Assert.That(plan.OverflowIds, Is.Empty);
            Assert.That(plan.VisibleIds, Is.SupersetOf(ModernLeft.Concat(ModernCenter).Concat(ModernRight)));
            Assert.That(plan.ShowMore, Is.False);
            Assert.That(plan.Gutter, Is.EqualTo(ControlBarAdaptiveLayout.VideoGutter));
        }
    }

    [Test]
    public void TimelineMarkersClampInsideTheirCanvasAndCentreVertically()
    {
        Assert.That(ControlBarTimelineGeometry.MarkerLeft(-0.2, 300, 18), Is.EqualTo(0));
        Assert.That(ControlBarTimelineGeometry.MarkerLeft(0.5, 300, 18), Is.EqualTo(141));
        Assert.That(ControlBarTimelineGeometry.MarkerLeft(1.2, 300, 18), Is.EqualTo(282));
        Assert.That(ControlBarTimelineGeometry.MarkerLeft(0.5, 10, 18), Is.EqualTo(0));
        Assert.That(ControlBarTimelineGeometry.MarkerLeft(double.NaN, 300, 18), Is.EqualTo(0));
        Assert.That(ControlBarTimelineGeometry.CenterTop(32, 18), Is.EqualTo(7));
        Assert.That(ControlBarTimelineGeometry.CenterTop(10, 18), Is.EqualTo(0));
        Assert.That(ControlBarTimelineGeometry.CenterTop(double.NaN, 18), Is.EqualTo(0));
    }
}
