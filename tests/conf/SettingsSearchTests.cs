using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI24 search semantics. These cases exercise the production ranker and path
/// grouper without a window: exact names must beat incidental mentions, raw
/// keys and mpv names accept hyphens/underscores/spaces, existing aliases stay
/// searchable, duplicate option keys collapse to one hit, and a path only
/// resolves to the real page that actually owns its target key.
/// </summary>
[TestFixture]
public sealed class SettingsSearchTests
{
    private static string LanguagePath(string code) => Path.Combine(
        TestContext.CurrentContext.TestDirectory, "Languages", code + ".json");

    private static AppLang Load(string code)
    {
        var lang = new AppLang();
        lang.LoadFromJson(LanguagePath(code));
        return lang;
    }

    private static OptionSearchEntry Entry(
        string key,
        string label,
        string mpv = "",
        string description = "",
        SettingsSearchPath? path = null,
        int order = 0,
        string[]? aliases = null,
        string[]? values = null) => new()
    {
        Key = key,
        Label = label,
        MpvName = mpv,
        Description = description,
        Path = path ?? new SettingsSearchPath("audio", "Audio", "", "", "", false, false),
        Order = order,
        Aliases = aliases ?? [],
        Values = values ?? [],
    };

    [Test]
    public void OldPageAliasDoesNotBuildUnrelatedEditorsFromFragmentsAcrossFields()
    {
        var unrelated = Entry("position", "OSD", description: "position");
        var actual = Entry("OsdAlignX", "Horizontal alignment", aliases: ["osd-position"]);
        Assert.That(SettingsSearch.Rank("osd-position", unrelated), Is.EqualTo(SettingsSearch.RankNone));
        Assert.That(SettingsSearch.Search([unrelated, actual], "osd-position"), Is.EqualTo(new[] { actual }));
        var abbreviation = Entry("SubFontSize", "Text size");
        Assert.That(SettingsSearch.Search([abbreviation], "sbfntz"), Has.Count.EqualTo(1));
        var literal = Entry("sbfntz", "Custom");
        Assert.That(SettingsSearch.Search([abbreviation, literal], "sbfntz"), Is.EqualTo(new[] { literal }));
    }

    [Test]
    public void ExactLabelPrefixAndLabelContainsBeatIncidentalMentions()
    {
        var matches = SettingsSearch.Search(
        [
            Entry("description", "Buffer", description: "font fallback detail", order: 3),
            Entry("mpv", "Something", mpv: "font-provider", order: 2),
            Entry("contains", "Subtitle font", order: 1),
            Entry("prefix", "Font size", order: 0),
            Entry("exact", "Font", order: 4),
        ], "font");

        Assert.That(matches.Select(match => match.Key), Is.EqualTo(
        [
            "exact", "prefix", "contains", "mpv", "description",
        ]));
        Assert.That(SettingsSearch.Rank("font", matches[0]), Is.EqualTo(SettingsSearch.RankLabelExact));
        Assert.That(SettingsSearch.Rank("font", matches[1]), Is.EqualTo(SettingsSearch.RankLabelPrefix));
        Assert.That(SettingsSearch.Rank("font", matches[2]), Is.EqualTo(SettingsSearch.RankLabelContains));
    }

    [Test]
    public void ChineseAndEnglishRealNamesReachTheSameSetting()
    {
        var zh = Load("zh-CN");
        var en = Load("en-US");
        var entry = Entry(
            "SubFontSize",
            zh.SettingsSubFontSize,
            description: zh.SettingsHelpSubFontSize,
            path: new SettingsSearchPath(
                "subtitles", zh.SettingsCategorySubtitles,
                SettingsBrowsePages.SubtitlesStylePage, zh.SectionSubtitleStyle,
                zh.ShellDetailGroupSubtitleFont, false, true),
            aliases: [en.SettingsSubFontSize]);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsSearch.Rank(zh.SettingsSubFontSize, entry),
                Is.EqualTo(SettingsSearch.RankLabelExact));
            Assert.That(SettingsSearch.Rank(en.SettingsSubFontSize, entry),
                Is.EqualTo(SettingsSearch.RankAliasExact));
            Assert.That(SettingsSearch.Rank(zh.ShellDetailGroupSubtitleFont, entry),
                Is.EqualTo(SettingsSearch.RankLabelContains).Or.EqualTo(SettingsSearch.RankGroupExact));
            Assert.That(SettingsSearch.Rank(zh.SettingsCategorySubtitles, entry),
                Is.LessThanOrEqualTo(SettingsSearch.RankCategoryExact));
            Assert.That(SettingsSearch.Rank("sub-font-size", Entry(
                "SubFontSize", "Font size", mpv: "sub-font-size")),
                Is.EqualTo(SettingsSearch.RankMpvExact));
        });
    }

    [Test]
    public void BilingualVocabularyMakesAuthoredEnglishNamesSearchableFromChineseUi()
    {
        var zh = Load("zh-CN");
        var en = Load("en-US");
        var vocabulary = new BilingualSearchVocabulary(zh, en);
        var labelAlternatives = vocabulary.AlternativesFor(zh.SettingsSubFontSize);
        var descriptionAlternatives = vocabulary.AlternativesFor(zh.SettingsHelpSubFontSize);
        var groupAlternatives = vocabulary.AlternativesFor(zh.ShellDetailGroupSubtitleFont);
        var entry = Entry(
            "SubFontSize",
            zh.SettingsSubFontSize,
            description: zh.SettingsHelpSubFontSize,
            path: new SettingsSearchPath(
                "subtitles", zh.SettingsCategorySubtitles,
                SettingsBrowsePages.SubtitlesStylePage, zh.SectionSubtitleStyle,
                zh.ShellDetailGroupSubtitleFont, false, true),
            aliases: labelAlternatives.Concat(descriptionAlternatives).Concat(groupAlternatives).ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(labelAlternatives, Does.Contain(en.SettingsSubFontSize));
            Assert.That(descriptionAlternatives, Does.Contain(en.SettingsHelpSubFontSize));
            Assert.That(groupAlternatives, Does.Contain(en.ShellDetailGroupSubtitleFont));
            Assert.That(SettingsSearch.Rank(en.SettingsSubFontSize, entry),
                Is.EqualTo(SettingsSearch.RankAliasExact));
            Assert.That(SettingsSearch.Rank(en.SettingsHelpSubFontSize, entry),
                Is.EqualTo(SettingsSearch.RankAliasExact));
        });
    }

    [Test]
    public void RawKeyAndMpvNameAcceptHyphenUnderscoreSpaceAndCase()
    {
        var entry = Entry("Mpv_sub_font_size", "SubFontSize", mpv: "sub-font-size");

        Assert.Multiple(() =>
        {
            foreach (var query in new[] { "sub-font-size", "sub_font_size", "SUB FONT SIZE" })
            {
                Assert.That(SettingsSearch.Rank(query, entry),
                    Is.EqualTo(SettingsSearch.RankMpvExact), query);
            }
            Assert.That(SettingsSearch.Rank("mpv_sub_font_size", entry),
                Is.EqualTo(SettingsSearch.RankKeyExact));
            Assert.That(SettingsSearch.Rank("sub-font", entry),
                Is.EqualTo(SettingsSearch.RankMpvName));
            Assert.That(SettingsSearch.Rank("sbfntz", entry),
                Is.EqualTo(SettingsSearch.RankFuzzy));
        });
    }

    [Test]
    public void PageGroupCategoryAliasDescriptionAndStaticChoicesAreSearchable()
    {
        var entry = Entry(
            "Example",
            "A row",
            description: "explains sharpness",
            path: new SettingsSearchPath(
                "video", "Video", SettingsBrowsePages.VideoScalePage,
                "Scaling", "Advanced sampling", false, true),
            aliases: ["pinyin-alias"],
            values: ["lanczos"]);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsSearch.Rank("Scaling", entry), Is.EqualTo(SettingsSearch.RankPageExact));
            Assert.That(SettingsSearch.Rank("sampling", entry), Is.EqualTo(SettingsSearch.RankGroupContains));
            Assert.That(SettingsSearch.Rank("Video", entry), Is.EqualTo(SettingsSearch.RankCategoryExact));
            Assert.That(SettingsSearch.Rank("pinyin-alias", entry), Is.EqualTo(SettingsSearch.RankAliasExact));
            Assert.That(SettingsSearch.Rank("sharpness", entry), Is.EqualTo(SettingsSearch.RankDescription));
            Assert.That(SettingsSearch.Rank("lanczos", entry), Is.EqualTo(SettingsSearch.RankValues));
        });
    }

    [Test]
    public void SearchDeduplicatesOptionKeysKeepingTheBestRankAndStableOrder()
    {
        var path = new SettingsSearchPath("video", "Video", "output", "Output", "", false, true);
        var matches = SettingsSearch.Search(
        [
            Entry("same", "Other", description: "font detail", path: path, order: 1),
            Entry("same", "Font", path: path, order: 7),
            Entry("other", "Font", path: path, order: 2),
        ], "font");

        Assert.That(matches.Select(match => match.Key), Is.EqualTo(new[] { "other", "same" }));
        Assert.That(matches[1].Label, Is.EqualTo("Font"));
        Assert.That(matches.Count(match => match.Key == "same"), Is.EqualTo(1));
    }

    [Test]
    public void MatchesGroupByRealPathWithoutRepeatingSegments()
    {
        var dlss = new SettingsSearchPath(
            "video", "Video", SettingsBrowsePages.VideoDlss5Group, "NVIDIA > DLSS 5",
            "Advanced", true, true);
        var other = new SettingsSearchPath(
            "audio", "Audio", SettingsBrowsePages.AudioQualityPage, "Quality",
            "Quality", false, true);
        var matches = SettingsSearch.Search(
        [
            Entry("second", "Reset skin", path: dlss, order: 2),
            Entry("first", "Reset", path: dlss, order: 1),
            Entry("audio", "Reset", path: other, order: 3),
        ], "reset");
        var groups = SettingsSearch.BuildGroups(matches);

        Assert.That(groups, Has.Count.EqualTo(2));
        Assert.That(groups[0].Path, Is.EqualTo(dlss));
        Assert.That(groups[0].Entries.Select(entry => entry.Key), Is.EqualTo(new[] { "first", "second" }));
        Assert.That(groups[1].Path.DisplayText, Is.EqualTo("Audio › Quality"));
        Assert.That(groups[0].Path.DisplayText, Is.EqualTo("Video › NVIDIA > DLSS 5 › Advanced"));
        Assert.That(groups[0].Path.GroupIsExpander, Is.True);
    }

    [Test]
    public void UnlocatableEntriesStayEditableAndGroupedWithoutFakeNavigation()
    {
        var direct = new SettingsSearchPath(
            "video", "Video", SettingsBrowsePages.VideoDlss5Group, "NVIDIA > DLSS 5",
            "", false, false);
        var entry = Entry("ActionDlss5Reprobe", "Reprobe runtime", path: direct, order: 1);
        var groups = SettingsSearch.BuildGroups([entry]);

        Assert.That(groups, Has.Count.EqualTo(1));
        Assert.That(groups[0].Path.CanNavigate, Is.False);
        Assert.That(groups[0].Entries, Has.Count.EqualTo(1));
        Assert.That(groups[0].Entries[0].Key, Is.EqualTo("ActionDlss5Reprobe"));
        Assert.That(SettingsSearch.ResolvePage([], groups[0].Path, entry.Key), Is.Null);
    }

    [Test]
    public void PathResolutionUsesTheActualPageAndRejectsFabricatedOrUnsafePaths()
    {
        const string group = SettingsBrowsePages.VideoDlss5Group;
        var keys = SettingsBrowsePages.VideoLeafKeys(group);
        var pages = SettingsBrowsePages.Build(keys.Select(key =>
            new SettingsBrowseRow(key, group, "NVIDIA > DLSS 5", false)));
        var real = new SettingsSearchPath(
            "video", "Video", group, "NVIDIA > DLSS 5", "Advanced", true, true);
        var fabricated = real with { PageAddress = "invented-destination" };
        var notRevealable = real with { CanNavigate = false };

        Assert.Multiple(() =>
        {
            var resolved = SettingsSearch.ResolvePage(pages, real, "ActionDlss5Strength");
            Assert.That(resolved, Is.Not.Null);
            Assert.That(resolved!.Address, Is.EqualTo(group));
            Assert.That(resolved.Keys, Does.Contain("ActionDlss5Strength"));
            Assert.That(SettingsSearch.ResolvePage(pages, fabricated, "ActionDlss5Strength"), Is.Null);
            Assert.That(SettingsSearch.ResolvePage(pages, notRevealable, "ActionDlss5Strength"), Is.Null);
            Assert.That(SettingsSearch.ResolvePage(pages, real, "Mpv_not_on_this_page"), Is.Null);
        });
    }

    [Test]
    public void PathNavigationPushesOneSearchStepAndBackRestoresItsQuery()
    {
        var history = new SettingsNavigationHistory();
        var leaf = new SettingsLocation("subtitles", SettingsBrowsePages.SubtitlesStylePage, false, "", 120);
        history.Visit(leaf, 0);
        history.Visit(leaf with { Query = "font" }, 120);
        history.Visit(leaf with { Query = "font size" }, 0);
        Assert.That(history.CanGoBack, Is.True);

        history.Visit(new SettingsLocation(
            "video", SettingsBrowsePages.VideoFiltersShadersGroup, false, ""), 0);
        var restored = history.Back();

        Assert.That(restored, Is.Not.Null);
        Assert.That(restored!.Query, Is.EqualTo("font size"));
        Assert.That(restored.Category, Is.EqualTo("subtitles"));
        Assert.That(restored.Anchor, Is.EqualTo(SettingsBrowsePages.SubtitlesStylePage));
    }
}
