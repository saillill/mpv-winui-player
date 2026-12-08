using System;
using System.IO;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>Which of the two libraries a network source feeds.</summary>
[Flags]
internal enum RemoteMediaKinds
{
    None = 0,
    Music = 1,
    Video = 2,
}

/// <summary>Why a candidate source was refused, for the dialog's message.</summary>
internal enum RemoteSourceError
{
    None = 0,

    /// <summary>The display name is empty, too long, or carries control characters.</summary>
    InvalidName,

    /// <summary>The root is not a canonical Windows UNC path (see <see cref="TryNormalizeUnc"/>).</summary>
    InvalidRoot,

    /// <summary>Neither Music nor Video was chosen, or a bit outside the two was set.</summary>
    InvalidKinds,

    /// <summary>The root is not a usable WebDAV collection URI (see <see cref="WebDavUri"/>).</summary>
    InvalidWebDavRoot,

    /// <summary>The root is not a usable Jellyfin server address (see <see cref="JellyfinServerUri"/>).</summary>
    InvalidJellyfinRoot,

    /// <summary>The root is not a usable Emby server address (see <see cref="EmbyServerUri"/>).</summary>
    InvalidEmbyRoot,

    /// <summary>The root is not a usable Plex Media Server address (see <see cref="PlexServerUri"/>).</summary>
    InvalidPlexRoot,

    /// <summary>
    /// A Plex source has no token configuration, so it cannot read anything.
    ///
    /// <para><b>Its own refusal rather than a shared one.</b> The other two media servers refuse
    /// an editor without a session by reusing their "sign in needed" sentence, because there the
    /// missing thing is a login. Here the missing thing is a token the person has to obtain from
    /// their own account and paste, which is a different instruction - and a source that saved
    /// anyway would show up as a row that can never answer.</para>
    /// </summary>
    InvalidPlexToken,
}

/// <summary>
/// Which network protocol a source speaks.
///
/// <para><b>Absent means SMB.</b> The protocol is an OPTIONAL field in
/// <c>remote-media-sources.json</c>, because that file already exists on machines
/// that never saw WebDAV, and a required field would refuse to read them. A record
/// with no <c>Protocol</c> member is an SMB source - the only protocol that could
/// have written it.</para>
///
/// <para>The values are the strings stored in the file. Renaming one is a data
/// migration; the constants below exist so the name is written once.</para>
/// </summary>
internal static class RemoteProtocols
{
    /// <summary>A Windows UNC share, reached with the logon session.</summary>
    internal const string Smb = "smb";

    /// <summary>An HTTP(S) WebDAV collection, reached with RFC 4918 PROPFIND.</summary>
    internal const string WebDav = "webdav";

    /// <summary>A Jellyfin media server, reached with its HTTP API under a session token.</summary>
    internal const string Jellyfin = "jellyfin";

    /// <summary>
    /// An Emby media server, reached with its HTTP API under a session token.
    ///
    /// <para>A separate protocol from <see cref="Jellyfin"/> and not an alias of it, because
    /// the two deployment paths differ in a way no request can paper over: Emby serves every
    /// route under <c>/emby/</c>, and its token transports are the ones its own documentation
    /// names. A record that said "jellyfin" for a server that is not Jellyfin would compose
    /// every route one segment short and answer 404 for a library that exists.</para>
    /// </summary>
    internal const string Emby = "emby";

    /// <summary>
    /// A Plex Media Server, reached with its HTTP API under a token.
    ///
    /// <para>A separate protocol from the other two and not an alias of either, for the same
    /// reason <see cref="Emby"/> is not an alias of <see cref="Jellyfin"/>: the token transport
    /// differs (<c>X-Plex-Token</c>), the API sits at the server's own root rather than under a
    /// product segment, the identity of the account is the token itself rather than a user id,
    /// and the items are identified by a ratingKey in a documented character set that is neither
    /// 32-hex nor decimal. A record that said "emby" for a Plex server would compose every route
    /// one segment too deep and answer 404 for a library that exists.</para>
    /// </summary>
    internal const string Plex = "plex";

    /// <summary>True when <paramref name="value"/> is a protocol this app speaks.</summary>
    internal static bool IsKnown(string? value) =>
        string.Equals(value, Smb, StringComparison.Ordinal)
        || string.Equals(value, WebDav, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Jellyfin, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Emby, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Plex, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the protocol names a server reached by HTTP(S) rather than a share.</summary>
    internal static bool IsHttp(string? value) =>
        string.Equals(value, WebDav, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Jellyfin, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Emby, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Plex, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the protocol is a media server rather than a share or a collection.</summary>
    internal static bool IsMediaServer(string? value) =>
        string.Equals(value, Jellyfin, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Emby, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, Plex, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One network (SMB) library source: a stable id, a display name, a canonical
/// Windows UNC root, and which libraries it feeds.
///
/// <para><b>The id is the identity, the root is not.</b> A person who renames a
/// source, or moves it from music to video, is editing one source - not making a
/// second one. So the id survives both edits (see <see cref="Renamed"/> and
/// <see cref="WithKinds"/>), and everything keyed by the id - the scan cache,
/// the filter dropdown, the saved record - keeps pointing at the same share.
/// The root is what invalidates a scan cache, because a cached listing from a
/// different folder would be a listing of the wrong files.</para>
///
/// <para><b>No credentials, ever.</b> The connection is the Windows logon
/// session: the app opens a UNC path the way Explorer does, and the redirector
/// negotiates the SMB session. Nothing here carries a user name, a password or a
/// domain, so nothing here can leak one into the config file, the log or the
/// queue. That is also why an embedded credential is REFUSED rather than
/// stripped: <c>\\user:pass@server\share</c> would mean the person expected the
/// password to be remembered, and silently dropping it would leave a source that
/// fails with no explanation.</para>
/// </summary>
internal sealed record RemoteMediaSource(
    Guid Id,
    string Name,
    string Root,
    RemoteMediaKinds Kinds,
    string Protocol = RemoteProtocols.Smb)
{    /// <summary>The two libraries a source may feed.</summary>
    internal const RemoteMediaKinds AllKinds = RemoteMediaKinds.Music | RemoteMediaKinds.Video;

    /// <summary>
    /// Longest accepted display name. Generous for a person, short enough that a
    /// caption, a menu row and a log line still read as one line.
    /// </summary>
    internal const int MaxNameLength = 120;

    /// <summary>True when this source is reached over WebDAV rather than SMB.</summary>
    [JsonIgnore]
    public bool IsWebDav => string.Equals(Protocol, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this source is a Jellyfin server rather than a share or a collection.</summary>
    [JsonIgnore]
    public bool IsJellyfin => string.Equals(Protocol, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this source is an Emby server rather than a share or a collection.</summary>
    [JsonIgnore]
    public bool IsEmby => string.Equals(Protocol, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this source is a Plex Media Server rather than a share or a collection.</summary>
    [JsonIgnore]
    public bool IsPlex => string.Equals(Protocol, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this source is reached over the network by HTTP(S).</summary>
    [JsonIgnore]
    public bool IsHttpProtocol => IsWebDav || IsJellyfin || IsEmby || IsPlex;

    /// <summary>The parsed WebDAV root, or null for an SMB source or an unusable root.</summary>
    [JsonIgnore]
    internal WebDavRoot? WebDavRoot =>
        IsWebDav && WebDavUri.TryNormalize(Root, out var root, out _) ? root : null;

    /// <summary>The parsed Jellyfin server address, or null for another protocol or an unusable root.</summary>
    [JsonIgnore]
    internal JellyfinServer? JellyfinServer =>
        IsJellyfin && JellyfinServerUri.TryNormalize(Root, out var server, out _) ? server : null;

    /// <summary>The parsed Emby server address, or null for another protocol or an unusable root.</summary>
    [JsonIgnore]
    internal EmbyServer? EmbyServer =>
        IsEmby && EmbyServerUri.TryNormalize(Root, out var server, out _) ? server : null;

    /// <summary>The parsed Plex server address, or null for another protocol or an unusable root.</summary>
    [JsonIgnore]
    internal PlexServer? PlexServer =>
        IsPlex && PlexServerUri.TryNormalize(Root, out var server, out _) ? server : null;

    /// <summary>
    /// The Jellyfin user this source signs in as, or empty.
    ///
    /// <para><b>Why this is on the record and the token is not.</b> A Jellyfin user id is
    /// a server-side primary key: it identifies which account's libraries to ask for, it
    /// is not a secret, and losing it would mean signing in again on every launch and
    /// showing a different account's library in between. It is the non-sensitive "user
    /// identifier" the data contract allows in the configuration file. The token that
    /// proves the account is not here - that is in the credential store - so a copy of
    /// this file cannot be used to act as the account.</para>
    ///
    /// <para>Empty for every non-Jellyfin source, and for a Jellyfin source that has not
    /// signed in yet. <see cref="RemoteMediaSourceStore"/> writes it only when it is set,
    /// so an existing SMB or WebDAV record saves to the exact bytes it read.</para>
    /// </summary>
    public string JellyfinUserId { get; init; } = string.Empty;

    /// <summary>True when this source has enough recorded to ask the server for anything.</summary>
    [JsonIgnore]
    internal bool HasJellyfinUser => IsJellyfin && JellyfinIdentity.IsServerId(JellyfinUserId);

    /// <summary>
    /// The Emby account this source signs in as, or empty.
    ///
    /// <para><b>The same rule as <see cref="JellyfinUserId"/>, on its own field.</b> A user id
    /// is a server-side primary key, it is not a secret, and it names whose libraries to ask
    /// for - which an Emby request needs in the route itself
    /// (<c>/emby/Users/{UserId}/…</c>). Sharing one field between the two protocols would mean
    /// a source switched from Jellyfin to Emby inherited an id that names an account on a
    /// different server, and the first request would be made as that id.</para>
    ///
    /// <para>Empty for every non-Emby source, and for an Emby source that has not signed in
    /// yet. The store writes it only when it is set, so an existing Jellyfin, WebDAV or SMB
    /// record saves to the exact bytes it read.</para>
    /// </summary>
    public string EmbyUserId { get; init; } = string.Empty;

    /// <summary>True when this source has enough recorded to ask the server for anything.</summary>
    [JsonIgnore]
    internal bool HasEmbyUser => IsEmby && EmbyIdentity.IsUserId(EmbyUserId);

    /// <summary>
    /// The Emby server id the login reported, or empty.
    ///
    /// <para><b>Why it is worth a field.</b> Two Emby deployments can answer on the same
    /// address over time - a Docker container rebuilt behind one hostname is the ordinary
    /// case - and the server's own id is what tells them apart. It is not part of the
    /// credential (a token is bound to the address, not to this value) and it is not a secret;
    /// it is recorded so the evidence and the round-2 check can say WHICH server a result came
    /// from rather than only where it was reached. Absent for every non-Emby source.</para>
    /// </summary>
    public string EmbyServerId { get; init; } = string.Empty;

    /// <summary>
    /// The Plex server's own <c>machineIdentifier</c>, or empty.
    ///
    /// <para><b>The same reasoning as <see cref="EmbyServerId"/>, on Plex's own field.</b> Two Plex
    /// deployments can answer on one address over time - a container rebuilt behind one hostname
    /// is the ordinary case - and PMS's own identifier is what tells them apart. It is recorded
    /// because a Plex token is bound to a DEPLOYMENT and not merely to an address: the token the
    /// person pasted was authorised for one server's account, and a different installation behind
    /// the same hostname has never heard of it.</para>
    ///
    /// <para>Not a secret: PMS documents it as a plain attribute of its identity answer and it
    /// appears in every <c>server://</c> URI the product writes. Absent for every non-Plex source,
    /// and written only when set, so an existing SMB, WebDAV, Jellyfin or Emby record saves to the
    /// exact bytes it read.</para>
    /// </summary>
    public string PlexMachineIdentifier { get; init; } = string.Empty;

    /// <summary>
    /// The revision of the token configuration this record currently stands for, or empty.
    ///
    /// <para><b>Why a machine identifier is not enough.</b> Two accounts can present tokens for
    /// the SAME server: one machine, one address, one <c>machineIdentifier</c>, and two
    /// different account populations behind it. Saving the second account's token therefore
    /// changes nothing the record can see, and a cache keyed on the machine identifier keeps
    /// showing the FIRST account's recently-added list - which is worse than showing nothing,
    /// because it looks like the new account's library and is not. The same holds after a token
    /// replacement for one account, and it is at its worst when the new account's first scan
    /// fails: the old listing survives the failure by design (a failure keeps the last answer),
    /// so nothing ever replaces it.</para>
    ///
    /// <para><b>What the value is.</b> <see cref="PlexCredential.NewRevision"/> - a random,
    /// non-secret identifier minted with each token configuration and already stored in the
    /// credential's own blob. It carries nothing of the token, is not derived from it, and
    /// survives revocation as nothing at all: what it says is "this is one particular token
    /// configuration", which is exactly the question two accounts on one server make
    /// unanswerable from the machine identifier. It is recorded here so the record, the cache
    /// and the relay grant can all see it without reading the credential store.</para>
    ///
    /// <para><b>Empty is a real state, and it means "re-verify".</b> A record written by an
    /// earlier build of this protocol has no revision. There is no previous Plex deployment, so
    /// there is nothing to migrate: such a record reports that it needs its token verified again,
    /// once, and the verification writes both the machine identifier and the revision. Every
    /// non-Plex record - and every Plex record whose revision is absent - saves to the bytes it
    /// read, which is what keeps this field invisible to the other four protocols.</para>
    /// </summary>
    public string PlexCredentialRevision { get; init; } = string.Empty;

    /// <summary>True when this source has enough recorded to ask the server for anything.</summary>
    [JsonIgnore]
    internal bool HasPlexIdentity => IsPlex && PlexMachineIdentifier.Length > 0;

    /// <summary>
    /// True when this Plex record names the token configuration it is currently browsed with.
    ///
    /// <para><b>Both halves are required, and the revision is the half that catches two
    /// accounts.</b> The machine identifier proves the record still points at the same
    /// installation; the revision proves it still points at the same TOKEN configuration. Two
    /// accounts on one server have one machine identifier, so a test that asked only that
    /// question says "unchanged" after the person saved the other account's token - and the
    /// cache then keeps the first account's listing.</para>
    ///
    /// <para><b>False for a record that has never been verified.</b> There is no previous Plex
    /// deployment, so no record can be carrying a revision from an older build; a record with no
    /// revision is one whose token was never checked by this build, and the honest answer is
    /// "verify it" rather than "this is fine". See <see cref="PlexCredentialRevision"/>.</para>
    /// </summary>
    [JsonIgnore]
    internal bool HasPlexCredentialBinding =>
        IsPlex
        && PlexMachineIdentifier.Length > 0
        && PlexCredential.IsRevision(PlexCredentialRevision);

    /// <summary>
    /// True when <paramref name="other"/> is the same SOURCE under the same authority: same id,
    /// same protocol, same root, same account surface and same server identity.
    ///
    /// <para><b>Why a binding comparison and not <c>Equals</c>.</b> The record carries a display
    /// name and a set of libraries that a person may change while a request is in flight, and
    /// neither of those changes whose authority a reply belongs to. Everything else does: a
    /// repointed root, a protocol switch, a different account or a server that was reinstalled
    /// under one address all mean the answer being waited for is about a source that no longer
    /// exists.</para>
    ///
    /// <para><b>The Plex credential revision is part of the binding, and it is what makes two
    /// accounts on one server distinguishable.</b> Renaming a source, or moving it between music
    /// and video, keeps the binding; replacing the token - including with another account's
    /// token for the SAME installation - ends it, because the listing behind the old one is a
    /// different account's.</para>
    ///
    /// <para>Used where an <c>await</c> separates "the person asked" from "the answer arrived" -
    /// a playback that resolves a stream URL, and a browse that resolves a level.</para>
    /// </summary>
    internal bool HasSameBinding(RemoteMediaSource? other) =>
        other is not null
        && other.Id == Id
        && string.Equals(NormalizeProtocol(other.Protocol), NormalizeProtocol(Protocol), StringComparison.Ordinal)
        && string.Equals(other.Root, Root, StringComparison.Ordinal)
        && string.Equals(other.EmbyUserId, EmbyUserId, StringComparison.OrdinalIgnoreCase)
        && string.Equals(other.EmbyServerId, EmbyServerId, StringComparison.OrdinalIgnoreCase)
        && string.Equals(other.JellyfinUserId, JellyfinUserId, StringComparison.OrdinalIgnoreCase)
        && string.Equals(other.PlexMachineIdentifier, PlexMachineIdentifier, StringComparison.OrdinalIgnoreCase)
        && string.Equals(other.PlexCredentialRevision, PlexCredentialRevision, StringComparison.Ordinal);

    /// <summary>True when this source contributes to the music library.</summary>
    [JsonIgnore]
    public bool IncludesMusic => (Kinds & RemoteMediaKinds.Music) != 0;

    /// <summary>True when this source contributes to the video library.</summary>
    [JsonIgnore]
    public bool IncludesVideo => (Kinds & RemoteMediaKinds.Video) != 0;

    /// <summary>
    /// True when <paramref name="path"/> is this source's root or sits under it.
    ///
    /// <para><b>The comparison is the protocol's, not one rule for both.</b> SMB
    /// compares case-insensitively on the backslash boundary, because that is how
    /// the redirector resolves a share. WebDAV compares the URI path
    /// case-SENSITIVELY on the slash boundary, because an HTTP server may name two
    /// collections that differ only in case, and sending one source's request to
    /// the other is exactly the crossing this feature must not do.</para>
    /// </summary>
    internal bool Contains(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        if (IsJellyfin)
        {
            // A Jellyfin card's path is not an address at all: it is a source id plus an
            // item id (see JellyfinIdentity). "Is this path inside this source" is
            // therefore a question about which SOURCE the identity names, not about a
            // string prefix - and answering it with the URI rule would say "no" for every
            // card this source produced.
            return JellyfinIdentity.TryParse(path, out var owner, out _) && owner == Id;
        }

        if (IsEmby)
        {
            // The same answer and the same reason, on the Emby scheme: the two are checked
            // apart because an id from one server is meaningless to the other, and a card
            // whose scheme disagrees with this record belongs to a different source.
            return EmbyIdentity.TryParse(path, out var owner, out _) && owner == Id;
        }

        if (IsPlex)
        {
            // And again on Plex's scheme. Both halves are checked by the parser (the source id
            // and the level letter's own id shape), so a card either names this source or is not
            // a Plex card at all - there is no prefix rule that could claim another server's.
            return PlexIdentity.TryParse(path, out var owner, out _, out _) && owner == Id;
        }

        if (IsWebDav)
        {
            var root = WebDavRoot;

            if (root is null || !Uri.TryCreate(path, UriKind.Absolute, out var candidate))
                return false;

            return root.IsSameOrigin(candidate) && WebDavUri.IsUnderRoot(root, candidate.AbsolutePath);
        }

        if (path.Equals(Root, StringComparison.OrdinalIgnoreCase))
            return true;

        return path.Length > Root.Length
            && path.StartsWith(Root, StringComparison.OrdinalIgnoreCase)
            && path[Root.Length] == '\\';
    }

    /// <summary>
    /// True when the two roots name the same collection.
    ///
    /// <para>Case-insensitive for SMB and case-SENSITIVE for WebDAV, for the reason
    /// given on <see cref="Contains"/>. Two WebDAV roots that differ only in the
    /// case of a path segment are two different collections, and refusing the
    /// second as a duplicate would make one of them unreachable.</para>
    /// </summary>
    internal bool HasRoot(string? other)
    {
        if (string.IsNullOrEmpty(other))
            return false;

        if (IsJellyfin || IsEmby || IsPlex || IsWebDav)
        {
            // The three media-server protocols and WebDAV compare their address case-SENSITIVELY
            // on the path, for the reason given on Contains: two addresses that differ only
            // in the case of a path segment are two different deployments, and refusing the
            // second as a duplicate would make one of them unreachable. A media server
            // additionally treats a trailing slash as insignificant, because its address
            // normaliser adds one - and Emby treats a trailing "/emby" the same way, because
            // EmbyServerUri folds it.
            if (IsJellyfin)
            {
                var mine = JellyfinServer;

                return mine is not null
                    && JellyfinServerUri.TryNormalize(other, out var theirs, out _)
                    && mine.Uri.AbsoluteUri.Equals(theirs!.Uri.AbsoluteUri, StringComparison.Ordinal);
            }

            if (IsEmby)
            {
                var mine = EmbyServer;

                return mine is not null
                    && EmbyServerUri.TryNormalize(other, out var theirs, out _)
                    && mine.Uri.AbsoluteUri.Equals(theirs!.Uri.AbsoluteUri, StringComparison.Ordinal)
                    && mine.BaseUrlPath.Equals(theirs!.BaseUrlPath, StringComparison.Ordinal);
            }

            if (IsPlex)
            {
                var mine = PlexServer;

                return mine is not null
                    && PlexServerUri.TryNormalize(other, out var theirs, out _)
                    && mine.CanonicalPath.Equals(theirs!.CanonicalPath, StringComparison.Ordinal);
            }

            var dav = WebDavRoot;

            return dav is not null
                && WebDavUri.TryNormalize(other, out var davTheirs, out _)
                && dav.Uri.AbsoluteUri.Equals(davTheirs!.Uri.AbsoluteUri, StringComparison.Ordinal);
        }

        return other.Equals(Root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The same source under a new display name. The id is untouched.</summary>
    internal RemoteMediaSource Renamed(string? name)
    {
        if (!TryNormalizeName(name, out var normalized))
            throw new ArgumentException("The display name is not usable.", nameof(name));

        return this with { Name = normalized };
    }

    /// <summary>The same source feeding a different set of libraries. The id is untouched.</summary>
    internal RemoteMediaSource WithKinds(RemoteMediaKinds kinds)
    {
        if (!IsUsableKinds(kinds))
            throw new ArgumentException("At least one library must be chosen.", nameof(kinds));

        return this with { Kinds = kinds };
    }

    /// <summary>
    /// A new source from the two fields a person types, or a reason it was refused.
    ///
    /// <para>The root arrives as typed, so it goes through the protocol's own
    /// normaliser before it is stored: what lands in the configuration file is the
    /// canonical form every later comparison uses. Which normaliser runs is decided
    /// by <paramref name="protocol"/> and nothing else, so a WebDAV URI can never be
    /// validated as a share and vice versa - the two rules disagree about case and
    /// about what a boundary is, and the wrong one would accept a root the browser
    /// then refuses to leave.</para>
    /// </summary>
    internal static bool TryCreate(
        string? name,
        string? root,
        RemoteMediaKinds kinds,
        out RemoteMediaSource? source,
        out RemoteSourceError error) =>
        TryCreate(name, root, kinds, RemoteProtocols.Smb, out source, out error);

    /// <inheritdoc cref="TryCreate(string?, string?, RemoteMediaKinds, out RemoteMediaSource?, out RemoteSourceError)"/>
    internal static bool TryCreate(
        string? name,
        string? root,
        RemoteMediaKinds kinds,
        string? protocol,
        out RemoteMediaSource? source,
        out RemoteSourceError error)
    {
        source = null;

        if (!TryNormalizeName(name, out var normalizedName))
        {
            error = RemoteSourceError.InvalidName;

            return false;
        }

        var resolvedProtocol = NormalizeProtocol(protocol);

        if (!TryNormalizeRoot(resolvedProtocol, root, out var normalizedRoot))
        {
            error = resolvedProtocol switch
            {
                not null when string.Equals(resolvedProtocol, RemoteProtocols.WebDav, StringComparison.Ordinal)
                    => RemoteSourceError.InvalidWebDavRoot,
                not null when string.Equals(resolvedProtocol, RemoteProtocols.Jellyfin, StringComparison.Ordinal)
                    => RemoteSourceError.InvalidJellyfinRoot,
                not null when string.Equals(resolvedProtocol, RemoteProtocols.Emby, StringComparison.Ordinal)
                    => RemoteSourceError.InvalidEmbyRoot,
                not null when string.Equals(resolvedProtocol, RemoteProtocols.Plex, StringComparison.Ordinal)
                    => RemoteSourceError.InvalidPlexRoot,
                _ => RemoteSourceError.InvalidRoot,
            };

            return false;
        }

        if (!IsUsableKinds(kinds))
        {
            error = RemoteSourceError.InvalidKinds;

            return false;
        }

        source = new RemoteMediaSource(
            Guid.NewGuid(), normalizedName, normalizedRoot, kinds, resolvedProtocol);
        error = RemoteSourceError.None;

        return true;
    }

    /// <summary>
    /// The stored spelling of a protocol name, or <c>smb</c> when the field is absent.
    ///
    /// <para>Absent means SMB: the file predates WebDAV support, and SMB is the only
    /// thing it could mean. An UNKNOWN name does not fall back to SMB - a record
    /// claiming a protocol this build does not speak is refused by the store, because
    /// reading it as SMB would try to open <c>https://…</c> as a share.</para>
    /// </summary>
    internal static string NormalizeProtocol(string? protocol) =>
        string.IsNullOrWhiteSpace(protocol) ? RemoteProtocols.Smb : protocol.Trim();

    /// <summary>True when <paramref name="protocol"/> is one this build speaks.</summary>
    internal static bool IsKnownProtocol(string? protocol) =>
        RemoteProtocols.IsKnown(NormalizeProtocol(protocol));

    /// <summary>The declared root's canonical form under its own protocol, or false.</summary>
    internal static bool TryNormalizeRoot(string? protocol, string? root, out string normalized)
    {
        normalized = string.Empty;

        var resolved = NormalizeProtocol(protocol);

        if (string.Equals(resolved, RemoteProtocols.WebDav, StringComparison.Ordinal))
        {
            if (!WebDavUri.TryNormalize(root, out var davRoot, out _))
                return false;

            normalized = davRoot!.Uri.AbsoluteUri;

            return true;
        }

        if (string.Equals(resolved, RemoteProtocols.Jellyfin, StringComparison.Ordinal))
        {
            if (!JellyfinServerUri.TryNormalize(root, out var jellyfin, out _))
                return false;

            normalized = jellyfin!.Uri.AbsoluteUri;

            return true;
        }

        if (string.Equals(resolved, RemoteProtocols.Emby, StringComparison.Ordinal))
        {
            if (!EmbyServerUri.TryNormalize(root, out var emby, out _))
                return false;

            normalized = emby!.Uri.AbsoluteUri;

            return true;
        }

        if (string.Equals(resolved, RemoteProtocols.Plex, StringComparison.Ordinal))
        {
            // The CANONICAL spelling rather than Uri.AbsoluteUri, because PlexServer's
            // canonical form is what the credential identity is composed from: storing one
            // spelling and comparing another is how a default port turns one server into two
            // records (see PlexServer.CanonicalPath).
            if (!PlexServerUri.TryNormalize(root, out var plex, out _))
                return false;

            normalized = plex!.CanonicalPath;

            return true;
        }

        return TryNormalizeUnc(root, out normalized);
    }

    /// <summary>True when the flags name at least one library and nothing else.</summary>
    internal static bool IsUsableKinds(RemoteMediaKinds kinds) =>
        kinds != RemoteMediaKinds.None && (kinds & ~AllKinds) == RemoteMediaKinds.None;

    /// <summary>
    /// Trims a display name and refuses the ones that cannot be printed.
    ///
    /// Leading and trailing whitespace is trimmed rather than refused - a pasted
    /// name usually carries it - but a name that is only whitespace, carries a
    /// control character, or is longer than <see cref="MaxNameLength"/> is
    /// refused. Line breaks are refused with the rest: this string reaches a card
    /// caption, a menu row and a log line, and a name that splits any of those
    /// into two is a name that lies about what was saved.
    /// </summary>
    internal static bool TryNormalizeName(string? name, out string normalized)
    {
        normalized = string.Empty;

        if (name is null)
            return false;

        var trimmed = name.Trim();

        if (trimmed.Length == 0 || trimmed.Length > MaxNameLength)
            return false;

        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch))
                return false;
        }

        normalized = trimmed;

        return true;
    }

    /// <summary>
    /// The canonical form of a Windows UNC path, or false.
    ///
    /// <para>Requirements, all of them from
    /// <see href="https://learn.microsoft.com/windows/win32/fileio/naming-a-file#paths">the
    /// Windows path rules</see> plus this app's own scope:</para>
    ///
    /// <list type="bullet">
    /// <item>Starts with exactly two backslashes and names a server AND a share
    /// (<c>\\server\share</c> is the shortest accepted root).</item>
    /// <item>Trailing backslashes and repeated separators are folded away, so
    /// <c>\\nas\media\\</c> and <c>\\nas\media</c> are one root - which is what
    /// makes the duplicate check and the case-insensitive comparison work.</item>
    /// <item>No forward slash: a URL copied out of a browser is
    /// <c>smb://nas/media</c> or <c>//nas/media</c>, and it is not a UNC path.
    /// The scheme separator is refused outright.</item>
    /// <item>No device path (<c>\\?\</c>, <c>\\.\</c>) and no drive-relative,
    /// mapped-drive or root-relative form: <c>C:\media</c>, <c>\media</c> and
    /// <c>media</c> all fail, because none of them identifies a share.</item>
    /// <item>No colon anywhere, which also rules out an embedded credential
    /// (<c>\\nas\share:password</c>) and a file stream suffix. No <c>@</c> either:
    /// <c>\\user@nas\share</c> is a credential shape the Windows redirector does
    /// not accept.</item>
    /// <item>Every segment is a legal file-name segment: no <c>&lt; &gt; : " | ? *</c>,
    /// no control character, no segment ending in a space or a dot, no
    /// <c>.</c> / <c>..</c> segment.</item>
    /// </list>
    ///
    /// <para>The letter case is preserved, not folded: SMB compares share names
    /// case-insensitively but a person reading the list expects the spelling they
    /// typed, and every comparison in this feature is
    /// <see cref="StringComparison.OrdinalIgnoreCase"/> anyway.</para>
    ///
    /// <para><b>Known limitation.</b> An IPv6 literal root
    /// (<c>\\[fe80::1]\share</c>) is refused by the colon rule. Loopback and
    /// named-server roots are the supported shapes.</para>
    /// </summary>
    internal static bool TryNormalizeUnc(string? path, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(path))
            return false;

        var candidate = path.Trim();

        // A copied URL keeps its scheme; the redirector would answer with an
        // "unknown network provider" error that names nothing the user typed.
        if (candidate.Contains("://", StringComparison.Ordinal))
            return false;

        if (!TryValidateUnc(candidate, out var validated))
            return false;

        try
        {
            // Path.GetFullPath turns a UNC path into the same UNC path with the
            // legal spellings folded (repeated separators, a "." segment). It also
            // throws on a form the file system itself rejects, which is a second
            // opinion worth having before the root reaches a directory call.
            return TryValidateUnc(Path.GetFullPath(validated), out normalized);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            normalized = string.Empty;

            return false;
        }
    }

    private static bool TryValidateUnc(string? path, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrEmpty(path) || path.Length < 5)
            return false;

        if (path[0] != '\\' || path[1] != '\\' || path[2] == '\\')
            return false;

        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            return false;

        if (path.IndexOf('/') >= 0 || path.IndexOf(':') >= 0 || path.IndexOf('@') >= 0)
            return false;

        ReadOnlySpan<char> span = path.AsSpan();

        while (span.Length > 2 && span[^1] == '\\')
            span = span[..^1];

        var text = span.ToString();
        var segments = text.Split('\\');

        var first = 0;
        while (first < segments.Length && segments[first].Length == 0)
            first++;

        // A server and a share, at minimum. "\\nas" alone names a host, not a
        // folder, and the library scan needs a folder.
        if (segments.Length - first < 2)
            return false;

        for (var i = first; i < segments.Length; i++)
        {
            var segment = segments[i];

            if (segment.Length == 0 || segment == "." || segment == "..")
                return false;

            foreach (var ch in segment)
            {
                if (ch < 0x20 || ch == 0x7F || ch is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*')
                    return false;
            }

            if (segment[^1] is ' ' or '.')
                return false;
        }

        normalized = text;

        return true;
    }
}
