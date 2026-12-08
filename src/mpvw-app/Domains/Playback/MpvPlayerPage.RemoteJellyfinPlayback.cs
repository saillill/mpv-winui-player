using System;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Playing a Jellyfin item: resolve the server's stream URL, then hand the player a relay
/// URL rather than the token.
///
/// <para><b>Why the token may not go to mpv.</b> The same measurement the WebDAV round
/// recorded, and it is about mpv rather than about WebDAV: mpv re-sends a per-file
/// <c>Authorization</c> header to whatever origin a 302 names (measured with two servers on
/// two ports - the second received the same value), disabling redirects to stop it also
/// breaks legitimate ones, and at <c>all=v</c> mpv logs the header verbatim. A Jellyfin
/// session token is the same kind of secret on the same kind of journey, so it gets the same
/// treatment: the player only ever talks to <c>127.0.0.1</c>, and the credential stays in
/// this process.</para>
///
/// <para><b>One relay for both protocols.</b> <see cref="RemoteRelay"/> is the engine the
/// WebDAV path now also uses, so the rules - loopback only, per-session token, one target,
/// Range forwarded, redirects refused, the ephemeral URL pruned out of mpv's recent list on
/// dispose - exist once and cannot drift between two copies. The Jellyfin-specific part is
/// one closure that writes the <c>Authorization</c> header.</para>
///
/// <para><b>Direct play is the only thing offered.</b> The URL asked for is
/// <c>?static=true</c>, which measured as the original bytes with a 206 to a range request.
/// A server that answers "this cannot be direct played" produces a sentence rather than a
/// transcode, because a transcode would be neither seekable the same way nor the file the
/// person owns, and building one would be a feature this app does not have.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// Plays one Jellyfin item from the normal media entry.
    ///
    /// <para>The entry point is deliberately the same call the SMB, WebDAV and local paths
    /// use (<c>_mediaPlayer.OpenAsync</c>): "play from the normal media entry" is a
    /// requirement, and a second player path would be a second place for the playing marker,
    /// the surface request and the error reporting to drift.</para>
    /// </summary>
    private async Task PlayJellyfinItemAsync(LibraryEntry entry, RemoteMediaSource source)
    {
        if (_tornDown || !JellyfinIdentity.TryParse(entry.Path, out var owner, out var itemId))
            return;

        if (owner != source.Id)
        {
            // The card names another source: routing it by path would have found that one,
            // so this only happens if two lists disagreed. Refused rather than played, because
            // the item id would then be resolved against the wrong server.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryJellyfinOutOfServer,
                string.Empty);

            return;
        }

        var credential = JellyfinSessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded,
                string.Empty);

            return;
        }

        var kind = entry.IsVideo ? JellyfinMediaKind.Video : JellyfinMediaKind.Audio;

        var playback = await JellyfinClient.ResolveStreamAsync(
            source.JellyfinServer,
            session,
            source.JellyfinUserId,
            itemId,
            kind,
            RemoteMediaServerTimeout);

        if (_tornDown)
            return;

        if (!playback.IsUsable)
        {
            // Two sentences, because they send a person to two different places: "sign in
            // again" is the account, and "cannot be played here" is the file.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                playback.Status == JellyfinStatus.Malformed
                    ? AppContext.AppLang.RemoteLibraryJellyfinNeedsTranscode
                    : StatusTextForJellyfin(playback.Status),
                string.Empty);

            return;
        }

        // Serialized with the WebDAV path: one relay per page, and disposing the previous one
        // while a new load is starting is a race the player would see as a connection reset.
        await RetireRelayAsync();

        var headers = new RemoteRelayHeaders(request => request.Headers.TryAddWithoutValidation(
            "Authorization",
            JellyfinClient.AuthorizationHeader(session.Token, session.DeviceId)));

        var relay = RemoteRelay.TryStart(playback.Uri, headers);

        if (relay is null)
        {
            // No loopback socket. Playing the URL directly would send no token - and the
            // measured stream route answers even without one, so it might silently work on
            // one server and 401 on the next. Saying so is better than a playback whose
            // authority depends on a server's local-network policy.
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryDavRelayFailed,
                string.Empty);

            return;
        }

        _webDavRelay = relay;
        _webDavRelayUrl = relay.Url.AbsoluteUri;

        // The session report is best effort and deliberately after the relay exists: it
        // records what is ABOUT to play, and its failure must not fail the playback.
        _ = JellyfinClient.ReportStartAsync(
            source.JellyfinServer,
            session,
            itemId,
            playback.PlaySessionId,
            playback.MediaSourceId,
            isAudio: kind == JellyfinMediaKind.Audio,
            RemoteMediaServerTimeout);

        PlayChain.Note(
            "jellyfin",
            $"play item={itemId} container={playback.Container} relayed=True direct=True");

        await _mediaPlayer.OpenAsync(new FileItem(relay.Url.AbsoluteUri, FileType.Url));
    }
}
