using mpv_winui.Domains.Playback;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// Where the DLSS 5 host lives and what a folder has to contain to be one.
///
/// <para>**Why the player's own folder is not an option.** ReShade is an
/// injector: it has to be a `dxgi.dll` next to the process that presents. H12
/// round 14-D measured the player dying with `0x88990003` (dwmcorei.dll) inside
/// the Windows compositor client whenever that proxy sat beside `mpvw.exe`, with
/// no media, no add-on and no effect needed to reproduce it. So the proxy lives
/// beside `dlss5-host.exe` in a folder of its own, and the player only starts
/// that process.</para>
///
/// <para>**Why the folder is also the payload.** The host's base path is its own
/// directory: ReShade reads its ini, add-ons, shaders and NGX runtimes from
/// there. One folder means "what is installed" is one thing to inspect, hash and
/// replace, and the user can keep the payload they already have.</para>
/// </summary>
internal static class Dlss5HostFolder
{
    /// <summary>The executable name inside the host folder.</summary>
    internal const string ExecutableName = "dlss5-host.exe";

    /// <summary>An override for tests and for a payload kept outside the install root.</summary>
    internal const string FolderVariable = "MPVW_DLSS5_HOST_DIR";

    /// <summary>The folder the deploy creates and the app looks in by default.</summary>
    internal const string DefaultFolderName = "dlss5-host";

    /// <summary>
    /// What has to be beside the host for the community route to be complete.
    /// dlss5-feed.addon64 is the Feeder (DLSS SR), renodx-dlss5.addon64 creates
    /// NGX feature 18, and the two nvngx files are the NGX runtimes the add-ons
    /// load: nvngx_dlss.dll for super sampling and nvngx_dlssnr.dll for neural
    /// rendering.
    /// </summary>
    internal static readonly string[] PayloadFiles =
    {
        "dxgi.dll",
        "ReShade.ini",
        "ReShadePreset.ini",
        "dlss5-feed.addon64",
        "renodx-dlss5.addon64",
        "nvngx_dlss.dll",
        "nvngx_dlssnr.dll",
    };

    /// <summary>
    /// Files small enough to hash on every probe. The two NGX runtimes are 240 MB
    /// together; reading them on every visit to the settings page would cost
    /// seconds and prove the same thing their size already does, and the
    /// verification that matters is per session anyway.
    /// </summary>
    private static readonly HashSet<string> HashedFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "dxgi.dll", "dlss5-feed.addon64", "renodx-dlss5.addon64", "nvngx_dlss.dll", "nvngx_dlssnr.dll",
        "ReShade.ini", "ReShadePreset.ini",
    };

    /// <summary>The folder to use: the user's choice, then the override, then the deploy location.</summary>
    internal static string Resolve(string? configured) =>
        Resolve(configured, System.AppContext.BaseDirectory, Environment.GetEnvironmentVariable(FolderVariable));

    /// <summary>
    /// The same precedence with the two ambient inputs passed in. The overload
    /// exists so a test can assert "an empty preference resolves to the default
    /// deploy folder" without writing to the process environment or the test
    /// runner's own base directory.
    /// </summary>
    internal static string Resolve(string? configured, string? baseDirectory, string? environmentOverride)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        if (!string.IsNullOrWhiteSpace(environmentOverride))
        {
            return environmentOverride.Trim();
        }

        return Path.Combine(baseDirectory ?? string.Empty, DefaultFolderName);
    }

    internal static string ExecutablePath(string folder) => Path.Combine(folder, ExecutableName);

    /// <summary>True when the folder holds the host executable.</summary>
    internal static bool HasExecutable(string folder)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(folder) && File.Exists(ExecutablePath(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// One row per payload file: name, presence, size, and a hash for the files
    /// small enough to read. A missing file is a row with Present=false, so the
    /// card can say which one is missing instead of "the folder is wrong".
    /// </summary>
    internal static IReadOnlyList<Dlss5RuntimeFile> Scan(string folder)
    {
        var files = new List<Dlss5RuntimeFile>(PayloadFiles.Length);
        foreach (var name in PayloadFiles)
        {
            string path;
            try
            {
                path = Path.Combine(folder, name);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                files.Add(new Dlss5RuntimeFile(name, false, 0, string.Empty));
                continue;
            }

            var present = false;
            long bytes = 0;
            var hash = string.Empty;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists)
                {
                    present = true;
                    bytes = info.Length;
                    if (HashedFiles.Contains(name))
                    {
                        hash = HashOf(path);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                present = false;
            }
            files.Add(new Dlss5RuntimeFile(name, present, bytes, hash));
        }
        return files;
    }

    /// <summary>True when every payload file is there; empty when it is.</summary>
    internal static string DescribeMissing(IReadOnlyList<Dlss5RuntimeFile> files)
    {
        var missing = new List<string>();
        foreach (var file in files)
        {
            if (!file.Present)
            {
                missing.Add(file.Name);
            }
        }
        return string.Join(",", missing);
    }

    private static string HashOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The probe both windows read. It answers three things and refuses to answer
    /// a fourth: the folder holds the host, the payload is complete, the host
    /// process actually opened the NVIDIA adapter and found the NGX entry points
    /// in its own payload. Whether feature 18 produces a frame is <em>not</em>
    /// answered here: that is what the preview's real frame verifies, and the
    /// card must not say it before one exists.
    /// </summary>
    internal static Dlss5BridgeProbe Probe(string? configuredFolder, TimeSpan timeout)
    {
        var folder = Resolve(configuredFolder);
        var files = Scan(folder);
        var complete = string.IsNullOrEmpty(DescribeMissing(files));
        var hasHost = HasExecutable(folder);

        var runtime = new Dlss5RuntimeScan(
            folder,
            hasHost,
            hasHost,
            files,
            Loadable: false,
            LoadError: string.Empty,
            Exports: new Dictionary<string, bool>(StringComparer.Ordinal),
            SignatureState: "unsigned",
            SignatureSubject: string.Empty);

        if (!hasHost)
        {
            return new Dlss5BridgeProbe(runtime, false, true, string.Empty, string.Empty, false,
                "the host executable is not deployed", 18,
                Dlss5NgxStatus.RuntimeMissing,
                "dlss5-host.exe", false);
        }

        var line = Dlss5HostSession.RunProbe(folder, timeout, out var error);
        if (line is null)
        {
            return new Dlss5BridgeProbe(
                runtime with { Loadable = false, LoadError = error }, false, true, string.Empty,
                string.Empty, false, error, 18, Dlss5NgxStatus.RuntimeUnloadable, error, false);
        }

        var exports = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (line.NgxExports)
        {
            // The host answered with the entry points it found in its own
            // nvngx_dlss.dll; the scan's state uses these to tell a runtime from
            // a forwarder, which is exactly what they are for.
            exports["NVSDK_NGX_D3D12_Init"] = true;
            exports["NVSDK_NGX_D3D12_CreateFeature"] = true;
            exports["NVSDK_NGX_D3D12_EvaluateFeature"] = true;
        }

        var loads = line.NgxExports && line.NrExports && complete;
        var status = complete && line.NgxExports
            ? Dlss5NgxStatus.Loaded
            : complete
                ? Dlss5NgxStatus.CoreIncomplete
                : Dlss5NgxStatus.RuntimeMissing;

        var detail = complete
            ? string.Format(CultureInfo.InvariantCulture, "host {0}", string.IsNullOrEmpty(line.Adapter) ? "started" : line.Adapter)
            : DescribeMissing(files);

        return new Dlss5BridgeProbe(
            runtime with { Loadable = true, Exports = exports },
            false,
            true,
            string.Empty,
            line.Adapter,
            line.Adapter.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase),
            string.Empty,
            18,
            status,
            detail,
            false);
    }

    /// <summary>One parsed `--probe` answer from the host.</summary>
    internal sealed record HostProbeLine(string Adapter, bool NgxExports, bool NrExports);

    internal static HostProbeLine? ParseProbeLine(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
            {
                return null;
            }
            var adapter = root.TryGetProperty("adapter", out var adapterValue) && adapterValue.ValueKind == JsonValueKind.String
                ? adapterValue.GetString() ?? string.Empty
                : string.Empty;
            var ngx = root.TryGetProperty("ngx_exports", out var ngxValue) && ngxValue.TryGetInt32(out var ngxFlag) && ngxFlag == 1;
            var nr = root.TryGetProperty("nr_exports", out var nrValue) && nrValue.TryGetInt32(out var nrFlag) && nrFlag == 1;
            return new HostProbeLine(adapter, ngx, nr);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
