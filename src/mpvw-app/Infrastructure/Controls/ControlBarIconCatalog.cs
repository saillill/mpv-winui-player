using mpv_winui.Domains.Playback;
using Microsoft.UI.Xaml;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace mpv_winui.Infrastructure.Controls;

/// <summary>
/// Canonical control-bar icon catalog for the drag canvas. Glyphs and zone
/// partitions mirror the real control bar (PlayerControl.xaml +
/// ApplyControlBarOrder): every button uses a glyph from the Windows
/// symbol font, matching the real bar. 原版 (classic) splits the bar
/// into a left transport zone and a right cluster; 居中 (modernx) forces
/// three zones — left cluster, centered transport, right cluster.
/// </summary>
public static class ControlBarIconCatalog
{
    /// <summary>Fixed transport buttons, in 原版 (classic) order.</summary>
    public static (string Id, string Label, string Glyph)[] FixedButtons { get; } =
    [
        ("play", "Play/Pause", "\uF5B0"),
        ("previous", "Previous", "\uE892"),
        ("next", "Next", "\uE893"),
        ("skip-back", "Skip Backward", "\uED3C"),
        ("skip-forward", "Skip Forward", "\uEB9D"),
    ];

    /// <summary>Reorderable/hideable buttons (the canvas's movable set).</summary>
    public static (string Id, string Label, string Glyph)[] MovableButtons { get; } =
    [
        ("volume", "Volume", "\uE995"),
        ("tracks", "Tracks", "\uED1F"),
        ("random", "Playback mode", ControlBarIcons.Shuffle),
        ("panel", "Control panel", "\uE713"),
        ("aspect", "Aspect ratio", "\uE799"),
        ("pip", "Picture-in-picture", ControlBarIcons.PictureInPicture),
        ("audio-mini", "Audio mini player", "\uE8D6"),
        ("music-queue", "Play queue", "\uE8FD"),
        ("music-lyrics", "Lyrics", "\uED1F"),
        ("fullwindow", "Full window", ControlBarIcons.FullWindow),
        ("fullscreen", "Full screen", "\uE740"),
    ];

    internal static int DefaultZone(string layout, string id)
    {
        if (id is "music-queue" or "music-lyrics") return 2;
        if (id == "audio-mini") id = "pip";
        return layout == "modernx" ? ModernXRight.Contains(id) ? 2 : 0
            : ClassicLeft.Contains(id) ? 0 : 2;
    }

    /// <summary>居中 left zone: volume, tracks, random, speed (reorderable), then the fixed tail.</summary>
    public static string[] ModernXLeft { get; } =
        ["volume", "tracks", "random", "panel"];

    /// <summary>居中 right zone: aspect, pip, fullwindow, fullscreen.</summary>
    public static string[] ModernXRight { get; } =
        ["aspect", "pip", "fullwindow", "fullscreen"];

    /// <summary>原版 left zone (after the transport cluster): repeat, random.</summary>
    public static string[] ClassicLeft { get; } =
        ["panel", "random"];

    /// <summary>原版 right zone: volume, speed, tracks, aspect, pip, fullwindow, fullscreen, then the fixed tail.</summary>
    public static string[] ClassicRight { get; } =
        ["volume", "tracks", "aspect", "pip", "fullwindow", "fullscreen"];

    /// <summary>Fixed tail appended after a layout's movable partition (equalizer, delay).</summary>
    public static string[] FixedTail { get; } =
        [];

    /// <summary>Looks an id up in the movable then the fixed catalog.</summary>
    public static (string Id, string Label, string Glyph) Find(string id)
    {
        foreach (var item in MovableButtons)
        {
            if (item.Id == id)
            {
                return (item.Id, Label(item.Id), item.Glyph);
            }
        }
        foreach (var item in FixedButtons)
        {
            if (item.Id == id)
            {
                return (item.Id, Label(item.Id), item.Glyph);
            }
        }
        return (id, Label(id), "\uE713");
    }

    /// <summary>Localized label for a control-bar id, falling back to the catalog label.</summary>
    public static string Label(string id)
    {
        var lang = mpv_winui.AppContext.AppLang;
        return id switch
        {
            "play" => lang.Play,
            "previous" => lang.MorePreviousTrack,
            "next" => lang.MoreNextTrack,
            "skip-back" => lang.MoreSkipBackward,
            "skip-forward" => lang.MoreSkipForward,
            "volume" => lang.ControlBarIconVolume,
            "tracks" => lang.ControlBarIconTracks,
            "random" => lang.ControlBarIconPlaybackMode,
            "panel" => lang.ControlBarIconPanel,
            "aspect" => lang.ControlBarIconAspect,
            "pip" => lang.ControlBarIconPiP,
            "audio-mini" => lang.AudioMiniPlayer,
            "music-queue" => lang.ShellNavQueue,
            "music-lyrics" => lang.PanelLyrics,
            "fullwindow" => lang.ControlBarIconFullWindow,
            "fullscreen" => lang.ControlBarIconFullScreen,
            _ => id,
        };
    }

    /// <summary>Applies the transport symbol font to a control-bar FontIcon.</summary>
    public static FontIcon ApplyGlyphFont(FontIcon icon, string id)
    {
        icon.FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"];
        if (id == "fullwindow")
        {
            icon.FontSize *= (double)Application.Current.Resources["MpvWindowIconSize"]
                / (double)Application.Current.Resources["MpvTransportIconSize"];
        }
        return icon;
    }
}
