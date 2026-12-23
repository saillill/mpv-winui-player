using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI28 adds eleven top-level captions plus one split-page description. Only
/// zh-CN and en-US author them; the seven other language files omit them and
/// must fall back to the C# English defaults after switching from Chinese,
/// without disturbing earlier UI16-UI26 families or old translations.
/// </summary>
[TestFixture]
public class SettingsUi28FallbackTests
{
    private static readonly string[] Ui28Keys =
    [
        "ShellUi28CategoryGeneral", "ShellUi28CategoryAppearance",
        "ShellUi28CategoryPlayback", "ShellUi28CategoryVideo",
        "ShellUi28CategoryAudio", "ShellUi28CategorySubtitles",
        "ShellUi28CategoryMusic", "ShellUi28CategoryNetwork",
        "ShellUi28CategoryShortcutsActions", "ShellUi28CategoryComponents",
        "ShellUi28CategoryAbout", "ShellUi28GeneralApplicationDescription",
    ];

    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo Ui28Property(string name)
    {
        var properties = typeof(AppLang)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => string.Equals(p.Name, name, StringComparison.Ordinal))
            .ToArray();
        Assert.That(properties, Has.Length.EqualTo(1),
            "the UI28 fallback family must own exactly one property per pinned caption: " + name);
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
    public void Ui28FamilyIsTwelveNonEmptyWritableEnglishDefaults()
    {
        var defaults = new AppLang();
        foreach (var name in Ui28Keys)
        {
            var property = Ui28Property(name);
            Assert.That(property.PropertyType, Is.EqualTo(typeof(string)), name);
            Assert.That(property.CanWrite, Is.True, name);
            Assert.That(property.GetValue(defaults) as string, Is.Not.Null.And.Not.Empty, name);
        }
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishUi28Captions(string code)
    {
        var defaults = new AppLang();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        foreach (var name in Ui28Keys)
        {
            var property = Ui28Property(name);
            var expectedChinese = chinese.GetProperty(name).GetString();
            Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese), code + ": zh-CN " + name);
            Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string), code + ": zh " + name);
        }

        lang.LoadFromJson(LanguagePath(code));
        foreach (var name in Ui28Keys)
        {
            Assert.That(target.TryGetProperty(name, out _), Is.False, $"{code} must omit the UI28-only key {name}");
            Assert.That(Ui28Property(name).GetValue(lang), Is.EqualTo(Ui28Property(name).GetValue(defaults)),
                $"{code}: {name} should show the English fallback after switching from zh-CN");
        }

        Assert.That(lang.CustomizeTreeTitle, Is.EqualTo(defaults.CustomizeTreeTitle),
            "the UI26 fallback must still run alongside UI28");
        Assert.That(lang.CustomizeSaveFailedNotice, Is.EqualTo(defaults.CustomizeSaveFailedNotice),
            "the UI25 fallback must still run alongside UI28");
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: an old translation must still come from its target file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()), code + ": About");
    }

    [Test]
    public void AuthoredChineseAndEnglishUi28CaptionsComeFromTheirFiles()
    {
        var defaults = new AppLang();
        var chinese = ReadLanguage("zh-CN");
        var english = ReadLanguage("en-US");
        var zhLang = new AppLang();
        var enLang = new AppLang();
        zhLang.LoadFromJson(LanguagePath("zh-CN"));
        enLang.LoadFromJson(LanguagePath("en-US"));

        foreach (var name in Ui28Keys)
        {
            var property = Ui28Property(name);
            Assert.That(english.TryGetProperty(name, out var enValue), Is.True, "en-US " + name);
            Assert.That(chinese.TryGetProperty(name, out var zhValue), Is.True, "zh-CN " + name);
            Assert.That(property.GetValue(enLang), Is.EqualTo(enValue.GetString()), "en-US value " + name);
            Assert.That(property.GetValue(enLang), Is.EqualTo(property.GetValue(defaults)), "English default " + name);
            Assert.That(property.GetValue(zhLang), Is.EqualTo(zhValue.GetString()), "zh-CN value " + name);
            Assert.That(property.GetValue(zhLang), Is.Not.EqualTo(property.GetValue(enLang)), "zh differs " + name);
        }
    }
}
