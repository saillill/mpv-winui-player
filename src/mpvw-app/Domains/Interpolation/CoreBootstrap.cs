using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace mpv_winui.Domains.Interpolation;
/// <summary>
/// Loads the optional application-specific core before any code can activate
/// <c>mpv_winrt.dll</c>.
///
/// <para><b>Why preloading works.</b> <c>mpv_winrt.dll</c> imports
/// <c>mpv-2.dll</c> by name. Windows resolves an import against the already
/// loaded module list first, so loading the verified core by full path before
/// the component is activated makes every later import bind to that module.
/// The production core stays untouched next to the executable; when no
/// alternate is selected, this class does nothing.</para>
///
/// <para><b>Why the hash gate.</b> This is a DLL loaded into the user's
/// player. Accepting any file picked from disk would turn one settings row into
/// an arbitrary-code path. Only the build verified in stage 4A7 (official mpv
/// 0.42.0 libmpv, SHA-256 below) is accepted; anything else falls back to the
/// production core and says so.</para>
/// </summary>
internal static class CoreBootstrap
{
    internal const string VerifiedCoreSha256 =
        "59D68B9670699B30D2C3D47BD29B1856DBDE92ADE136FA57711413A5C3E07B10";

    internal const long VerifiedCoreBytes = 159_640_576;

    internal const string VerifiedCoreLabel = "mpv 0.42.0 (official libmpv, VapourSynth enabled)";

    internal sealed record Result(
        bool AlternateRequested,
        string? SelectedPath,
        bool Preloaded,
        string? ActualPath,
        string? FallbackReason);

    private static Result? _result;

    internal static Result Current => _result ??= new Result(false, null, false, null, null);

    /// <summary>The core selected in settings, if it exists on disk.</summary>
    internal static string? ResolveSelectedCore(InterpolationSettings settings)
    {
        if (!settings.UseAlternateCore)
        {
            return null;
        }

        foreach (var candidate in CandidatePaths(settings))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string[] CandidatePaths(InterpolationSettings settings)
    {
        var installDir = Path.Combine(System.AppContext.BaseDirectory, "cores", "mpv-0.42.0", "mpv-2.dll");
        var localDir = Path.Combine(InterpolationSettings.DataDirectory, "interpolation", "core", "mpv-2.dll");
        return string.IsNullOrWhiteSpace(settings.CoreFile)
            ? [installDir, localDir]
            : [settings.CoreFile, installDir, localDir];
    }

    /// <summary>
    /// Called once from <c>Program.Main</c>, before WinRT and XAML start.
    /// Never throws: a missing or rejected core must leave the player running
    /// on the production core, not fail startup.
    /// </summary>
    internal static void Apply()
    {
        try
        {
            var settings = InterpolationSettings.Load();
            if (!settings.UseAlternateCore)
            {
                _result = new Result(false, null, false, null, null);
                Log("alternate core not selected; the production core remains in use");
                return;
            }

            var selected = ResolveSelectedCore(settings);
            if (selected is null)
            {
                _result = new Result(true, null, false, null, "selected core file not found");
                Log("alternate core requested but no candidate file exists; falling back");
                return;
            }

            if (!MatchesVerifiedBuild(selected, out var mismatch))
            {
                _result = new Result(true, selected, false, null, mismatch);
                Log($"alternate core rejected ({mismatch}); falling back to the production core");
                return;
            }

            var module = NativeLibrary.Load(selected);
            if (module == IntPtr.Zero)
            {
                _result = new Result(true, selected, false, null, "the loader returned a null module");
                Log($"loading '{selected}' returned a null module; falling back");
                return;
            }

            var actual = GetLoadedCorePath();
            var boundToSelected = actual is not null
                && string.Equals(Path.GetFullPath(actual), Path.GetFullPath(selected), StringComparison.OrdinalIgnoreCase);
            _result = new Result(true, selected, true, actual,
                boundToSelected ? null : "the module loaded, but the process reports a different core path");
            Log(boundToSelected
                ? $"preloaded verified core: {selected}"
                : $"preloaded '{selected}', but the loaded module reports '{actual}'");
        }
        catch (Exception ex)
        {
            _result = new Result(false, null, false, null, ex.GetType().Name + ": " + ex.Message);
            Log("core bootstrap threw: " + ex);
        }
    }

    /// <summary>The path of the <c>mpv-2.dll</c> the process actually loaded, or null.</summary>
    internal static string? GetLoadedCorePath()
    {
        try
        {
            foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
            {
                if (string.Equals(module.ModuleName, "mpv-2.dll", StringComparison.OrdinalIgnoreCase))
                {
                    return module.FileName;
                }
            }
        }
        catch
        {
            // A process that is tearing down can refuse the snapshot; the
            // caller treats null as "not known yet", not as a failure.
        }

        return null;
    }

    /// <summary>
    /// True when <paramref name="path"/> is the build verified in stage 4A7.
    /// Size is checked first so an unrelated 152 MB file does not cost a hash.
    /// </summary>
    internal static bool MatchesVerifiedBuild(string path, out string mismatch)
    {
        mismatch = string.Empty;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                mismatch = "file not found";
                return false;
            }

            if (info.Length != VerifiedCoreBytes)
            {
                mismatch = $"size {info.Length:N0} bytes, expected {VerifiedCoreBytes:N0}";
                return false;
            }

            using var stream = File.OpenRead(path);
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(hash, VerifiedCoreSha256, StringComparison.OrdinalIgnoreCase))
            {
                mismatch = "SHA-256 does not match the verified 0.42.0 build";
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            mismatch = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Copies a user-chosen core into the application-specific directory after
    /// verifying it. The install directory is preferred; LocalAppData is the
    /// fallback when the install is not writable.
    /// </summary>
    internal static string Import(string sourcePath)
    {
        if (!MatchesVerifiedBuild(sourcePath, out var mismatch))
        {
            throw new InvalidOperationException($"not the verified 0.42.0 core: {mismatch}");
        }

        var targets = new[]
        {
            Path.Combine(System.AppContext.BaseDirectory, "cores", "mpv-0.42.0"),
            Path.Combine(InterpolationSettings.DataDirectory, "interpolation", "core"),
        };

        Exception? last = null;
        foreach (var directory in targets)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var target = Path.Combine(directory, "mpv-2.dll");
                var temp = target + ".importing";
                File.Copy(sourcePath, temp, overwrite: true);
                if (!MatchesVerifiedBuild(temp, out var copiedMismatch))
                {
                    File.Delete(temp);
                    throw new InvalidOperationException("copy verification failed: " + copiedMismatch);
                }

                File.Move(temp, target, overwrite: true);
                Log($"imported verified core to {target}");
                return target;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                last = ex;
            }
        }

        throw new InvalidOperationException("could not write the core into either application directory", last);
    }

    private static void Log(string message)
    {
        try
        {
            var directory = Path.Combine(InterpolationSettings.DataDirectory, "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "core-bootstrap.log"),
                $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}",
                Encoding.UTF8);
        }
        catch
        {
            // Startup logging must never become the startup failure.
        }
    }
}
