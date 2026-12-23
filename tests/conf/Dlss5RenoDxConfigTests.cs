using mpv_winui.Domains.Dlss5;
using System.Collections.Generic;

namespace mpv_conf_test;

[TestFixture]
public sealed class Dlss5RenoDxConfigTests
{
    [Test]
    public void V108TableUsesTheActualManagedRanges()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRIntensity").Min, Is.EqualTo(0.0));
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRIntensity").Max, Is.EqualTo(1.0),
                "v10.8 stops NRIntensity at 1, not the older 0..2 range");
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRAutoMask").Default, Is.EqualTo(1.0));
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRSkinStructure").Min, Is.EqualTo(-1.0));
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRSkinStructure").Max, Is.EqualTo(1.0));
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRPasses").Max, Is.EqualTo(4.0));
            Assert.That(Dlss5RenoDxSpec.FieldFor("NRResolutionScale").Min, Is.EqualTo(0.33));
        });
    }

    [Test]
    public void QuickAndSettingsPagesShareExactlyTheTenRealRenoDxKeys()
    {
        Assert.That(Dlss5RenoDxSpec.ManagedFields.Select(field => field.Key), Is.EquivalentTo(new[]
        {
            "NRIntensity", "NRAutoMask", "NRSkinStructure", "NRLocalTone", "NRLocalStructure",
            "NRTransferStrength", "NRColorStrength", "NRDetailStability", "NRPasses", "NRResolutionScale",
        }));
    }

    [Test]
    public void PatchChangesOnlyTheTargetKeyAndLeavesOtherSectionsUntouched()
    {
        const string original =
            "[GENERAL]\r\n" +
            "PreprocessorDefinitions=DLSS5_MV_PROVIDER=2\r\n" +
            "[RenoDX.DLSS5]\r\n" +
            "ConfigVersion=10\r\n" +
            "; user comment stays\r\n" +
            "NRIntensity=1\r\n" +
            "NRAutoMask=0\r\n" +
            "NRPreset=2\r\n" +
            "[OTHER]\r\n" +
            "NRIntensity=keep-me\r\n";
        var updated = Dlss5RenoDxIni.PatchIniText(original,
            new Dictionary<string, string> { ["NRIntensity"] = "0.35" });
        Assert.That(updated, Does.Contain("[GENERAL]\r\nPreprocessorDefinitions=DLSS5_MV_PROVIDER=2\r\n"));
        Assert.That(updated, Does.Contain("; user comment stays\r\n"));
        Assert.That(updated, Does.Contain("NRAutoMask=0\r\n"));
        Assert.That(updated, Does.Contain("NRPreset=2\r\n"));
        Assert.That(updated, Does.Contain("[OTHER]\r\nNRIntensity=keep-me\r\n"));
        Assert.That(updated, Does.Contain("[RenoDX.DLSS5]\r\nConfigVersion=10\r\n"));
        Assert.That(updated, Does.Contain("NRIntensity=0.35\r\n"));
        Assert.That(updated.Split("NRIntensity=keep-me").Length, Is.EqualTo(2));
    }

    [Test]
    public void MissingKeyIsInsertedInsideTheRenoDxSection()
    {
        const string original = "[GENERAL]\r\nKey=1\r\n[RenoDX.DLSS5]\r\nNRIntensity=1\r\n[STYLE]\r\nAlpha=1\r\n";
        var updated = Dlss5RenoDxIni.PatchIniText(original,
            new Dictionary<string, string> { ["NRAutoMask"] = "1" });
        var section = Dlss5RenoDxIni.ParseSection(updated);
        Assert.That(section["NRIntensity"], Is.EqualTo("1"));
        Assert.That(section["NRAutoMask"], Is.EqualTo("1"));
        Assert.That(updated.IndexOf("NRAutoMask=1"), Is.LessThan(updated.IndexOf("[STYLE]")));
        Assert.That(updated, Does.Contain("[GENERAL]\r\nKey=1\r\n"));
    }
}
