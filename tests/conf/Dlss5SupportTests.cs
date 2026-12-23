using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

/// <summary>
/// The DLSS 5 row's rules.
///
/// Two things are being pinned here. The first is the version conversion:
/// <c>32.0.16.2147</c> is <c>621.47</c> and a machine that reports its driver in
/// the UMD form must not be judged against a minimum it never saw. The second is
/// that the verdict is a function of observations rather than a constant: the
/// same code that says "not on this card" says "yes" for a 50 series card on a
/// new enough driver, which is what proves the row is reading facts instead of
/// printing a disclaimer.
/// </summary>
[TestFixture]
public sealed class Dlss5SupportTests
{
    // The machine this was written on: an Ada card on a driver that is already
    // newer than Neural Rendering asks for. The driver is not the blocker here,
    // which is exactly the distinction the row has to keep.
    private static Dlss5Machine ThisMachine => new(
        Dlss5AdapterRead.Found,
        "NVIDIA GeForce RTX 4070 Ti SUPER",
        621,
        47);

    private static Dlss5Machine Rtx50(int major = 621, int minor = 47) => new(
        Dlss5AdapterRead.Found,
        "NVIDIA GeForce RTX 5090",
        major,
        minor);

    // ---------- the UMD version, in NVIDIA's numbering ----------

    [TestCase("32.0.16.2147", 621, 47)]
    [TestCase("31.0.15.3623", 536, 23)]
    [TestCase("32.0.15.6070", 560, 70)]
    [TestCase("32.0.16.2140", 621, 40)]
    public void ReadsTheDriverVersionTheWayNvidiaNumbersIt(string umd, int major, int minor)
    {
        var parsed = NvidiaDriverVersion.Parse(umd);
        Assert.That(parsed, Is.Not.Null);
        Assert.That(parsed!.Value.Major, Is.EqualTo(major));
        Assert.That(parsed.Value.Minor, Is.EqualTo(minor));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("621.47")]           // already in NVIDIA's numbering: nothing to convert
    [TestCase("32.0.16")]          // no fourth component to read
    [TestCase("32.0.16.21")]       // fewer than five digits to split
    [TestCase("abc.def.ghi.jkl")]
    public void RefusesToInventADriverVersion(string? umd)
    {
        Assert.That(NvidiaDriverVersion.Parse(umd), Is.Null);
    }

    [Test]
    public void PrintsTheDriverTheWayTheCardShowsIt()
    {
        Assert.That(ThisMachine.DriverVersion, Is.EqualTo("621.47"));
        Assert.That(Rtx50(621, 5).DriverVersion, Is.EqualTo("621.05"));
        Assert.That(new Dlss5Machine(Dlss5AdapterRead.Found, "NVIDIA GeForce RTX 5090", null, null).DriverVersion, Is.Null);
    }

    // ---------- which family an adapter name belongs to ----------

    [TestCase("NVIDIA GeForce RTX 5090", true)]
    [TestCase("NVIDIA GeForce RTX 5080", true)]
    [TestCase("NVIDIA GeForce RTX 5070 Ti", true)]
    [TestCase("NVIDIA GeForce RTX 5060", true)]
    [TestCase("NVIDIA GeForce RTX 5080 Laptop GPU", true)]
    [TestCase("NVIDIA GeForce RTX 4070 Ti SUPER", false)]
    [TestCase("NVIDIA GeForce RTX 4090", false)]
    [TestCase("NVIDIA GeForce RTX 3060", false)]
    // "RTX 50" appears in both of these and neither is a 50 series GeForce card.
    [TestCase("Quadro RTX 5000", false)]
    [TestCase("NVIDIA RTX 5000 Ada Generation", false)]
    [TestCase("GameViewer Virtual Display Adapter", false)]
    [TestCase(null, false)]
    public void ReadsTheCardFamilyFromTheName(string? name, bool expected)
    {
        Assert.That(Dlss5Support.IsRtx50Series(name), Is.EqualTo(expected));
    }

    // ---------- the verdict ----------

    [Test]
    public void BlocksThisMachineOnTheCardAndTheVideoPath()
    {
        var blocks = Dlss5Support.Evaluate(ThisMachine, sdkPubliclyAvailable: false);

        Assert.That(blocks, Is.EqualTo(new[]
        {
            Dlss5Block.SdkNotPublic,
            Dlss5Block.NotRtx50,
            Dlss5Block.NoEngineMotionVectors,
        }));
    }

    [Test]
    public void TheDriverOnThisMachineIsNewEnough()
    {
        // 621.47 is above the 615.64 Neural Rendering asks for, so the driver
        // must not be listed as a reason. A row that blamed the driver here
        // would send the user chasing an update that changes nothing.
        Assert.That(Dlss5Support.Evaluate(ThisMachine, false), Has.No.Member(Dlss5Block.DriverTooOld));
        Assert.That(Dlss5Support.Evaluate(ThisMachine, false), Has.No.Member(Dlss5Block.DriverUnreadable));
    }

    [Test]
    public void ACardOnTheSupportMatrixOnlyLeavesTheSdkAndTheVideoPath()
    {
        var blocks = Dlss5Support.Evaluate(Rtx50(), sdkPubliclyAvailable: false);

        Assert.That(blocks, Is.EqualTo(new[]
        {
            Dlss5Block.SdkNotPublic,
            Dlss5Block.NoEngineMotionVectors,
        }));
    }

    [Test]
    public void EverythingExceptTheVideoPathClearsOnAPublishedSdkAndASupportedCard()
    {
        // Not reachable today -- no card can satisfy the video input contract --
        // but this is the test that proves the row is reading facts rather than
        // printing a fixed sentence: change the two arguments and the verdict
        // changes with them.
        var blocks = Dlss5Support.Evaluate(Rtx50(), sdkPubliclyAvailable: true);

        Assert.That(blocks, Is.EqualTo(new[] { Dlss5Block.NoEngineMotionVectors }));
    }

    [TestCase(615, 64, false)]  // exactly the minimum
    [TestCase(616, 0, false)]
    [TestCase(621, 47, false)]
    [TestCase(615, 63, true)]
    [TestCase(614, 99, true)]
    [TestCase(580, 159, true)]
    public void ComparesTheDriverAgainstTheMinimum(int major, int minor, bool tooOld)
    {
        var blocks = Dlss5Support.Evaluate(Rtx50(major, minor), sdkPubliclyAvailable: true);

        Assert.That(blocks.Contains(Dlss5Block.DriverTooOld), Is.EqualTo(tooOld));
    }

    [Test]
    public void AnUnreadableDriverIsReportedAsUnreadableNotAsTooOld()
    {
        var blocks = Dlss5Support.Evaluate(
            new Dlss5Machine(Dlss5AdapterRead.Found, "NVIDIA GeForce RTX 5090", null, null),
            sdkPubliclyAvailable: true);

        Assert.That(blocks, Is.EqualTo(new[] { Dlss5Block.DriverUnreadable, Dlss5Block.NoEngineMotionVectors }));
    }

    [Test]
    public void AMachineWithNoNvidiaAdapterIsNotAlsoCalledTheWrongCard()
    {
        var blocks = Dlss5Support.Evaluate(
            new Dlss5Machine(Dlss5AdapterRead.NotFound, null, null, null),
            sdkPubliclyAvailable: true);

        Assert.That(blocks, Is.EqualTo(new[]
        {
            Dlss5Block.NoNvidiaAdapter,
            Dlss5Block.DriverUnreadable,
            Dlss5Block.NoEngineMotionVectors,
        }));
    }

    [Test]
    public void AFailedReadIsNotReportedAsAnAbsentCard()
    {
        // The first build of this row said "no NVIDIA display adapter" whenever
        // the read threw, and it did throw: System.Management could not start an
        // MTA in this process. A machine that could not be read has not said it
        // has no card, and the row must not put those words in its mouth.
        var blocks = Dlss5Support.Evaluate(
            new Dlss5Machine(Dlss5AdapterRead.Unreadable, null, null, null),
            sdkPubliclyAvailable: true);

        Assert.That(blocks, Is.EqualTo(new[]
        {
            Dlss5Block.AdapterUnreadable,
            Dlss5Block.DriverUnreadable,
            Dlss5Block.NoEngineMotionVectors,
        }));
        Assert.That(blocks, Has.No.Member(Dlss5Block.NoNvidiaAdapter));
    }

    [Test]
    public void TheVideoPathIsAlwaysAReason()
    {
        // The one block that no driver, card or license can clear: a decoder has
        // no depth buffer and no engine writing motion vectors.
        foreach (var sdk in new[] { true, false })
        {
            foreach (var machine in new[] { ThisMachine, Rtx50(), Rtx50(580, 159) })
            {
                Assert.That(
                    Dlss5Support.Evaluate(machine, sdk),
                    Has.Member(Dlss5Block.NoEngineMotionVectors),
                    $"sdk={sdk} machine={machine.AdapterName}");
            }
        }
    }
}
