using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Components;

public enum ComponentRuntimeMessage
{
    Busy, Installed, Cancelled, Removed, UnknownAdapter, Damaged, MissingDependency, ApplyFailed,
}

/// <summary>Application boundary; the runtime transaction can be exercised without a window or decoder.</summary>
public sealed class ComponentRuntimeHost
{
    public required Func<IReadOnlyList<string>> ReadShaderPaths { get; init; }
    public required Func<IReadOnlyList<string>, Task<bool>> WriteShaderPaths { get; init; }
    public required Func<ComponentDefinition, string?> UnavailableReason { get; init; }
    public Func<string?> LocalShaderUnavailableReason { get; init; } = () => null;
    public Func<ComponentRuntimeMessage, string> Message { get; init; } = key => key.ToString();
    public Action<Exception, string>? Log { get; init; }
}
