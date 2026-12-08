using System;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Platform.AppModel;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Playing a WebDAV file: the one place a URL on a collection becomes something the
/// player loads.
///
/// <para><b>Why the file exists.</b> A card whose path is an HTTP URL cannot be handed
/// to the player the way a local path can, and the reason is not cosmetic: the file
/// may need a credential, and the credential may not go to mpv. The measurement that
/// forces this design is in <see cref="WebDavRelay"/>: mpv re-sends a per-file
/// Authorization header to whatever origin a 302 names. So the choice is</para>
///
/// <list type="bullet">
/// <item>give mpv the URL and the header, and accept that any server can redirect the
/// credential anywhere it likes - measured, and refused;</item>
/// <item>give mpv a loopback URL and keep the credential in this process - chosen.</item>
/// </list>
///
/// <para><b>Anonymous sources take the short path.</b> No credential means nothing to
/// protect, so the file is played by its own URL directly, through the same player
/// entry every other card uses. A relay for those would add a socket, a token and a
/// failure mode to buy nothing.</para>
///
/// <para><b>One relay per playback.</b> The relay is stored on the page, and starting
/// another playback disposes the previous one: a set of sessions that outlived their
/// files would be a set of open ports. The queue's role is unchanged - a WebDAV entry
/// queued through <c>Append</c> arrives here one file at a time, because that is what
/// the queue does with every other card.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>The relay serving the file currently playing, or null.</summary>
    private RemoteRelay? _webDavRelay;

    /// <summary>
    /// The URL this page last handed the player through a relay, or null.
    ///
    /// <para>Remembered so a LATER load of anything else can tell "this start-file is
    /// the relay's own file" from "the person moved on". Without it the relay would
    /// live until the page was unloaded, which is measured: pressing back to the
    /// library left the loopback port open and the relay's row in mpv's recent list,
    /// because going back does not tear the page down.</para>
    /// </summary>
    private string? _webDavRelayUrl;

    /// <summary>
    /// Retires the relay when playback moves to a different file.
    ///
    /// <para>Called from the start-file handler. A start for the relay's own URL is the
    /// load that relay exists for and is left alone; any other start means the session
    /// that opened the relay is over, so the socket is closed and the ephemeral URL is
    /// taken back out of mpv's recent list.</para>
    /// </summary>
    private void RetireRelayForStartedFile(string? currentUrl)
    {
        if (_webDavRelay is null)
            return;

        if (currentUrl is not null
            && _webDavRelayUrl is not null
            && currentUrl.Equals(_webDavRelayUrl, StringComparison.Ordinal))
        {
            return;
        }

        _webDavRelayUrl = null;

        RetireRelayAsync().FireAndForget(OnException);
    }

    /// <summary>
    /// Loads one WebDAV file, through a relay when the source has a credential.
    ///
    /// <para>The entry point is deliberately the same call the SMB and local paths use
    /// (<c>_mediaPlayer.OpenAsync</c>): "play from the normal media entry" is a
    /// requirement, and a second player path would be a second place for the playing
    /// marker, the surface request and the error reporting to drift.</para>
    /// </summary>
    private async Task PlayRemoteUrlAsync(string path, RemoteMediaSource source)
    {
        if (_tornDown || !Uri.TryCreate(path, UriKind.Absolute, out var url))
            return;

        var root = source.WebDavRoot;

        // The URL came from a listing that was already checked against the root, so
        // this is the second check rather than the only one. It is kept because the
        // path can also arrive from a queued item or a history row, and neither of
        // those was built by the browser.
        if (root is null || !root.IsSameOrigin(url) || !WebDavUri.IsUnderRoot(root, url.AbsolutePath))
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryDavOutOfRoot,
                string.Empty);

            return;
        }

        var credential = CredentialFor(source);

        // Serialized: disposing the previous relay while a new load is starting is a
        // race the player would see as a connection reset, and the two are always one
        // user action apart.
        await RetireRelayAsync();

        RemoteRelay? relay = null;

        if (credential is { IsUsable: true })
        {
            relay = WebDavRelay.TryStart(url, credential);

            if (relay is null)
            {
                // No loopback socket. Playing the URL directly would send no credential
                // and fail with a 401 the user cannot act on; saying so is better.
                ShowPlaybackInfoBar(
                    Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                    AppContext.AppLang.RemoteLibraryDavRelayFailed,
                    string.Empty);

                return;
            }

            _webDavRelay = relay;
        }

        var target = relay?.Url ?? url;

        _webDavRelayUrl = relay is null ? null : target.AbsoluteUri;

        PlayChain.Note("webdav", $"play original={Redact(url.AbsoluteUri)} relayed={relay is not null}");

        await _mediaPlayer.OpenAsync(new FileItem(target.AbsoluteUri, FileType.Url));
    }

    /// <summary>
    /// Disposes any relay still running. Called before a new remote playback, from the page's
    /// teardown so a closed window leaves no listening socket, and by the Emby and Plex paths when
    /// the grant a relay was opened under stops holding.
    ///
    /// <para><b>The media servers' authorities go with the relay.</b> Each describes one grant with
    /// the socket: leaving the record behind after the socket closed would let a later retirement
    /// check believe there was still a playback to police, and it would be policing a disposed
    /// relay.</para>
    /// </summary>
    private async Task RetireRelayAsync()
    {
        var relay = _webDavRelay;

        _webDavRelay = null;
        _webDavRelayUrl = null;
        _embyRelayAuthority = null;
        _plexRelayAuthority = null;

        if (relay is not null)
            await relay.DisposeAsync();
    }

    /// <summary>
    /// A URL safe to put in the log: the query and the user information are dropped.
    ///
    /// <para>The root rule refuses both on a source, and a listing's hrefs inherit
    /// that, so this is belt to that brace - a log line is the one place a credential
    /// would survive longest.</para>
    /// </summary>
    private static string Redact(string url)
    {
        try
        {
            var parsed = new Uri(url);

            return parsed.GetComponents(
                UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        }
        catch (UriFormatException)
        {
            return "(unparseable url)";
        }
    }
}
