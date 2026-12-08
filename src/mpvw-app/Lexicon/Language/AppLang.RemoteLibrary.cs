namespace mpv_winui.Lexicon.Language;

/// <summary>
/// The network (SMB) source surface: the manager dialog, the filter, the status
/// words and the offline banner.
///
/// <para>Every key here is read by <c>RemoteSourcesDialog</c>,
/// <c>MpvPlayerPage.RemoteLibrary</c> or <c>MpvPlayerPage.RemoteSources</c>, and
/// every one of them must exist in all nine language files:
/// <c>check-localization</c> fails on a hand-written AppLang key that a language
/// file does not carry. (The generated <c>Schema*</c> layer is the only layer
/// allowed to be missing.)</para>
/// </summary>
public partial class AppLang
{
    public string RemoteLibrarySources { get; set; } = "Network sources";

    public string RemoteLibrarySourceName { get; set; } = "Source name";

    public string RemoteLibraryUncPath { get; set; } = "Windows share path";

    public string RemoteLibraryInvalidSource { get; set; } = "Enter a name and a valid Windows share path, such as \\\\server\\share\\folder.";

    public string RemoteLibraryAllSources { get; set; } = "All sources";

    public string RemoteLibraryLocalSources { get; set; } = "Local files";

    public string RemoteLibraryOffline { get; set; } = "Offline, showing the last successful scan";

    public string RemoteLibraryApplyFailed { get; set; } = "Could not save network sources. The previous file is unchanged.";

    /// <summary>The filter button's own label, printed before the current value.</summary>
    public string RemoteLibraryFilterLabel { get; set; } = "Source";

    public string RemoteLibraryManage { get; set; } = "Manage network sources";

    public string RemoteLibraryRescan { get; set; } = "Rescan";

    public string RemoteLibraryScanning { get; set; } = "Scanning";

    public string RemoteLibraryAdd { get; set; } = "Add a source";

    public string RemoteLibraryEdit { get; set; } = "Edit";

    public string RemoteLibrarySaveAction { get; set; } = "Save";

    public string RemoteLibraryTestAction { get; set; } = "Test";

    /// <summary>The library checkboxes' heading in the editor.</summary>
    public string RemoteLibraryKindsLabel { get; set; } = "Show in";

    public string RemoteLibraryKindMusic { get; set; } = "Music";

    public string RemoteLibraryKindVideo { get; set; } = "Video";

    public string RemoteLibraryStatusAvailable { get; set; } = "Available";

    public string RemoteLibraryStatusAccessDenied { get; set; } = "Access denied";

    public string RemoteLibraryStatusUnavailable { get; set; } = "Unreachable";

    public string RemoteLibraryStatusTimedOut { get; set; } = "No answer (timed out)";

    public string RemoteLibraryStatusUnknown { get; set; } = "Not scanned yet";

    public string RemoteLibraryNoSources { get; set; } = "No network sources yet. Add one to browse a Windows share from this library.";

    /// <summary>Shown when the source file exists but cannot be parsed.</summary>
    public string RemoteLibraryDamaged { get; set; } = "The network source file could not be read. Saving replaces it, and the old file is kept as a copy.";

    /// <summary>The offline banner's title.</summary>
    public string RemoteLibraryOfflineTitle { get; set; } = "A network source is offline";

    /// <summary>The offline banner's body: what the cards are, and what playing them needs.</summary>
    public string RemoteLibraryOfflineDetail { get; set; } = "Showing the last successful scan. Playing these files needs the network.";

    public string RemoteLibraryDuplicateRoot { get; set; } = "Another source already uses this share.";

    // ---- WebDAV -------------------------------------------------------------------
    // The protocol selector and the WebDAV editor. Every one of these is read by
    // RemoteSourcesDialog or by the page's WebDAV paths.

    /// <summary>The protocol selector's heading in the editor.</summary>
    public string RemoteLibraryProtocolLabel { get; set; } = "Protocol";

    /// <summary>The protocol row's first choice: a Windows share.</summary>
    public string RemoteLibraryProtocolSmb { get; set; } = "Windows share";

    /// <summary>The protocol row's second choice: a WebDAV collection.</summary>
    public string RemoteLibraryProtocolWebDav { get; set; } = "WebDAV";

    /// <summary>The WebDAV root field's heading.</summary>
    public string RemoteLibraryDavUrl { get; set; } = "WebDAV address";

    /// <summary>The example address the field shows when empty.</summary>
    public string RemoteLibraryDavUrlPlaceholder { get; set; } = "https://server/dav/folder/";

    /// <summary>Shown when the entered address is not a usable collection URI.</summary>
    public string RemoteLibraryDavInvalidUrl { get; set; } =
        "Enter an http or https WebDAV folder address, such as https://server/dav/folder/. An address with a user name, password, query or fragment is not accepted.";

    public string RemoteLibraryDavUser { get; set; } = "User name";

    public string RemoteLibraryDavPassword { get; set; } = "Password";

    /// <summary>What the password box says when a credential is already stored.</summary>
    public string RemoteLibraryDavPasswordStored { get; set; } =
        "A password is saved for this source. Leave it empty to keep it, or type a new one to replace it.";

    /// <summary>Shown when a changed user name has no new password to go with it.</summary>
    public string RemoteLibraryDavPasswordNeeded { get; set; } =
        "Type the password for this user name. A stored password is only kept for the account it was saved with.";

    /// <summary>The check box that turns an authenticated source back into an anonymous one.</summary>
    public string RemoteLibraryDavAnonymous { get; set; } = "Connect without a password";

    /// <summary>
    /// Shown under the credential fields: where the password goes, and where it does not.
    /// </summary>
    public string RemoteLibraryDavCredentialsNote { get; set; } =
        "The user name and password are kept in the Windows credential store under this source, never in the source file. Removing the source removes its saved password.";

    /// <summary>A source is a WebDAV collection that answered 404 or 410.</summary>
    public string RemoteLibraryStatusMissing { get; set; } = "Folder not found";

    /// <summary>A WebDAV server answered with a document this client cannot read.</summary>
    public string RemoteLibraryStatusMalformed { get; set; } = "Unreadable answer from the server";

    /// <summary>A directory listing tried to leave the configured collection.</summary>
    public string RemoteLibraryDavOutOfRoot { get; set; } =
        "The server offered an item outside this source's folder. It was not opened.";

    /// <summary>No loopback socket could be opened for an authenticated playback.</summary>
    public string RemoteLibraryDavRelayFailed { get; set; } =
        "Could not start a local playback relay for this WebDAV source.";

    /// <summary>The card that leaves a collection and returns to the one above it.</summary>
    public string RemoteLibraryFolderUp { get; set; } = "Up one folder";

    // ---- Jellyfin -----------------------------------------------------------------
    // The third protocol: a media server rather than a share or a collection. Every one of
    // these is read by RemoteSourcesDialog, by MpvPlayerPage.RemoteJellyfin or by the
    // playback path, and every one must exist in all nine language files.

    /// <summary>The protocol selector's third choice: a Jellyfin server.</summary>
    public string RemoteLibraryProtocolJellyfin { get; set; } = "Jellyfin";

    /// <summary>The Jellyfin address field's heading.</summary>
    public string RemoteLibraryJellyfinUrl { get; set; } = "Server address";

    /// <summary>The example address the field shows when empty.</summary>
    public string RemoteLibraryJellyfinUrlPlaceholder { get; set; } = "http://192.168.1.10:8096";

    /// <summary>Shown when the entered address is not a usable server address.</summary>
    public string RemoteLibraryJellyfinInvalidUrl { get; set; } =
        "Enter an http or https Jellyfin server address, such as http://192.168.1.10:8096. An address with a user name, password, query or fragment is not accepted.";

    /// <summary>The account field's heading in the Jellyfin editor.</summary>
    public string RemoteLibraryJellyfinUser { get; set; } = "User name";

    /// <summary>The password field's heading in the Jellyfin editor.</summary>
    public string RemoteLibraryJellyfinPassword { get; set; } = "Password";

    /// <summary>
    /// Shown under the Jellyfin credential fields: where the session goes, and where the
    /// password does not.
    /// </summary>
    public string RemoteLibraryJellyfinCredentialsNote { get; set; } =
        "Signing in exchanges the password for a session token that is kept in the Windows credential store under this source. The password itself is never saved. Removing the source removes its session.";

    /// <summary>Shown when a Jellyfin source has no usable session.</summary>
    public string RemoteLibraryJellyfinSignInNeeded { get; set; } =
        "Sign in again: the saved session for this Jellyfin source is no longer valid.";

    /// <summary>The action that exchanges a typed password for a session token.</summary>
    public string RemoteLibraryJellyfinSignIn { get; set; } = "Sign in";

    /// <summary>Shown when the sign-in succeeded.</summary>
    public string RemoteLibraryJellyfinSignedIn { get; set; } = "Signed in";

    /// <summary>Shown when the account was refused.</summary>
    public string RemoteLibraryJellyfinSignInRefused { get; set; } =
        "The server refused this user name or password.";

    /// <summary>The action that drops a stored session.</summary>
    public string RemoteLibraryJellyfinSignOut { get; set; } = "Sign out";

    /// <summary>Shown when a Jellyfin list could not be read.</summary>
    public string RemoteLibraryJellyfinUnreadable { get; set; } =
        "The server answered with a list this app could not read.";

    /// <summary>Shown when the server would have to transcode the file.</summary>
    public string RemoteLibraryJellyfinNeedsTranscode { get; set; } =
        "This server will not send this file unmodified, so it cannot be played here. Playing it would need transcoding, which this app does not do.";

    /// <summary>The card that asks for more of a long Jellyfin level.</summary>
    public string RemoteLibraryJellyfinMore { get; set; } = "Load more";

    /// <summary>Shown when a browse request was refused before it was sent.</summary>
    public string RemoteLibraryJellyfinOutOfServer { get; set; } =
        "The server offered an item outside this source's server. It was not opened.";

    /// <summary>
    /// The subtitle a library view card carries: what kind of library it is.
    /// </summary>
    public string RemoteLibraryJellyfinLibraryKind(string? collectionType) => collectionType switch
    {
        "movies" => RemoteLibraryKindVideo,
        "tvshows" => RemoteLibraryJellyfinKindShows,
        "music" => RemoteLibraryKindMusic,
        "musicvideos" => RemoteLibraryJellyfinKindMusicVideos,
        "books" => RemoteLibraryJellyfinKindBooks,
        "photos" => RemoteLibraryJellyfinKindPhotos,
        "homevideos" => RemoteLibraryJellyfinKindHomeVideos,
        "mixed" => RemoteLibraryJellyfinKindMixed,
        _ => RemoteLibraryJellyfinKindGeneric,
    };

    public string RemoteLibraryJellyfinKindShows { get; set; } = "Shows";

    public string RemoteLibraryJellyfinKindMusicVideos { get; set; } = "Music videos";

    public string RemoteLibraryJellyfinKindBooks { get; set; } = "Books";

    public string RemoteLibraryJellyfinKindPhotos { get; set; } = "Photos";

    public string RemoteLibraryJellyfinKindHomeVideos { get; set; } = "Home videos";

    public string RemoteLibraryJellyfinKindMixed { get; set; } = "Mixed";

    public string RemoteLibraryJellyfinKindGeneric { get; set; } = "Library";

    // ---- Emby ---------------------------------------------------------------------
    // The fourth protocol, and the second media server. Its own vocabulary rather than a
    // parameterised copy of the Jellyfin keys: a shared key would have to name both products
    // in every sentence, and the sentences that matter here are about which server refused a
    // sign-in and which one is unreachable.

    /// <summary>The protocol selector's fourth choice: an Emby server.</summary>
    public string RemoteLibraryProtocolEmby { get; set; } = "Emby";

    /// <summary>The Emby address field's heading.</summary>
    public string RemoteLibraryEmbyUrl { get; set; } = "Server address";

    /// <summary>The example address the field shows when empty.</summary>
    public string RemoteLibraryEmbyUrlPlaceholder { get; set; } = "http://192.168.1.10:8096";

    /// <summary>Shown when the entered Emby address is not usable.</summary>
    public string RemoteLibraryEmbyInvalidUrl { get; set; } =
        "Enter an http or https Emby server address, such as http://192.168.1.10:8096. An address with a user name, password, query or fragment is not accepted.";

    /// <summary>
    /// Shown under the Emby credential fields: where the session goes, and where the password
    /// does not.
    /// </summary>
    public string RemoteLibraryEmbyCredentialsNote { get; set; } =
        "Signing in exchanges the password for a session token that is kept in the Windows credential store under this source. The password itself is never saved. Removing the source removes its session.";

    /// <summary>Shown when an Emby source has no usable session for its address and account.</summary>
    public string RemoteLibraryEmbySignInNeeded { get; set; } =
        "Sign in again: the saved session for this Emby source is no longer valid.";

    /// <summary>The action that exchanges a typed password for an Emby session token.</summary>
    public string RemoteLibraryEmbySignIn { get; set; } = "Sign in";

    /// <summary>Shown when the Emby sign-in succeeded.</summary>
    public string RemoteLibraryEmbySignedIn { get; set; } = "Signed in";

    /// <summary>Shown when an Emby server refused the account.</summary>
    public string RemoteLibraryEmbySignInRefused { get; set; } =
        "The Emby server refused this user name or password.";

    /// <summary>Shown when an Emby list could not be read.</summary>
    public string RemoteLibraryEmbyUnreadable { get; set; } =
        "The Emby server answered with a list this app could not read.";

    /// <summary>Shown when Emby would have to transcode the file.</summary>
    public string RemoteLibraryEmbyNeedsTranscode { get; set; } =
        "This Emby server will not send this file unmodified, so it cannot be played here. Playing it would need transcoding, which this app does not do.";

    /// <summary>
    /// Shown when an Emby card names a source other than the one it was routed to.
    ///
    /// <para><b>The same sentence as Jellyfin's, on its own key.</b> It is not shared with
    /// <see cref="RemoteLibraryJellyfinOutOfServer"/> because the two protocols have separate
    /// authors and separate servers: a translator fixing the Emby wording must not silently
    /// change what a Jellyfin refusal says. The situation is identical - a card whose identity
    /// names another source - so the words are, which is worth reading rather than deduplicating.
    /// </para>
    /// </summary>
    public string RemoteLibraryEmbyOutOfServer { get; set; } =
        "The server offered an item outside this source's server. It was not opened.";

    /// <summary>
    /// Shown when the sources were saved but a saved session or password was not.
    ///
    /// <para><b>Two outcomes, one save.</b> The source file is written before any credential, so
    /// a credential store that refuses leaves a correct list and a session that is not there.
    /// Saying "could not save network sources" would be false, and saying nothing leaves a source
    /// that reports "sign in again" for a reason the person cannot see.</para>
    /// </summary>
    public string RemoteLibraryCredentialStoreFailed { get; set; } =
        "The network sources were saved, but the Windows credential store refused a saved sign-in. Sign in to that source again.";

    // ---- Plex ---------------------------------------------------------------------
    // The protocol selector's fifth choice and the Plex editor. This protocol's entry point is a
    // SERVER ADDRESS plus a token the account has already authorised - there is no password
    // exchange here, which is why the field is a token and why the note says where it goes
    // instead of promising a sign-in.

    /// <summary>The protocol selector's fifth choice: a Plex Media Server.</summary>
    public string RemoteLibraryProtocolPlex { get; set; } = "Plex";

    /// <summary>The Plex address field's heading.</summary>
    public string RemoteLibraryPlexUrl { get; set; } = "Server address";

    /// <summary>The placeholder: PMS's own default port, which is what its settings page shows.</summary>
    public string RemoteLibraryPlexUrlPlaceholder { get; set; } = "http://192.168.1.10:32400";

    /// <summary>
    /// Shown when the entered Plex address is not usable.
    ///
    /// <para>Names the two mistakes this protocol actually attracts: a query string (the support
    /// article's own examples put <c>X-Plex-Token</c> there, so a copied URL arrives with a live
    /// token in it) and a user name or password (a pasted client URL).</para>
    /// </summary>
    public string RemoteLibraryPlexInvalidUrl { get; set; } =
        "Enter an http or https Plex Media Server address, such as http://192.168.1.10:32400. An address with a user name, password, query or fragment is not accepted.";

    /// <summary>The token field's heading. The box itself is a password box.</summary>
    public string RemoteLibraryPlexToken { get; set; } = "Plex token";

    /// <summary>
    /// Shown under the Plex token field: where the token goes, and what it is not.
    ///
    /// <para><b>Deliberately explicit about the three things a person needs to know</b>: the token
    /// is stored per source in the credential manager (not in the configuration file), it is sent
    /// only to the server named above, and removing the source removes it. The wording avoids
    /// claiming an account binding this round does not implement.</para>
    /// </summary>
    public string RemoteLibraryPlexTokenNote { get; set; } =
        "Paste an X-Plex-Token your Plex account has already authorised for this server. The token is kept in the Windows credential store under this source, is sent only to this server, and is never saved in this app's configuration file. Removing the source removes the token.";

    /// <summary>
    /// Shown when a Plex source has no token for the server it now names.
    ///
    /// <para>Two causes, both stated, because they lead to the same action: nothing was pasted, or
    /// the address was edited and the stored token belongs to the previous server.</para>
    /// </summary>
    public string RemoteLibraryPlexTokenNeeded { get; set; } =
        "Enter a Plex token: this source has none saved for this server, or the saved one belongs to a different server.";

    /// <summary>
    /// The action that verifies the token against the server in the editor.
    ///
    /// <para><b>Not "sign in".</b> Nothing is exchanged and no account is bound: the button reads
    /// the server's identity and lists its sections, which is exactly what it proves.</para>
    /// </summary>
    public string RemoteLibraryPlexTokenCheck { get; set; } = "Check";

    /// <summary>
    /// Shown when a token was typed but not yet verified.
    ///
    /// <para><b>Its own sentence, because its own action.</b> The other token sentence says the
    /// source has NO token for this server; this one says it has one that has not been checked -
    /// and the fix is one button press rather than fetching anything. Sharing the first sentence
    /// would tell a person who just pasted a token that they had not pasted one.</para>
    /// </summary>
    public string RemoteLibraryPlexTokenCheckNeeded { get; set; } =
        "Press Check to verify this token against the server before saving.";

    /// <summary>
    /// Shown when a Plex source is saved but the token configuration behind it cannot be proven
    /// current.
    ///
    /// <para><b>Why this is its own sentence.</b> Two states reach it, and neither is "offline"
    /// or "the token was refused": a token configuration that was saved while the Windows
    /// credential store refused the write, so the record names a configuration the store does not
    /// hold; and a record written before this build recorded which configuration it stands for.
    /// In both cases nothing is wrong with the network or with the secret, and what fixes it is
    /// one check in the source editor. Reporting either as a refused token would send the person
    /// to fetch a token they already have.</para>
    ///
    /// <para><b>What it deliberately does NOT say.</b> It does not say the previous listing is
    /// gone, because the page drops that listing separately and only for the source concerned -
    /// and it does not name a credential, a revision or an account, none of which the person can
    /// look up.</para>
    /// </summary>
    public string RemoteLibraryPlexReverifyNeeded { get; set; } =
        "This Plex source was saved without its token being stored. Press Check in the source editor to verify the token for this server again.";

    /// <summary>Shown when the token was accepted and the server answered with its sections.</summary>
    public string RemoteLibraryPlexTokenAccepted { get; set; } = "Connected";

    /// <summary>Shown when the server rejected the token (401).</summary>
    public string RemoteLibraryPlexTokenRefused { get; set; } =
        "This Plex server rejected the token. Paste a current one from your account.";

    /// <summary>
    /// Shown when the server answered 503 because it is starting up.
    ///
    /// <para>Its own sentence because its remedy is its own: nothing is wrong, and the answer
    /// arrives in a minute. Reporting it as unreachable would send a person to check a network
    /// that is working.</para>
    /// </summary>
    public string RemoteLibraryPlexMaintenance { get; set; } =
        "This Plex server is busy starting up. Try again in a moment.";

    /// <summary>Shown when a Plex list could not be read.</summary>
    public string RemoteLibraryPlexUnreadable { get; set; } =
        "The Plex server answered with a list this app could not read.";

    /// <summary>Shown when a Plex item has no part this client will stream unmodified.</summary>
    public string RemoteLibraryPlexNoPart { get; set; } =
        "This Plex item has no file the server will send unmodified, so it cannot be played here. Playing it would need transcoding, which this app does not do.";

    /// <summary>
    /// Shown when a Plex card names a source other than the one it was routed to.
    ///
    /// <para>Its own key for the reason <see cref="RemoteLibraryEmbyOutOfServer"/> records: the
    /// three media-server protocols have separate authors and servers, and a translator fixing one
    /// wording must not silently change another.</para>
    /// </summary>
    public string RemoteLibraryPlexOutOfServer { get; set; } =
        "The server offered an item outside this source's server. It was not opened.";
}
