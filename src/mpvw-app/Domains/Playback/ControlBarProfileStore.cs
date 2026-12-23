using System;
using System.Text.Json;
using mpv_winui.Domains.SettingsModel;

namespace mpv_winui.Domains.Playback;

internal static class ControlBarProfileStore
{
    internal static BarProfiles Load(bool forEdit = false)
    {
        var s = AppContext.AppSetting;
        var legacy = new BarProfile(ControlBarLayoutGrammar.Normalize(s.ControlBarLayout),
            new(s.ControlBarCustomOrderClassic, s.ControlBarHiddenIconsClassic, s.ControlBarZonesClassic),
            new(s.ControlBarCustomOrderModernX, s.ControlBarHiddenIconsModernX, s.ControlBarZonesModernX),
            new());
        try
        {
            return BarProfiles.Read(legacy, s.ControlBarProfiles);
        }
        catch (JsonException ex) when (!forEdit)
        {
            AppContext.AppLogger.Error(ex, "Cannot read control bar preferences, using the existing video layout");
            return new(legacy, legacy, null);
        }
    }

    internal static void Commit(BarProfiles original, BarProfiles edited)
    {
        if (original == edited) return;
        if (original != Load(forEdit: true))
            throw new InvalidOperationException("Control bar settings changed while editing");

        var json = edited.Serialize();
        if (json.Length > 3900 || BarProfiles.Read(edited.Video, json) != edited)
            throw new InvalidOperationException("Cannot store control bar settings");

        // Keep the existing seven keys interoperable with old builds. Do not
        // rewrite aliases, formatting, or a layout the user did not edit.
        var s = AppContext.AppSetting;
        var before = original.Video;
        var after = edited.Video;
        s.ControlBarProfiles = json;
        if (before.Layout != after.Layout) s.ControlBarLayout = after.Layout;
        if (before.Classic.Order != after.Classic.Order) s.ControlBarCustomOrderClassic = after.Classic.Order;
        if (before.Classic.Hidden != after.Classic.Hidden) s.ControlBarHiddenIconsClassic = after.Classic.Hidden;
        if (before.Classic.Zones != after.Classic.Zones) s.ControlBarZonesClassic = after.Classic.Zones;
        if (before.Modern.Order != after.Modern.Order) s.ControlBarCustomOrderModernX = after.Modern.Order;
        if (before.Modern.Hidden != after.Modern.Hidden) s.ControlBarHiddenIconsModernX = after.Modern.Hidden;
        if (before.Modern.Zones != after.Modern.Zones) s.ControlBarZonesModernX = after.Modern.Zones;
        s.Flush();
        AppContext.NotifySettingChanged(nameof(AppSettings.ControlBarLayout), after.Layout);
    }
}
