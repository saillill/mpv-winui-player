using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System;
using System.IO;

namespace mpv_conf_test;

/// <summary>
/// The host route's pure parts: which folder is used, what a `--probe` answer
/// means, and which log lines make a session "feature 18 ran".
///
/// <para>**Why these can be pinned without a GPU.** The three decisions that
/// matter are about values: a resolved folder, one JSON line the host printed on
/// this machine, and the exact log lines ReShade and RenoDX wrote in round 14-B
/// and round 15. A test that needed a driver would be run once; these run
/// everywhere, and they fail if the strings the reader looks for ever drift away
/// from what the add-ons actually print.</para>
/// </summary>
[TestFixture]
public class Dlss5HostTests
{
    /// <summary>A real `--probe` answer, copied from round 15's run on this machine.</summary>
    private const string ProbeLine =
        "{\"ok\":true,\"backend\":\"host\",\"mode\":\"probe\",\"adapter\":\"NVIDIA GeForce RTX 4070 Ti SUPER\"," +
        "\"ngx_exports\":1,\"nr_exports\":1}";

    [Test]
    public void TheHostProbeLineIsParsedAsTheAdapterAndTwoExportAnswers()
    {
        var line = Dlss5HostFolder.ParseProbeLine(ProbeLine);

        Assert.That(line, Is.Not.Null);
        Assert.That(line!.Adapter, Is.EqualTo("NVIDIA GeForce RTX 4070 Ti SUPER"));
        Assert.That(line.NgxExports, Is.True);
        Assert.That(line.NrExports, Is.True);
    }

    [Test]
    public void AProbeLineThatIsNotAnOkAnswerIsRefusedRatherThanInvented(
        [Values("", "not json", "{\"ok\":false}", "[]")] string text)
    {
        Assert.That(Dlss5HostFolder.ParseProbeLine(text), Is.Null);
    }

    [Test]
    public void AConfiguredFolderWinsOverTheDeployLocation()
    {
        var configured = Path.Combine(Path.GetTempPath(), "mpvw-r15-payload");
        Assert.That(Dlss5HostFolder.Resolve(configured), Is.EqualTo(configured));
        Assert.That(Dlss5HostFolder.Resolve(null), Is.Not.Empty);
        Assert.That(Dlss5HostFolder.Resolve("  "), Is.Not.Empty);
    }

    [Test]
    public void AnEmptyFolderReportsEveryPayloadFileAsMissing()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mpvw-r15-missing-" + Guid.NewGuid().ToString("N"));
        var files = Dlss5HostFolder.Scan(folder);
        var missing = Dlss5HostFolder.DescribeMissing(files);

        Assert.That(files.Count, Is.EqualTo(Dlss5HostFolder.PayloadFiles.Length));
        Assert.That(files, Has.All.Matches<Dlss5RuntimeFile>(file => !file.Present));
        Assert.That(missing, Does.Contain("dxgi.dll"));
        Assert.That(missing, Does.Contain("nvngx_dlssnr.dll"));
    }

    /// <summary>
    /// The lines the host's add-ons actually wrote in round 14-B2 (960x540) and
    /// round 15 (1920x1080), trimmed to the fields the reader uses.
    /// </summary>
    private const string ReShadeLog =
        "16:11:30:580 [41744] | INFO | [DLSS 5 Neural Rendering] DLSS5 Generic: feature 18 create starting: NR input 1920x1080 -> output 1920x1080, flags 0x4a, SDR\r\n" +
        "16:11:30:882 [41744] | INFO | [DLSS 5 Neural Rendering] DLSS5 Generic: feature 18 created via the signed snippet after DLSS/DLAA for NR input 1920x1080 -> output 1920x1080\r\n" +
        "16:11:30:960 [41744] | INFO | [DLSS 5 Neural Rendering] DLSS5 Generic: inline feature 18 evaluation succeeded (count=1, NR input 1920x1080 (guides 1920x1080), output 1920x1080, 1 stack pass(es) [native])\r\n" +
        "16:11:35:012 [41744] | INFO | [DLSS 5 Neural Rendering] DLSS5 Generic: inline feature 18 evaluation succeeded (count=60, NR input 1920x1080 (guides 1920x1080), output 1920x1080, 1 stack pass(es) [native])\r\n" +
        "16:11:48:953 [49732] | INFO | [DLSS 5 Neural Rendering] DLSS5 Generic: NR-VERDICT v3 state=ENGAGED stage=- reason=state_target missing=heaps seen=500 eligible=251 evals=248 ratio=0.9880 unaccounted=0 submitted=249 presents=320 build=v10.8.0 trigger=shutdown api=d3d11 path=foreign overaccounted=0\r\n";

    private const string FeederLog =
        "16:11:30.269  [feed] feature ready: 1920x1080 DLAA, flags=74 (SDR MVLowRes DepthInverted AutoExposure), color R10G10B10A2_UNORM -> output R10G10B10A2_UNORM\r\n";

    [Test]
    public void TheEffectChainIsRecognisedFromTheLinesTheAddOnsWrote()
    {
        var evidence = Dlss5HostEvidenceReader.Parse(ReShadeLog, FeederLog);

        Assert.That(evidence.DlaaReady, Is.True);
        Assert.That(evidence.Width, Is.EqualTo(1920));
        Assert.That(evidence.Height, Is.EqualTo(1080));
        Assert.That(evidence.Feature18Created, Is.True);
        Assert.That(evidence.Feature18Evals, Is.EqualTo(60), "the last count, not the first");
        Assert.That(evidence.NrState, Is.EqualTo("ENGAGED"));
        Assert.That(evidence.NrEvals, Is.EqualTo(248));
        Assert.That(evidence.NrPresents, Is.EqualTo(320));
        Assert.That(evidence.Feature18Ran, Is.True);
        Assert.That(evidence.IsEngaged, Is.True, "the display gate waits for the last verdict to stay ENGAGED");
    }

    [Test]
    public void AFrameThatArrivedBeforeTheFeatureExistedIsNotEvidence()
    {
        // What the first sixty frames of every session look like: Feeder is
        // running, feature 18 is not created yet, so the pixels coming back are
        // the super-sampled picture rather than the neural one.
        var evidence = Dlss5HostEvidenceReader.Parse(
            "16:10:05:559 [46432] | WARN | ... NR-VERDICT v3 state=NOT_ENGAGED stage=nr_feature_ready reason=state_target seen=2 eligible=2 evals=0 ratio=0.0000 presents=72\r\n",
            FeederLog);

        Assert.That(evidence.DlaaReady, Is.True);
        Assert.That(evidence.Feature18Created, Is.False);
        Assert.That(evidence.Feature18Evals, Is.EqualTo(0));
        Assert.That(evidence.Feature18Ran, Is.False);
        Assert.That(evidence.IsEngaged, Is.False);
    }

    [Test]
    public void AnEmptyOrAbsentLogIsNoEvidence()
    {
        Assert.That(Dlss5HostEvidenceReader.Parse(null, null).Feature18Ran, Is.False);
        Assert.That(Dlss5HostEvidenceReader.Parse(string.Empty, string.Empty).Feature18Ran, Is.False);
        Assert.That(Dlss5HostEvidenceReader.Parse("garbage\r\n", "garbage\r\n").Feature18Ran, Is.False);
    }
}
