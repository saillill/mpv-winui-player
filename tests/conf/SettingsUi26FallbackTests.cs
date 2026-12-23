using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI26 adds four customize-layout captions (sidebar title, Add button and
/// tooltip, hidden-state badge). Only zh-CN and en-US author them; the seven
/// other language files omit them and must fall back to the C# English
/// defaults after switching from Chinese, without disturbing the earlier
/// UI16-UI25 fallback families or old translations.
/// </summary>
[TestFixture]
public class SettingsUi26FallbackTests
{
    private static readonly string[] Ui26Keys =
    [
        "CustomizeTreeTitle", "CustomizeTreeAdd", "CustomizeTreeAddHint", "CustomizeHiddenBadge",
    ];

    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo Ui26Property(string name)
    {
        var properties = typeof(AppLang)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => string.Equals(p.Name, name, StringComparison.Ordinal))
            .ToArray();
        Assert.That(properties, Has.Length.EqualTo(1),
            "the UI26 fallback family must own exactly one property per pinned caption: " + name);
        return properties[0];
    }

    private static string LanguagePath(string code) => Path.Combine(
        TestContext.CurrentContext.TestDirectory, "Languages", code + ".json");

    private static JsonElement ReadLanguage(string code)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LanguagePath(code)));
        return doc.RootElement.Clone();
    }

    [Test]
    public void Ui26FamilyIsFourNonEmptyWritableEnglishDefaults()
    {
        var defaults = new AppLang();
        foreach (var name in Ui26Keys)
        {
            var property = Ui26Property(name);
            Assert.That(property.PropertyType, Is.EqualTo(typeof(string)), name);
            Assert.That(property.CanWrite, Is.True, name);
            Assert.That(property.GetValue(defaults) as string, Is.Not.Null.And.Not.Empty, name);
        }
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishUi26Captions(string code)
    {
        var defaults = new AppLang();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        foreach (var name in Ui26Keys)
        {
            var property = Ui26Property(name);
            var expectedChinese = chinese.GetProperty(name).GetString();
            Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese), code + ": zh-CN " + name);
            Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string), code + ": zh " + name);
        }

        lang.LoadFromJson(LanguagePath(code));
        foreach (var name in Ui26Keys)
        {
            var targetHasKey = target.TryGetProperty(name, out _);
            Assert.That(targetHasKey, Is.False, $"{code} must omit the UI26-only key {name}");
            Assert.That(Ui26Property(name).GetValue(lang), Is.EqualTo(Ui26Property(name).GetValue(defaults)),
                $"{code}: {name} should show the English fallback after switching from zh-CN");
        }

        // Earlier fallback families and ordinary translations keep working.
        Assert.That(lang.CustomizeSaveFailedNotice, Is.EqualTo(defaults.CustomizeSaveFailedNotice),
            "the UI25 fallback must still run alongside UI26");
        Assert.That(lang.ShellUi22GroupCurlBuffersRanges, Is.EqualTo(defaults.ShellUi22GroupCurlBuffersRanges),
            "the UI22 fallback must still run alongside UI26");
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: an old translation must still come from its target file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()), code + ": About");
    }

    [Test]
    public void AuthoredChineseAndEnglishUi26CaptionsComeFromTheirFiles()
    {
        var defaults = new AppLang();
        var chinese = ReadLanguage("zh-CN");
        var english = ReadLanguage("en-US");
        var zhLang = new AppLang();
        var enLang = new AppLang();

        zhLang.LoadFromJson(LanguagePath("zh-CN"));
        enLang.LoadFromJson(LanguagePath("en-US"));

        foreach (var name in Ui26Keys)
        {
            var property = Ui26Property(name);
            Assert.That(english.TryGetProperty(name, out var enValue), Is.True, "en-US " + name);
            Assert.That(chinese.TryGetProperty(name, out var zhValue), Is.True, "zh-CN " + name);
            Assert.That(property.GetValue(enLang), Is.EqualTo(enValue.GetString()), "en-US value " + name);
            Assert.That(property.GetValue(enLang), Is.EqualTo(property.GetValue(defaults)), "English default " + name);
            Assert.That(property.GetValue(zhLang), Is.EqualTo(zhValue.GetString()), "zh-CN value " + name);
            Assert.That(property.GetValue(zhLang), Is.Not.EqualTo(property.GetValue(enLang)), "zh differs " + name);
        }
    }
}
