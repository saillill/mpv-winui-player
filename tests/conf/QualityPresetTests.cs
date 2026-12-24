using System.Text.Json;
using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class QualityPresetTests
{
    private static QualityPreset Sample(string name = "Night", VideoFilterMode filter = VideoFilterMode.Sharpen) =>
        new("0123456789abcdef0123456789abcdef", name, filter, true, false,
            [new("Anime4K", "Fast", 1, true), new("FSRCNNX", "Lite", 0, false)]);

    [Test]
    public void LibraryRoundTripsEveryCompatibleField()
    {
        var presets = new[]
        {
            Sample() with { Id = "id-one" },
            Sample("Soft", VideoFilterMode.Blur) with { Id = "id-two", Deband = false, Deinterlace = true },
            Sample("Plain", VideoFilterMode.None) with { Id = "id-three", Shaders = [] },
        };
        var json = QualityPresetCodec.SerializeLibrary(presets);
        var back = QualityPresetCodec.ParseLibrary(json);

        Assert.That(back, Has.Count.EqualTo(3));
        for (var i = 0; i < presets.Length; i++)
        {
            Assert.That(back[i].Id, Is.EqualTo(presets[i].Id));
            Assert.That(back[i].Name, Is.EqualTo(presets[i].Name));
            Assert.That(back[i].Filter, Is.EqualTo(presets[i].Filter));
            Assert.That(back[i].Deband, Is.EqualTo(presets[i].Deband));
            Assert.That(back[i].Deinterlace, Is.EqualTo(presets[i].Deinterlace));
            Assert.That(back[i].Shaders, Is.EqualTo(presets[i].Shaders));
        }
    }

    [Test]
    public void CompatibleShaderReferencesAreTheOnlyThingStored()
    {
        var json = QualityPresetCodec.SerializeLibrary([Sample()]);
        using var document = JsonDocument.Parse(json);
        var preset = document.RootElement.GetProperty("presets")[0];
        var keys = preset.EnumerateObject().Select(p => p.Name).ToArray();

        Assert.That(keys, Is.EqualTo(new[] { "id", "name", "filter", "deband", "deinterlace", "shaders" }));
        var shader = preset.GetProperty("shaders")[0];
        Assert.That(shader.EnumerateObject().Select(p => p.Name).ToArray(),
            Is.EqualTo(new[] { "component", "preset", "file", "enabled" }));
        Assert.That(json, Does.Not.Contain("\\"));
        Assert.That(json, Does.Not.Contain("/Users/"));
    }

    [Test]
    public void ExportIsSanitizedAndRoundTripsThroughTheExportSchema()
    {
        var preset = Sample("Evening \"quoted\"", VideoFilterMode.SharpenAndBlur);
        var json = QualityPresetCodec.Export(preset);
        var back = QualityPresetCodec.ParseExport(json);

        Assert.That(back.Id, Is.EqualTo("export"));
        Assert.That(back.Name, Is.EqualTo(preset.Name));
        Assert.That(back.Filter, Is.EqualTo(preset.Filter));
        Assert.That(back.Shaders, Is.EqualTo(preset.Shaders));
        using var document = JsonDocument.Parse(json);
        Assert.That(document.RootElement.EnumerateObject().Select(p => p.Name).ToArray(),
            Is.EqualTo(new[] { "schema", "version", "preset" }));
        var exported = document.RootElement.GetProperty("preset");
        Assert.That(exported.EnumerateObject().Select(p => p.Name).ToArray(),
            Is.EqualTo(new[] { "name", "filter", "deband", "deinterlace", "shaders" }));
        Assert.That(json, Does.Not.Contain("C:"));
        Assert.That(json, Does.Not.Contain("/Users/"));
        Assert.That(json, Does.Not.Contain("token"));
        Assert.That(json, Does.Not.Contain("password"));
        Assert.That(json, Does.Not.Contain("http"));
    }

    [TestCase("Night")]
    [TestCase("  Night  ")]
    [TestCase("夜间高质量")]
    public void ValidNamesAreAccepted(string name) => Assert.That(QualityPresetCodec.IsValidName(name), Is.True);

    [Test]
    public void MaxLengthNameIsAccepted() =>
        Assert.That(QualityPresetCodec.IsValidName(new string('a', QualityPreset.MaxNameLength)), Is.True);

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("a\nb")]
    [TestCase("a\tb")]
    [TestCase(null)]
    public void InvalidNamesAreRejected(string? name) => Assert.That(QualityPresetCodec.IsValidName(name), Is.False);

    [Test]
    public void OverlongNamesAreRejected() =>
        Assert.That(QualityPresetCodec.IsValidName(new string('a', QualityPreset.MaxNameLength + 1)), Is.False);

    [Test]
    public void ExportFileNameIsStrippedOfUnsafeCharactersAndLimited()
    {
        var name = QualityPresetCodec.SanitizeFileName("Night: max/quality? " + new string('x', 60));
        Assert.That(name, Does.Not.Contain(":").And.Not.Contain("/").And.Not.Contain("?"));
        Assert.That(name.Length, Is.LessThanOrEqualTo(32));
        Assert.That(name, Is.Not.Empty);
    }

    [TestCase("{")]
    [TestCase("[]")]
    [TestCase("{\"schema\":\"wrong\",\"version\":1,\"presets\":[]}")]
    [TestCase("{\"schema\":\"mpvw-quality-presets\",\"version\":2,\"presets\":[]}")]
    public void MalformedOrUnknownLibrariesAreRejected(string json)
    {
        var error = Assert.Catch<Exception>(() => QualityPresetCodec.ParseLibrary(json));
        Assert.That(error, Is.InstanceOf<FormatException>().Or.InstanceOf<JsonException>());
    }

    [Test]
    public void InvalidFilterModeInsideAFileIsRejected()
    {
        const string json = "{\"schema\":\"mpvw-quality-presets\",\"version\":1,\"presets\":[{\"id\":\"a\",\"name\":\"n\",\"filter\":\"Magic\",\"deband\":false,\"deinterlace\":false,\"shaders\":[]}]}";
        Assert.Throws<FormatException>(() => QualityPresetCodec.ParseLibrary(json));
    }

    [Test]
    public void MoreThanThePresetLimitIsRejected()
    {
        var presets = Enumerable.Range(0, QualityPreset.MaxPresets + 1)
            .Select(i => Sample("P" + i))
            .ToArray();
        Assert.Throws<FormatException>(() => QualityPresetCodec.SerializeLibrary(presets));
    }

    [Test]
    public void UndefinedFilterEnumIsInvalid()
    {
        var preset = Sample() with { Filter = (VideoFilterMode)99 };
        Assert.That(preset.IsValid(), Is.False);
        Assert.Throws<FormatException>(() => QualityPresetCodec.Export(preset));
    }

    [Test]
    public void ShaderChainFromEntriesKeepsOrderAndDropsBlanks()
    {
        var chain = ShaderChainSnapshot.FromEntries(
            [new(@"C:\a.glsl", true), new("", true), new(@"C:\b.glsl", false), new(@"C:\a.glsl", true)]);
        Assert.That(chain.Compose(), Is.EqualTo(@"C:\a.glsl;!C:\b.glsl;C:\a.glsl"));
        Assert.That(ShaderChainSnapshot.FromEntries([]).Count, Is.Zero);
    }
}
