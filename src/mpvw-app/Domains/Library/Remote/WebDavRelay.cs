using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The WebDAV face of <see cref="RemoteRelay"/>: everything about the loopback relay
/// that is specific to a WebDAV collection, and nothing else.
///
/// <para><b>Why this is a thin adapter and not a second relay.</b> The relay rules -
/// loopback only, a per-session token, one target, <c>Range</c> forwarded, redirects
/// refused, the credential attached per request from memory, the ephemeral URL pruned
/// out of mpv's recent list on dispose - were measured against WebDAV but none of them
/// is a WebDAV fact. They are the rules for "hand mpv a URL without handing it a
/// secret", and Jellyfin needs exactly the same ones. Two implementations would be two
/// places for that list to drift, and the drift would be silent: a relay that forgot
/// one rule still plays video.</para>
///
/// <para>What is left here is the one thing that IS protocol-specific: turning a
/// <see cref="WebDavCredential"/> into the header the collection expects. The engine
/// never sees the credential, only a closure that writes one header onto one message.
/// </para>
/// </summary>
internal static class WebDavRelay
{
    /// <inheritdoc cref="RemoteRelay.IdleTimeout"/>
    internal static TimeSpan IdleTimeout => RemoteRelay.IdleTimeout;

    /// <summary>
    /// Starts a relay for one collection file, or null when the target is not a usable
    /// URL.
    ///
    /// <para>The credential may be null: an anonymous collection still gets a relay
    /// when the caller asks for one, which is what makes the playback path identical
    /// for both. The page does not ask - see <see cref="RemoteRelay"/>.</para>
    /// </summary>
    internal static RemoteRelay? TryStart(Uri? target, WebDavCredential? credential) =>
        RemoteRelay.TryStart(target, Headers(credential));

    /// <summary>
    /// The Basic header as a relay closure, or null for an anonymous collection.
    ///
    /// <para>Null rather than an empty closure: "no credential" and "a credential that
    /// happens to add nothing" have to be distinguishable by the caller deciding
    /// whether to relay at all.</para>
    /// </summary>
    internal static RemoteRelayHeaders? Headers(WebDavCredential? credential) =>
        credential is { IsUsable: true } usable
            ? new RemoteRelayHeaders(request => request.Headers
                .TryAddWithoutValidation("Authorization", usable.AuthorizationHeader()))
            : null;

    /// <summary>See <see cref="RemoteRelay.ReadRequestAsync"/>.</summary>
    internal static Task<RemoteRelay.RelayRequest?> ReadRequestAsync(
        System.IO.Stream stream,
        CancellationToken token) => RemoteRelay.ReadRequestAsync(stream, token);

    /// <summary>See <see cref="RemoteRelay.KnownRecentPaths"/>.</summary>
    internal static IEnumerable<string> KnownRecentPaths() => RemoteRelay.KnownRecentPaths();

    /// <summary>See <see cref="RemoteRelay.RemoveTokenEntries"/>.</summary>
    internal static int RemoveTokenEntries(string path, string marker) =>
        RemoteRelay.RemoveTokenEntries(path, marker);
}
