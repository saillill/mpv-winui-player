namespace mpv_winui.Domains.Library.Remote;

/// <summary>Which slice of the library the source filter is showing.</summary>
internal enum RemoteFilterMode
{
    /// <summary>Local files and every network source.</summary>
    All,

    /// <summary>Local files only - the library as it was before network sources existed.</summary>
    Local,

    /// <summary>One network source only.</summary>
    Source,
}

/// <summary>
/// The source filter's value: a mode plus, for <see cref="RemoteFilterMode.Source"/>,
/// which source.
///
/// <para>A record struct rather than a nullable Guid: "no filter", "local only" and
/// "one source" are three different answers, and encoding the first two as a
/// missing value makes every reader re-derive which one it got.</para>
///
/// <para>Here rather than in the page's partial because it is a pure value with a
/// pure rule, and the rule - which half of the list a choice shows - is worth
/// asserting without a window. The page owns the field; this owns the meaning.</para>
/// </summary>
internal readonly record struct RemoteFilter(RemoteFilterMode Mode, System.Guid SourceId)
{
    internal static RemoteFilter All => new(RemoteFilterMode.All, System.Guid.Empty);

    internal static RemoteFilter Local => new(RemoteFilterMode.Local, System.Guid.Empty);

    internal static RemoteFilter Only(System.Guid id) => new(RemoteFilterMode.Source, id);

    /// <summary>True when local files are part of what the filter shows.</summary>
    internal bool IncludesLocal => Mode != RemoteFilterMode.Source;

    /// <summary>True when this source's files are part of what the filter shows.</summary>
    internal bool IncludesSource(System.Guid id) => Mode switch
    {
        RemoteFilterMode.All => true,
        RemoteFilterMode.Source => id == SourceId,
        _ => false,
    };
}
