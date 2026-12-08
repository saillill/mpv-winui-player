using System.Collections.Generic;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What a listing attempt found at a source's root.
///
/// <para>The four values are the four sentences a person can act on. They are
/// separate members rather than one "failed" because the fixes differ: an empty
/// share is fine and nothing is wrong, a refused share needs the share's own
/// permission list, a host that is not there needs the network, and a share that
/// never answered needs the host woken or the timeout raised.</para>
///
/// <para><b>Its own file, beside <see cref="SmbScanResult"/>, and not inside
/// <c>SmbMediaBrowser</c>.</b> The cache, the filter and the dialog all name these
/// two types, and the test project links the cache without linking the browser
/// (which would drag in real UNC enumeration). Keeping them here is what makes
/// "does a failed scan keep the previous listing" answerable without a share.</para>
/// </summary>
internal enum SmbScanStatus
{
    /// <summary>The root was listed successfully.</summary>
    Available,

    /// <summary>The share answered and refused this account.</summary>
    AccessDenied,

    /// <summary>The host or share is gone, or the name does not resolve.</summary>
    Unavailable,

    /// <summary>Nothing answered within the deadline.</summary>
    TimedOut,
}

/// <summary>One listing attempt: what happened, and the files when it worked.</summary>
internal sealed record SmbScanResult(SmbScanStatus Status, IReadOnlyList<string> Paths)
{
    internal static SmbScanResult Ok(IReadOnlyList<string> paths) => new(SmbScanStatus.Available, paths);

    internal static SmbScanResult Denied() => new(SmbScanStatus.AccessDenied, []);

    internal static SmbScanResult Unavailable() => new(SmbScanStatus.Unavailable, []);

    internal static SmbScanResult TimedOut() => new(SmbScanStatus.TimedOut, []);
}
