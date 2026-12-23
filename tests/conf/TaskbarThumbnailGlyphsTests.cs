using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// The three marks the taskbar thumbnail toolbar draws.
///
/// <para>They are rasterised rather than taken from the app's icon font (that
/// font carries no filled pause - 9689 glyphs, all "regular"), so what is left to
/// assert is the arithmetic: each mark lands inside the box, covers a plausible
/// fraction of it, is horizontally centred, and - the one that matters - previous
/// and next are mirror images rather than the same picture twice.</para>
/// </summary>
[TestFixture]
public class TaskbarThumbnailGlyphsTests
{
    private const int Pixels = 32;

    private static byte[] Render(TaskbarThumbnailCommand command, bool pauseGlyph = false) =>
        TaskbarThumbnailGlyphs.Render(command, pauseGlyph, Pixels, red: 255, green: 255, blue: 255);

    private static double Coverage(byte[] bgra)
    {
        double sum = 0;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            sum += bgra[i + 3] / 255.0;
        }

        return sum;
    }

    /// <summary>Horizontal centre of mass of the mark, in pixels.</summary>
    private static double CentreOfMassX(byte[] bgra)
    {
        double weighted = 0;
        double mass = 0;
        for (var y = 0; y < Pixels; y++)
        {
            for (var x = 0; x < Pixels; x++)
            {
                var alpha = bgra[(((y * Pixels) + x) * 4) + 3] / 255.0;
                weighted += alpha * (x + 0.5);
                mass += alpha;
            }
        }

        return mass == 0 ? double.NaN : weighted / mass;
    }

    [Test]
    public void Buffer_IsBgraForTheRequestedSize()
    {
        var bytes = TaskbarThumbnailGlyphs.Render(TaskbarThumbnailCommand.PlayPause, false, 16, 1, 2, 3);

        Assert.That(bytes.Length, Is.EqualTo(16 * 16 * 4));

        // 32bpp DIB order: blue, green, red, alpha.
        var ink = Enumerable.Range(0, 16 * 16).First(i => bytes[(i * 4) + 3] == 255);
        Assert.That(bytes[(ink * 4) + 0], Is.EqualTo(3), "blue channel first");
        Assert.That(bytes[(ink * 4) + 1], Is.EqualTo(2));
        Assert.That(bytes[(ink * 4) + 2], Is.EqualTo(1));
    }

    [Test]
    public void EmptyPixels_AreFullyTransparent()
    {
        var bytes = Render(TaskbarThumbnailCommand.PlayPause);

        // The corners are outside every mark at every size.
        foreach (var (x, y) in new[] { (0, 0), (Pixels - 1, 0), (0, Pixels - 1), (Pixels - 1, Pixels - 1) })
        {
            Assert.That(bytes[(((y * Pixels) + x) * 4) + 3], Is.Zero, $"corner {x},{y}");
        }
    }

    [TestCase(TaskbarThumbnailCommand.Previous, false)]
    [TestCase(TaskbarThumbnailCommand.PlayPause, false)]
    [TestCase(TaskbarThumbnailCommand.PlayPause, true)]
    [TestCase(TaskbarThumbnailCommand.Next, false)]
    public void EveryMark_CoversAPlausibleShareOfTheBox(TaskbarThumbnailCommand command, bool pauseGlyph)
    {
        var coverage = Coverage(Render(command, pauseGlyph)) / (Pixels * Pixels);

        // A glyph that covered nothing would be an invisible button; one that
        // covered everything would be a filled square. The marks sit between
        // those: measured 0.20-0.45 of the box.
        Assert.That(coverage, Is.GreaterThan(0.10), "an invisible button is worse than a disabled one");
        Assert.That(coverage, Is.LessThan(0.60), "the mark must read as a glyph, not as a filled square");
    }

    [TestCase(TaskbarThumbnailCommand.PlayPause, false)]
    [TestCase(TaskbarThumbnailCommand.PlayPause, true)]
    public void PlayAndPause_AreHorizontallyCentred(TaskbarThumbnailCommand command, bool pauseGlyph)
    {
        var centre = CentreOfMassX(Render(command, pauseGlyph));

        Assert.That(centre, Is.EqualTo(Pixels / 2.0).Within(1.5),
            "an off-centre mark inside a 16px button reads as a rendering fault");
    }

    /// <summary>
    /// The skip marks are bar-plus-triangle, so their mass is deliberately off
    /// centre: the bar is the heavier end. What matters is that they are exact
    /// mirrors of each other, which is the property a copy-paste that leaves both
    /// buttons showing the same arrow destroys.
    /// </summary>
    [Test]
    public void PreviousIsTheMirrorOfNext()
    {
        var previous = Render(TaskbarThumbnailCommand.Previous);
        var next = Render(TaskbarThumbnailCommand.Next);

        Assert.That(previous, Is.Not.EqualTo(next), "the two skip buttons must not show the same picture");

        for (var y = 0; y < Pixels; y++)
        {
            for (var x = 0; x < Pixels; x++)
            {
                var mine = previous[(((y * Pixels) + x) * 4) + 3];
                var mirrored = next[(((y * Pixels) + (Pixels - 1 - x)) * 4) + 3];
                Assert.That(mine, Is.EqualTo(mirrored), $"row {y}, column {x} is not mirrored");
            }
        }
    }

    /// <summary>
    /// Which way round they are, stated as the ink's centre: previous carries its
    /// bar on the left, so its mass sits right of the middle; next carries the bar
    /// on the right, so its mass sits left of it. Swapping the two would still
    /// pass a mirror test and would still look like transport controls.
    /// </summary>
    [Test]
    public void Previous_CarriesItsBarOnTheLeft_NextOnTheRight()
    {
        var previous = CentreOfMassX(Render(TaskbarThumbnailCommand.Previous));
        var next = CentreOfMassX(Render(TaskbarThumbnailCommand.Next));

        Assert.That(previous, Is.GreaterThan(Pixels / 2.0), "|◀ puts the bar - the heavy end - on the left");
        Assert.That(next, Is.LessThan(Pixels / 2.0), "▶| puts the bar on the right");
    }

    /// <summary>
    /// The skip marks are the same shape with the bar on the other side, so their
    /// coverage matches to within a pixel's worth of sampling noise. A mismatch
    /// means one of them was edited on its own.
    /// </summary>
    [Test]
    public void PreviousAndNext_HaveTheSameAmountOfInk()
    {
        var previous = Coverage(Render(TaskbarThumbnailCommand.Previous));
        var next = Coverage(Render(TaskbarThumbnailCommand.Next));

        Assert.That(previous, Is.EqualTo(next).Within(previous * 0.05));
    }

    [Test]
    public void Pause_HasMoreInkThanPlay()
    {
        var play = Coverage(Render(TaskbarThumbnailCommand.PlayPause, pauseGlyph: false));
        var pause = Coverage(Render(TaskbarThumbnailCommand.PlayPause, pauseGlyph: true));

        Assert.That(pause, Is.GreaterThan(play),
            "two bars outline the whole height where a triangle tapers, so pause must be the heavier mark");
    }

    [Test]
    public void Pause_HasAColumnOfNothingDownItsMiddle()
    {
        // The two bars are what make it a pause instead of a block: the middle
        // third of the mark must be empty on every row.
        var bytes = Render(TaskbarThumbnailCommand.PlayPause, pauseGlyph: true);
        var middleFrom = (int)(Pixels * 0.46);
        var middleTo = (int)(Pixels * 0.54);

        for (var y = 0; y < Pixels; y++)
        {
            for (var x = middleFrom; x < middleTo; x++)
            {
                Assert.That(bytes[(((y * Pixels) + x) * 4) + 3], Is.Zero, $"row {y}, column {x}");
            }
        }
    }

    [Test]
    public void NormalSizes_AllRender()
    {
        foreach (var pixels in new[] { 16, 20, 24, 32, 48 })
        {
            foreach (var command in Enum.GetValues<TaskbarThumbnailCommand>())
            {
                var bytes = TaskbarThumbnailGlyphs.Render(command, pauseGlyph: false, pixels, 0, 0, 0);
                Assert.That(bytes.Length, Is.EqualTo(pixels * pixels * 4));
                Assert.That(bytes.Any(b => b != 0), Is.True, $"{command} at {pixels}px is blank");
            }
        }
    }

    [Test]
    public void ZeroPixels_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TaskbarThumbnailGlyphs.Render(TaskbarThumbnailCommand.Next, false, 0, 0, 0, 0));
    }
}
