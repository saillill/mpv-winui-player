using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

[TestFixture]
public sealed class AbLoopActionStateTests
{
    [TestCase(-1.0, -1.0)]
    [TestCase(-0.5, -1.0)]
    [TestCase(-1.0, -0.001)]
    [TestCase(-100.0, -50.0)]
    public void NeitherPointSetTargetsSetStart(double a, double b)
    {
        Assert.That(AbLoopActionState.Classify(a, b), Is.EqualTo(AbLoopNextAction.SetStart));
    }

    [TestCase(0.0, -1.0)]
    [TestCase(0.25, -0.5)]
    [TestCase(100.0, -0.0001)]
    public void OnlyAIsSetTargetsSetEndIncludingZero(double a, double b)
    {
        Assert.That(AbLoopActionState.Classify(a, b), Is.EqualTo(AbLoopNextAction.SetEnd));
    }

    [TestCase(0.0, 0.0)]
    [TestCase(0.5, 0.75)]
    [TestCase(12.0, 15.5)]
    [TestCase(20.0, 5.0)]
    [TestCase(-1.0, 0.0)]
    [TestCase(-0.5, 9.0)]
    public void BothPointsOrStoredBAloneTargetClear(double a, double b)
    {
        Assert.That(AbLoopActionState.Classify(a, b), Is.EqualTo(AbLoopNextAction.Clear));
    }

    [Test]
    public void NonFiniteReadbackIsUnknown()
    {
        double[] bad = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (var value in bad)
        {
            Assert.That(AbLoopActionState.Classify(value, -1.0), Is.EqualTo(AbLoopNextAction.Unknown), $"a={value}");
            Assert.That(AbLoopActionState.Classify(1.0, value), Is.EqualTo(AbLoopNextAction.Unknown), $"b={value}");
            Assert.That(AbLoopActionState.Classify(value, value), Is.EqualTo(AbLoopNextAction.Unknown), $"both={value}");
        }
    }

    [Test]
    public void ZeroIsARealSetPointNotTheUnsetSentinel()
    {
        Assert.That(AbLoopActionState.Classify(0.0, -1.0), Is.EqualTo(AbLoopNextAction.SetEnd));
        Assert.That(AbLoopActionState.Classify(0.0, 0.0), Is.EqualTo(AbLoopNextAction.Clear));
        Assert.That(AbLoopActionState.Classify(-1.0, 0.0), Is.EqualTo(AbLoopNextAction.Clear));
    }

    [Test]
    public void ConstantsMatchTheMpvPropertiesAndClearValue()
    {
        Assert.That(AbLoopActionState.PropertyA, Is.EqualTo("ab-loop-a"));
        Assert.That(AbLoopActionState.PropertyB, Is.EqualTo("ab-loop-b"));
        Assert.That(AbLoopActionState.ClearValue, Is.EqualTo("no"));
    }

    [TestCase("zh-CN", true)]
    [TestCase("en-US", true)]
    [TestCase("zh-cn", true)]
    [TestCase("EN-us", true)]
    [TestCase("de-DE", false)]
    [TestCase("es-ES", false)]
    [TestCase("fr-FR", false)]
    [TestCase("ja-JP", false)]
    [TestCase("ko-KR", false)]
    [TestCase("ru-RU", false)]
    [TestCase("zh-TW", false)]
    [TestCase(null, false)]
    [TestCase("", false)]
    public void OnlySimplifiedChineseAndEnglishUseActionLabels(string? language, bool expected)
    {
        Assert.That(AbLoopActionState.HasActionLabels(language), Is.EqualTo(expected));
    }

    [Test]
    public void ActionLabelsShareTheAbLoopContextAndNextStep()
    {
        const string original = "A-B 循环";
        const string setStart = "A-B 循环：设起点";
        const string setEnd = "A-B 循环：设终点";
        const string clear = "A-B 循环：清除";

        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.SetStart, "zh-CN", original, setStart, setEnd, clear), Is.EqualTo(setStart));
        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.SetEnd, "zh-CN", original, setStart, setEnd, clear), Is.EqualTo(setEnd));
        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.Clear, "zh-CN", original, setStart, setEnd, clear), Is.EqualTo(clear));
    }

    [Test]
    public void EnglishActionLabelsAreMappedByAction()
    {
        const string original = "A-B loop";
        const string setStart = "A-B loop: Set start";
        const string setEnd = "A-B loop: Set end";
        const string clear = "A-B loop: Clear";

        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.SetStart, "en-US", original, setStart, setEnd, clear), Is.EqualTo(setStart));
        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.SetEnd, "en-US", original, setStart, setEnd, clear), Is.EqualTo(setEnd));
        Assert.That(AbLoopActionState.SelectLabel(AbLoopNextAction.Clear, "en-US", original, setStart, setEnd, clear), Is.EqualTo(clear));
    }

    [TestCase("de-DE", "A-B-Schleife")]
    [TestCase("es-ES", "Bucle A-B")]
    [TestCase("fr-FR", "Boucle A-B")]
    [TestCase("ja-JP", "A-Bループ")]
    [TestCase("ko-KR", "A-B 반복")]
    [TestCase("ru-RU", "Петля A-B")]
    [TestCase("zh-TW", "A-B 迴圈")]
    public void OtherLanguagesKeepTheirOriginalLocalizedLabel(string language, string original)
    {
        foreach (var action in new[]
                 {
                     AbLoopNextAction.Unknown,
                     AbLoopNextAction.SetStart,
                     AbLoopNextAction.SetEnd,
                     AbLoopNextAction.Clear,
                 })
        {
            Assert.That(
                AbLoopActionState.SelectLabel(action, language, original, "Set start", "Set end", "Clear"),
                Is.EqualTo(original),
                action.ToString());
        }
    }

    [Test]
    public void UnknownOrMissingActionLabelFallsBackToTheOriginal()
    {
        foreach (var language in new[] { "en-US", "zh-CN" })
        {
            Assert.That(
                AbLoopActionState.SelectLabel(AbLoopNextAction.Unknown, language, "A-B loop", "set start", "set end", "clear"),
                Is.EqualTo("A-B loop"));
            Assert.That(
                AbLoopActionState.SelectLabel(AbLoopNextAction.SetStart, language, "A-B loop", "", "set end", "clear"),
                Is.EqualTo("A-B loop"));
            Assert.That(
                AbLoopActionState.SelectLabel(AbLoopNextAction.SetEnd, language, "A-B loop", "set start", "   ", "clear"),
                Is.EqualTo("A-B loop"));
            Assert.That(
                AbLoopActionState.SelectLabel(AbLoopNextAction.Clear, language, "A-B loop", "set start", "set end", null!),
                Is.EqualTo("A-B loop"));
        }
    }
}
