using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using mpv_winui.Domains.Menu.Scene;

namespace mpv_winui.Domains.Menu.MpvMenu;

/// <summary>
/// App-owned rules for the menu mpv scripts publish through <c>menu-data</c>.
///
/// <para>The script titles are English and carry their own accelerator marks.
/// A11 replaces only captions that are stable built-in operations, by clean
/// caption first (the command alone cannot tell Play from Pause: both are
/// <c>cycle pause</c>). Unknown and user/extensions keep their caption and
/// command verbatim. English UI keeps the cleaned script caption.</para>
///
/// <para>Duplicates are a separate question: an app scene entry already covers
/// a command when its action is in that scene's plan (so hiding the app entry
/// brings the mpv item back). This class owns the action-to-command table;
/// captions never decide what is a duplicate.</para>
/// </summary>
public static class MpvMenuLocalizer
{
    private static readonly Regex s_spaces = new(@"\s+", RegexOptions.Compiled);

    // Built-in mpv menu captions (accelerators removed). zh-CN / zh-TW use
    // these; other UI languages fall back to English. Values/symbols and
    // technical names (profiles, devices, track names, percentages) are
    // deliberately absent so they pass through untouched.
    private static readonly Dictionary<string, string> s_zh = new(StringComparer.Ordinal)
    {
        ["Open"] = "打开",
        ["Playlist"] = "播放列表",
        ["Tracks"] = "轨道",
        ["Playback"] = "播放",
        ["Chapters"] = "章节",
        ["Editions/Titles"] = "版本/标题",
        ["Video"] = "视频",
        ["Audio"] = "音频",
        ["Subtitle"] = "字幕",
        ["Subtitles"] = "字幕",
        ["Window"] = "窗口",
        ["View"] = "视图",
        ["Profiles"] = "配置预设",
        ["Tools"] = "工具",
        ["Track"] = "轨道",
        ["Zoom"] = "缩放",
        ["Aspect ratio"] = "宽高比",
        ["Display duration"] = "图片显示时长",
        ["Speed"] = "速度",
        ["Devices"] = "输出设备",
        ["Channels"] = "声道",
        ["Secondary subtitle"] = "次字幕",
        ["Window scale"] = "窗口大小",
        ["OSC layout"] = "OSC 布局",

        ["Play"] = "播放",
        ["Pause"] = "暂停",
        ["Stop"] = "停止",
        ["Clipboard"] = "剪贴板",
        ["History"] = "历史记录",
        ["Watch later"] = "稍后观看",
        ["Fullscreen"] = "全屏",
        ["Border"] = "边框",
        ["Title bar"] = "标题栏",
        ["Always on top"] = "始终置顶",
        ["Screenshot window"] = "截取窗口",
        ["Playback statistics"] = "播放统计",
        ["File information"] = "文件信息",
        ["Key bindings"] = "快捷键",
        ["Time OSD"] = "时间 OSD",
        ["Cycle OSC visibility"] = "切换 OSC 可见性",
        ["Hardware decoding"] = "硬件解码",
        ["Properties"] = "属性",
        ["Console"] = "控制台",
        ["Edit config file"] = "编辑配置文件",
        ["Edit key bindings"] = "编辑快捷键",
        ["Online documentation"] = "在线文档",
        ["Support"] = "支持",
        ["Quit"] = "退出",
        ["Quit and save position"] = "退出并保存进度",
        ["Reload"] = "重新加载",
        ["Next file"] = "下一个文件",
        ["Previous file"] = "上一个文件",
        ["Next sub-playlist"] = "下一个子播放列表",
        ["Previous sub-playlist"] = "上一个子播放列表",
        ["Shuffle"] = "随机播放",
        ["Unshuffle"] = "取消随机播放",
        ["Set/clear A-B loop points"] = "设置/清除 A-B 循环点",
        ["Loop file"] = "循环当前文件",
        ["Loop playlist"] = "循环播放列表",
        ["Seek 10 seconds forward"] = "快进 10 秒",
        ["Seek 10 seconds backward"] = "后退 10 秒",
        ["Seek 10 minutes forward"] = "快进 10 分钟",
        ["Seek 10 minutes backward"] = "后退 10 分钟",
        ["Screenshot"] = "截图",
        ["Screenshot without subtitles"] = "无字幕截图",
        ["Fill"] = "填充",
        ["Stretch"] = "拉伸",
        ["Unscaled"] = "原始大小",
        ["Center"] = "居中",
        ["Rotate clockwise"] = "顺时针旋转",
        ["Rotate counterclockwise"] = "逆时针旋转",
        ["Deband"] = "去色带",
        ["Deinterlace"] = "反交错",
        ["Copy path"] = "复制文件路径",
        ["Copy subtitle"] = "复制字幕文本",
        ["Copy title"] = "复制标题",
        ["Increase volume"] = "增大音量",
        ["Decrease volume"] = "减小音量",
        ["Mute"] = "静音",
        ["Increase delay"] = "增加延迟",
        ["Decrease delay"] = "减少延迟",
        ["Scale up"] = "放大字幕",
        ["Scale down"] = "缩小字幕",
        ["Visible"] = "显示",
        ["Lines"] = "字幕行",
        ["Auto"] = "自动",
        ["Stereo"] = "立体声",
        ["Mono"] = "单声道",
        ["Infinite"] = "无限",
        ["1 second"] = "1 秒",
        ["2 seconds"] = "2 秒",
        ["5 seconds"] = "5 秒",
        ["10 seconds"] = "10 秒",
        ["Default"] = "默认",
        ["auto (Autoselect device)"] = "自动（自动选择设备）",
        ["Bottom bar"] = "底栏",
        ["Top bar"] = "顶栏",
        ["Floating"] = "浮动",
        ["Box"] = "方框",
        ["Slimbox"] = "精简方框",
        ["Slim bottom bar"] = "精简底栏",
        ["Slim top bar"] = "精简顶栏",
        ["Next chapter"] = "下一章节",
        ["Previous chapter"] = "上一章节",
        ["Next frame"] = "下一帧",
        ["Previous frame"] = "上一帧",
        ["Toggle loop"] = "切换循环",
        ["Toggle hardware decoding"] = "切换硬件解码",
        ["Auto device"] = "自动选择设备",
        ["Output device"] = "输出设备",
        ["Copy MediaInfo"] = "复制媒体信息",
        ["Show properties"] = "显示属性",
    };

    /// <summary>Removes mpv accelerator marks; <c>&amp;&amp;</c> is a literal ampersand.</summary>
    public static string CleanTitle(string? title)
    {
        if (string.IsNullOrEmpty(title)) return string.Empty;
        var sb = new StringBuilder(title.Length);
        for (var i = 0; i < title.Length; i++)
        {
            var c = title[i];
            if (c != '&') { sb.Append(c); continue; }
            if (i + 1 < title.Length && title[i + 1] == '&') { sb.Append('&'); i++; }
        }
        return sb.ToString();
    }

    /// <summary>The caption App renders for a script menu item. Unknown titles pass through clean.</summary>
    public static string LocalizeTitle(string? title, string? uiLanguage)
    {
        var clean = CleanTitle(title);
        if ((uiLanguage?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false)
            && s_zh.TryGetValue(clean, out var translated))
        {
            return translated;
        }
        return clean;
    }

    /// <summary>Canonical form used only to compare commands for duplicate detection.</summary>
    public static string NormalizeCommand(string? command) =>
        string.IsNullOrWhiteSpace(command) ? string.Empty : s_spaces.Replace(command.Trim(), " ");

    /// <summary>
    /// Stable command(s) already provided by an app scene action. A trailing
    /// <c>*</c> is a prefix rule for commands that embed user text after a
    /// fixed leading command (open-clipboard).
    /// </summary>
    public static IReadOnlyList<string> CommandsForAction(string? actionId) => actionId switch
    {
        "open-watch-history" => ["script-binding select/select-watch-history"],
        "open-watch-later" => ["script-binding select/select-watch-later"],
        "open-clipboard" => ["update-clipboard*"],
        "quit" => ["quit"],
        "screenshot" => ["screenshot"],
        "screenshot-no-sub" => ["screenshot video"],
        _ => Array.Empty<string>(),
    };

    /// <summary>Collects the commands covered by actions present in a planned scene.</summary>
    public static HashSet<string> CollectOwnedCommands(IEnumerable<SceneMenuNode> nodes)
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);
        AddOwned(nodes, owned);
        return owned;
    }

    private static void AddOwned(IEnumerable<SceneMenuNode> nodes, HashSet<string> owned)
    {
        foreach (var node in nodes)
        {
            foreach (var signature in CommandsForAction(node.Action))
            {
                owned.Add(signature);
            }
            if (node.Children.Count > 0) AddOwned(node.Children, owned);
        }
    }

    /// <summary>True when the dynamic item is already represented by an app entry in this scene.</summary>
    public static bool IsOwnedDuplicate(string? command, IReadOnlySet<string>? owned)
    {
        if (owned is null || owned.Count == 0) return false;
        var normalized = NormalizeCommand(command);
        if (normalized.Length == 0) return false;
        foreach (var signature in owned)
        {
            if (signature.EndsWith("*", StringComparison.Ordinal))
            {
                if (normalized.StartsWith(signature[..^1], StringComparison.Ordinal)) return true;
            }
            else if (string.Equals(normalized, signature, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}