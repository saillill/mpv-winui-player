using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI16's 25 new ShellGroup captions are bilingual only. These cases load the
/// real checked-in language JSON into the real AppLang runtime: the seven
/// non-target files must omit the keys and still display English after a
/// switch from zh-CN, while old translations and both authored files keep
/// their values. They do not exercise a reimplementation of the fallback.
/// </summary>
[TestFixture]
public class SettingsGroupFallbackTests
{
    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo[] GroupProperties() =>
        typeof(AppLang).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name.StartsWith("ShellGroup", StringComparison.Ordinal))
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
    public void Ui16GroupFamilyIsExactlyTwentyFiveNonEmptyEnglishDefaults()
    {
        var properties = GroupProperties();
        Assert.That(properties.Length, Is.EqualTo(25), "the bilingual fallback family must stay pinned to UI16's 25 captions");
        var defaults = new AppLang();
        foreach (var property in properties)
        {
            Assert.That(property.PropertyType, Is.EqualTo(typeof(string)), property.Name);
            Assert.That(property.CanWrite, Is.True, property.Name);
            var value = property.GetValue(defaults) as string;
            Assert.That(value, Is.Not.Null, property.Name);
            Assert.That(string.IsNullOrWhiteSpace(value), Is.False, property.Name);
        }
    }

    [TestCaseSource(nameof(NonTargetLanguages))]
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishGroupCaptions(string code)
    {
        var defaults = new AppLang();
        var properties = GroupProperties();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        foreach (var property in properties)
        {
            var expectedChinese = chinese.GetProperty(property.Name).GetString();
            Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese),
                $"zh-CN should still load its authored caption: {property.Name}");
            Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string),
                $"zh-CN must be the authored translation, not a copied English value: {property.Name}");
        }

        lang.LoadFromJson(LanguagePath(code));
        foreach (var property in properties)
        {
            Assert.That(target.TryGetProperty(property.Name, out _), Is.False,
                $"{code} must omit UI16-only key {property.Name} rather than carry an English copy");
            Assert.That(property.GetValue(lang), Is.EqualTo(property.GetValue(defaults)),
                $"{code}: {property.Name} should display the runtime English default after switching from zh-CN");
        }

        // Only the UI16 caption family gets an explicit fallback. Existing
        // translations must still be loaded from the target language file.
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: existing About translation must come from its own file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()),
            $"{code}: old labels must not remain stuck on Chinese");
    }

    [Test]
    public void AuthoredChineseAndEnglishCaptionsStillComeFromTheirLanguageFiles()
    {
        var defaults = new AppLang();
        var properties = GroupProperties();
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
            Assert.That(enLang.GetType().GetProperty(property.Name)!.GetValue(enLang),
                Is.EqualTo(english.GetProperty(property.Name).GetString()),
                $"en-US: {property.Name}");
            Assert.That(property.GetValue(enLang), Is.EqualTo(property.GetValue(defaults)),
                $"en-US: {property.Name} should match the declared runtime English default");
            Assert.That(property.GetValue(zhLang), Is.EqualTo(chinese.GetProperty(property.Name).GetString()),
                $"zh-CN: {property.Name}");
            Assert.That(property.GetValue(zhLang), Is.Not.EqualTo(property.GetValue(enLang)),
                $"zh-CN: {property.Name} must remain translated");
        }
    }
}
