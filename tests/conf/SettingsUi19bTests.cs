using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Lexicon.Language;
using NUnit.Framework;
using System.Text.Json;

namespace mpv_conf_test;

/// <summary>
/// UI19b component-centre search vocabulary. The page is still one existing
/// option and one search hit; these cases pin the real zh-CN/en-US names that
/// reach it, the single ordinary navigation destination, and the existing
/// UI16-18/UI19 fallback behavior that must not be widened or disturbed.
/// </summary>
[TestFixture]
public sealed class SettingsUi19bTests
{
    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static string LanguagePath(string code) => Path.Combine(
        TestContext.CurrentContext.TestDirectory, "Languages", code + ".json");

    private static AppLang Load(string code)
    {
        var lang = new AppLang();
        lang.LoadFromJson(LanguagePath(code));
        return lang;
    }

    private static JsonElement ReadLanguage(string code)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LanguagePath(code)));
        return doc.RootElement.Clone();
    }

    [Test]
    public void ChineseAndEnglishRealNamesAreBothIndexed()
    {
        var zh = Load("zh-CN");
        var en = Load("en-US");
        var text = ComponentCenterSearch.SearchText(zh, en);
        var expected = new[]
        {
            "组件中心", "组件", "重新检查", "更新组件目录", "组件目录", "本地组件",
            "管理 DLSS 5 组件", "重新检测", "组件与模型", "说明", "安装可选组件",
            "Component centre", "Component Center", "Components", "Check again",
            "Update component catalog", "Component catalog", "Local components",
            "Manage DLSS 5 components", "Detect again", "Components & models", "Notes",
            "Install optional components",
        };

        Assert.Multiple(() =>
        {
            foreach (var query in expected)
            {
                Assert.That(text.Contains(query, StringComparison.OrdinalIgnoreCase), Is.True,
                    $"component-centre search vocabulary is missing real name: {query}");
            }
        });
    }

    [Test]
    public void ChineseUiAlsoFindsEnglishComponentCenterAndCheckAgain()
    {
        var zh = Load("zh-CN");
        // The page passes its current language plus the authored zh-CN copy;
        // English defaults are part of the same search vocabulary.
        var text = ComponentCenterSearch.SearchText(zh, zh);

        Assert.Multiple(() =>
        {
            Assert.That(text.Contains("Component Center", StringComparison.OrdinalIgnoreCase), Is.True);
            Assert.That(text.Contains("Component centre", StringComparison.OrdinalIgnoreCase), Is.True);
            Assert.That(text.Contains("Check again", StringComparison.OrdinalIgnoreCase), Is.True);
            Assert.That(ComponentCenterSearch.ResultTitle(zh), Is.EqualTo("组件中心"));
            Assert.That(ComponentCenterSearch.ResultDescription(zh),
                Is.EqualTo("安装可选组件，管理处理链与预设。"));
        });
    }

    [Test]
    public void EnglishUiAlsoFindsChineseNamesThroughTheAuthoredVocabulary()
    {
        var zh = Load("zh-CN");
        var en = Load("en-US");
        var text = ComponentCenterSearch.SearchText(en, zh);

        Assert.Multiple(() =>
        {
            Assert.That(text.Contains("组件中心", StringComparison.Ordinal), Is.True);
            Assert.That(text.Contains("重新检查", StringComparison.Ordinal), Is.True);
            Assert.That(text.Contains("更新组件目录", StringComparison.Ordinal), Is.True);
            Assert.That(ComponentCenterSearch.ResultTitle(en), Is.EqualTo("Component centre"));
        });
    }

    [Test]
    public void SearchNamesAreDeduplicatedAndKeepExistingDescriptionTerms()
    {
        var zh = Load("zh-CN");
        var en = Load("en-US");
        var keywords = ComponentCenterSearch.Keywords(zh, en);

        Assert.Multiple(() =>
        {
            Assert.That(keywords.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(keywords.Count));
            Assert.That(keywords.Count(k => k.Equals("组件中心", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1));
            Assert.That(keywords.Count(k => k.Equals("Check again", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1));
            Assert.That(keywords.Count(k => k.Equals("Component center", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1));
            Assert.That(keywords.Any(k => k.Contains("安装可选组件", StringComparison.Ordinal)), Is.True,
                "the old description terms of the component option must remain searchable");
            Assert.That(keywords.Any(k => k.Contains("Install optional components", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }

    [Test]
    public void EveryHitUsesOneStableOrdinaryDestinationAndNotTheDlssDirectTag()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ComponentCenterSearch.ResultAddress, Is.EqualTo("search:component-center"));
            Assert.That(ComponentCenterSearch.ResultAddress,
                Is.Not.EqualTo(SettingsComponentCenter.NavigationTag));
            Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: false), Is.Null,
                "search selection must open the ordinary component centre without a DLSS 5 focus request");
            Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: true),
                Is.EqualTo(SettingsComponentCenter.Dlss5EntryId),
                "the DLSS 5 detail card keeps its one-shot direct-entry behavior");
            Assert.That(ComponentCenterSearch.ResultGlyph, Is.Not.Empty);
        });
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void NonTargetLanguagesKeepEnglishFallbackAndStillSearchBothLanguages(string code)
    {
        var zh = Load("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();
        lang.LoadFromJson(LanguagePath("zh-CN"));
        lang.LoadFromJson(LanguagePath(code));

        var defaults = new AppLang();
        var text = ComponentCenterSearch.SearchText(lang, zh);
        Assert.Multiple(() =>
        {
            Assert.That(target.TryGetProperty("ShellUi19CatalogTitle", out _), Is.False,
                $"{code} must keep omitting the UI19-only key");
            Assert.That(lang.ShellUi19CatalogTitle, Is.EqualTo(defaults.ShellUi19CatalogTitle),
                $"{code}: UI19 fallback must still restore English");
            Assert.That(lang.ShellUi18GroupOsdSeekHints, Is.EqualTo(defaults.ShellUi18GroupOsdSeekHints),
                $"{code}: UI18 fallback must still run");
            Assert.That(lang.ShellDetailGroupVolumeMute, Is.EqualTo(defaults.ShellDetailGroupVolumeMute),
                $"{code}: UI17 fallback must still run");
            Assert.That(lang.ShellGroupWindowStartup, Is.EqualTo(defaults.ShellGroupWindowStartup),
                $"{code}: UI16 fallback must still run");
            Assert.That(text.Contains("组件中心", StringComparison.Ordinal), Is.True,
                $"{code}: the component-centre search vocabulary must stay bilingual");
            Assert.That(text.Contains("Component Center", StringComparison.OrdinalIgnoreCase), Is.True,
                $"{code}: English Component Center must remain searchable");
            Assert.That(text.Contains("Check again", StringComparison.OrdinalIgnoreCase), Is.True,
                $"{code}: English Check again must remain searchable");
        });
    }
}
