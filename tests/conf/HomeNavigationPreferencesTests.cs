using System.Linq;
using System;
using mpv_winui.Domains.SettingsModel;
using NUnit.Framework;

[TestFixture]
public class HomeNavigationPreferencesTests
{
    [Test]
    public void DefaultsMatchTheExistingHomeAndSidebar()
    {
        var value = HomeNavigationPreferences.CreateDefault();

        Assert.That(value.HomeSections.Select(item => item.Id),
            Is.EqualTo(new[] { "watched", "listened" }));
        Assert.That(value.HomeSections.All(item => item.Visible && item.Rows == 0 && item.Source == "local"),
            Is.True);
        Assert.That(value.QuickActions.Select(item => item.Id),
            Is.EqualTo(new[] { "open-file", "open-folder", "open-url" }));
        Assert.That(value.NavigationItems.Select(item => item.Id),
            Is.EqualTo(new[] { "home", "music", "videos", "queue", "playlists" }));
        Assert.That(value.NavigationItems.All(item => item.Visible), Is.True);
    }

    [Test]
    public void ReadRepairsKnownRowsButPreservesUnknownIdsAndFields()
    {
        const string json = """
            {
              "version": 1,
              "homeSections": [
                {"id":"watched","visible":false,"rows":99,"source":"not-a-source","future":{"kind":"x"}},
                {"id":"listened","visible":true,"rows":-2,"source":"local"},
                {"id":"watched","visible":true,"rows":1,"source":"local"},
                {"id":"future-section","visible":false,"rows":4,"source":"future-source","custom":7}
              ],
              "quickActions": [
                {"id":"open-url","visible":false,"extra":"keep"},
                {"id":"future-action","visible":false}
              ],
              "navigationItems": [
                {"id":"home","visible":false},
                {"id":"videos","visible":false,"keep":true}
              ],
              "futureTop": {"a":1}
            }
            """;

        var value = HomeNavigationPreferences.Read(json);
        var watched = value.HomeSections.Single(item => item.Id == "watched");
        var listened = value.HomeSections.Single(item => item.Id == "listened");

        Assert.That(value.HomeSections.Select(item => item.Id),
            Is.EqualTo(new[] { "watched", "listened", "future-section" }));
        Assert.That(watched.Visible, Is.False);
        Assert.That(watched.Rows, Is.EqualTo(6));
        Assert.That(watched.Source, Is.EqualTo("local"));
        Assert.That(listened.Rows, Is.EqualTo(0));
        Assert.That(value.QuickActions.Select(item => item.Id),
            Is.EqualTo(new[] { "open-url", "future-action", "open-file", "open-folder" }));
        Assert.That(value.QuickActions[0].Visible, Is.False);
        Assert.That(value.NavigationItems.Single(item => item.Id == "home").Visible, Is.True);
        Assert.That(value.NavigationItems.Single(item => item.Id == "videos").Visible, Is.False);

        var saved = value.Serialize();
        Assert.That(saved, Does.Contain("\"futureTop\":{\"a\":1}"));
        Assert.That(saved, Does.Contain("\"id\":\"future-section\""));
        Assert.That(saved, Does.Contain("\"source\":\"future-source\""));
        Assert.That(saved, Does.Contain("\"future\":{\"kind\":\"x\"}"));
        Assert.That(saved, Does.Contain("\"extra\":\"keep\""));
    }

    [Test]
    public void MalformedJsonFallsBackToDefaultsInsteadOfThrowing()
    {
        var value = HomeNavigationPreferences.Read("{ not json");
        Assert.That(value.Serialize(), Is.EqualTo(HomeNavigationPreferences.CreateDefault().Serialize()));
    }

    [Test]
    public void SourceFormattingAndFilteringNeverLeakAnotherSource()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var other = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var source = HomeNavigationPolicy.SourceForRemote(id);

        Assert.That(HomeNavigationPolicy.TryGetRemoteSourceId(source, out var parsed), Is.True);
        Assert.That(parsed, Is.EqualTo(id));
        Assert.That(HomeNavigationPolicy.NormalizeSource("REMOTE:" + id.ToString("B").ToUpperInvariant()),
            Is.EqualTo(source));
        Assert.That(HomeNavigationPolicy.NormalizeSource("C:\\private\\folder"), Is.EqualTo("local"));

        Assert.That(HomeNavigationPolicy.MatchesSource(Guid.Empty, false, "local"), Is.True);
        Assert.That(HomeNavigationPolicy.MatchesSource(id, true, "local"), Is.False);
        Assert.That(HomeNavigationPolicy.MatchesSource(id, true, "all"), Is.True);
        Assert.That(HomeNavigationPolicy.MatchesSource(id, true, source), Is.True);
        Assert.That(HomeNavigationPolicy.MatchesSource(other, true, source), Is.False);
        Assert.That(HomeNavigationPolicy.MatchesSource(Guid.Empty, false, source), Is.False);
    }

    [Test]
    public void ReorderingKnownItemsLeavesUnknownSlotsStable()
    {
        var value = new HomeNavigationPreferences(
            1,
            [
                new("future-a"),
                new("watched"),
                new("listened"),
                new("future-b"),
            ],
            [new("open-file"), new("open-folder"), new("open-url")],
            [new("home"), new("music"), new("videos"), new("queue"), new("playlists")]);

        var moved = value.MoveHomeSection("watched", 1);

        Assert.That(moved.HomeSections.Select(item => item.Id),
            Is.EqualTo(new[] { "future-a", "listened", "watched", "future-b" }));
        Assert.That(moved.HomeSections.Select(item => item.Id).ToArray(),
            Is.Not.EqualTo(value.HomeSections.Select(item => item.Id).ToArray()));
    }

    [Test]
    public void HomeCannotBeHiddenButOtherDestinationsCan()
    {
        var value = HomeNavigationPreferences.CreateDefault()
            .SetNavigationVisible("home", false)
            .SetNavigationVisible("music", false)
            .MoveNavigationItem("playlists", -1);

        Assert.That(value.NavigationItems.Single(item => item.Id == "home").Visible, Is.True);
        Assert.That(value.NavigationItems.Single(item => item.Id == "music").Visible, Is.False);
        Assert.That(value.NavigationItems.Select(item => item.Id),
            Is.EqualTo(new[] { "home", "music", "videos", "playlists", "queue" }));
    }

    [Test]
    public void RestoreDefaultsDropsOverridesAndUnknownRows()
    {
        var custom = HomeNavigationPreferences.Read("""
            {"homeSections":[{"id":"future"}],"quickActions":[],"navigationItems":[]}
            """)
            .SetHomeSectionVisible("watched", false)
            .SetQuickActionVisible("open-url", false);

        var restored = HomeNavigationPreferences.CreateDefault();

        Assert.That(restored.Serialize(), Is.Not.EqualTo(custom.Serialize()));
        Assert.That(restored.HomeSections.Select(item => item.Id),
            Is.EqualTo(new[] { "watched", "listened" }));
        Assert.That(restored.QuickActions.All(item => item.Visible), Is.True);
    }

    [Test]
    public void RowLimitUsesColumnsAndZeroMeansAll()
    {
        Assert.That(HomeNavigationPolicy.TakeCount(0, 5, 100), Is.EqualTo(100));
        Assert.That(HomeNavigationPolicy.TakeCount(2, 5, 100), Is.EqualTo(10));
        Assert.That(HomeNavigationPolicy.TakeCount(2, 5, 7), Is.EqualTo(7));
        Assert.That(HomeNavigationPolicy.TakeCount(2, 0, 7), Is.EqualTo(7));
    }
}