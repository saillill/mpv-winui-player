using mpv_winui.Infrastructure.Common;

namespace mpv_winui_test;

[TestFixture]
public sealed class AccentPaletteTests
{
    [TestCase(0x000000u)]
    [TestCase(0xFFFFFFu)]
    [TestCase(0xFFB900u)]
    [TestCase(0x00CC6Au)]
    [TestCase(0x0078D4u)]
    [TestCase(0xEA005Eu)]
    public void CustomColorsKeepTheChosenHueAndReadableThemeSteps(uint rgb)
    {
        var ramp = AccentPalette.Create(rgb);
        Assert.That(ramp[0], Is.EqualTo(0xFF000000u | rgb));
        Assert.That(ramp.All(color => color >> 24 == 255), Is.True);
        for (var i = 1; i <= 3; i++)
            Assert.That((AccentPalette.Luminance(ramp[i]) + .05) / .05, Is.GreaterThanOrEqualTo(4.5), $"Dark theme step {i}");
        for (var i = 4; i <= 6; i++)
            Assert.That(1.05 / (AccentPalette.Luminance(ramp[i]) + .05), Is.GreaterThanOrEqualTo(4.5), $"Light theme step {i}");
    }
}
