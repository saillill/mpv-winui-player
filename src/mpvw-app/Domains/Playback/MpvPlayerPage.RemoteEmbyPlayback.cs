using System;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Playing an Emby item: resolve the server's stream URL, then hand the player a relay URL
/// rather than the token.
///
/// <para><b>Why the token may not go to mpv.</b> The measurement the WebDAV round recorded is
/// about mpv rather than about any one protocol: mpv re-sends a per-file
/// <c>Authorization</c> header to whatever origin a 302 names (measured with two servers on two
/// ports - the second received the same value), disabling redirects to stop it also breaks
/// legitimate ones, and at <c>all=v</c> mpv logs the header verbatim. An Emby session token is
/// the same kind of secret on the same kind of journey, so it gets the same treatment: the
/// player only ever talks to <c>127.0.0.1</c>, and the credential stays in this process.</para>
///
/// <para><b>One relay for every protocol that has a secret.</b> <see cref="RemoteRelay"/> is the
/// engine the WebDAV and Jellyfin paths already use, so the rules - loopback only, per-session
/// token, one target, Range forwarded, redirects refused, the ephemeral URL pruned out of mpv's
/// recent list on dispose - exist once and cannot drift. The Emby-specific part is one closure
/// that writes the two documented headers.</para>
///
/// <para><b>An Emby grant has a lifetime, and it is shorter than a socket's.</b> Resolving a
/// stream is an <c>await</c>, and so is retiring the previous relay: the account can be switched,
/// the source repointed, the protocol changed, the server replaced, the token replaced or the
/// source removed while either of them is in flight, and the answer that comes back is about the
/// authority that asked. <see cref="EmbyRelayAuthority"/> is that authority written down as a
/// value, and it is used three times:</para>
/// <list type="bullet">
/// <item>once after each <c>await</c>, so a playback whose authority changed is never started -
/// it reports "sign in again" instead of spending a grant the new state never issued;</item>
/// <item>as the relay's owner, so every forwarded request re-asks before it goes out and a relay
/// whose source changed answers 410 and contacts nothing (see
/// <see cref="RemoteRelay.TryStart(Uri?, RemoteRelayHeaders?, object, Func{object, bool})"/>);
/// </item>
/// <item>as the record the page checks after a save, so the relay for a source that was edited or
/// removed is closed rather than merely unused.</item>
/// </list>
///
/// <para><b>Nothing here reads a WinUI element.</b> The relay's predicate runs on a socket
/// thread, so the only state it touches is the source list (replaced wholesale, never mutated in
/// place) and the credential store, and everything it decides is decided by
/// <see cref="EmbyRelayAuthority.StillHolds"/>.</para>
///
/// <para><b>Direct Stream is the only thing offered.</b> The URL asked for is
/// <c>?static=true</c>, which Emby's documentation describes as the file served statically with
/// client-side seeking (it calls this "Direct Stream"; "Direct Play" there means reading the
/// server's own file system, which this app does not do). A server that answers "this cannot be
/// direct played" produces a sentence rather than a transcode.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// The authority the relay currently on <see cref="_webDavRelay"/> was opened under, or null
    /// when that relay was not started for an Emby playback.
    ///
    /// <para>Kept beside the relay rather than inside it because the page is what answers "is
    /// this still the current source" - the relay only asks. Cleared wherever the relay is
    /// retired, so the two cannot disagree about whether an Emby grant is outstanding.</para>
    /// </summary>
    private EmbyRelayAuthority? _embyRelayAuthority;

    /// <summary>
    /// Plays one Emby item from the normal media entry.
    ///
    /// <para>The entry point is deliberately the same call the SMB, WebDAV, Jellyfin and local
    /// paths use (<c>_mediaPlayer.OpenAsync</c>): "play from the normal media entry" is a
    /// requirement, and a second player path would be a second place for the playing marker,
    /// the surface request and the error reporting to drift.</para>
    /// </summary>
    private async Task PlayEmbyItemAsync(LibraryEntry entry, RemoteMediaSource source)
    {
        if (_tornDown || !EmbyIdentity.TryParse(entry.Path, out var owner, out var itemId))
            return;

        if (owner != source.Id)
        {
            // The card names another source: routing it by path would have found that one, so
            // this only happens if two lists disagreed. Refused rather than played, because the
            // item id would then be resolved against the wrong server.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryEmbyOutOfServer,
                string.Empty);

            return;
        }

        var credential = EmbySessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryEmbySignInNeeded,
                string.Empty);

            return;
        }

        // The kind comes from the card's own flag, which was set from the SERVER's item type -
        // never from a file extension, because an Emby identity has none.
        var kind = entry.IsVideo ? EmbyMediaKind.Video : EmbyMediaKind.Audio;

        // The grant this attempt spends is captured HERE, before the first await, out of the
        // original record and the original session - and every check below asks whether THAT
        // grant still holds, never whether some newer grant would. A re-read would answer "the
        // state is self-consistent", which is true after any edit: the resolve in flight was
        // asked of the old address and can come back with a URL for it, and pairing that URL
        // with a credential read after the edit is how an old deployment's answer would stream
        // under a new account.
        if (EmbyRelayAuthority.For(source, session) is not { } authority)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryEmbySignInNeeded,
                string.Empty);

            return;
        }

        var playback = await EmbyClient.ResolveStreamAsync(
            source.EmbyServer,
            session,
            source.EmbyUserId,
            itemId,
            kind,
            RemoteMediaServerTimeout);

        if (_tornDown)
            return;

        // FIRST re-check, after the resolve. An account switch, a repointed root, a replaced
        // server, a protocol change, a replaced token or a source that was removed all arrive
        // here as "this answer is not mine any more" - and the honest answer is to say so rather
        // than to start a playback the new state never authorised.
        if (!EmbyPlaybackAuthorityStillHolds(authority))
            return;

        if (!playback.IsUsable)
        {
            ReportEmbyPlaybackFailure(playback.Status, session, authority.Source);

            return;
        }

        // Serialized with the WebDAV and Jellyfin paths: one relay per page, and disposing the
        // previous one while a new load is starting is a race the player would see as a
        // connection reset.
        await RetireRelayAsync();

        if (_tornDown)
            return;

        // SECOND re-check, after the retire, and against the SAME grant as the first one.
        // Disposing the previous relay is an await too, and it is a long one when that relay has
        // a request in flight: an edit, a sign-out or a removal that landed while it ran would
        // otherwise be spent here, on a socket opened for the state that has just been replaced.
        // The check is not rebuilt from the page's current records - that would only prove the
        // new state agrees with itself, and would let this attempt carry on with a URL resolved
        // for the old address.
        if (!EmbyPlaybackAuthorityStillHolds(authority))
            return;

        // Both headers are built from the session the resolve used, not from one read now: the
        // relay must present the credential the grant was recorded with, or the very first
        // forwarded request would fail the predicate the relay was started under.
        var headers = new RemoteRelayHeaders(request =>
        {
            request.Headers.TryAddWithoutValidation(
                "Authorization",
                EmbyClient.AuthorizationHeader(session.Token, session.UserId, session.DeviceId));

            request.Headers.TryAddWithoutValidation(
                "X-Emby-Token", EmbyClient.EscapeHeaderValue(session.Token));
        });

        // The relay is told which grant it belongs to. That is what lets a later authority change
        // stop it: a relay whose closure still holds the previous account's token would otherwise
        // be an open loopback port still able to fetch the previous account's stream.
        var relay = RemoteRelay.TryStart(
            playback.Uri,
            headers,
            authority,
            EmbyRelayOwnerStillAuthorised);

        if (relay is null)
        {
            // No loopback socket. Playing the URL directly would send no token, and whether that
            // works depends on a server's local-network policy this app cannot see. Saying so is
            // better than a playback whose authority is undefined.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryDavRelayFailed,
                string.Empty);

            return;
        }

        if (_tornDown)
        {
            // The page went away between the second check and the socket: close what was just
            // opened rather than leaving a port behind for a playback nobody can see.
            await relay.DisposeAsync();

            return;
        }

        _webDavRelay = relay;
        _webDavRelayUrl = relay.Url.AbsoluteUri;
        _embyRelayAuthority = authority;

        PlayChain.Note(
            "emby",
            $"play item={itemId} container={playback.Container} relayed=True directStream=True");

        await _mediaPlayer.OpenAsync(new FileItem(relay.Url.AbsoluteUri, FileType.Url));
    }

    /// <summary>
    /// True while the grant one in-flight playback attempt was captured under still holds, or
    /// false after reporting why the attempt cannot continue.
    ///
    /// <para><b>Asked twice, against one captured value.</b> Both the resolve and the retire are
    /// awaits, and either can outlive the click that started them. Asking "does the grant I
    /// started with still hold" is the only question whose answer says whether THIS attempt is
    /// still authorised; rebuilding a grant from the records as they are now would answer a
    /// different question - whether the new state is self-consistent - and would be true after
    /// every edit, including the one that repointed the address.</para>
    ///
    /// <para>The source is looked up by the authority's own id so a protocol switch or a removal
    /// arrives as a null (or non-Emby) record, which <see cref="EmbyRelayAuthority.StillHolds"/>
    /// rejects rather than trusts.</para>
    /// </summary>
    private bool EmbyPlaybackAuthorityStillHolds(EmbyRelayAuthority authority)
    {
        var current = CurrentEmbySource(authority.SourceId);

        if (authority.StillHolds(current, EmbySessionFor(current)))
            return true;

        ShowPlaybackInfoBar(
            Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
            AppContext.AppLang.RemoteLibraryEmbySignInNeeded,
            string.Empty);

        return false;
    }

    /// <summary>
    /// The source as the page currently holds it, or null when it is no longer configured.
    ///
    /// <para>Read from <see cref="_remoteSources"/> - the list the last refresh installed - rather
    /// than from the record the caller was handed: the caller's record is a snapshot of the
    /// moment the person clicked, and the point of asking is to find out whether that moment is
    /// still the current one.</para>
    /// </summary>
    private RemoteMediaSource? CurrentEmbySource(Guid id)
    {
        foreach (var candidate in _remoteSources)
        {
            if (candidate.Id == id)
                return candidate.IsEmby ? candidate : null;
        }

        return null;
    }

    /// <summary>
    /// True while the grant a relay was opened under still holds, asked before every forwarded
    /// request.
    ///
    /// <para><b>What it adds over "the id is still configured".</b> The id alone says nothing
    /// about whose stream this is: editing one source onto another account, another address,
    /// another Base URL path or another protocol keeps the id, and replacing the stored token
    /// keeps everything except the token. All of those are the same event to this method - the
    /// grant recorded at start no longer describes the source - and the answer is that the relay
    /// must not forward, so the previous account's credential stops travelling without waiting
    /// for the page to notice.</para>
    ///
    /// <para><b>Runs on the relay's socket thread.</b> It reads the source list and the
    /// credential store, and touches no WinUI element: a predicate that reached the page's
    /// controls from there would be a cross-thread access on a background thread, which is the
    /// one thing this path must not do.</para>
    /// </summary>
    private bool EmbyRelayOwnerStillAuthorised(object candidate)
    {
        if (candidate is not EmbyRelayAuthority authority)
            return false;

        var current = CurrentEmbySource(authority.SourceId);

        if (authority.StillHolds(current, EmbySessionFor(current)))
            return true;

        // Once, per refusal: a relay can be asked several times before the player gives up, and a
        // line per request would turn one edit into a wall of log. The credential itself is never
        // interpolated - only the source id, which is not a secret.
        _logger.Warn(
            $"emby relay refused: source {authority.SourceId:D} is no longer the authority it was opened for");

        return false;
    }

    /// <summary>
    /// Closes the Emby playback relay when the authority it was opened under no longer holds.
    ///
    /// <para><b>Why a hook and not only the predicate.</b> The predicate is the guard, not the
    /// cleanup: it stops the credential travelling, but the port stays open until the idle
    /// timeout unless somebody closes it. Called after the sources are saved and after a refresh
    /// installs them, so an edit that ended a grant also ends its socket.</para>
    /// </summary>
    private void RetireEmbyRelayIfAuthorityGone()
    {
        if (_embyRelayAuthority is not { } authority)
            return;

        var current = CurrentEmbySource(authority.SourceId);

        if (authority.StillHolds(current, EmbySessionFor(current)))
            return;

        RetireRelayAsync().FireAndForget(OnException);
    }

    /// <summary>
    /// The two sentences an unusable playback deserves, and the retry they imply.
    ///
    /// <para><b>A refused token is not the same as a file that cannot be streamed.</b> The first
    /// sends a person to the sign-in control and is reported as a warning, because nothing is
    /// wrong with the file; the second is about the FILE and is reported as an error. Everything
    /// else is the manager's vocabulary.</para>
    /// </summary>
    private void ReportEmbyPlaybackFailure(
        EmbyStatus status,
        EmbyCredential session,
        RemoteMediaSource source)
    {
        _ = session;
        _ = source;

        ShowPlaybackInfoBar(
            Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
            StatusTextForEmby(status),
            string.Empty);
    }
}
