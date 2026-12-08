using mpv_winui.Domains.Playback;
using System.Text;

namespace mpv_winui_test;

/// <summary>
/// Which disc a path denotes, and the argv that opens it.
///
/// <para>These assertions are about real directory trees on disk, created per
/// test and deleted afterwards: the whole point of the classifier is that it
/// answers from `BDMV\index.bdmv` actually being there, so faking the file
/// system would test the fake. No player and no window are involved.</para>
///
/// <para>The argv assertions exist because the two ways to get this wrong are
/// both silent: an unquoted device value is cut at its first comma (measured:
/// "couldn't open Blu-ray device"), and a title passed as the `edition`
/// property instead of a per-file option leaves a sticky title number that
/// breaks the NEXT disc (also measured).</para>
/// </summary>
[TestFixture]
public sealed class BluRayDiscTests
{
    private string _root = string.Empty;

    [SetUp]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-bd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void DeleteRoot()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    private string MakeDisc(string parent, string name, string bdmvName = "BDMV")
    {
        var disc = Path.Combine(parent, name);
        var bdmv = Path.Combine(disc, bdmvName);
        Directory.CreateDirectory(Path.Combine(bdmv, "PLAYLIST"));
        Directory.CreateDirectory(Path.Combine(bdmv, "STREAM"));
        File.WriteAllBytes(Path.Combine(bdmv, "index.bdmv"), [0]);
        File.WriteAllBytes(Path.Combine(bdmv, "MovieObject.bdmv"), [0]);
        return disc;
    }

    // ---------------------------------------------------------------- classify

    [Test]
    public void DiscRootIsRecognised()
    {
        var disc = MakeDisc(_root, "disc");

        var kind = BluRayDisc.Classify(disc, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.DiscRoot));
        Assert.That(root, Is.EqualTo(disc));
    }

    [Test]
    public void DiscRootWithTrailingSeparatorIsTheSameDisc()
    {
        var disc = MakeDisc(_root, "disc");

        var kind = BluRayDisc.Classify(disc + Path.DirectorySeparatorChar, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.DiscRoot));
        Assert.That(root, Is.EqualTo(disc));
    }

    [Test]
    public void BdmvDirectoryResolvesToItsDiscRoot()
    {
        var disc = MakeDisc(_root, "disc");

        var kind = BluRayDisc.Classify(Path.Combine(disc, "BDMV"), out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.DiscRoot));
        Assert.That(root, Is.EqualTo(disc));
    }

    /// <summary>
    /// `BDMV\index.bdmv` is what a file dialog shows when someone browses into a
    /// disc, and it is the one shape the installed core fails outright
    /// ("unrecognized file format") when it is handed over as a file.
    /// </summary>
    [Test]
    public void IndexFileResolvesToItsDiscRoot()
    {
        var disc = MakeDisc(_root, "disc");

        var kind = BluRayDisc.Classify(Path.Combine(disc, "BDMV", "index.bdmv"), out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.IndexFile));
        Assert.That(root, Is.EqualTo(disc));
    }

    [Test]
    public void CaseSpellingOfBdmvAndIndexDoesNotMatter()
    {
        var disc = MakeDisc(_root, "disc", bdmvName: "bdmv");
        File.Move(
            Path.Combine(disc, "bdmv", "index.bdmv"),
            Path.Combine(disc, "bdmv", "INDEX.BDMV"));

        var kind = BluRayDisc.Classify(Path.Combine(disc, "Bdmv", "Index.Bdmv"), out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.IndexFile));
        Assert.That(root, Is.EqualTo(disc));
    }

    [Test]
    public void SpacesAndChineseInThePathAreFine()
    {
        var disc = MakeDisc(_root, "蓝光 盘 2024");

        var kind = BluRayDisc.Classify(disc, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.DiscRoot));
        Assert.That(root, Is.EqualTo(disc));
    }

    /// <summary>
    /// The "I picked the folder above the disc" case. Without this the directory
    /// demuxer builds a playlist of the files inside and every m2ts becomes its
    /// own queue entry.
    /// </summary>
    [Test]
    public void ParentFolderHoldingExactlyOneDiscResolvesToThatDisc()
    {
        var disc = MakeDisc(_root, "the disc");

        var kind = BluRayDisc.Classify(_root, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.DiscRoot));
        Assert.That(root, Is.EqualTo(disc));
    }

    [Test]
    public void ParentFolderHoldingTwoDiscsIsRefusedRatherThanGuessed()
    {
        MakeDisc(_root, "disc A");
        MakeDisc(_root, "disc B");

        var kind = BluRayDisc.Classify(_root, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    /// <summary>
    /// A media folder that happens to contain a disc and other things is a media
    /// folder; calling it a disc would hide everything else in it.
    /// </summary>
    [Test]
    public void ParentFolderWithLooseFilesIsNotADisc()
    {
        MakeDisc(_root, "disc");
        File.WriteAllBytes(Path.Combine(_root, "something.mkv"), [0]);

        var kind = BluRayDisc.Classify(_root, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    [Test]
    public void FolderWithoutBdmvIsNotADisc()
    {
        Directory.CreateDirectory(Path.Combine(_root, "plain", "VIDEO_TS"));
        File.WriteAllBytes(Path.Combine(_root, "plain", "VIDEO_TS", "VIDEO_TS.IFO"), [0]);

        var kind = BluRayDisc.Classify(Path.Combine(_root, "plain"), out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    [Test]
    public void BdmvDirectoryWithoutIndexIsNotADisc()
    {
        var bdmv = Path.Combine(_root, "disc", "BDMV");
        Directory.CreateDirectory(bdmv);

        var kind = BluRayDisc.Classify(bdmv, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    [Test]
    public void IndexFileOutsideABdmvIsNotADisc()
    {
        Directory.CreateDirectory(Path.Combine(_root, "elsewhere"));
        var index = Path.Combine(_root, "elsewhere", "index.bdmv");
        File.WriteAllBytes(index, [0]);

        var kind = BluRayDisc.Classify(index, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    [TestCase(".iso")]
    [TestCase(".mkv")]
    [TestCase(".m2ts")]
    public void AnImageOrMediaFileIsNotClassifiedAsADiscRoot(string extension)
    {
        // Deliberate: an .iso is only a Blu-ray if libmpv says so, and the
        // ordinary Open dialog must keep letting the core decide. Only the
        // explicit "Open BD Img" entry forces the disc path.
        var file = Path.Combine(_root, "sample" + extension);
        File.WriteAllBytes(file, [0]);

        var kind = BluRayDisc.Classify(file, out var root);

        Assert.That(kind, Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void AnEmptyPathIsNotADisc(string? path)
    {
        Assert.That(BluRayDisc.Classify(path, out var root), Is.EqualTo(BluRayDisc.PathKind.NotDisc));
        Assert.That(root, Is.Null);
    }

    // ---------------------------------------------------------------- argv

    [Test]
    public void DefaultLoadPlaysTheLongestTitleWithTheDeviceAsAPerFileOption()
    {
        var argv = BluRayDisc.LoadFileArguments(@"D:\discs\film");

        Assert.That(argv, Is.EqualTo(new[]
        {
            "osd-auto",
            "loadfile",
            "bd://longest",
            "replace+play",
            "-1",
            "bluray-device=\"D:\\discs\\film\"",
        }));
    }

    [Test]
    public void TheDeviceValueIsAlwaysQuoted()
    {
        var argv = BluRayDisc.LoadFileArguments(@"D:\my films, remuxed\disc");

        Assert.That(argv[^1], Is.EqualTo("bluray-device=\"D:\\my films, remuxed\\disc\""));
    }

    [Test]
    public void AChosenTitleRidesOnTheSamePerFileOptionList()
    {
        var argv = BluRayDisc.LoadFileArguments(@"D:\discs\film", edition: 1);

        Assert.That(argv[^1], Is.EqualTo("bluray-device=\"D:\\discs\\film\",edition=1"));
        // Still one loadfile: the title is not a second command.
        Assert.That(argv.Count(a => a == "loadfile"), Is.EqualTo(1));
    }

    [TestCase(null)]
    [TestCase(-1)]
    public void NoTitleMeansAutoAndTheOptionIsAbsent(int? edition)
    {
        var argv = BluRayDisc.LoadFileArguments(@"D:\discs\film", edition);

        Assert.That(argv[^1], Does.Not.Contain("edition"));
    }

    [Test]
    public void TitleZeroIsExpressedRatherThanTreatedAsUnset()
    {
        var argv = BluRayDisc.LoadFileArguments(@"D:\discs\film", edition: 0);

        Assert.That(argv[^1], Is.EqualTo("bluray-device=\"D:\\discs\\film\",edition=0"));
    }

    [Test]
    public void TheLoadfileUsesTheReplacePlayFormWithAnIndex()
    {
        // The third argument has to be the insertion index (-1) for the fourth to
        // be read as options at all; without it mpv reads the options as the
        // index. That is a documented trap, so it is asserted.
        var argv = BluRayDisc.LoadFileArguments(@"D:\discs\film");

        Assert.That(argv[3], Is.EqualTo("replace+play"));
        Assert.That(argv[4], Is.EqualTo("-1"));
    }
}
