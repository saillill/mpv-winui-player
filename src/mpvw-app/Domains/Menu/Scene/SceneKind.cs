using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// The four surfaces whose right-click menu is configurable, one config each.
///
/// <para>These are the surfaces the request names — the playback picture, the
/// library objects (cards), the music page and the queue — and they are
/// deliberately *not* "every menu in the app". Each one already had a
/// hand-written menu with its own handlers; the scene is the identity that
/// makes their contents configurable without inventing a fifth menu system next
/// to the menu bar and the mpv menu.</para>
///
/// <para>The wire name (used in <c>menus.scenes.json</c>) is
/// <see cref="SceneKindNames.ToWire"/>: renaming the enum member must not
/// silently orphan a user's saved scene, so the two are kept apart and the
/// mapping is asserted by a test.</para>
/// </summary>
public enum SceneKind
{
    PlayerView,
    LibraryCard,
    MusicPage,
    Queue,
}

/// <summary>Enum ↔ JSON key mapping for <see cref="SceneKind"/>.</summary>
public static class SceneKindNames
{
    public const string PlayerView = "playerView";
    public const string LibraryCard = "libraryCard";
    public const string MusicPage = "musicPage";
    public const string Queue = "queue";

    public static string ToWire(SceneKind scene) => scene switch
    {
        SceneKind.PlayerView => PlayerView,
        SceneKind.LibraryCard => LibraryCard,
        SceneKind.MusicPage => MusicPage,
        SceneKind.Queue => Queue,
        _ => throw new ArgumentOutOfRangeException(nameof(scene), scene, "Unknown scene."),
    };

    public static bool TryParse(string? wire, out SceneKind scene)
    {
        switch (wire)
        {
            case PlayerView: scene = SceneKind.PlayerView; return true;
            case LibraryCard: scene = SceneKind.LibraryCard; return true;
            case MusicPage: scene = SceneKind.MusicPage; return true;
            case Queue: scene = SceneKind.Queue; return true;
            default: scene = default; return false;
        }
    }

    /// <summary>
    /// Every scene, in the order the editor lists them.
    ///
    /// <para>A concrete array behind an <see cref="IReadOnlyList{T}"/> rather than
    /// a collection expression on the interface: the WinRT type-info generator
    /// cannot give a collection expression targeting a non-mutable interface a
    /// concrete type, and says so (CsWinRT1032) for trimming/AOT reasons.</para>
    /// </summary>
    public static IReadOnlyList<SceneKind> All => _all;

    private static readonly SceneKind[] _all =
        [SceneKind.PlayerView, SceneKind.LibraryCard, SceneKind.MusicPage, SceneKind.Queue];
}
