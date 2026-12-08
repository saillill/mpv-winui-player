using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The authority one Emby playback relay was opened under, in a form that can be compared
/// against the state on screen later: the source record as it was when the relay started,
/// and the session token the relay's closure carries.
///
/// <para><b>Why a value and not a closure over the page.</b> A relay is a loopback socket
/// that lives past the click which opened it, and the question "may this socket still
/// fetch that file" has to be answerable from two places that must not disagree: the next
/// forward on the relay's own thread, and the page after a save changed the sources. Both
/// ask the same comparison, so it is written once, here, over two records - and it is a
/// pure function over them, which is why the five transitions that end a grant can be
/// asserted without a socket, a window or a credential store.</para>
///
/// <para><b>What a grant is, exactly.</b> A source that is still configured under the same
/// id, the same protocol, the same address (including Emby's Base URL path) and the same
/// account and server identity, plus the session that was current when the relay started.
/// Anything else ends it:</para>
/// <list type="bullet">
/// <item>the source was removed - there is no record left to compare, so
/// <see cref="StillHolds"/> is false for a null <paramref name="current"/>;</item>
/// <item>the address or the Base URL path was edited - a different deployment, and the
/// stream URL the relay holds was composed from the old one;</item>
/// <item>the protocol was switched away from Emby - the record now names something else
/// entirely;</item>
/// <item>the record was signed in as another account, or answered by a reinstalled server
/// under one address - both of those are the "old account's authority must not cross into
/// the new account" rule, and both are visible in the record's own fields;</item>
/// <item>the stored token was replaced - the closure still holds the PREVIOUS token, and a
/// socket that keeps presenting a replaced credential is exactly the leak a re-sign-in is
/// supposed to end.</item>
/// </list>
///
/// <para><b>What a grant is not.</b> It is not the display name and not the set of
/// libraries: renaming a source or moving it between music and video says nothing about
/// whose stream this is, so neither ends a playback that is already running. That is the
/// same line <see cref="RemoteMediaSource.HasSameBinding"/> draws, and this type calls it
/// rather than restating the field list.</para>
///
/// <para><b>The token never leaves this value.</b> It is held so that a replaced token can
/// be recognised, it is compared ordinally, and this type's generated <c>ToString</c> is
/// never called on a live value - the same rule <see cref="EmbyCredential"/> carries.</para>
/// </summary>
internal readonly record struct EmbyRelayAuthority(RemoteMediaSource Source, string Token)
{
    /// <summary>The source id, which is also what the relay reports as its owner.</summary>
    internal Guid SourceId => Source.Id;

    /// <summary>
    /// The authority one relay is being opened under, or null when either half is not one.
    ///
    /// <para>Null rather than an exception: both halves are already validated by the time a
    /// playback gets this far (<see cref="EmbySessionFor"/> only answers with a session that
    /// belongs to this source), and a value type that refused to be built would turn a
    /// coding mistake into a crash in a playback path.</para>
    /// </summary>
    internal static EmbyRelayAuthority? For(RemoteMediaSource? source, EmbyCredential? session) =>
        source is { IsEmby: true } && session is { IsUsable: true } usable
            ? new EmbyRelayAuthority(source, usable.Token)
            : null;

    /// <summary>
    /// True when this grant still describes the source and the session as they are now.
    ///
    /// <para><b>Both halves are required and both are asked.</b> The record covers the
    /// address, the protocol, the account and the server identity (see
    /// <see cref="RemoteMediaSource.HasSameBinding"/>); the session covers the token, which
    /// the record deliberately never holds. A caller that could only produce one of the two -
    /// a background thread that cannot read the credential store, say - must pass null and
    /// get false rather than be told the grant survives on half the evidence.</para>
    /// </summary>
    internal bool StillHolds(RemoteMediaSource? current, EmbyCredential? currentSession) =>
        Source.HasSameBinding(current)
        && !string.IsNullOrEmpty(Token)
        && currentSession is { IsUsable: true } session
        && string.Equals(session.Token, Token, StringComparison.Ordinal);
}
