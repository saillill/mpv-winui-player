using System;
using System.IO;

namespace mpv_winui.Domains.Interpolation;

/// <summary>
/// The one piece of state the settings window and the player both need.
///
/// <para>The switch lives in the settings window; the filter lives in the
/// player window. Putting the persisted state and the change event here means
/// neither window reaches into the other, and the player can apply a change the
/// moment the card makes it (its controller polls, so even a crash in one
/// window cannot leave the other switched to a state nobody owns).</para>
/// </summary>
internal static class InterpolationHub
{
    private static InterpolationSettings? _settings;
    private static InterpolationRuntimeState? _runtime;
    private static string _runtimeFolder = "\0";

    internal static InterpolationSettings Settings => _settings ??= InterpolationSettings.Load();

    internal static event Action? Changed;

    /// <summary>The last attach failure the player reported, if any.</summary>
    internal static string? LastFailure { get; set; }

    internal static string? LastFailurePath { get; set; }

    // A quick-panel request lives for one file, independently of the saved switch.
    private static bool? _fileEnabled;
    internal static bool PlaybackEnabled => _fileEnabled ?? Enabled;

    /// <summary>The explicit per-file override, if any, so a compare hold can restore it exactly.</summary>
    internal static bool? FileEnabledOverride => _fileEnabled;

    internal static void SetFileEnabled(bool? enabled)
    {
        if (_fileEnabled == enabled) return;
        _fileEnabled = enabled;
        RaiseChanged();
    }

    internal static bool Enabled
    {
        get => Settings.Enabled;
        set
        {
            if (Settings.Enabled == value && _fileEnabled is null)
            {
                return;
            }

            _fileEnabled = null;
            Settings.Enabled = value;
            Settings.Save();
            RaiseChanged();
        }
    }

    internal static InterpolationRuntimeState Runtime
    {
        get
        {
            if (_runtime is null || !string.Equals(_runtimeFolder, Settings.RuntimeFolder, StringComparison.OrdinalIgnoreCase))
            {
                _runtimeFolder = Settings.RuntimeFolder;
                _runtime = InterpolationRuntime.Inspect(Settings.RuntimeFolder);
            }

            return _runtime;
        }
    }

    internal static void SetRuntimeFolder(string folder)
    {
        Settings.RuntimeFolder = (folder ?? string.Empty).Trim();
        Settings.Save();
        _runtime = null;
        RaiseChanged();
    }

    internal static void SetCoreFile(string path)
    {
        Settings.CoreFile = (path ?? string.Empty).Trim();
        Settings.Save();
        RaiseChanged();
    }

    internal static void SetUseAlternateCore(bool value)
    {
        if (Settings.UseAlternateCore == value)
        {
            return;
        }

        Settings.UseAlternateCore = value;
        Settings.Save();
        RaiseChanged();
    }

    internal static void Reprobe()
    {
        _runtime = null;
        RaiseChanged();
    }

    /// <summary>The core the process actually loaded, or null before mpv exists.</summary>
    internal static string? ActualCorePath => CoreBootstrap.GetLoadedCorePath();

    internal static string ProductionCorePath => Path.Combine(System.AppContext.BaseDirectory, "mpv-2.dll");

    internal static bool ActualCoreIsAlternate =>
        CoreBootstrap.Current.Preloaded
        && ActualCorePath is { } actual
        && !string.Equals(Path.GetFullPath(actual), Path.GetFullPath(ProductionCorePath), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the running core is not the one the settings ask for. A core
    /// can only be chosen before mpv starts, so this is the honest "restart to
    /// apply" signal rather than a switch that quietly does nothing.
    /// </summary>
    internal static bool RestartPending
    {
        get
        {
            var selected = CoreBootstrap.ResolveSelectedCore(Settings);
            var desiredAlternate = Settings.UseAlternateCore;
            if (desiredAlternate != ActualCoreIsAlternate)
            {
                return true;
            }

            if (!desiredAlternate)
            {
                return false;
            }

            var actual = ActualCorePath;
            return selected is not null && actual is not null
                && !string.Equals(Path.GetFullPath(selected), Path.GetFullPath(actual), StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static void RaiseChanged() => Changed?.Invoke();
}
