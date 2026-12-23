using System.Reflection;
using System.Text.Json;
using mpv_winui.Lexicon.Language;

namespace mpv_conf_test;

/// <summary>
/// UI22 adds 24 short captions for the remaining audio, subtitle and network
/// detail pages. Only zh-CN and en-US author them; these cases load the real
/// checked-in JSON through AppLang and prove the seven other languages show
/// the English defaults after a switch from Chinese without disturbing any
/// prior fallback family or their old translated values.
/// </summary>
[TestFixture]
public class SettingsUi22FallbackTests
{
    private static readonly string[] NonTargetLanguages =
    [
        "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
    ];

    private static PropertyInfo[] Ui22Properties() =>
        typeof(AppLang).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name.StartsWith("ShellUi22Group", StringComparison.Ordinal))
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
    public void Ui22FamilyIsExactlyTwentyFourNonEmptyEnglishDefaults()
    {
        var properties = Ui22Properties();
        Assert.That(properties.Length, Is.EqualTo(24),
            "the UI22 fallback family must stay pinned to 24 captions");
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
    public void SwitchingFromChineseToNonTargetLanguageShowsEnglishUi22Captions(string code)
    {
        var defaults = new AppLang();
        var properties = Ui22Properties();
        var chinese = ReadLanguage("zh-CN");
        var target = ReadLanguage(code);
        var lang = new AppLang();

        lang.LoadFromJson(LanguagePath("zh-CN"));
        foreach (var property in properties)
        {
            var expectedChinese = chinese.GetProperty(property.Name).GetString();
            Assert.That(property.GetValue(lang), Is.EqualTo(expectedChinese),
                $"zh-CN should load its authored UI22 caption: {property.Name}");
            Assert.That(expectedChinese, Is.Not.EqualTo(property.GetValue(defaults) as string),
                $"zh-CN must be an authored translation, not copied English: {property.Name}");
        }

        lang.LoadFromJson(LanguagePath(code));
        foreach (var property in properties)
        {
            Assert.That(target.TryGetProperty(property.Name, out _), Is.False,
                $"{code} must omit UI22-only key {property.Name}");
            Assert.That(property.GetValue(lang), Is.EqualTo(property.GetValue(defaults)),
                $"{code}: {property.Name} should show the English fallback after switching from zh-CN");
        }

        Assert.That(lang.ShellUi21GroupConfigRunMode, Is.EqualTo(defaults.ShellUi21GroupConfigRunMode),
            "the existing UI21 fallback must still run alongside UI22");
        Assert.That(lang.ShellUi20GroupDecodeMode, Is.EqualTo(defaults.ShellUi20GroupDecodeMode),
            "the existing UI20 fallback must still run alongside UI22");
        Assert.That(lang.ShellUi19Details, Is.EqualTo(defaults.ShellUi19Details),
            "the existing UI19 fallback must still run alongside UI22");
        Assert.That(lang.ShellUi18GroupOsdSeekHints, Is.EqualTo(defaults.ShellUi18GroupOsdSeekHints),
            "the existing UI18 fallback must still run alongside UI22");
        Assert.That(lang.ShellDetailGroupVolumeMute, Is.EqualTo(defaults.ShellDetailGroupVolumeMute),
            "the existing UI17 fallback must still run alongside UI22");
        Assert.That(lang.ShellGroupWindowStartup, Is.EqualTo(defaults.ShellGroupWindowStartup),
            "the existing UI16 fallback must still run alongside UI22");
        Assert.That(lang.About, Is.EqualTo(target.GetProperty("About").GetString()),
            $"{code}: an old translation must still come from its target file");
        Assert.That(lang.About, Is.Not.EqualTo(chinese.GetProperty("About").GetString()));
    }

    [Test]
    public void AuthoredChineseAndEnglishUi22CaptionsStillComeFromTheirFiles()
    {
        var defaults = new AppLang();
        var properties = Ui22Properties();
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
