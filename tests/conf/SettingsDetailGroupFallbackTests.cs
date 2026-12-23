using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI17 adds 39 short group captions for the six detail pages. They are authored
/// only in zh-CN/en-US; these cases load the checked-in files into the real
/// AppLang runtime so the seven other languages must fall back to the declared
/// English defaults after a switch from Chinese, without disturbing old values
/// or the UI16 caption family.
/// </summary>
[TestFixture]
public class SettingsDetailGroupFallbackTests
{
    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo[] DetailGroupProperties() =>
        typeof(AppLang).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name.StartsWith("ShellDetailGroup", StringComparison.Ordinal))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();

    private static string LanguagePath(string code) => Path.Combine(
        TestContext.CurrentContext.TestDirectory, "Languages", code + ".json");

    private static JsonElement ReadLanguage(string code)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LanguagePath(code)));
        return doc.RootElement.Clone();
    }

    [Test]
    public void Ui17DetailGroupFamilyIsExactlyThirtyNineNonEmptyEnglishDefaults()
    {
        var properties = DetailGroupProperties();
        Assert.That(properties.Length, Is.EqualTo(39),
            "the UI17 fallback family must stay pinned to 39 captions");
        var defaults = new AppLang();
        foreach (var property in properties)
        {
            Assert.That(property.PropertyType, Is.EqualTo(typeof(string)), property.Name);
            Assert.That(property.CanWrite, Is.True, property.Name);
            var value = property.GetValue(defaults) as string;
            Assert.That(string.IsNullOrWhiteSpace(value), Is.False, property.Name);
        }
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishDetailGroupCaptions(string code)
    {
        var defaults = new AppLang();
        var properties = DetailGroupProperties();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        foreach (var property in properties)
        {
            var expectedChinese = chinese.GetProperty(property.Name).GetString();
            Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese),
                $"zh-CN should load its authored UI17 caption: {property.Name}");
            Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string),
                $"zh-CN must be an authored translation, not copied English: {property.Name}");
        }

        lang.LoadFromJson(LanguagePath(code));
        foreach (var property in properties)
        {
            Assert.That(target.TryGetProperty(property.Name, out _), Is.False,
                $"{code} must omit UI17-only key {property.Name}");
            Assert.That(property.GetValue(lang), Is.EqualTo(property.GetValue(defaults)),
                $"{code}: {property.Name} should show the English fallback after switching from zh-CN");
        }

        Assert.That(lang.ShellGroupWindowStartup, Is.EqualTo(defaults.ShellGroupWindowStartup),
            "the existing UI16 fallback must still run alongside UI17");
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: an old translation must still come from its target file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()));
    }

    [Test]
    public void AuthoredChineseAndEnglishDetailGroupCaptionsStillComeFromTheirFiles()
    {
        var defaults = new AppLang();
        var properties = DetailGroupProperties();
        var chinese = ReadLanguage("zh-CN");
        var english = ReadLanguage("en-US");
        var zhLang = new AppLang();
        var enLang = new AppLang();

        zhLang.LoadFromJson(LanguagePath("zh-CN"));
        enLang.LoadFromJson(LanguagePath("en-US"));
        foreach (var property in properties)
        {
            Assert.That(english.TryGetProperty(property.Name, out _), Is.True,
                $"en-US must explicitly carry {property.Name}");
            Assert.That(chinese.TryGetProperty(property.Name, out _), Is.True,
                $"zh-CN must explicitly carry {property.Name}");
            Assert.That(property.GetValue(enLang), Is.EqualTo(english.GetProperty(property.Name).GetString()),
                $"en-US: {property.Name}");
            Assert.That(property.GetValue(enLang), Is.EqualTo(property.GetValue(defaults)),
                $"en-US: {property.Name} should match the C# English default");
            Assert.That(property.GetValue(zhLang), Is.EqualTo(chinese.GetProperty(property.Name).GetString()),
                $"zh-CN: {property.Name}");
            Assert.That(property.GetValue(zhLang), Is.Not.EqualTo(property.GetValue(enLang)),
                $"zh-CN: {property.Name} must remain translated");
        }
    }
}
