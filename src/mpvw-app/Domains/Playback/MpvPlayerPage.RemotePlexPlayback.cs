using System;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.AppModel;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Playing a Plex item: resolve the server's part URL, then hand the player a relay URL rather
/// than the token.
///
/// <para><b>Why the token may not go to mpv.</b> The measurement the WebDAV round recorded is
/// about mpv rather than about any one protocol: mpv re-sends a per-file <c>Authorization</c>
/// header to whatever origin a 302 names, disabling redirects to stop it also breaks legitimate
/// ones, and at <c>all=v</c> mpv logs the header verbatim. A Plex token is the same kind of
/// secret on the same journey - and PMS accepts it as a QUERY argument too, which is the one
/// transport this client never uses - so it gets the same treatment: the player only ever talks
/// to <c>127.0.0.1</c>, and the credential stays in this process.</para>
///
/// <para><b>One relay for every protocol that has a secret.</b> <see cref="RemoteRelay"/> is the
/// engine the WebDAV, Jellyfin and Emby paths already use, so the rules - loopback only,
/// per-session token, one target, Range forwarded, redirects refused, the ephemeral URL pruned out
/// of mpv's recent list on dispose - exist once and cannot drift. The Plex-specific part is one
/// closure that writes <c>X-Plex-Token</c>.</para>
///
/// <para><b>A Plex grant has a lifetime, and it is shorter than a socket's.</b> Resolving a stream
/// is an <c>await</c>, and so is retiring the previous relay: the address can be edited, the
/// protocol changed, the token replaced, the server replaced or the source removed while either is
/// in flight, and the answer that comes back is about the authority that asked.
/// <see cref="PlexRelayAuthority"/> is that authority written down as a value, and it is used in
/// the three places <see cref="EmbyRelayAuthority"/> documents: after each <c>await</c>, as the
/// relay's owner so every forwarded request re-asks, and as the record the page checks after a
/// save so the relay for an edited source is closed rather than merely unused.</para>
///
/// <para><b>Original bytes are the only thing offered.</b> The URL is the part key the server
/// reported under <c>/library/parts/</c>, resolved against the configured Base URL. A transcode
/// (<c>/video/:/transcode/…</c>) is not built and an item with no library part produces a
/// sentence rather than a stream.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// The authority the relay currently on <see cref="_webDavRelay"/> was opened under, or null
    /// when that relay was not started for a Plex playback.
    ///
    /// <para>Kept beside the relay rather than inside it because the page is what answers "is this
    /// still the current source" - the relay only asks. Cleared wherever the relay is retired, so
    /// the two cannot disagree about whether a Plex grant is outstanding.</para>
    /// </summary>
    private PlexRelayAuthority? _plexRelayAuthority;

    /// <summary>
    /// Plays one Plex item from the normal media entry.
    ///
    /// <para>The entry point is deliberately the same call the SMB, WebDAV, Jellyfin, Emby and
    /// local paths use (<c>_mediaPlayer.OpenAsync</c>): "play from the normal media entry" is a
    /// requirement, and a second player path would be a second place for the playing marker, the
    /// surface request and the error reporting to drift.</para>
    /// </summary>
    private async Task PlayPlexItemAsync(LibraryEntry entry, RemoteMediaSource source)
    {
        if (_tornDown || !PlexLevel.TryFromPath(entry.Path, out var owner, out var level))
            return;

        if (owner != source.Id)
        {
            // The card names another source: routing it by path would have found that one, so this
            // only happens if two lists disagreed. Refused rather than played, because the
            // ratingKey would then be resolved against the wrong server.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryPlexOutOfServer,
                string.Empty);

            return;
        }

        // A SECTION cannot be played: it is a place. Reaching here means a card lost its folder
        // flag, and resolving a "stream" for a section id would ask the server for an item that
        // does not exist.
        if (level.IsSection)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryPlexNoPart,
                string.Empty);

            return;
        }

        var credential = PlexSessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryPlexTokenNeeded,
                string.Empty);

            return;
        }

        // The grant this attempt spends is captured HERE, before the first await, out of the
        // original record and the original credential - and every check below asks whether THAT
        // grant still holds, never whether some newer one would. A re-read would answer "the state
        // is self-consistent", which is true after any edit: the resolve in flight was asked of
        // the old address and can come back with a URL for it, and pairing that URL with a token
        // read after the edit is how an old deployment's answer would stream under a new one.
        if (PlexRelayAuthority.For(source, session) is not { } authority)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryPlexTokenNeeded,
                string.Empty);

            return;
        }

        var playback = await PlexClient.ResolveStreamAsync(
            source.PlexServer,
            session,
            session.Token,
            source.Id,
            level.Id,
            RemoteMediaServerTimeout);

        if (_tornDown)
            return;

        // FIRST re-check, after the resolve.
        if (!PlexPlaybackAuthorityStillHolds(authority))
            return;

        if (!playback.IsUsable)
        {
            ReportPlexPlaybackFailure(playback.Status);

            return;
        }

        // Serialized with the other protocols' paths: one relay per page, and disposing the
        // previous one while a new load is starting is a race the player would see as a
        // connection reset.
        await RetireRelayAsync();

        if (_tornDown)
            return;

        // SECOND re-check, after the retire, and against the SAME grant as the first one.
        // Disposing the previous relay is an await too, and it is a long one when that relay has a
        // request in flight: an edit, a token replacement or a removal that landed while it ran
        // would otherwise be spent here, on a socket opened for the state that has just been
        // replaced.
        if (!PlexPlaybackAuthorityStillHolds(authority))
            return;

        // Built from the credential the resolve used, not from one read now: the relay must
        // present the token the grant was recorded with, or the very first forwarded request would
        // fail the predicate the relay was started under.
        var headers = new RemoteRelayHeaders(request =>
            request.Headers.TryAddWithoutValidation("X-Plex-Token", PlexClient.Sanitize(session.Token)));

        // The relay is told which grant it belongs to. That is what lets a later authority change
        // stop it: a relay whose closure still holds the previous token would otherwise be an open
        // loopback port still able to fetch the previous server's stream.
        var relay = RemoteRelay.TryStart(
            playback.Uri,
            headers,
            authority,
            PlexRelayOwnerStillAuthorised);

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
        _plexRelayAuthority = authority;

        // The part's ROUTE, never its file path: /library/parts/{id}/{file} names a library
        // object, while the file attribute names a directory on the server's disk. The log line
        // says which one was used, and says nothing about the token.
        PlayChain.Note(
            "plex",
            $"play item={level.Id} container={playback.Container} relayed=True part=True");

        await _mediaPlayer.OpenAsync(new FileItem(relay.Url.AbsoluteUri, FileType.Url));
    }

    /// <summary>
    /// True while the grant one in-flight playback attempt was captured under still holds, or
    /// false after reporting why the attempt cannot continue.
    ///
    /// <para><b>Asked twice, against one captured value.</b> Both the resolve and the retire are
    /// awaits, and either can outlive the click that started them. Asking "does the grant I started
    /// with still hold" is the only question whose answer says whether THIS attempt is still
    /// authorised; rebuilding a grant from the records as they are now would answer a different
    /// question - whether the new state is self-consistent - and would be true after every edit,
    /// including the one that repointed the address.</para>
    /// </summary>
    private bool PlexPlaybackAuthorityStillHolds(PlexRelayAuthority authority)
    {
        var current = CurrentPlexSource(authority.SourceId);

        if (authority.StillHolds(current, PlexSessionFor(current)))
            return true;

        ShowPlaybackInfoBar(
            Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
            AppContext.AppLang.RemoteLibraryPlexTokenNeeded,
            string.Empty);

        return false;
    }

    /// <summary>
    /// The source as the page currently holds it, or null when it is no longer configured.
    ///
    /// <para>Read from <see cref="_remoteSources"/> - the list the last refresh installed - rather
    /// than from the record the caller was handed: the caller's record is a snapshot of the moment
    /// the person clicked, and the point of asking is to find out whether that moment is still the
    /// current one.</para>
    /// </summary>
    private RemoteMediaSource? CurrentPlexSource(Guid id)
    {
        foreach (var candidate in _remoteSources)
        {
            if (candidate.Id == id)
                return candidate.IsPlex ? candidate : null;
        }

        return null;
    }

    /// <summary>
    /// True while the grant a relay was opened under still holds, asked before every forwarded
    /// request.
    ///
    /// <para><b>What it adds over "the id is still configured".</b> The id alone says nothing about
    /// whose stream this is: editing one source onto another address, another Base URL path,
    /// another protocol or another server identity keeps the id, and replacing the stored token
    /// keeps everything except the token. All of those are the same event to this method - the
    /// grant recorded at start no longer describes the source - and the answer is that the relay
    /// must not forward, so the previous token stops travelling without waiting for the page to
    /// notice.</para>
    ///
    /// <para><b>Runs on the relay's socket thread.</b> It reads the source list and the credential
    /// store, and touches no WinUI element: a predicate that reached the page's controls from there
    /// would be a cross-thread access on a background thread, which is the one thing this path must
    /// not do.</para>
    /// </summary>
    private bool PlexRelayOwnerStillAuthorised(object candidate)
    {
        if (candidate is not PlexRelayAuthority authority)
            return false;

        var current = CurrentPlexSource(authority.SourceId);

        if (authority.StillHolds(current, PlexSessionFor(current)))
            return true;

        // Once, per refusal: a relay can be asked several times before the player gives up, and a
        // line per request would turn one edit into a wall of log. The token is never
        // interpolated - only the source id, which is not a secret.
        _logger.Warn(
            $"plex relay refused: source {authority.SourceId:D} is no longer the authority it was opened for");

        return false;
    }

    /// <summary>
    /// Closes the Plex playback relay when the authority it was opened under no longer holds.
    ///
    /// <para><b>Why a hook and not only the predicate.</b> The predicate is the guard, not the
    /// cleanup: it stops the token travelling, but the port stays open until the idle timeout
    /// unless somebody closes it. Called after the sources are saved and after a refresh installs
    /// them, so an edit that ended a grant also ends its socket.</para>
    /// </summary>
    private void RetirePlexRelayIfAuthorityGone()
    {
        if (_plexRelayAuthority is not { } authority)
            return;

        var current = CurrentPlexSource(authority.SourceId);

        if (authority.StillHolds(current, PlexSessionFor(current)))
            return;

        RetireRelayAsync().FireAndForget(OnException);
    }

    /// <summary>
    /// The sentence an unusable playback deserves.
    ///
    /// <para><b>A refused token is not the same as an item with no part.</b> The first sends a
    /// person to the token box and is reported as a warning, because nothing is wrong with the
    /// item; the second is about the ITEM. Everything else is the manager's vocabulary.</para>
    /// </summary>
    private void ReportPlexPlaybackFailure(PlexStatus status)
    {
        ShowPlaybackInfoBar(
            Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
            StatusTextForPlex(status),
            string.Empty);
    }
}
