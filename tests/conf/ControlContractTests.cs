using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class ControlContractTests
{
    [Test]
    public void EmptyNumericPropertyIsUnknownRatherThanZero()
    {
        var value = ControlValueCodec.ReadDouble(string.Empty);

        Assert.That(value.IsKnown, Is.False);
    }

    [Test]
    public void ValidZeroIsKnown()
    {
        var value = ControlValueCodec.ReadDouble("0");

        Assert.That(value.IsKnown, Is.True);
        Assert.That(value.Value, Is.Zero);
    }

    [TestCase("NaN")]
    [TestCase("Infinity")]
    [TestCase("-Infinity")]
    [TestCase("1e999")]
    public void NonFiniteValuesAreUnknown(string raw)
    {
        Assert.That(ControlValueCodec.ReadDouble(raw).IsKnown, Is.False);
    }

    [TestCase("yes", true)]
    [TestCase("true", true)]
    [TestCase("1", true)]
    [TestCase("no", false)]
    [TestCase("false", false)]
    [TestCase("0", false)]
    public void BooleanValuesFollowMpvSpelling(string raw, bool expected)
    {
        var value = ControlValueCodec.ReadBool(raw);

        Assert.That(value.IsKnown, Is.True);
        Assert.That(value.Value, Is.EqualTo(expected));
    }

    [Test]
    public void SubtitlePositionNeutralIsOneHundred()
    {
        Assert.That(QuickControlDefaults.SubtitlePosition, Is.EqualTo(100.0));
    }

    [Test]
    public void SpeedNeutralIsOne()
    {
        Assert.That(QuickControlDefaults.Speed, Is.EqualTo(1.0));
    }

    [Test]
    public void ResetUsesNeutralValueAndSkipsUnknownState()
    {
        var current = FieldReadResult<double>.Unknown("speed unavailable");
        var writes = new List<double>();
        var speed = new ControlDescriptor<double>(
            "speed", ControlScope.CurrentFile, ControlSource.MpvProperty,
            () => current, FieldReadResult<double>.Known(1.0),
            () => FieldReadResult<double>.Known(1.25), writes.Add, false, () => true);

        speed.ResetCommand();
        Assert.That(writes, Is.Empty);

        current = FieldReadResult<double>.Known(1.4);
        speed.ResetCommand();
        Assert.That(writes, Is.EqualTo(new[] { 1.0 }));
        Assert.That(speed.DefaultValue.Value, Is.EqualTo(1.25));
    }
}
