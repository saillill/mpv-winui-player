using mpv_winui.Domains.MpvConf;
using mpv_winui.Platform.FileSystem;
using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Components;

public sealed partial class ComponentRuntime
{
    // The factory is lazy: a malformed optional component state must not prevent AppContext from initializing.
    public ComponentRuntime() : this(
        () => new ComponentManager(AppData.Current.ResolveLocalData("components"), new HttpClient { Timeout = TimeSpan.FromMinutes(15) }),
        Path.Combine(System.AppContext.BaseDirectory, "Components", "catalog.json"),
        new ComponentRuntimeHost
        {
            ReadShaderPaths = () => AppContext.GetMpvShaderPaths?.Invoke()
                ?? throw new InvalidOperationException(AppContext.AppLang.ComponentsNeedsPlayer),
            WriteShaderPaths = paths => AppContext.SetMpvShaderPaths?.Invoke(paths)
                ?? Task.FromException<bool>(new InvalidOperationException(AppContext.AppLang.ComponentsNeedsPlayer)),
            UnavailableReason = ApplicationUnavailableReason,
            LocalShaderUnavailableReason = OwnershipReason,
            Message = ApplicationMessage,
            Log = (error, message) => AppContext.AppLogger.Warn(error, message),
        }) { }

    private static string? OwnershipReason() =>
        MpvConfOverrides.IsUserOwned("glsl-shaders") || MpvConfOverrides.IsUserOwned("glsl-shaders-append")
            ? AppContext.AppLang.ComponentsConfigOwned : null;

    private static string? ApplicationUnavailableReason(ComponentDefinition definition)
    {
        var lang = AppContext.AppLang;
        if (!ComponentAdapters.SupportsInstallation(definition)) return lang.ComponentsUnknownAdapter;
        var platform = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "win-x64",
            Architecture.Arm64 => "win-arm64",
            _ => "",
        };
        if (!definition.Platforms.Contains(platform)) return lang.ComponentsWrongPlatform;
        if (ComponentAdapters.RequiresAppApproval(definition)) return null;
        if (OwnershipReason() is { } reason) return reason;
        if (AppContext.GetMpvShaderPaths is null || AppContext.SetMpvShaderPaths is null) return lang.ComponentsNeedsPlayer;
        var backend = AppContext.GetMpvProperty?.Invoke("current-vo");
        if (string.IsNullOrEmpty(backend)) backend = AppContext.GetMpvProperty?.Invoke("vo");
        return backend is "gpu" or "gpu-next" ? null : lang.ComponentsBackend;
    }

    private static string ApplicationMessage(ComponentRuntimeMessage message)
    {
        var lang = AppContext.AppLang;
        return message switch
        {
            ComponentRuntimeMessage.Busy => lang.ComponentsBusy,
            ComponentRuntimeMessage.Installed => lang.ComponentsInstalled,
            ComponentRuntimeMessage.Cancelled => lang.ComponentsCancelled,
            ComponentRuntimeMessage.Removed => lang.ComponentsRemoved,
            ComponentRuntimeMessage.UnknownAdapter => lang.ComponentsUnknownAdapter,
            ComponentRuntimeMessage.Damaged => lang.ComponentsDamaged,
            ComponentRuntimeMessage.MissingDependency => lang.ComponentsMissingDependency,
            _ => lang.ComponentsApplyFailed,
        };
    }
}
