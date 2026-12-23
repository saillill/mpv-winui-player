using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace mpv_conf_test;

/// <summary>
/// The "is there a real video frame?" gate that runs before a host is started.
///
/// <para>The log that motivated this fixture had an idle 960x540 surface, no
/// start-file/file-loaded event, and three `screenshot-raw` failures. These
/// tests pin the distinctions that keep that state from looking playable: a
/// path/stream, a current video frame, a selected real video track, and no
/// audio cover. Pause is deliberately not part of the input; a paused frame is
/// still a frame.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5MediaGateTests
{
    private static Dlss5MediaFacts Facts(
        string? path = "C:/media/video.mkv",
        string? videoParams = "w=1920,h=1080",
        bool? albumArt = null,
        bool? image = null,
        params Dlss5MediaTrack[] tracks) => new(
            path,
            videoParams,
            albumArt,
            image,
            tracks.Length == 0
                ? new List<Dlss5MediaTrack> { new(true, "h264", 1920, 1080, 24) }
                : tracks);

    [Test]
    public void AnEmptyPathIsRejectedEvenWhenAStaleSizeIsPresent()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(path: "", videoParams: "w=960,h=540"));

        Assert.Multiple(() =>
        {
            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.NoFile),
                "idle leftovers must not pass just because a width/height is readable");
        });
    }

    [Test]
    public void AFileWithoutACurrentFrameIsRejected()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(videoParams: ""));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.NoVideoFrame));
    }

    [Test]
    public void TheNarrowFrameCheckRejectsAStaleSizeWithoutAPath()
    {
        Assert.That(Dlss5MediaGate.HasCurrentFrame(null, "w=960,h=540"), Is.False);
        Assert.That(Dlss5MediaGate.HasCurrentFrame("", "w=960,h=540"), Is.False);
    }

    [Test]
    public void TheNarrowFrameCheckRequiresBothPathAndCurrentParams()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Dlss5MediaGate.HasCurrentFrame("C:/media/video.mkv", null), Is.False);
            Assert.That(Dlss5MediaGate.HasCurrentFrame("C:/media/video.mkv", "w=1920,h=1080"), Is.True);
            Assert.That(Dlss5MediaGate.HasCurrentFrame("https://example.invalid/live", "w=1280,h=720"), Is.True);
        });
    }

    [Test]
    public void AnAudioOnlyFileWithNoVideoTrackIsRejected()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            path: "C:/music/song.flac",
            tracks: new Dlss5MediaTrack(false, "flac", 0, 0, 0)));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.NoVideoTrack));
    }

    [Test]
    public void AnAudioCoverIsRejectedByTheAlbumArtFlag()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            path: "C:/music/song.flac",
            albumArt: true,
            tracks: new Dlss5MediaTrack(true, "mjpeg", 600, 600, 0)));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.AudioCover));
    }

    [Test]
    public void AnAudioCoverIsRejectedByTheImageFlag()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            path: "C:/music/song.flac",
            image: true,
            tracks: new Dlss5MediaTrack(true, "png", 600, 600, 0)));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.AudioCover));
    }

    [Test]
    public void AnAudioCoverIsRejectedByAnImageCodecWhenTheFlagsAreUnreadable()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            path: "C:/music/song.flac",
            tracks: new Dlss5MediaTrack(true, "mjpeg", 600, 600, 0)));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.AudioCover));
    }

    [Test]
    public void APausedVideoWithACurrentFrameIsAllowed()
    {
        // Pause is not an input: the frame is still there and the user may
        // enable the enhancement while paused.
        var decision = Dlss5MediaGate.Evaluate(Facts(
            tracks: new Dlss5MediaTrack(true, "hevc", 1920, 1080, 0)));

        Assert.That(decision.IsReady, Is.True);
    }

    [Test]
    public void ANetworkStreamWithASelectedVideoTrackIsAllowed()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            path: "https://example.invalid/live/stream.m3u8",
            tracks: new Dlss5MediaTrack(true, "h264", 1280, 720, 30)));

        Assert.That(decision.IsReady, Is.True);
    }

    [Test]
    public void ASelectedRealVideoTrackIsAllowed()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts());

        Assert.That(decision.IsReady, Is.True);
    }

    [Test]
    public void ASelectedTrackIsRequired()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            tracks: new Dlss5MediaTrack(false, "h264", 1920, 1080, 24)));

        Assert.That(decision.Block, Is.EqualTo(Dlss5MediaBlock.NoVideoTrack));
    }

    [Test]
    public void OneRealSelectedTrackIsEnoughWhenAnotherImageTrackExists()
    {
        var decision = Dlss5MediaGate.Evaluate(Facts(
            tracks:
            [
                new Dlss5MediaTrack(true, "h264", 1920, 1080, 24),
                new Dlss5MediaTrack(false, "mjpeg", 600, 600, 0),
            ]));

        Assert.That(decision.IsReady, Is.True);
    }

    [Test]
    public void APlainCommandFailureIsStillNotMistakenForAnIdleGate()
    {
        // The gate refuses before a host starts when there is no media. It must
        // not reclassify a command error that arrives after a real start.
        Assert.That(Dlss5BridgeSupport.FailureFrom("error running command").Failure,
            Is.EqualTo(Dlss5FailureKind.Unknown),
            "the gate is a precondition; it must not swallow genuine host/frame failures");
    }
}
