using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One Jellyfin account as the client needs it: who it is, the session token that
/// stands for them, and the server the token was minted for.
///
/// <para><b>A token, not a password.</b> The task asks for the per-user session token
/// to be preferred, and the measurement makes that the only sane order: Jellyfin's
/// token is revocable on the server, scoped to one user, and worth less than the
/// password that can mint an unlimited supply of them. Nothing in this app ever writes
/// the password anywhere - it is typed into the editor, used for exactly one
/// <c>AuthenticateByName</c> call, and dropped. The token is what survives the call.</para>
///
/// <para><b>Why the server is part of the value.</b> A token is only meaningful to the
/// server that issued it. Pointing a source at a different address while keeping its id
/// - which is exactly what editing a source does - must not carry the old token to the
/// new host, because the new host would answer 401 at best and, if it happened to be
/// the same Jellyfin instance under another name, would silently play as the wrong
/// account. Carrying the authority with the token makes that check possible, and
/// <see cref="AppliesTo"/> is the check. This is the "switch server or account, isolate
/// the old credential" requirement, made mechanical.</para>
///
/// <para><b>This value never reaches a log, a file or a URL.</b> It is created from the
/// store when a request is about to be made, is turned into one header on one message,
/// and is retained only for the length of one playback session inside the relay closure.
/// The user name is not secret and the manager shows it; the token is, and no method
/// here interpolates it into an exception or a message.</para>
/// </summary>
internal readonly record struct JellyfinCredential(string User, string Token, string Authority, string DeviceId)
{
    /// <summary>
    /// Longest accepted field. Jellyfin's own tokens are 32 hex characters; this is
    /// generous for a field a hand-written entry might carry, and short enough that a
    /// pasted document is refused rather than stored.
    /// </summary>
    internal const int MaxFieldLength = 512;

    /// <summary>True when both halves are present, which is what "signed in" means.</summary>
    internal bool IsUsable =>
        !string.IsNullOrEmpty(User) && !string.IsNullOrEmpty(Token) && !string.IsNullOrEmpty(Authority);

    /// <summary>True when the three stored fields fit the limit.</summary>
    internal bool IsWithinLimits =>
        User.Length <= MaxFieldLength && Token.Length <= MaxFieldLength && Authority.Length <= MaxFieldLength;

    /// <summary>
    /// The same identity for one source, with the device id this app reports to that
    /// server.
    ///
    /// <para><b>Why the device id is carried rather than derived at the call site.</b> The
    /// authorization header is one string containing five named values, and every request
    /// has to build it. Deriving the device id inside the transport left the transport
    /// with no source id to derive it from, and the first version of this code silently
    /// sent <c>mvpw-00000000000000000000000000000000</c> for every source - which the
    /// server accepts, so nothing failed: two servers' sessions were filed under one
    /// device, and the dashboard showed one device for both. Carrying it makes the header
    /// buildable from the value alone, and makes the mistake impossible to repeat.
    /// </para>
    /// </summary>
    internal JellyfinCredential ForSource(Guid sourceId) =>
        this with { DeviceId = JellyfinClient.DeviceIdFor(sourceId) };

    /// <summary>
    /// True when this token may be presented to the server at <paramref name="server"/>.
    ///
    /// <para>Compared on <see cref="JellyfinServer.Authority"/> - scheme, host and port -
    /// and not on the Base URL path. That is deliberate: a person who moves the same
    /// Jellyfin from <c>/jellyfin</c> to <c>/</c> by reconfiguring the reverse proxy has
    /// not changed accounts, and refusing their token would make them sign in again for a
    /// routing change. A different host or port, on the other hand, is a different server,
    /// and the token is not offered to it.</para>
    /// </summary>
    internal bool AppliesTo(JellyfinServer? server) =>
        server is not null
        && !string.IsNullOrEmpty(Authority)
        && string.Equals(Authority, server.Authority, StringComparison.OrdinalIgnoreCase);
}
