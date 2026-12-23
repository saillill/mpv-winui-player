using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace mpv_winui.Domains.Interpolation;

/// <summary>The portable runtime a user imports for RIFE. Declared by a file,
/// never discovered by guessing: a folder is only "ready" when every path this
/// class needs is present.</summary>
internal sealed class InterpolationRuntimeManifest
{
    public int SchemaVersion { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Backend { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public int Factor { get; set; }

    public string PythonHome { get; set; } = string.Empty;

    public string Site { get; set; } = string.Empty;

    public string Pylib { get; set; } = string.Empty;

    public string Pydeps { get; set; } = string.Empty;

    public string Plugins { get; set; } = string.Empty;

    public string AppData { get; set; } = string.Empty;

    public string Vpy { get; set; } = string.Empty;

    internal static InterpolationRuntimeManifest? Read(string folder)
    {
        var path = Path.Combine(folder, InterpolationRuntime.ManifestName);
        if (!File.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new InterpolationRuntimeManifest
        {
            SchemaVersion = ReadInt(root, "schemaVersion"),
            Name = ReadString(root, "name"),
            Backend = ReadString(root, "backend"),
            Model = ReadString(root, "model"),
            Factor = ReadInt(root, "factor"),
            PythonHome = ReadString(root, "pythonHome"),
            Site = ReadString(root, "site"),
            Pylib = ReadString(root, "pylib"),
            Pydeps = ReadString(root, "pydeps"),
            Plugins = ReadString(root, "plugins"),
            AppData = ReadString(root, "appData"),
            Vpy = ReadString(root, "vpy"),
        };
    }

    private static int ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static string ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}

internal sealed record InterpolationRuntimeState(
    string Folder,
    bool Ready,
    string? Issue,
    string Detail,
    InterpolationRuntimeManifest? Manifest)
{
    internal static InterpolationRuntimeState NotConfigured() =>
        new(string.Empty, false, "not-configured", string.Empty, null);
}

/// <summary>
/// Finds and configures the user-imported VapourSynth runtime.
///
/// <para>Nothing is downloaded, copied or redistributed here. The folder is
/// read, its manifest is checked, and the process environment is set for the
/// child-free libmpv process so <c>vsscript.dll</c> can find the Python it was
/// built against. The environment is process-local and is restored when the
/// switch is turned off.</para>
/// </summary>
internal static class InterpolationRuntime
{
    internal const string ManifestName = "mpvw-interp.json";

    private static readonly Dictionary<string, string?> PreviousEnvironment = new(StringComparer.Ordinal);

    private static string? _configuredFolder;

    internal static bool IsConfigured => _configuredFolder is not null;

    private const string EnvironmentMarker = "MVPW_INTERP_ENV";

    /// <summary>
    /// VapourSynth's Python lookup reads the environment block the process was
    /// created with. Variables written by <c>SetEnvironmentVariable</c> after
    /// startup are not visible to it (measured: Python raised KeyError for a
    /// variable the managed side could read). When interpolation is enabled and
    /// a ready runtime is configured, restart this executable once with the
    /// runtime environment in place. The parent window never appears; the child
    /// is an ordinary launch and the marker stops a second restart.
    /// </summary>
    internal static bool TryRelaunchForEnvironment(string[] args)
    {
        try
        {
            if (Environment.GetEnvironmentVariable(EnvironmentMarker) == "1")
            {
                return false;
            }

            var settings = InterpolationSettings.Load();
            if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.RuntimeFolder))
            {
                return false;
            }

            var state = Inspect(settings.RuntimeFolder);
            if (!state.Ready || state.Manifest is not { } manifest)
            {
                return false;
            }

            var variables = BuildEnvironment(state.Folder, manifest);
            if (variables.All(pair => string.Equals(
                    Environment.GetEnvironmentVariable(pair.Key), pair.Value, StringComparison.Ordinal)))
            {
                return false;
            }

            var executable = Environment.ProcessPath;
            if (string.IsNullOrEmpty(executable))
            {
                return false;
            }

            var start = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                WorkingDirectory = Environment.CurrentDirectory,
            };
            foreach (var argument in args)
            {
                start.ArgumentList.Add(argument);
            }

            foreach (var pair in variables)
            {
                start.Environment[pair.Key] = pair.Value;
            }

            start.Environment[EnvironmentMarker] = "1";
            var child = Process.Start(start);
            if (child is null)
            {
                return false;
            }

            // The parent only lives long enough to confirm the child started.
            // If the child exits immediately, continue here so a bad runtime
            // costs interpolation, not the player window.
            if (child.WaitForExit(3000) && child.HasExited && child.ExitCode != 0)
            {
                Trace($"relaunched child exited early ({child.ExitCode})");
                return false;
            }

            Trace("relaunched with the interpolation runtime environment");
            return true;
        }
        catch (Exception ex)
        {
            Trace($"relaunch failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static Dictionary<string, string> BuildEnvironment(string folder, InterpolationRuntimeManifest manifest)
    {
        var python = Resolve(folder, manifest.PythonHome);
        var site = Resolve(folder, manifest.Site);
        var pylib = Resolve(folder, manifest.Pylib);
        var pydeps = Resolve(folder, manifest.Pydeps);
        var plugins = Resolve(folder, manifest.Plugins);
        var appData = Resolve(folder, manifest.AppData);
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["VSSCRIPT_PATH"] = Path.Combine(site, "vapoursynth", "vsscript.dll"),
            ["PYTHONHOME"] = python,
            ["PYTHONPATH"] = string.Join(Path.PathSeparator, site, pylib, pydeps),
            ["VSMLRT_PLUGINS_DIR"] = plugins,
            ["CUDA_MODULE_LOADING"] = "LAZY",
            ["VS_PROBE_RIFE_MODEL"] = manifest.Model,
            ["VS_PROBE_RIFE_FP16"] = "1",
            ["APPDATA"] = appData,
            ["PATH"] = string.Join(Path.PathSeparator,
                plugins, python, Path.Combine(site, "vapoursynth"), currentPath),
        };
    }

    /// <summary>
    /// Applies the runtime environment before WinRT starts. `vsscript.dll`
    /// reaches its configuration through the C runtime's environment copy,
    /// which is captured at process start: setting APPDATA later changes the
    /// Win32 block but not the copy `_wgetenv` reads. Preparing here is what
    /// makes an imported runtime usable without touching the user's real
    /// %APPDATA%\vapoursynth.
    /// </summary>
    internal static bool ConfigureAtStartup()
    {
        try
        {
            var settings = InterpolationSettings.Load();
            if (!settings.Enabled)
            {
                Trace("startup: interpolation disabled");
                return false;
            }

            if (string.IsNullOrWhiteSpace(settings.RuntimeFolder))
            {
                Trace("startup: no runtime folder configured");
                return false;
            }

            var state = Inspect(settings.RuntimeFolder);
            if (!state.Ready)
            {
                Trace($"startup: runtime not ready ({state.Issue}: {state.Detail})");
                return false;
            }

            Configure(state);
            Trace($"startup: configured apdata={Environment.GetEnvironmentVariable("APPDATA")} " +
                  $"vsscript={Environment.GetEnvironmentVariable("VSSCRIPT_PATH")} " +
                  $"pythonhome={Environment.GetEnvironmentVariable("PYTHONHOME")}");
            return true;
        }
        catch (Exception ex)
        {
            Trace($"startup: exception {ex.GetType().Name}: {ex.Message}");
            // A bad runtime must leave the player starting on its own settings.
            return false;
        }
    }

    private static void Trace(string message)
    {
        try
        {
            var directory = Path.Combine(InterpolationSettings.DataDirectory, "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "core-bootstrap.log"),
                $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never block startup.
        }
    }

    /// <summary>The vpy shipped with the product, copied into the deployed config layer.</summary>
    internal static string ProductVpyPath =>
        Path.Combine(mpv_winui.Platform.FileSystem.AppData.Current.MpvConfigDirectory, "vs", "MEMC_RIFE_TRT_2x.vpy");

    internal static InterpolationRuntimeState Inspect(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return InterpolationRuntimeState.NotConfigured();
        }

        var root = folder.Trim();
        if (!Directory.Exists(root))
        {
            return new InterpolationRuntimeState(root, false, "folder-missing", root, null);
        }

        InterpolationRuntimeManifest? manifest;
        try
        {
            manifest = InterpolationRuntimeManifest.Read(root);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new InterpolationRuntimeState(root, false, "manifest-invalid", ex.Message, null);
        }

        if (manifest is null)
        {
            return new InterpolationRuntimeState(root, false, "manifest-missing",
                Path.Combine(root, ManifestName), null);
        }

        if (manifest.SchemaVersion != 1)
        {
            return new InterpolationRuntimeState(root, false, "schema-unsupported",
                manifest.SchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), manifest);
        }

        // Only the combination verified in stages 4A3-4A7 is offered. An
        // option the UI cannot honestly describe is worse than no option.
        if (manifest.Factor != 2)
        {
            return new InterpolationRuntimeState(root, false, "factor-unsupported",
                manifest.Factor.ToString(System.Globalization.CultureInfo.InvariantCulture), manifest);
        }

        if (!string.Equals(manifest.Model, "v4_10", StringComparison.OrdinalIgnoreCase))
        {
            return new InterpolationRuntimeState(root, false, "model-unsupported", manifest.Model, manifest);
        }

        var python = Resolve(root, manifest.PythonHome);
        if (string.IsNullOrEmpty(python) || !File.Exists(Path.Combine(python, "python.exe")))
        {
            return new InterpolationRuntimeState(root, false, "python-missing", python, manifest);
        }

        var site = Resolve(root, manifest.Site);
        if (!File.Exists(Path.Combine(site, "vapoursynth", "vsscript.dll")))
        {
            return new InterpolationRuntimeState(root, false, "site-missing",
                Path.Combine(site, "vapoursynth", "vsscript.dll"), manifest);
        }

        var plugins = Resolve(root, manifest.Plugins);
        if (!File.Exists(Path.Combine(plugins, "vstrt_rtx.dll")))
        {
            return new InterpolationRuntimeState(root, false, "plugin-missing", plugins, manifest);
        }

        if (!File.Exists(Path.Combine(plugins, "vsmlrt-cuda", "tensorrt_rtx_1_4.dll")))
        {
            return new InterpolationRuntimeState(root, false, "tensorrt-missing",
                Path.Combine(plugins, "vsmlrt-cuda", "tensorrt_rtx_1_4.dll"), manifest);
        }

        if (!Directory.Exists(Path.Combine(plugins, "models", "rife")))
        {
            return new InterpolationRuntimeState(root, false, "models-missing",
                Path.Combine(plugins, "models", "rife"), manifest);
        }

        var appData = Resolve(root, manifest.AppData);
        if (string.IsNullOrEmpty(appData) || !File.Exists(Path.Combine(appData, "vapoursynth", "vapoursynth.toml")))
        {
            return new InterpolationRuntimeState(root, false, "vsscript-config-missing",
                Path.Combine(appData, "vapoursynth", "vapoursynth.toml"), manifest);
        }

        return new InterpolationRuntimeState(root, true, null, manifest.Name, manifest);
    }

    /// <summary>
    /// Sets the process environment VapourSynth and vs-mlrt read. Idempotent for
    /// the same folder; switching folders restores the first set before applying
    /// the next, so nothing leaks between runtimes.
    /// </summary>
    internal static void Configure(InterpolationRuntimeState state)
    {
        if (!state.Ready || state.Manifest is not { } manifest)
        {
            throw new InvalidOperationException("the interpolation runtime is not ready");
        }

        var folder = state.Folder;
        if (string.Equals(_configuredFolder, folder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Restore();

        var python = Resolve(folder, manifest.PythonHome);
        var site = Resolve(folder, manifest.Site);
        var pylib = Resolve(folder, manifest.Pylib);
        var pydeps = Resolve(folder, manifest.Pydeps);
        var plugins = Resolve(folder, manifest.Plugins);
        var appData = Resolve(folder, manifest.AppData);

        Set("VSSCRIPT_PATH", Path.Combine(site, "vapoursynth", "vsscript.dll"));
        Set("PYTHONHOME", python);
        Set("PYTHONPATH", string.Join(Path.PathSeparator, site, pylib, pydeps));
        Set("VSMLRT_PLUGINS_DIR", plugins);
        Set("CUDA_MODULE_LOADING", "LAZY");
        Set("VS_PROBE_RIFE_MODEL", manifest.Model);
        Set("VS_PROBE_RIFE_FP16", "1");

        // vsscript finds the interpreter through vapoursynth.toml under
        // %APPDATA%. This override is process-local; the user's own
        // %APPDATA%\vapoursynth is never written.
        Set("APPDATA", appData);

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        Set("PATH", string.Join(Path.PathSeparator,
            plugins, python, Path.Combine(site, "vapoursynth"), path));

        _configuredFolder = folder;
    }

    internal static void Restore()
    {
        foreach (var pair in PreviousEnvironment)
        {
            if (pair.Value is null)
            {
                Environment.SetEnvironmentVariable(pair.Key, null);
            }
            else
            {
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }

        PreviousEnvironment.Clear();
        _configuredFolder = null;
    }

    internal static string VpyPath(InterpolationRuntimeState state)
    {
        if (state.Manifest is { Vpy.Length: > 0 } manifest)
        {
            var declared = Resolve(state.Folder, manifest.Vpy);
            if (File.Exists(declared))
            {
                return declared;
            }
        }

        return ProductVpyPath;
    }

    private static string Resolve(string folder, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return Path.IsPathRooted(value) ? value : Path.Combine(folder, value);
    }

    private static void Set(string name, string value)
    {
        if (!PreviousEnvironment.ContainsKey(name))
        {
            PreviousEnvironment[name] = Environment.GetEnvironmentVariable(name);
        }

        Environment.SetEnvironmentVariable(name, value);
    }
}
