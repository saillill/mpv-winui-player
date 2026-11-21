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
    public void AudioContainersAreClassifiedAsAudio(string path, bool expected)
    {
        Assert.That(MediaKinds.IsAudio(path), Is.EqualTo(expected));
    }
}
