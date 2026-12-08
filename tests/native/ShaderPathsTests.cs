using mpv_winrt;

namespace mpv_winrt_test;

[TestFixture]
[NonParallelizable]
public sealed class ShaderPathsTests
{
    private MpvPlayer _player = null!;
    private string _configDirectory = string.Empty;

    [SetUp]
    public void InitializeWithAnIsolatedConfiguration()
    {
        _configDirectory = Path.Combine(Path.GetTempPath(), "mpvw-shader-path-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_configDirectory);
        File.WriteAllText(Path.Combine(_configDirectory, "mpv.conf"),
            "ao=null\nvo=null\nload-scripts=no\ninput-media-keys=no\nmedia-controls=no\n");
        _player = new MpvPlayer();
        _player.Initialize(_configDirectory, 1, 1, 30, DisplayColorKind.SDR, 60);
        Assert.That(_player.GetShaderPaths(), Is.Empty);
    }

    [TearDown]
    public void DestroyAndRemoveOnlyThisFixtureConfiguration()
    {
        _player?.Destroy();
        var parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mpvw-shader-path-tests"));
        if (!string.IsNullOrEmpty(_configDirectory)
            && string.Equals(Path.GetDirectoryName(Path.GetFullPath(_configDirectory)), parent,
                StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(_configDirectory))
        {
            Directory.Delete(_configDirectory, recursive: true);
        }
    }

    [Test]
    public void TypedPathsRoundTripSemicolonsSpacesAndUnicodeWithoutSplitting()
    {
        var paths = new List<string>
        {
            @"C:\mpvw shader test\with;separator.glsl",
            "C:/mpvw shader test/着色器😀.glsl",
            @"\\example.invalid\shader share\another;shader.glsl",
        };
        Assert.That(_player.SetShaderPaths(paths), Is.True);
        Assert.That(_player.GetShaderPaths().ToArray(), Is.EqualTo(paths));
    }

    [Test]
    public void TypedPathsPreservePassOrderAndIntentionalDuplicates()
    {
        var paths = new List<string>
        {
            "C:/mpvw-shader-test/first.glsl", "C:/mpvw-shader-test/second.glsl",
            "C:/mpvw-shader-test/first.glsl",
        };
        Assert.That(_player.SetShaderPaths(paths), Is.True);
        Assert.That(_player.GetShaderPaths().ToArray(), Is.EqualTo(paths));
    }

    [Test]
    public void EmptyTypedListClearsTheEntireShaderChain()
    {
        Assert.That(_player.SetShaderPaths(new List<string> { "C:/mpvw-shader-test/first.glsl" }), Is.True);
        Assert.That(_player.SetShaderPaths(new List<string>()), Is.True);
        Assert.That(_player.GetShaderPaths(), Is.Empty);
    }

    private static IEnumerable<TestCaseData> InvalidShaderPaths()
    {
        yield return new TestCaseData(string.Empty).SetName("EmptyShaderPathIsRejectedWithoutChangingTheChain");
        yield return new TestCaseData("bad\0path.glsl").SetName("NulInShaderPathIsRejectedWithoutChangingTheChain");
        yield return new TestCaseData("bad\npath.glsl").SetName("LineFeedInShaderPathIsRejectedWithoutChangingTheChain");
        yield return new TestCaseData("bad\rpath.glsl").SetName("CarriageReturnInShaderPathIsRejectedWithoutChangingTheChain");
    }

    [TestCaseSource(nameof(InvalidShaderPaths))]
    public void InvalidEntriesDoNotPartiallyReplaceTheShaderChain(string invalid)
    {
        var original = new List<string> { "C:/mpvw-shader-test/original;shader.glsl" };
        Assert.That(_player.SetShaderPaths(original), Is.True);
        var rejected = new List<string> { "C:/mpvw-shader-test/new.glsl", invalid, "C:/mpvw-shader-test/last.glsl" };
        Assert.That(_player.SetShaderPaths(rejected), Is.False);
        Assert.That(_player.GetShaderPaths().ToArray(), Is.EqualTo(original));
    }

    [Test]
    public void DestroyedPlayerRejectsWritesAndReportsReadFailureInsteadOfAnEmptyChain()
    {
        _player.Destroy();
        Assert.That(_player.SetShaderPaths(new List<string> { "C:/mpvw-shader-test/new.glsl" }), Is.False);
        var error = Assert.Catch<Exception>(() => _player.GetShaderPaths());
        Assert.That(error!.HResult, Is.EqualTo(unchecked((int)0x80004005)));
    }
}
