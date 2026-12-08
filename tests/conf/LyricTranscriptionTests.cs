using mpv_winui.Domains.Library;
using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_conf_test;

public class LyricTranscriptionTests
{
    [Test]
    public void TranscriptionBecomesOrderedTimedLyrics()
    {
        using var json = JsonDocument.Parse("""
            {"transcription":[
                {"offsets":{"from":68801,"to":70000},"text":"chorus"},
                {"offsets":{"from":0,"to":180},"text":" [intro] opening"},
                {"offsets":{"from":1512,"to":1601},"text":"唱 歌"},
                {"offsets":{"from":1519,"to":1999},"text":"second\r\npart"},
                {"offsets":{"from":71500,"to":74000},"text":"beyond the file"},
                {"offsets":{"from":5700,"to":5750},"text":"[BLANK_AUDIO]"},
                {"offsets":{"from":5900,"to":5950},"text":"(Music)"}
            ]}
            """);
        var rows = LyricsParser.Parse(LyricTranscriptionService.ToLrc(json.RootElement, 71500));
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(3));
            Assert.That(rows[0].Time, Is.EqualTo(TimeSpan.Zero));
            Assert.That(rows[0].Text, Is.EqualTo("[intro] opening"));
            Assert.That(rows[1].Time, Is.EqualTo(TimeSpan.FromMilliseconds(1510)));
            Assert.That(rows[1].Text, Is.EqualTo("唱 歌 second  part"));
            Assert.That(rows[2].Time, Is.EqualTo(TimeSpan.FromMilliseconds(68800)));
        });
    }

    [Test]
    public void CaptionsAndMalformedSegmentsDoNotBecomeLyrics()
    {
        using var json = JsonDocument.Parse("""
            {"transcription":[
                {"offsets":{"from":0,"to":1000},"text":"♪ ♪"},
                {"offsets":{"from":10,"to":20},"text":"   "},
                {"offsets":{"from":100,"to":99},"text":"negative span"},
                {"offsets":{"from":-5,"to":10},"text":"negative start"},
                {"offsets":{"from":"20","to":100},"text":"not an offset"},
                {"offsets":{"from":0,"to":1000},"text":null},
                {"offsets":{},"text":"missing offset"}
            ]}
            """);
        Assert.That(LyricTranscriptionService.ToLrc(json.RootElement, 1500), Is.Null);
    }

    [Test]
    public void MissingTranscriptionIsRuntimeFailure()
    {
        using var json = JsonDocument.Parse("""{"result":{"language":"en"}}""");
        Assert.Throws<InvalidDataException>(() => LyricTranscriptionService.ToLrc(json.RootElement, 1000));
    }

    [TestCase("whisper_print_progress_callback: progress =  35%", 35)]
    [TestCase("whisper_print_progress_callback: progress = 100%", 100)]
    [TestCase("whisper_print_progress_callback: progress = -5%", null)]
    [TestCase("whisper_print_progress_callback: progress = 270%", null)]
    [TestCase("similarly formatted noise: progress = 35%", null)]
    public void ReadsOnlyValidProgress(string line, int? expected) =>
        Assert.That(LyricTranscriptionService.ParseProgress(line), Is.EqualTo(expected));

    [TestCase(@"https://example.com/track.mp3")]
    [TestCase(@"\\host\music\track.mp3")]
    [TestCase(@"relative.mp3")]
    [TestCase(@"C:\fake.wav:alt.wav")]
    public void DoesNotOpenRemoteOrAmbiguousPaths(string path) =>
        Assert.That(LyricTranscriptionService.LocalAudioFormat(path), Is.Null);

    [Test]
    public void CancellationPreventsStartingEitherChild()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () =>
        {
            await LyricTranscriptionService.TranscribeAsync("ffmpeg", "whisper", "model", "audio", "auto", null, cancel.Token);
        });
    }
}
