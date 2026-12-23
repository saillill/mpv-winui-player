using mpv_winui.Domains.Settings.Shell;

namespace mpv_conf_test;

[TestFixture]
public sealed class SettingsShellRowLayoutTests
{
    [Test]
    public void LongEditorMovesBelowLongLabelWhenWidthIsInsufficient()
    {
        const double chrome = 72;
        const double editor = 360;
        const double label = 240;
        var required = SettingsShellRowLayout.RequiredWidth(editor, label, chrome);
        Assert.That(required, Is.EqualTo(684));
        Assert.That(SettingsShellRowLayout.ShouldStack(false, 650, editor, label, chrome), Is.True);
        Assert.That(SettingsShellRowLayout.ShouldStack(false, 760, editor, label, chrome), Is.False);
    }

    [Test]
    public void HysteresisPreventsOscillationAtTheSameWidth()
    {
        const double chrome = 72;
        const double editor = 360;
        const double label = 240;
        var required = SettingsShellRowLayout.RequiredWidth(editor, label, chrome);
        Assert.Multiple(() =>
        {
            // A row that is already stacked stays stacked through the band just
            // above the inline threshold; the same width in inline state stays inline.
            Assert.That(SettingsShellRowLayout.ShouldStack(true, required + 12, editor, label, chrome), Is.True);
            Assert.That(SettingsShellRowLayout.ShouldStack(false, required + 12, editor, label, chrome), Is.False);
            Assert.That(SettingsShellRowLayout.ShouldStack(true, required + 24, editor, label, chrome), Is.False);
        });
    }

    [Test]
    public void LongEditorIsCappedWhileInlineAndUnchangedBelowTheCap()
    {
        Assert.That(SettingsShellRowLayout.InlineEditorCap(600), Is.EqualTo(360));
        Assert.That(SettingsShellRowLayout.InlineEditorCap(260), Is.EqualTo(260));
        Assert.That(SettingsShellRowLayout.InlineEditorCap(0), Is.EqualTo(0));
    }

    [Test]
    public void CompactControlsAndMissingMeasurementsDoNotForceASwitch()
    {
        Assert.That(SettingsShellRowLayout.ShouldStack(false, 0, 360, 240, 72), Is.False);
        Assert.That(SettingsShellRowLayout.ShouldStack(true, 0, 360, 240, 72), Is.True);
        Assert.That(SettingsShellRowLayout.RequiredWidth(140, 80, 72), Is.LessThan(420));
    }
}
