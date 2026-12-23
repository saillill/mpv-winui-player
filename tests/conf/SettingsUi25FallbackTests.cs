using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI25 adds one customize-exit error caption. Only zh-CN and en-US author it;
/// the seven other language files omit it and must fall back to the C#
/// English default after switching from Chinese, without disturbing earlier
/// fallback families or old translations.
/// </summary>
[TestFixture]
public class SettingsUi25FallbackTests
{
    private const string Key = "CustomizeSaveFailedNotice";

    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo Ui25Property()
    {
        var properties = typeof(AppLang)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => string.Equals(p.Name, Key, StringComparison.Ordinal))
            .ToArray();
        Assert.That(properties, Has.Length.EqualTo(1),
            "the UI25 fallback family must stay pinned to its one caption");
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
    public void Ui25FamilyIsOneNonEmptyWritableEnglishDefault()
    {
        var property = Ui25Property();
        var defaults = new AppLang();
        Assert.That(property.PropertyType, Is.EqualTo(typeof(string)));
        Assert.That(property.CanWrite, Is.True);
        Assert.That(property.GetValue(defaults) as string, Is.Not.Null.And.Not.Empty);
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishUi25Caption(string code)
    {
        var defaults = new AppLang();
        var property = Ui25Property();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        var expectedChinese = chinese.GetProperty(Key).GetString();
        Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese));
        Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string));

        lang.LoadFromJson(LanguagePath(code));
        Assert.That(target.TryGetProperty(Key, out _), Is.False,
            $"{code} must omit the UI25-only key {Key}");
        Assert.That(property.GetValue(lang), Is.EqualTo(property.GetValue(defaults)),
            $"{code}: {Key} should show the English fallback after switching from zh-CN");

        Assert.That(lang.ShellUi22GroupCurlBuffersRanges,
            Is.EqualTo(defaults.ShellUi22GroupCurlBuffersRanges),
            "the UI22 fallback must still run alongside UI25");
        Assert.That(lang.ShellUi21GroupConfigRunMode,
            Is.EqualTo(defaults.ShellUi21GroupConfigRunMode),
            "the UI21 fallback must still run alongside UI25");
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: an old translation must still come from its target file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()));
    }

    [Test]
    public void AuthoredChineseAndEnglishUi25CaptionsComeFromTheirFiles()
    {
        var defaults = new AppLang();
        var property = Ui25Property();
        var chinese = ReadLanguage("zh-CN");
        var english = ReadLanguage("en-US");
        var zhLang = new AppLang();
        var enLang = new AppLang();

        zhLang.LoadFromJson(LanguagePath("zh-CN"));
        enLang.LoadFromJson(LanguagePath("en-US"));
        Assert.That(english.TryGetProperty(Key, out var enValue), Is.True);
        Assert.That(chinese.TryGetProperty(Key, out var zhValue), Is.True);
        Assert.That(property.GetValue(enLang), Is.EqualTo(enValue.GetString()));
        Assert.That(property.GetValue(enLang), Is.EqualTo(property.GetValue(defaults)));
        Assert.That(property.GetValue(zhLang), Is.EqualTo(zhValue.GetString()));
        Assert.That(property.GetValue(zhLang), Is.Not.EqualTo(property.GetValue(enLang)));
    }
}
