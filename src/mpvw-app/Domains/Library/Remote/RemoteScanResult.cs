using System.Collections.Generic;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What one source's last scan found, in terms both protocols can express.
///
/// <para><b>Why one status enum for the cache.</b> The cache's job is "keep the last
/// good listing and say what is wrong now", and that job is the same whether the
/// listing came from a share or a collection. The two browsers still report their own
/// protocols' statuses - a WebDAV server can answer "the collection is gone" and a
/// share cannot - and <see cref="RemoteScanStatus"/> is the union the cache, the
/// filter, the manager row and the banner all switch on.</para>
///
/// <para>SMB's four values are kept as the first four members with their meanings
/// unchanged, so every existing call site of <see cref="SmbScanStatus"/> still maps
/// without a second table.</para>
/// </summary>
internal enum RemoteScanStatus
{
    /// <summary>The source answered and its listing is current.</summary>
    Available,

    /// <summary>The server or share answered and refused this account.</summary>
    AccessDenied,

    /// <summary>The host or share is gone, or the name does not resolve.</summary>
    Unavailable,

    /// <summary>Nothing answered within the deadline.</summary>
    TimedOut,

    /// <summary>
    /// A WebDAV collection that is no longer there (404/410, or a redirect that was
    /// not followed).
    /// </summary>
    Missing,

    /// <summary>A WebDAV server answered with something this client cannot read.</summary>
    Malformed,

    /// <summary>An SMB-shaped refusal that names a problem the other statuses do not.</summary>
    Refused,
}

/// <summary>The mapping from each protocol's own status to the cache's.</summary>
internal static class RemoteScanStatusMap
{
    internal static RemoteScanStatus From(SmbScanStatus status) => status switch
    {
        SmbScanStatus.Available => RemoteScanStatus.Available,
        SmbScanStatus.AccessDenied => RemoteScanStatus.AccessDenied,
        SmbScanStatus.TimedOut => RemoteScanStatus.TimedOut,
        _ => RemoteScanStatus.Unavailable,
    };

    internal static RemoteScanStatus From(WebDavScanStatus status) => status switch
    {
        WebDavScanStatus.Available => RemoteScanStatus.Available,
        WebDavScanStatus.AccessDenied => RemoteScanStatus.AccessDenied,
        WebDavScanStatus.Missing => RemoteScanStatus.Missing,
        WebDavScanStatus.TimedOut => RemoteScanStatus.TimedOut,
        WebDavScanStatus.Malformed => RemoteScanStatus.Malformed,
        WebDavScanStatus.Refused => RemoteScanStatus.Refused,
        _ => RemoteScanStatus.Unavailable,
    };

    /// <summary>
    /// Jellyfin's statuses onto the cache's, keeping the one distinction the manager has to
    /// say out loud.
    ///
    /// <para><b>A refused token is not "access denied".</b> A 401 on a Jellyfin request
    /// means the session is gone - expired, or replaced by another sign-in on the same
    /// device id, which is measured behaviour - and the remedy is to sign in again. A 403
    /// means the account is valid and may not see this. Collapsing them would put "Access
    /// denied" in front of a person whose only problem is that their session aged out, and
    /// they would go looking for a permissions change that is not needed.</para>
    ///
    /// <para>So <see cref="RemoteScanStatus.AccessDenied"/> carries the 403, and
    /// <see cref="RemoteScanStatus.Refused"/> carries the 401: refused is what the manager
    /// row turns into "sign in again". The remaining values map one to one.</para>
    /// </summary>
    internal static RemoteScanStatus From(JellyfinStatus status) => status switch
    {
        JellyfinStatus.Available => RemoteScanStatus.Available,
        JellyfinStatus.TokenRejected => RemoteScanStatus.Refused,
        JellyfinStatus.AccessDenied => RemoteScanStatus.AccessDenied,
        JellyfinStatus.Missing => RemoteScanStatus.Missing,
        JellyfinStatus.TimedOut => RemoteScanStatus.TimedOut,
        JellyfinStatus.Malformed => RemoteScanStatus.Malformed,
        JellyfinStatus.Unreachable => RemoteScanStatus.Unavailable,
        JellyfinStatus.Cancelled => RemoteScanStatus.Unavailable,
        _ => RemoteScanStatus.Unavailable,
    };

    /// <summary>
    /// Emby's statuses onto the cache's, by the same rule the Jellyfin mapping states.
    ///
    /// <para><b>A refused token is still not "access denied".</b> Emby answers 401 for a
    /// revoked or unknown token and 403 for an account that may not see something; the
    /// remedy differs ("sign in again" versus "ask the server owner"), so the two map to
    /// different cache states. <see cref="RemoteScanStatus.Refused"/> is what the manager row
    /// turns into "sign in again".</para>
    /// </summary>
    internal static RemoteScanStatus From(EmbyStatus status) => status switch
    {
        EmbyStatus.Available => RemoteScanStatus.Available,
        EmbyStatus.TokenRejected => RemoteScanStatus.Refused,
        EmbyStatus.AccessDenied => RemoteScanStatus.AccessDenied,
        EmbyStatus.Missing => RemoteScanStatus.Missing,
        EmbyStatus.TimedOut => RemoteScanStatus.TimedOut,
        EmbyStatus.Malformed => RemoteScanStatus.Malformed,
        EmbyStatus.Unreachable => RemoteScanStatus.Unavailable,
        EmbyStatus.Cancelled => RemoteScanStatus.Unavailable,
        _ => RemoteScanStatus.Unavailable,
    };

    /// <summary>
    /// Plex's statuses onto the cache's, by the same rule the other two mappings state, with one
    /// value the other two servers do not have.
    ///
    /// <para><b>A refused token is not "access denied", again.</b> PMS answers 401 for a token
    /// that was revoked - which the support article's own rotation advice makes an expected
    /// event, not a fault - and 403 for a token whose account may not see the library. The
    /// remedies differ ("paste a current token" versus "ask whoever owns the server"), so the two
    /// map to different cache states and
    /// <see cref="RemoteScanStatus.Refused"/> is what the manager row turns into the token
    /// sentence.</para>
    ///
    /// <para><b>503 maps to <see cref="RemoteScanStatus.TimedOut"/>, not to "unreachable".</b>
    /// PMS answers every route with 503 while its startup maintenance runs, and the documented
    /// behaviour is that it recovers by itself. "No answer (timed out)" is the existing sentence
    /// that already means "nothing useful came back, try again"; calling it unreachable would send
    /// someone to check a network that is working.</para>
    /// </summary>
    internal static RemoteScanStatus From(PlexStatus status) => status switch
    {
        PlexStatus.Available => RemoteScanStatus.Available,
        PlexStatus.TokenRejected => RemoteScanStatus.Refused,
        PlexStatus.AccessDenied => RemoteScanStatus.AccessDenied,
        PlexStatus.Missing => RemoteScanStatus.Missing,
        PlexStatus.TimedOut => RemoteScanStatus.TimedOut,
        PlexStatus.Maintenance => RemoteScanStatus.TimedOut,
        PlexStatus.Malformed => RemoteScanStatus.Malformed,
        PlexStatus.Unsupported => RemoteScanStatus.Malformed,
        PlexStatus.Unreachable => RemoteScanStatus.Unavailable,
        PlexStatus.Cancelled => RemoteScanStatus.Unavailable,
        _ => RemoteScanStatus.Unavailable,
    };
}

/// <summary>
/// One scan's answer for one source: a status, and the files when it worked.
///
/// <para><b>Paths, not entries.</b> The page builds cards from these strings and
/// keeps the thumbnails and ticks; the cache keeps the strings. That split is what
/// lets a failed scan leave the cards alone while the status changes, which is the
/// behaviour the SMB round established and this round must not lose.</para>
///
/// <para>For a WebDAV source each path is the entry's absolute URL, already resolved
/// against the source's root and checked to be inside it.</para>
/// </summary>
internal sealed record RemoteScanResult(
    RemoteScanStatus Status,
    IReadOnlyList<string> Paths)
{
    internal static RemoteScanResult Ok(IReadOnlyList<string> paths) =>
        new(RemoteScanStatus.Available, paths);

    internal static RemoteScanResult From(SmbScanResult result) =>
        new(RemoteScanStatusMap.From(result.Status), result.Paths);
}
