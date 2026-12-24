using System.Collections.Generic;
using System.Linq;
using mpv_winui.Domains.Menu.MpvMenu;
using mpv_winui.Domains.Menu.Scene;
using NUnit.Framework;

namespace mpv_conf_test;

[TestFixture]
public class MpvMenuLocalizerTests
{
    [Test]
    public void CleanTitle_StripsAcceleratorsAndKeepsEscapedAmpersand()
    {
        Assert.That(MpvMenuLocalizer.CleanTitle("Pla&y"), Is.EqualTo("Play"));
        Assert.That(MpvMenuLocalizer.CleanTitle("Seek &10 seconds forward"), Is.EqualTo("Seek 10 seconds forward"));
        Assert.That(MpvMenuLocalizer.CleanTitle("R&D && friends"), Is.EqualTo("RD & friends"));
        Assert.That(MpvMenuLocalizer.CleanTitle(null), Is.Empty);
    }

    [Test]
    public void LocalizeTitle_ChineseBuiltInUsesChineseCaption()
    {
        Assert.That(MpvMenuLocalizer.LocalizeTitle("P&layback", "zh-CN"), Is.EqualTo("播放"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("Seek &10 seconds forward", "zh-CN"), Is.EqualTo("快进 10 秒"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("Sl&im top bar", "zh-CN"), Is.EqualTo("精简顶栏"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("Screenshot &without subtitles", "zh-TW"), Is.EqualTo("无字幕截图"));
    }

    [Test]
    public void LocalizeTitle_PreservesUserNamesTracksAndExtensions()
    {
        Assert.That(MpvMenuLocalizer.LocalizeTitle("R0-Pattern.mkv", "zh-CN"), Is.EqualTo("R0-Pattern.mkv"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("Video: (h264 640x360 10 fps)", "zh-CN"), Is.EqualTo("Video: (h264 640x360 10 fps)"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("My &Own Script", "zh-CN"), Is.EqualTo("My Own Script"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("fast", "zh-CN"), Is.EqualTo("fast"));
        // lowercase profile name must not collide with the title-case OSC option
        Assert.That(MpvMenuLocalizer.LocalizeTitle("box", "zh-CN"), Is.EqualTo("box"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("B&ox", "zh-CN"), Is.EqualTo("方框"));
    }

    [Test]
    public void LocalizeTitle_EnglishAndOtherLanguagesFallBackToCleanEnglish()
    {
        Assert.That(MpvMenuLocalizer.LocalizeTitle("Seek &10 seconds forward", "en-US"), Is.EqualTo("Seek 10 seconds forward"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("&Always on top", null), Is.EqualTo("Always on top"));
        Assert.That(MpvMenuLocalizer.LocalizeTitle("&Always on top", "ja-JP"), Is.EqualTo("Always on top"));
    }

    [Test]
    public void NormalizeCommand_CollapsesWhitespaceAndKeepsArguments()
    {
        Assert.That(MpvMenuLocalizer.NormalizeCommand("  seek  10  "), Is.EqualTo("seek 10"));
        Assert.That(MpvMenuLocalizer.NormalizeCommand("set audio-device \"auto\""), Is.EqualTo("set audio-device \"auto\""));
        Assert.That(MpvMenuLocalizer.NormalizeCommand(null), Is.Empty);
    }

    [Test]
    public void IsOwnedDuplicate_MatchesOnlyAppCommandsPresentInPlan()
    {
        var nodes = new[]
        {
            new SceneMenuNode(SceneNodeKind.Command, "quit", "Quit", null, "quit", null, null, []),
            new SceneMenuNode(SceneNodeKind.Command, "open-clipboard", "From clipboard", null, "open-clipboard", null, null, []),
            new SceneMenuNode(SceneNodeKind.Submenu, "open", "Open", null, null, null, null, new[]
            {
                new SceneMenuNode(SceneNodeKind.Command, "open-watch-history", "History", null, "open-watch-history", null, null, []),
            }),
        };
        var owned = MpvMenuLocalizer.CollectOwnedCommands(nodes);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("quit", owned), Is.True);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("  quit  ", owned), Is.True);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("update-clipboard text; loadfile ${clipboard/text}; show-text '+ ${clipboard/text}'", owned), Is.True);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("script-binding select/select-watch-history", owned), Is.True);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("quit-watch-later", owned), Is.False);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("script-binding commands/open", owned), Is.False);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("screenshot", owned), Is.False);
        Assert.That(MpvMenuLocalizer.IsOwnedDuplicate("quit", new HashSet<string>()), Is.False);
    }
}