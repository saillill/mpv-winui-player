using mpv_winui.Domains.Components;

namespace mpv_winui_test;

[TestFixture]
public sealed class ComponentAdaptersTests
{
    private static IEnumerable<TestCaseData> OfficialPresets()
    {
        yield return new("anime4k", "mode-a-fast", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Restore_CNN_M.glsl",
            "Anime4K_Upscale_CNN_x2_M.glsl", "Anime4K_AutoDownscalePre_x2.glsl",
            "Anime4K_AutoDownscalePre_x4.glsl", "Anime4K_Upscale_CNN_x2_S.glsl",
        });
        yield return new("anime4k", "mode-b-fast", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Restore_CNN_Soft_M.glsl",
            "Anime4K_Upscale_CNN_x2_M.glsl", "Anime4K_AutoDownscalePre_x2.glsl",
            "Anime4K_AutoDownscalePre_x4.glsl", "Anime4K_Upscale_CNN_x2_S.glsl",
        });
        yield return new("anime4k", "mode-c-fast", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Upscale_Denoise_CNN_x2_M.glsl",
            "Anime4K_AutoDownscalePre_x2.glsl", "Anime4K_AutoDownscalePre_x4.glsl",
            "Anime4K_Upscale_CNN_x2_S.glsl",
        });
        yield return new("anime4k", "mode-a-hq", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Restore_CNN_VL.glsl",
            "Anime4K_Upscale_CNN_x2_VL.glsl", "Anime4K_AutoDownscalePre_x2.glsl",
            "Anime4K_AutoDownscalePre_x4.glsl", "Anime4K_Upscale_CNN_x2_M.glsl",
        });
        yield return new("anime4k", "mode-b-hq", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Restore_CNN_Soft_VL.glsl",
            "Anime4K_Upscale_CNN_x2_VL.glsl", "Anime4K_AutoDownscalePre_x2.glsl",
            "Anime4K_AutoDownscalePre_x4.glsl", "Anime4K_Upscale_CNN_x2_M.glsl",
        });
        yield return new("anime4k", "mode-c-hq", new[]
        {
            "Anime4K_Clamp_Highlights.glsl", "Anime4K_Upscale_Denoise_CNN_x2_VL.glsl",
            "Anime4K_AutoDownscalePre_x2.glsl", "Anime4K_AutoDownscalePre_x4.glsl",
            "Anime4K_Upscale_CNN_x2_M.glsl",
        });
        yield return new("fsrcnnx", "8", new[] { "FSRCNNX_x2_8-0-4-1.glsl" });
        yield return new("fsrcnnx", "16", new[] { "FSRCNNX_x2_16-0-4-1.glsl" });
    }

    [TestCaseSource(nameof(OfficialPresets))]
    public void ResolvesTheExactOfficialPresetChain(string adapter, string preset, string[] expected)
    {
        Assert.That(ComponentAdapters.Resolve(adapter, preset).Files, Is.EqualTo(expected));
    }

    [TestCase("anime4k", null, "mode-a-fast")]
    [TestCase("anime4k", "", "mode-a-fast")]
    [TestCase("fsrcnnx", null, "8")]
    [TestCase("fsrcnnx", "", "8")]
    public void NewPreferencesUseTheirAdapterDefault(string adapter, string? selected, string expected)
    {
        Assert.That(ComponentAdapters.Resolve(adapter, selected).Id, Is.EqualTo(expected));
    }

    [TestCase("anime4k", "future-mode")]
    [TestCase("fsrcnnx", "32")]
    [TestCase("anime4k", "mode-a-fast ")]
    [TestCase("unknown", "")]
    public void AnUnknownSavedPresetIsNeverSilentlyReplaced(string adapter, string selected)
    {
        Assert.Throws<InvalidOperationException>(() => ComponentAdapters.Resolve(adapter, selected));
    }

    [Test]
    public void UnsupportedAdaptersHaveNoInstallableRuntimePreset()
    {
        Assert.That(ComponentAdapters.GetPresets("unknown"), Is.Empty);
        Assert.That(ComponentAdapters.GetPresets("anime4k"), Has.Count.EqualTo(6));
        Assert.That(ComponentAdapters.GetPresets("fsrcnnx"), Has.Count.EqualTo(2));
    }

    [Test]
    public void PresetsCannotBeMutatedThroughTheirExposedLists()
    {
        var presets = (IList<ComponentPreset>)ComponentAdapters.GetPresets("anime4k");
        Assert.Throws<NotSupportedException>(() => presets.RemoveAt(0));
        var files = (IList<string>)presets[0].Files;
        Assert.Throws<NotSupportedException>(() => files[0] = "other.glsl");
    }

    [Test]
    public void ChangingComponentsRetainsTheUsersOtherShadersAndOrder()
    {
        var result = ComponentShaderChain.Compose(
            ["C:/user/first.glsl", "C:/components/old.glsl", "C:/user/last.glsl"],
            ["C:/components/old.glsl"],
            ["C:/components/new-first.glsl", "C:/components/new-last.glsl"]);
        Assert.That(result, Is.EqualTo(new[]
        {
            "C:/user/first.glsl", "C:/user/last.glsl",
            "C:/components/new-first.glsl", "C:/components/new-last.glsl",
        }));
    }

    [Test]
    public void DisablingAComponentRemovesOnlyItsOwnPaths()
    {
        var result = ComponentShaderChain.Compose(
            ["C:/user/same-name.glsl", "C:/components/same-name.glsl", "C:/user/last.glsl"],
            ["C:/components/same-name.glsl"], []);
        Assert.That(result, Is.EqualTo(new[] { "C:/user/same-name.glsl", "C:/user/last.glsl" }));
    }

    [Test]
    public void UserRepeatsArePreservedWhileNewComponentReferencesAreDeduplicated()
    {
        var result = ComponentShaderChain.Compose(
            ["C:/user/repeated.glsl", "C:/user/repeated.glsl"], [],
            ["C:/component/new.glsl", "C:/component/new.glsl"]);
        Assert.That(result, Is.EqualTo(new[]
        {
            "C:/user/repeated.glsl", "C:/user/repeated.glsl", "C:/component/new.glsl",
        }));
    }

    [Test]
    public void ATargetAlreadyPresentInTheUserChainIsNotClaimedAsOwned()
    {
        var plan = ComponentShaderChain.Plan(["user.glsl", "C:/components/shared.glsl"], [], ["C:/components/shared.glsl"]);
        Assert.That(plan.OwnedPaths, Is.Empty);
        Assert.That(ComponentShaderChain.Compose(plan.Paths, plan.OwnedPaths, []), Is.EqualTo(new[] { "user.glsl", "C:/components/shared.glsl" }));
    }

    [Test]
    public void RemovingOwnedPassesPreservesOtherOccurrencesOfTheSameFile()
    {
        var plan = ComponentShaderChain.Plan(["same.glsl", "middle.glsl", "same.glsl", "same.glsl"], ["same.glsl"], []);
        Assert.That(plan.Paths, Is.EqualTo(new[] { "same.glsl", "middle.glsl", "same.glsl" }));
    }

    [Test]
    public void WindowsAbsolutePathsMatchAcrossCaseAndSlashDifferences()
    {
        var result = ComponentShaderChain.Compose(
            [@"C:\COMPONENTS\old.glsl", @"C:\USER\keep.glsl"],
            ["c:/components/OLD.glsl"], ["c:/user/KEEP.glsl", "C:/component/new.glsl"]);
        Assert.That(result, Is.EqualTo(new[] { @"C:\USER\keep.glsl", "C:/component/new.glsl" }));
    }

    [Test]
    public void UncPathsUseWindowsFilePathComparison()
    {
        var result = ComponentShaderChain.Compose(
            [@"\\nas\Share\old.glsl"], ["//NAS/share/OLD.glsl"], ["//nas/share/new.glsl"]);
        Assert.That(result, Is.EqualTo(new[] { "//nas/share/new.glsl" }));
    }

    [Test]
    public void UrlAndMpvAliasReferencesAreNeverExpandedAsWindowsPaths()
    {
        var result = ComponentShaderChain.Compose(
            ["https://example.invalid/A.glsl", "~~/A.glsl"],
            ["https://example.invalid/a.glsl", @"~~\A.glsl"],
            ["https://example.invalid/a.glsl", "~~/a.glsl"]);
        Assert.That(result, Is.EqualTo(new[]
        {
            "https://example.invalid/A.glsl", "~~/A.glsl",
            "https://example.invalid/a.glsl", "~~/a.glsl",
        }));
    }

    [Test]
    public void APathContainingASemicolonIsOneShaderReference()
    {
        var result = ComponentShaderChain.Compose(
            ["C:/user/with;separator.glsl"], [], ["C:/components/also;one.glsl"]);
        Assert.That(result, Is.EqualTo(new[]
        {
            "C:/user/with;separator.glsl", "C:/components/also;one.glsl",
        }));
    }

    [Test]
    public void ReorderingTargetsChangesOnlyTheOwnedTail()
    {
        var result = ComponentShaderChain.Compose(
            ["user.glsl", "C:/components/a.glsl", "C:/components/b.glsl"],
            ["C:/components/a.glsl", "C:/components/b.glsl"],
            ["C:/components/b.glsl", "C:/components/a.glsl"]);
        Assert.That(result, Is.EqualTo(new[] { "user.glsl", "C:/components/b.glsl", "C:/components/a.glsl" }));
    }

    [Test]
    public void InvalidTargetsAreRejectedWithoutChangingTheInputLists()
    {
        var current = new List<string> { "C:/user/keep.glsl" };
        foreach (var invalid in new[] { "", " ", "bad\0path", "bad\npath", "bad\rpath" })
        {
            Assert.Throws<ArgumentException>(() => ComponentShaderChain.Compose(current, [], [invalid]));
            Assert.That(current, Is.EqualTo(new[] { "C:/user/keep.glsl" }));
        }
    }

    [Test]
    public void NullInputEnumerablesAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => ComponentShaderChain.Compose(null!, [], []));
        Assert.Throws<ArgumentNullException>(() => ComponentShaderChain.Compose([], null!, []));
        Assert.Throws<ArgumentNullException>(() => ComponentShaderChain.Compose([], [], null!));
    }
}
