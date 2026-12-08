using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui_test;

[TestFixture]
public sealed class MediaKindsTests
{
    [TestCase("song.mka", true)]
    [TestCase("song.MKA", true)]
    [TestCase("song.m4a", true)]
    [TestCase("video.mkv", false)]
    [TestCase("song.mp3", true)]
    [TestCase("song.wv", true)]
    [TestCase("song.WV", true)]
    [TestCase("song.ac3", true)]
    [TestCase("song.AC3", true)]
    [TestCase("song.eac3", true)]
    [TestCase("song.EAC3", true)]
    [TestCase("song.thd", true)]
    [TestCase("song.THD", true)]
    [TestCase("song.dts", true)]
    [TestCase("song.DTS", true)]
    [TestCase("song.wv.jpg", false)]
    [TestCase("notes.txt", false)]
    public void AudioContainersAreClassifiedAsAudio(string path, bool expected)
    {
        Assert.That(MediaKinds.IsAudio(path), Is.EqualTo(expected));
    }
    [TestCase("song.wv")]
    [TestCase("song.ac3")]
    [TestCase("song.eac3")]
    [TestCase("song.thd")]
    [TestCase("song.dts")]
    public void AudioOnlyFormatsAreExcludedFromTheVideoLibrary(string path)
    {
        Assert.That(MediaKinds.IsVideo(path), Is.False);
    }

}
