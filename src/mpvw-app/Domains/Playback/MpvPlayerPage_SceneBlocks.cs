using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winrt;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The live half of the scene menus. Static labels, order and commands come
/// from <c>menus.scenes.json</c>; track lists, chapters, checked states and the
/// current named-playlist targets are read when the flyout opens because they
/// describe the file or queue in front of the user at that moment.
/// </summary>
public sealed partial class MpvPlayerPage
{
    private static readonly double[] ScenePlaybackSpeeds =
        [0.1, 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0];

    private static readonly int[] SceneVideoRotations = [0, 90, 180, 270];

    private enum SceneTrackKind
    {
        Video,
        Audio,
        Subtitle,
    }

    private void FillSceneStateBlock(SceneKind scene, IList<MenuFlyoutItemBase> target, string? block)
    {
        // These blocks describe the video stage. Audio-only playback has no
        // video panel to configure, and an idle player has no tracks to show;
        // returning nothing lets the parent submenu disappear cleanly.
        if ((block == SceneDynamicBlocks.PlayerVideoTracks
             || block == SceneDynamicBlocks.PlayerAspect
             || block == SceneDynamicBlocks.PlayerRotate)
            && (PlayerControl.IsAudioOnly || ActiveMediaPath is null))
        {
            return;
        }

        switch (block)
        {
            case SceneDynamicBlocks.PlayerSpeed:
                AddScenePlaybackSpeeds(target);
                break;
            case SceneDynamicBlocks.PlayerChapters:
                AddSceneChapters(target);
                break;
            case SceneDynamicBlocks.PlayerRepeatMode:
                AddSceneRepeatModes(target);
                break;
            case SceneDynamicBlocks.PlayerAbLoop:
                AddSceneAbLoop(target);
                break;
            case SceneDynamicBlocks.PlayerVideoTracks:
                AddSceneTracks(target, SceneTrackKind.Video);
                break;
            case SceneDynamicBlocks.PlayerAudioTracks:
                AddSceneTracks(target, SceneTrackKind.Audio);
                break;
            case SceneDynamicBlocks.PlayerSubtitleTracks:
                AddSceneTracks(target, SceneTrackKind.Subtitle);
                break;
            case SceneDynamicBlocks.PlayerAspect:
                AddSceneAspectOptions(target);
                break;
            case SceneDynamicBlocks.PlayerRotate:
                AddSceneRotationOptions(target);
                break;
            case SceneDynamicBlocks.PlaylistDestinations:
                AddScenePlaylistDestinations(scene, target);
                break;
        }
    }

    private string? ActiveMediaPath
    {
        get
        {
            try
            {
                var path = _mediaPlayer?.GetCurrentPath();
                return string.IsNullOrWhiteSpace(path) ? null : path;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "scene menu could not read the current media path");
                return null;
            }
        }
    }

    private ToggleMenuFlyoutItem SceneToggle(string text, bool isChecked, Action invoke)
    {
        var item = new ToggleMenuFlyoutItem
        {
            Text = text,
            IsChecked = isChecked,
        };
        AutomationProperties.SetName(item, text);
        item.Click += (_, _) =>
        {
            try
            {
                invoke();
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        };
        return item;
    }

    private static MenuFlyoutItem SceneUnavailableItem()
    {
        var text = AppContext.AppLang.SceneMenuUnavailable;
        var item = new MenuFlyoutItem
        {
            Text = text,
            IsEnabled = false,
        };
        AutomationProperties.SetName(item, text);
        AutomationProperties.SetHelpText(item, text);
        ToolTipService.SetToolTip(item, text);
        return item;
    }

    private void AddScenePlaybackSpeeds(IList<MenuFlyoutItemBase> target)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        try
        {
            var current = player.PlaybackSpeed();
            foreach (var speed in ScenePlaybackSpeeds)
            {
                var value = speed;
                target.Add(SceneToggle(
                    value.ToString("0.##", CultureInfo.InvariantCulture) + "x",
                    Math.Abs(current - value) < 0.001,
                    () => player.PlaybackSpeed(value)));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read playback speed");
            target.Add(SceneUnavailableItem());
        }
    }

    private void AddSceneChapters(IList<MenuFlyoutItemBase> target)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        try
        {
            var chapters = player.GetChapters();
            if (chapters is null || chapters.Count == 0)
            {
                return;
            }

            var current = player.CurrentChapter();
            foreach (var chapter in chapters)
            {
                var time = Math.Max(0, chapter.Time);
                var title = string.IsNullOrWhiteSpace(chapter.Title)
                    ? string.Format(AppContext.AppLang.BluRayChapterFallback, chapter.Id + 1)
                    : chapter.Title.Trim();
                var caption = $"{title}  {SceneTimeText(time)}";
                target.Add(SceneToggle(caption, chapter.Id == current, () => player.Position(time)));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read chapters");
            target.Add(SceneUnavailableItem());
        }
    }

    private void AddSceneRepeatModes(IList<MenuFlyoutItemBase> target)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        try
        {
            var current = player.GetRepeatState();
            var lang = AppContext.AppLang;
            target.Add(SceneToggle(lang.OsdLoopOff, current == RepeatState.None,
                () => player.SetRepeatState(RepeatState.None)));
            target.Add(SceneToggle(lang.OsdLoopPlaylist, current == RepeatState.All,
                () => player.SetRepeatState(RepeatState.All)));
            target.Add(SceneToggle(lang.OsdLoopFile, current == RepeatState.One,
                () => player.SetRepeatState(RepeatState.One)));
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read repeat mode");
            target.Add(SceneUnavailableItem());
        }
    }

    private void AddSceneAbLoop(IList<MenuFlyoutItemBase> target)
    {
        var state = ReadSceneAbLoopState();
        if (state == AbLoopNextAction.Unknown && _mediaPlayer is null)
        {
            return;
        }

        var lang = AppContext.AppLang;
        var caption = AbLoopActionState.SelectLabel(
            state,
            AppContext.AppSetting.CurrentLanguage,
            lang.ControlBarIconAbLoop,
            lang.ControlBarAbLoopSetStart,
            lang.ControlBarAbLoopSetEnd,
            lang.ControlBarAbLoopClear);
        var item = new MenuFlyoutItem
        {
            Text = caption,
            IsEnabled = state != AbLoopNextAction.Unknown,
        };
        AutomationProperties.SetName(item, caption);
        if (state == AbLoopNextAction.Unknown)
        {
            var reason = ActiveMediaPath is null
                ? AppContext.AppLang.SceneMenuNoActiveMedia
                : AppContext.AppLang.SceneMenuUnavailable;
            ToolTipService.SetToolTip(item, reason);
            AutomationProperties.SetHelpText(item, reason);
        }
        item.Click += (_, _) =>
        {
            try
            {
                ToggleSceneAbLoop();
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        };
        target.Add(item);
    }

    private AbLoopNextAction ReadSceneAbLoopState()
    {
        if (_mediaPlayer is not { } player)
        {
            return AbLoopNextAction.Unknown;
        }

        try
        {
            if (!player.TryGetPropertyString(AbLoopActionState.PropertyA, out _)
                || !player.TryGetPropertyString(AbLoopActionState.PropertyB, out _))
            {
                return AbLoopNextAction.Unknown;
            }

            return AbLoopActionState.Classify(player.AbLoopA(), player.AbLoopB());
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read A-B loop state");
            return AbLoopNextAction.Unknown;
        }
    }

    private void ToggleSceneAbLoop()
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        switch (ReadSceneAbLoopState())
        {
            case AbLoopNextAction.SetStart:
                player.Command(["set", AbLoopActionState.PropertyA,
                    player.Position().ToString(CultureInfo.InvariantCulture)]);
                break;
            case AbLoopNextAction.SetEnd:
                player.Command(["set", AbLoopActionState.PropertyB,
                    player.Position().ToString(CultureInfo.InvariantCulture)]);
                break;
            case AbLoopNextAction.Clear:
                player.Command(["set", AbLoopActionState.PropertyA, AbLoopActionState.ClearValue]);
                player.Command(["set", AbLoopActionState.PropertyB, AbLoopActionState.ClearValue]);
                break;
        }
    }

    private void AddSceneTracks(IList<MenuFlyoutItemBase> target, SceneTrackKind kind)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        try
        {
            if (kind == SceneTrackKind.Video)
            {
                var tracks = player.GetVideoTracks();
                if (tracks is null || tracks.Count == 0)
                {
                    return;
                }

                foreach (var track in tracks)
                {
                    var trackId = track.Id;
                    target.Add(SceneToggle(SceneTrackCaption(track), track.Selected,
                        () => player.CurrentVideoTrack(trackId)));
                }
                return;
            }

            if (kind == SceneTrackKind.Audio)
            {
                var tracks = player.GetAudioTracks();
                if (tracks is null || tracks.Count == 0)
                {
                    return;
                }

                foreach (var track in tracks)
                {
                    var trackId = track.Id;
                    target.Add(SceneToggle(SceneTrackCaption(track), track.Selected,
                        () => player.CurrentAudioTrack(trackId)));
                }
                return;
            }

            var subtitles = player.GetSubtitleTracks();
            if (subtitles is null || subtitles.Count == 0)
            {
                return;
            }

            target.Add(SceneToggle(AppContext.AppLang.Off, !subtitles.Any(track => track.Selected),
                () => player.CurrentSubtitleTrack(-1)));
            foreach (var track in subtitles)
            {
                var trackId = track.Id;
                target.Add(SceneToggle(SceneTrackCaption(track), track.Selected,
                    () => player.CurrentSubtitleTrack(trackId)));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read {0} tracks", kind);
            target.Add(SceneUnavailableItem());
        }
    }

    private static string SceneTrackCaption(MpvTrack track)
    {
        var fallback = string.Format(
            CultureInfo.CurrentCulture,
            AppContext.AppLang.SceneMenuTrackFallback,
            track.Index);
        var title = string.IsNullOrWhiteSpace(track.Title) ? fallback : track.Title.Trim();
        var lang = track.Lang?.Trim() ?? string.Empty;
        return lang.Length > 0 && !title.Contains(lang, StringComparison.OrdinalIgnoreCase)
            ? $"{title} · {lang}"
            : title;
    }

    private void AddSceneAspectOptions(IList<MenuFlyoutItemBase> target)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        string? readback = null;
        try
        {
            if (player.TryGetPropertyString(AspectRatioOverrideMenuState.PropertyName, out var raw))
            {
                readback = raw;
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read aspect ratio");
        }

        target.Add(SceneToggle(
            AppContext.AppLang.MoreZoomAuto,
            AspectRatioOverrideMenuState.IsChecked(readback, AspectRatioOverrideMenuState.AutoTag),
            () => player.SetAspectRatio(AspectRatioOverrideMenuState.AutoTag)));
        foreach (var (label, tag) in new[]
                 {
                     ("4:3", AspectRatioOverrideMenuState.Ratio43Tag),
                     ("16:9", AspectRatioOverrideMenuState.Ratio169Tag),
                     ("16:10", AspectRatioOverrideMenuState.Ratio1610Tag),
                 })
        {
            target.Add(SceneToggle(
                label,
                AspectRatioOverrideMenuState.IsChecked(readback, tag),
                () => player.SetAspectRatio(tag)));
        }
    }

    private void AddSceneRotationOptions(IList<MenuFlyoutItemBase> target)
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        var current = 0;
        try
        {
            if (player.TryGetPropertyString("video-rotate", out var raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                current = parsed;
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read video rotation");
        }

        foreach (var degrees in SceneVideoRotations)
        {
            var value = degrees;
            target.Add(SceneToggle(
                value.ToString(CultureInfo.InvariantCulture) + "°",
                ((current % 360) + 360) % 360 == value,
                () => player.RunCommandAsync(
                    "set video-rotate " + value.ToString(CultureInfo.InvariantCulture))
                    .FireAndForget(OnException)));
        }
    }

    private void AddScenePlaylistDestinations(SceneKind scene, IList<MenuFlyoutItemBase> target)
    {
        var path = scene switch
        {
            SceneKind.LibraryCard => _cardMenuEntry?.Path,
            SceneKind.MusicPage => _musicPath,
            SceneKind.Queue => _contextMenuItem.Path,
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IReadOnlyList<mpv_winui.Domains.Playlist.NamedPlaylist> playlists;
        try
        {
            playlists = _playlistStore.List();
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "scene menu could not read named playlists");
            target.Add(SceneUnavailableItem());
            return;
        }

        foreach (var playlist in playlists)
        {
            var name = playlist.Name;
            var item = new MenuFlyoutItem { Text = name };
            AutomationProperties.SetName(item, name);
            var selectedPath = path;
            item.Click += (_, _) =>
            {
                try
                {
                    _playlistStore.Append(name, [selectedPath]);
                }
                catch (Exception ex)
                {
                    OnException(ex);
                }
            };
            target.Add(item);
        }

        if (playlists.Count > 0)
        {
            target.Add(new MenuFlyoutSeparator());
        }

        var create = new MenuFlyoutItem { Text = AppContext.AppLang.PlaylistCreate };
        AutomationProperties.SetName(create, create.Text);
        var createPath = path;
        var createAnchor = _sceneMenuAnchor ?? ContentHost;
        var createMenu = _sceneMenuFlyout;
        create.Click += (_, _) =>
        {
            void OpenAfterMenu(object? sender, object args)
            {
                if (createMenu is not null)
                {
                    createMenu.Closed -= OpenAfterMenu;
                }
                ShowPlaylistForm(createAnchor, initialPaths: [createPath]);
            }

            if (createMenu is not null)
            {
                createMenu.Closed += OpenAfterMenu;
            }
            else
            {
                ShowPlaylistForm(createAnchor, initialPaths: [createPath]);
            }
        };
        target.Add(create);
    }

    private void OpenSceneMediaInfo(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (App.Window is MainWindow window)
        {
            window.OpenMediaInfoWindow(path);
        }
    }

    private void TogglePiPFromScene()
    {
        AppContext.AppSetting.WindowPiP = !AppContext.AppSetting.WindowPiP;
        AppContext.NotifySettingChanged(nameof(AppContext.AppSetting.WindowPiP), AppContext.AppSetting.WindowPiP);
        PlayerControl.UpdatePiPBar();
    }

    private void ShowMusicSettingsWindow()
    {
        if (App.Window is MainWindow window)
        {
            window.OpenSettingWindow(showMusicSettings: true);
        }
    }

    private void QueuePlayNext()
    {
        if (_mediaPlayer is not { } player)
        {
            return;
        }

        var queue = player.GetPlaylist();
        if (queue is null || queue.Count == 0)
        {
            return;
        }

        var selected = queue.FirstOrDefault(entry => entry.Id == _contextMenuItem.Id);
        var current = queue.FirstOrDefault(entry => entry.IsCurrent || entry.IsPlaying);
        if (selected is null || current is null)
        {
            return;
        }

        var from = selected.Index;
        var currentIndex = current.Index;
        if (from == currentIndex)
        {
            return;
        }

        var to = from < currentIndex ? currentIndex : currentIndex + 1;
        if (from == to)
        {
            return;
        }

        MovePlaylistItem(from, to);
    }

    private SceneItemState PlayerViewSceneState(SceneMenuNode node)
    {
        var hasMedia = ActiveMediaPath is not null;
        var audioOnly = PlayerControl.IsAudioOnly;
        var lang = AppContext.AppLang;

        switch (node.Action)
        {
            case "screenshot":
            case "screenshot-no-sub":
            case "load-subtitle":
            case "player-media-info":
                return hasMedia
                    ? SceneItemState.Shown
                    : SceneItemState.Disabled(lang.SceneMenuNoActiveMedia);

            case "picture-in-picture":
                return audioOnly ? SceneItemState.Hide
                    : hasMedia ? SceneItemState.Shown
                    : SceneItemState.Disabled(lang.SceneMenuNoActiveMedia);

            case "filters-panel":
            case "enhancements-panel":
                return hasMedia && !audioOnly
                    ? SceneItemState.Shown
                    : SceneItemState.Hide;

            default:
                return SceneItemState.Shown;
        }
    }

    private static string SceneTimeText(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}",
                (int)time.TotalHours, time.Minutes, time.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", time.Minutes, time.Seconds);
    }
}
