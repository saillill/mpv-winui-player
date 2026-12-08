using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The authority one Plex playback relay was opened under, in a form that can be compared
/// against the state on screen later: the source record as it was when the relay started, the
/// token the relay's closure carries, and the revision of that token configuration.
///
/// <para><b>Why a value and not a closure over the page.</b> The same reasoning
/// <see cref="EmbyRelayAuthority"/> records. A relay is a loopback socket that lives past the
/// click which opened it, and the question "may this socket still fetch that file" has to be
/// answerable from two places that must not disagree: the next forward on the relay's own
/// thread, and the page after a save changed the sources. Both ask the same comparison, so it is
/// written once, here, over two records - and it is a pure function over them, which is why the
/// transitions that end a grant can be asserted without a socket, a window or a credential
/// store.</para>
///
/// <para><b>What a grant is, exactly.</b> A source that is still configured under the same id,
/// the same protocol, the same address (including Plex's Base URL path) and the same server
/// identity, plus the token configuration that was current when the relay started. Anything
/// else ends it:</para>
/// <list type="bullet">
/// <item>the source was removed - there is no record left to compare, so
/// <see cref="StillHolds"/> is false for a null <paramref name="current"/>;</item>
/// <item>the address or the Base URL path was edited - a different deployment, and the stream
/// URL the relay holds was composed from the old one;</item>
/// <item>the protocol was switched away from Plex - the record now names something else
/// entirely;</item>
/// <item>a different server answered on one address (a rebuilt container) - the record's
/// <c>machineIdentifier</c> changed, and the items the relay's URL names do not exist there;
/// </item>
/// <item>the stored token was replaced - the closure still holds the PREVIOUS token, and a
/// socket that keeps presenting a replaced credential is exactly the leak a token change is
/// supposed to end. Recognised by <see cref="Revision"/> (a non-secret random id minted with
/// that configuration) and then confirmed against the token itself.</item>
/// </list>
///
/// <para><b>What a grant is not.</b> It is not the display name and not the set of libraries:
/// renaming a source or moving it between music and video says nothing about whose stream this
/// is. That is the same line <see cref="RemoteMediaSource.HasSameBinding"/> draws, and this type
/// calls it rather than restating the field list.</para>
///
/// <para><b>The token never leaves this value.</b> It is held so a replaced token can be
/// recognised, it is compared ordinally, and this type's generated <c>ToString</c> is never
/// called on a live value - the same rule <see cref="PlexCredential"/> carries.</para>
/// </summary>
internal readonly record struct PlexRelayAuthority(
    RemoteMediaSource Source,
    string Token,
    string Revision)
{
    /// <summary>The source id, which is also what the relay reports as its owner.</summary>
    internal Guid SourceId => Source.Id;

    /// <summary>
    /// The authority one relay is being opened under, or null when either half is not one.
    ///
    /// <para>Null rather than an exception: both halves are already validated by the time a
    /// playback gets this far (<c>PlexSessionFor</c> only answers with a credential that belongs
    /// to this source), and a value type that refused to be built would turn a coding mistake
    /// into a crash in a playback path.</para>
    /// </summary>
    internal static PlexRelayAuthority? For(RemoteMediaSource? source, PlexCredential? session) =>
        source is { IsPlex: true } && session is { IsUsable: true } usable
            ? new PlexRelayAuthority(source, usable.Token, usable.Revision)
            : null;

    /// <summary>
    /// True when this grant still describes the source and the token as they are now.
    ///
    /// <para><b>Both halves are required and both are asked.</b> The record covers the address,
    /// the protocol, the account surface and the server identity (see
    /// <see cref="RemoteMediaSource.HasSameBinding"/>); the credential covers the revision and
    /// the token, which the record deliberately never holds. A caller that could only produce
    /// one of the two - a background thread that cannot read the credential store, say - must
    /// pass null and get false rather than be told the grant survives on half the evidence.</para>
    /// </summary>
    internal bool StillHolds(RemoteMediaSource? current, PlexCredential? currentSession) =>
        Source.HasSameBinding(current)
        && !string.IsNullOrEmpty(Token)
        && currentSession is { IsUsable: true } session
        && string.Equals(session.Revision, Revision, StringComparison.Ordinal)
        && string.Equals(session.Token, Token, StringComparison.Ordinal);
}
