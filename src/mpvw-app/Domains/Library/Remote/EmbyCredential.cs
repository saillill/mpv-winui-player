using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One Emby account as the client needs it: who it is, the session token that stands for
/// them, and the server that issued the token.
///
/// <para><b>A token, not a password.</b> The password is typed into the editor, spent on
/// exactly one <c>AuthenticateByName</c> call, and dropped. What survives is the access
/// token, which the server can revoke and which is scoped to one account - worth strictly
/// less than the password that can mint an unlimited supply of them, and the only thing a
/// credential file copied out of this profile could be used for is a session the server can
/// end.</para>
///
/// <para><b>The identity is the whole server, including its Base URL path, plus the ids
/// the login handed back.</b> Three separate crossovers are refused by
/// <see cref="AppliesTo"/> and <see cref="MatchesAccount"/>:</para>
/// <list type="bullet">
/// <item>editing the source to another ADDRESS - the token is not offered to the new host,
/// because a token is only meaningful to the server that minted it;</item>
/// <item>editing the source to another BASE PATH on the same host - a different Emby
/// deployment behind a reverse proxy is a different server, and Emby's API is namespaced by
/// that path (<see cref="EmbyServer.ApiRootPath"/>), so the token was never valid there;
/// </item>
/// <item>editing the ACCOUNT on one server - the token names a user, and a record that now
/// says another account must not browse as the first one. The user id and the server's own
/// id both travel with the token so the check needs no network round trip.</item>
/// </list>
///
/// <para><b>This value never reaches a log, a file or a URL.</b> It is built from the
/// credential store when a request is about to be made, becomes two headers on one message,
/// and is retained only for the length of one playback session inside the relay closure.
/// The user name is not secret and the manager shows it; the token and <see cref="ToString"/>
/// are, and this record's generated <c>ToString</c> is never called on a live value.</para>
/// </summary>
internal readonly record struct EmbyCredential(
    string User,
    string UserId,
    string Token,
    string ServerId,
    string ServerPath,
    string DeviceId)
{
    /// <summary>
    /// Longest accepted field. Emby's own tokens are 32 hex characters; this is generous for
    /// a field a hand-written entry might carry, and short enough that a pasted document is
    /// refused rather than stored.
    /// </summary>
    internal const int MaxFieldLength = 512;

    /// <summary>True when everything a request needs is present, which is what "signed in" means.</summary>
    internal bool IsUsable =>
        !string.IsNullOrEmpty(User)
        && !string.IsNullOrEmpty(UserId)
        && !string.IsNullOrEmpty(Token)
        && !string.IsNullOrEmpty(ServerPath);

    /// <summary>True when every stored field fits the limit.</summary>
    internal bool IsWithinLimits =>
        User.Length <= MaxFieldLength
        && UserId.Length <= MaxFieldLength
        && Token.Length <= MaxFieldLength
        && ServerId.Length <= MaxFieldLength
        && ServerPath.Length <= MaxFieldLength;

    /// <summary>
    /// The same identity for one source, with the device id this app reports to that server.
    ///
    /// <para>Carried rather than derived at the call site for the reason
    /// <see cref="JellyfinCredential.ForSource"/> records: the authorization header needs the
    /// device id on every request, and deriving it inside the transport left the transport
    /// with no source id - which produced one device id for every source, silently.</para>
    /// </summary>
    internal EmbyCredential ForSource(Guid sourceId) =>
        this with { DeviceId = EmbyClient.DeviceIdFor(sourceId) };

    /// <summary>
    /// The server identity this token was minted for: scheme, host, port and Base URL path.
    ///
    /// <para>Derived from the server VALUE at sign-in rather than hand-assembled at the call
    /// site, so the string compared here is the string stored, character for character. It is
    /// <see cref="EmbyServer.CanonicalPath"/> - the same composition the stored root uses - which
    /// is what keeps a default port from making two spellings of one server compare unequal.</para>
    /// </summary>
    internal static string IdentityOf(EmbyServer? server) =>
        server is null ? string.Empty : server.CanonicalPath;

    /// <summary>
    /// True when this token may be presented to the server at <paramref name="server"/>.
    ///
    /// <para><b>Compared ordinally, after the host is folded.</b> The authority is already
    /// lower-cased by <see cref="EmbyServer.Authority"/>, because DNS is case-insensitive, so the
    /// only case left in the string belongs to the PATH - and an HTTP path is case-sensitive.
    /// <see cref="StringComparison.OrdinalIgnoreCase"/> here mixed <c>https://host/Media/</c> with
    /// <c>https://host/media/</c>, which are two deployments behind a case-sensitive proxy, and
    /// offered one's token to the other.</para>
    /// </summary>
    internal bool AppliesTo(EmbyServer? server) =>
        server is not null
        && !string.IsNullOrEmpty(ServerPath)
        && string.Equals(ServerPath, IdentityOf(server), StringComparison.Ordinal);

    /// <summary>
    /// True when this token still names the account the record is configured for.
    ///
    /// <para>Used where a record carries an account id (see
    /// <see cref="RemoteMediaSource.EmbyUserId"/>): a re-sign-in as somebody else, or a
    /// session left over from another account, must report "sign in again" rather than browse
    /// as the account the token actually belongs to.</para>
    /// </summary>
    internal bool MatchesAccount(string? userId) =>
        !string.IsNullOrEmpty(userId)
        && string.Equals(UserId, userId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the server that issued this token is still the one the record names.
    ///
    /// <para><b>Why an address match is not enough.</b> A Docker container rebuilt behind one
    /// hostname answers on the same address with a different <c>ServerId</c> and knows nothing
    /// about the old token population. The record keeps the server id the sign-in reported (see
    /// <see cref="RemoteMediaSource.EmbyServerId"/>), so the two can be compared without a
    /// request - and a mismatch means the stored session cannot be shown as "signed in".</para>
    ///
    /// <para>The check passes when the record has not recorded a server id: older records,
    /// hand-written ones and a server that declined to report one must not be turned into
    /// "sign in again" by a field that is only informational.</para>
    /// </summary>
    internal bool MatchesServer(string? recordedServerId) =>
        string.IsNullOrEmpty(recordedServerId)
        || (ServerId.Length > 0
            && string.Equals(ServerId, recordedServerId, StringComparison.OrdinalIgnoreCase));
}
