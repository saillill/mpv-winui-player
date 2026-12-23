using mpv_winui.Domains.Playback;
using mpv_winui.Platform.FileSystem;
using System;
using System.IO;
using System.Text.Json;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// What the DLSS 5 card remembers between launches.
///
/// <para>**Why a file of its own instead of AppSettings.** These are not mpv
/// options and must never reach mpv.conf: a runtime folder, a processing
/// strength and a preview cadence describe this app's own bridge. Putting them
/// in the settings table would also mean a generated schema row and a translation
/// for each, for values mpv can neither read nor validate.</para>
///
/// <para>**Why it is allowed to fail.** A corrupt or unreadable file falls back
/// to defaults and says so in the log. A card that refuses to render because a
/// preference file is bad is worse than a card with defaults.</para>
/// </summary>
internal sealed class Dlss5BridgeSettings
{
    /// <summary>The folder the user chose, or empty when none was chosen.</summary>
    public string RuntimeFolder { get; set; } = string.Empty;

    /// <summary>Processing strength, 0-100. Passed to the bridge, not stored and ignored.</summary>
    public int Strength { get; set; } = 100;

    /// <summary>Preview frames per second while playing.</summary>
    public int FramesPerSecond { get; set; } = 24;

    /// <summary>
    /// Whether the preview starts with playback, for this session only.
    ///
    /// <para>**Deliberately not saved.** A stored "on" would make the next launch
    /// show an enabled preview whose verification never ran: the switch would be
    /// evidence-free, which is the exact claim round 5 proved false. Enabling is
    /// an explicit act, so it is forgotten with the session that performed
    /// it.</para>
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Enabled { get; set; }

    // The generated context is the only serializer this type may use. This app
    // is published AOT/trimmed, where reflection-based serialization is disabled
    // and throws InvalidOperationException at run time; round 17 measured that
    // exception escaping the fallback path as a stowed exception (0xC000027B).
    private static readonly Dlss5BridgeSettingsJsonContext SerializerContext = Dlss5BridgeSettingsJsonContext.Default;

    /// <summary>The app's local-data folder, which is also where the logs live.</summary>
    internal static string DefaultPath => AppData.Current.ResolveLocalData("dlss5-bridge.json");

    internal static Dlss5BridgeSettings Load(string? path = null)
    {
        var target = path ?? DefaultPath;
        try
        {
            if (!File.Exists(target))
            {
                return new Dlss5BridgeSettings();
            }

            var json = File.ReadAllText(target);
            var settings = JsonSerializer.Deserialize(json, SerializerContext.Dlss5BridgeSettings)
                ?? new Dlss5BridgeSettings();
            settings.Normalize();
            return settings;
        }
        catch (Exception ex)
        {
            // A preference read is never allowed to take the player down: a
            // corrupt file, an inaccessible path and a serializer configured
            // against this AOT build all fall back to defaults with a log line.
            AppContext.AppLogger.Warn(ex, "DLSS 5 bridge settings could not be read; defaults are in use");
            return new Dlss5BridgeSettings();
        }
    }

    internal void Save(string? path = null)
    {
        var target = path ?? DefaultPath;
        try
        {
            Normalize();
            var folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
            File.WriteAllText(target, JsonSerializer.Serialize(this, SerializerContext.Dlss5BridgeSettings));
        }
        catch (Exception ex)
        {
            // A preference write is never allowed to take the player down. This
            // matters most on the failure path: the switch is turned off from a
            // dispatcher callback after the helper died, and an exception thrown
            // there becomes a stowed exception that kills the player. The
            // in-memory values stay in force for this session.
            AppContext.AppLogger.Warn(ex, "DLSS 5 bridge settings could not be written");
        }
    }

    /// <summary>Clamps every value to what the bridge accepts, so a hand-edited file cannot.</summary>
    internal void Normalize()
    {
        RuntimeFolder ??= string.Empty;
        Strength = Dlss5BridgeSupport.ClampStrength(Strength);
        FramesPerSecond = Dlss5BridgeSupport.ClampFrameRate(FramesPerSecond);
    }
}
