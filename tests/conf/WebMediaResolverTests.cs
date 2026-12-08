using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace mpv_conf_test;

public class WebMediaResolverTests
{
    [TestCase("https://www.example.com/watch?v=123", true)]
    [TestCase("http://127.0.0.1:9000/video", true)]
    [TestCase("ftp://example.com/path", false)]
    [TestCase("file:///C:/secret", false)]
    [TestCase("https://alice:secret@example.com/video", false)]
    [TestCase("https://example.com/\r\npath", false)]
    public void RestrictsManagedParserInput(string address, bool expected) =>
        Assert.That(WebMediaResolver.TryPageUrl(address, out _), Is.EqualTo(expected));

    [Test]
    public void ParsesVerifiedSelectorsWithoutRetainingStreamUrls()
    {
        using var doc = JsonDocument.Parse("""
            {
              "title": "Example",
              "formats": [
                {"format_id":"hls-480", "url":"https://example.com/signed?token=video", "protocol":"m3u8_native", "height":480, "vcodec":"avc1", "acodec":"none"},
                {"format_id":"hls-audio-low", "url":"https://example.com/signed?token=audio", "protocol":"m3u8_native", "vcodec":"none", "language":"en"},
                {"format_id":"http-240", "url":"https://example.com/240", "protocol":"https", "height":240, "ext":"mp4"},
                {"format_id":"bad+selector", "url":"https://example.com/not-safe", "protocol":"https", "ext":"mp4"},
                {"format_id":"drm", "url":"https://example.com/drm", "protocol":"https", "ext":"mp4", "has_drm":true},
                {"format_id":"local", "url":"file:///C:/private", "protocol":"https", "ext":"mp4"}
              ],
              "subtitles": {
                "en": [{"name":"English", "url":"https://example.com/sub?token=en"}],
                "xx": [{"name":"Local", "url":"file:///C:/private"}]
              },
              "automatic_captions": {
                "en": [{"name":"Duplicate", "url":"https://example.com/auto"}],
                "zh-Hans": [{"name":"中文", "url":"https://example.com/zh"}]
              }
            }
            """);
        var info = WebMediaResolver.Parse(doc.RootElement);
        Assert.Multiple(() =>
        {
            Assert.That(info.Formats.Select(x => x.Id), Is.EqualTo(new[] {"hls-480", "http-240", "hls-audio-low"}));
            Assert.That(info.Formats.Single(x => x.Id == "hls-audio-low").HasAudio, Is.True);
            Assert.That(info.Formats.Single(x => x.Id == "http-240").HasAudio, Is.True);
            Assert.That(info.Subtitles.Select(x => (x.Code, x.Automatic)), Is.EqualTo(new[] {("en", false), ("zh-Hans", true)}));
            Assert.That(info.ToString(), Does.Not.Contain("token="));
        });
    }

    [Test]
    public void BuildsPerFileFormatAudioAndSubtitleOptions()
    {
        var video = new WebMediaFormat("hls-511", 478, 270, 30, 511, null, null, true, false);
        var audio = new WebMediaFormat("hls-audio0-low", null, null, null, 64, "en", null, false, true);
        var caption = new WebMediaSubtitle("zh.Hans", "Chinese", true);
        var info = new WebMediaInfo("Example", [video, audio], [caption]);
        var options = WebMediaResolver.PlaybackOptions(@"C:\用户 项目\yt-dlp.exe", info, video, audio, caption, "my-tool");
        Assert.Multiple(() =>
        {
            Assert.That(options, Does.StartWith("ytdl-format=hls-511+hls-audio0-low,"));
            Assert.That(options, Does.Contain("sub-langs=^zh[.]Hans$"));
            Assert.That(options, Does.Contain("write-auto-subs="));
            Assert.That(options, Does.Contain("sid=auto,slang=zh.Hans"));
            Assert.That(options, Does.Contain("ytdl_hook-ytdl_path=C:/用户 项目/yt-dlp.exe;my-tool"));
            Assert.That(WebMediaResolver.PlaybackOptions("tool", info, null, audio, null, null),
                Does.StartWith("ytdl-format=bestvideo+hls-audio0-low,").And.Contain("sid=no"));
        });
    }

    [Test]
    public void RejectsSelectionsOutsideTheProbeResult()
    {
        var outside = new WebMediaFormat("unsafe", null, null, null, null, null, null, true, true);
        var info = new WebMediaInfo("Example", [], []);
        Assert.Throws<System.ArgumentException>(() =>
            WebMediaResolver.PlaybackOptions("tool", info, outside, null, null, null));
        Assert.Throws<InvalidDataException>(() =>
            WebMediaResolver.PlaybackOptions("C:/invalid;path/yt-dlp.exe", info, null, null, null, null));
    }

    [Test, NonParallelizable]
    public void PlaybackRestoresTheEnvironmentOnFailure()
    {
        var temp = Environment.GetEnvironmentVariable("TEMP");
        var tmp = Environment.GetEnvironmentVariable("TMP");
        var work = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        try
        {
            Assert.ThrowsAsync<InvalidDataException>(async () => await WebMediaResolver.RunPlaybackAsync(work, () =>
            {
                Assert.That(Directory.Exists(work), Is.True);
                Assert.That(Environment.GetEnvironmentVariable("TEMP"), Is.EqualTo(work));
                Assert.That(Environment.GetEnvironmentVariable("TMP"), Is.EqualTo(work));
                throw new InvalidDataException("Playback failed.");
            }));
            Assert.That(Environment.GetEnvironmentVariable("TEMP"), Is.EqualTo(temp));
            Assert.That(Environment.GetEnvironmentVariable("TMP"), Is.EqualTo(tmp));
        }
        finally
        {
            if (Directory.Exists(work))
                Directory.Delete(work);
        }
    }
}
