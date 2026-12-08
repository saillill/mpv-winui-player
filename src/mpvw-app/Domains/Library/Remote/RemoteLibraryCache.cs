using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What one source currently looks like to the library: its last answer, and
/// whether the files behind that answer are still usable.
/// </summary>
internal readonly record struct RemoteSourceState(
    Guid Id,
    string Name,
    string Root,
    RemoteMediaKinds Kinds,
    RemoteScanStatus Status,
    bool HasAnswer,
    int FileCount,
    DateTimeOffset? LastSuccessAt)
{
    /// <summary>True when this source has cards to show, whatever its status.</summary>
    internal bool HasListing => FileCount > 0;
}

/// <summary>
/// The scanned listings, one per source, kept apart from the configuration file.
///
/// <para><b>Why it is a separate object.</b> A listing is a fact about the network
/// at a moment, not a setting: it is rebuilt on every successful scan, thrown away
/// when the source's root changes or the source goes, and never written to disk.
/// Keeping it beside the records in the store would make every scan a write of the
/// configuration file, and a crash mid-scan would then leave half a file whose
/// listings disagree with its sources.</para>
///
/// <para><b>Lifetime, in full.</b> The cache lives as long as the page that owns
/// it: it is created with the library, survives section switches and scans, and is
/// discarded when the page is torn down - nothing is restored from disk, so a
/// restart begins with no listings and every source starts in
/// <see cref="RemoteScanStatus.Unavailable"/> until its first scan answers. Within one
/// session a listing is replaced only by a SUCCESSFUL scan of the same source at the
/// same root; a failed or timed-out scan updates the status and leaves the listing
/// in place. It is dropped outright on three events: the source is removed, the
/// source's root changes (a listing of the old folder would be a listing of the
/// wrong files), and the page is torn down.</para>
///
/// <para><b>Why the listing is keyed by root as well as by id.</b> The id is what
/// survives a rename; the root is what the listing is OF. Storing both and comparing
/// both is what makes "the person just pointed this source at a different share"
/// invalidate the cards instead of showing the previous share's files under the new
/// name.</para>
///
/// <para>Pure: no WinUI, no file system, no network. The page owns the entries
/// built from these paths, because an entry carries a thumbnail and a tick and
/// those must survive a status change.</para>
/// </summary>
internal sealed class RemoteLibraryCache
{
    private sealed class Slot
    {
        internal required Guid Id { get; init; }

        internal required string Root { get; set; }

        /// <summary>
        /// The protocol this slot's listing came from, and the one that decides how
        /// two roots are compared. Stored rather than read off the source, because a
        /// slot outlives the edit that changed the protocol and the comparison has to
        /// be the one that was in force when the listing was made.
        /// </summary>
        internal string Protocol { get; set; } = RemoteProtocols.Smb;

        /// <summary>
        /// The Jellyfin account this slot's listing came from, or empty.
        ///
        /// <para>Stored for the same reason as <see cref="Protocol"/>: a slot outlives the
        /// edit that changed the account, and two accounts on one server see different
        /// libraries, so the comparison has to be made against the account the listing was
        /// actually produced by.</para>
        /// </summary>
        internal string JellyfinUserId { get; set; } = string.Empty;

        /// <summary>
        /// The Emby account this slot's listing came from, or empty.
        ///
        /// <para>Kept apart from <see cref="JellyfinUserId"/> rather than sharing one
        /// "account" field: the two are ids on different servers, and one field would make a
        /// source switched from Jellyfin to Emby look unchanged because the id happened to
        /// match - or, more likely, would be cleared by the switch and then not compared.</para>
        /// </summary>
        internal string EmbyUserId { get; set; } = string.Empty;

        /// <summary>
        /// The Emby server id this slot's listing came from, or empty.
        ///
        /// <para><b>Part of the key, and that is the point.</b> A Docker container rebuilt behind
        /// one hostname answers on the SAME address and the SAME Base URL path, with the same
        /// account still signed in by name - and knows nothing about the items the previous
        /// instance listed. Item ids are that server's primary keys, so a cached listing from the
        /// old instance names items the new one does not have. The address cannot see the
        /// difference; the server's own id can, and it is already recorded on the source.</para>
        /// </summary>
        internal string EmbyServerId { get; set; } = string.Empty;

        /// <summary>
        /// The Plex server's own id this slot's listing came from, or empty.
        ///
        /// <para><b>Part of the key for the reason <see cref="EmbyServerId"/> records, with more
        /// force.</b> A Plex item is identified by a ratingKey, which is that SERVER's primary
        /// key: two installs both have a ratingKey "1049" and they are different films. A
        /// container rebuilt behind one hostname lists different items under the same address, so
        /// a cached listing from the old instance would name items the new one does not have.</para>
        /// </summary>
        internal string PlexMachineIdentifier { get; set; } = string.Empty;

        /// <summary>
        /// The revision of the Plex token configuration this slot's listing came from, or empty.
        ///
        /// <para><b>The field that makes two accounts on one server distinguishable.</b> A Plex
        /// listing is not a set of addresses but a set of ratingKeys, and a ratingKey is that
        /// SERVER's primary key - so two accounts sharing one server answer the same key for
        /// items only one of them may see, and "recently added" is literally the previous
        /// account's list. The machine identifier cannot see the change, because the server did
        /// not change; the token did. This is the revision of the token configuration the listing
        /// was produced under, and a slot whose revision disagrees with the record's is a
        /// listing another account produced.</para>
        /// </summary>
        internal string PlexCredentialRevision { get; set; } = string.Empty;

        internal RemoteMediaKinds Kinds { get; set; }

        internal string Name { get; set; } = string.Empty;

        internal IReadOnlyList<string> Listing { get; set; } = [];

        /// <summary>False until the first answer of any kind arrives.</summary>
        internal bool HasAnswer { get; set; }

        internal RemoteScanStatus Status { get; set; } = RemoteScanStatus.Unavailable;

        /// <summary>
        /// When this source last answered successfully, or null.
        ///
        /// <para>Kept across a failure and reported on the manager's row, because
        /// "offline" alone leaves the reader asking the obvious question - how old
        /// are the cards I am looking at.</para>
        /// </summary>
        internal DateTimeOffset? LastSuccessAt { get; set; }

        /// <summary>
        /// True when the two roots name the same collection, by THIS slot's protocol.
        ///
        /// <para>A share compares case-insensitively; an HTTP path does not, because
        /// two collections may differ only in the case of a segment and treating them
        /// as one would show one collection's files under the other's name. Jellyfin
        /// takes the HTTP rule for the same reason, and because repointing a source from
        /// one server to another must invalidate everything the old one listed.
        /// </para>
        ///
        /// <para><b>A Jellyfin or Emby item's path is not an address at all</b>, so its slot
        /// additionally has to be invalidated when the ACCOUNT changes: two accounts on one
        /// server see different libraries, and a stale listing would show the previous
        /// account's files under the current one's name. The account id is therefore compared
        /// here, and the caller passes it with the root.</para>
        /// </summary>
        internal bool IsSameRoot(
            string? root,
            string? protocol,
            string? jellyfinUserId = null,
            string? embyUserId = null,
            string? embyServerId = null,
            string? plexMachineIdentifier = null,
            string? plexCredentialRevision = null)
        {
            var normalized = RemoteMediaSource.NormalizeProtocol(protocol);

            // A PROTOCOL SWITCH is a different source even when the address is one string. The
            // same URL answers as one product or the other, and the items are identified by
            // different schemes - jellyfin:<id>/<item> against emby:<id>/<item> against
            // plex:<id>/<level><id> - so a listing that survived the switch would be a set of
            // cards the new protocol's client cannot resolve. Compared first, because everything
            // below assumes one protocol.
            if (!string.Equals(Protocol, normalized, StringComparison.OrdinalIgnoreCase))
                return false;

            var http = string.Equals(Protocol, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, RemoteProtocols.WebDav, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Protocol, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, RemoteProtocols.Jellyfin, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Protocol, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, RemoteProtocols.Emby, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Protocol, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, RemoteProtocols.Plex, StringComparison.OrdinalIgnoreCase);

            if (!http)
                return string.Equals(Root, root, StringComparison.OrdinalIgnoreCase);

            if (!string.Equals(Root, root, StringComparison.Ordinal))
                return false;

            // Only a media-server slot compares accounts; the parameters are empty for the
            // other protocols and then the root comparison is the whole answer.
            if (jellyfinUserId is not null
                && !string.Equals(JellyfinUserId, jellyfinUserId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (embyUserId is not null
                && !string.Equals(EmbyUserId, embyUserId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // And the server that produced the listing. One address answering as another
            // installation (a container rebuilt behind one hostname) is another server whose item
            // ids mean nothing here, even when the account name and the address are unchanged.
            if (embyServerId is not null
                && !string.Equals(EmbyServerId, embyServerId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Plex's identity, on the same rule and for the same reason: a ratingKey is one
            // installation's primary key.
            if (plexMachineIdentifier is not null
                && !string.Equals(
                    PlexMachineIdentifier, plexMachineIdentifier, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // And the token configuration, which is the ONLY half that can see an account
            // change. Two accounts on one server report the same machineIdentifier, so without
            // this the previous account's listing survived a save of the new account's token -
            // and survived it hardest when the new account's first scan failed, because a
            // failure keeps the last answer by design. Compared ordinally: a revision is a hex
            // identifier, not a name.
            return plexCredentialRevision is null
                || string.Equals(
                    PlexCredentialRevision, plexCredentialRevision, StringComparison.Ordinal);
        }
    }

    private readonly Dictionary<Guid, Slot> _slots = [];

    /// <summary>The records the cache currently describes, in configuration order.</summary>
    internal IReadOnlyList<RemoteMediaSource> Sources { get; private set; } = [];

    /// <summary>
    /// Reconciles the cache with the stored records.
    ///
    /// <para>A source that is gone loses its slot; a source whose root moved loses
    /// its listing and starts again as "not asked yet". A rename or a change of
    /// libraries keeps everything: neither says anything about the files.</para>
    ///
    /// <returns>the ids whose cache was dropped, so the page can drop the matching
    /// entries in the same pass.</returns>
    /// </summary>
    internal IReadOnlyList<Guid> Sync(IReadOnlyList<RemoteMediaSource>? sources)
    {
        var next = sources ?? [];

        var present = new HashSet<Guid>(next.Count);

        foreach (var source in next)
            present.Add(source.Id);

        List<Guid> dropped = [];

        foreach (var id in _slots.Keys.ToList())
        {
            if (!present.Contains(id))
            {
                _slots.Remove(id);
                dropped.Add(id);
            }
        }

        foreach (var source in next)
        {
            if (!_slots.TryGetValue(source.Id, out var slot))
            {
                _slots[source.Id] = new Slot
                {
                    Id = source.Id,
                    Root = source.Root,
                    Protocol = source.Protocol,
                    JellyfinUserId = source.JellyfinUserId,
                    EmbyUserId = source.EmbyUserId,
                    EmbyServerId = source.EmbyServerId,
                    PlexMachineIdentifier = source.PlexMachineIdentifier,
                    PlexCredentialRevision = source.PlexCredentialRevision,
                    Kinds = source.Kinds,
                    Name = source.Name,
                };

                continue;
            }

            if (!slot.IsSameRoot(
                source.Root,
                source.Protocol,
                source.JellyfinUserId,
                source.EmbyUserId,
                source.EmbyServerId,
                source.PlexMachineIdentifier,
                source.PlexCredentialRevision))
            {
                // Same id, different collection, server or account: the listing belongs to
                // the old one - and for a media-server source the files themselves are a
                // different set of items, because item ids are per server.
                slot.Listing = [];
                slot.HasAnswer = false;
                slot.Status = RemoteScanStatus.Unavailable;
                slot.LastSuccessAt = null;
                slot.Root = source.Root;
                slot.Protocol = source.Protocol;
                slot.JellyfinUserId = source.JellyfinUserId;
                slot.EmbyUserId = source.EmbyUserId;
                slot.EmbyServerId = source.EmbyServerId;
                slot.PlexMachineIdentifier = source.PlexMachineIdentifier;
                slot.PlexCredentialRevision = source.PlexCredentialRevision;

                dropped.Add(source.Id);
            }

            slot.Name = source.Name;
            slot.Kinds = source.Kinds;
            slot.Protocol = source.Protocol;
            slot.JellyfinUserId = source.JellyfinUserId;
            slot.EmbyUserId = source.EmbyUserId;
            slot.EmbyServerId = source.EmbyServerId;
            slot.PlexMachineIdentifier = source.PlexMachineIdentifier;
            slot.PlexCredentialRevision = source.PlexCredentialRevision;
        }

        Sources = next;

        return dropped;
    }

    /// <summary>
    /// Records one scan's outcome.
    ///
    /// <para><see cref="RemoteScanStatus.Available"/> replaces the listing and stamps
    /// the time. Every other status only updates the status: the listing that is
    /// there is the last one that worked, and the reader keeps seeing it (dimmed
    /// and behind an "offline" banner) rather than watching the library empty
    /// itself because the laptop left the house.</para>
    ///
    /// <para>An answer for a root the cache does not hold is dropped rather than
    /// filed under the id: that is the shape of a scan that finished after the
    /// source had been repointed, and filing it would show one share's files under
    /// another share's name.</para>
    ///
    /// <para><b>A late answer is dropped by the same rule, and a Plex one needs
    /// <paramref name="plexCredentialRevision"/> to say so.</b> A scan that was asked under one
    /// token and finishes after the token was replaced is an answer about the previous account -
    /// the same shape as the repoint, and reachable without any network fault: the new account's
    /// first scan can fail, and a failure keeps the last listing by design, so the only thing
    /// that stops the OLD listing from being re-affirmed by the late answer is this comparison.
    /// Passing the revision the scan was STARTED under is what makes it a real question rather
    /// than the slot compared against itself.</para>
    /// </summary>
    internal bool Record(
        Guid id,
        string root,
        RemoteScanResult result,
        string? plexCredentialRevision = null)
    {
        if (result is null || !_slots.TryGetValue(id, out var slot))
            return false;

        // The slot's own protocol and account: an answer for a level is only filed under the
        // identity that asked. A scan that finishes after a repoint, an account change or a server
        // replacement is dropped rather than shown under the new name.
        if (!slot.IsSameRoot(
            root,
            slot.Protocol,
            slot.JellyfinUserId,
            slot.EmbyUserId,
            slot.EmbyServerId,
            slot.PlexMachineIdentifier,
            plexCredentialRevision))
        {
            return false;
        }

        slot.HasAnswer = true;
        slot.Status = result.Status;

        if (result.Status != RemoteScanStatus.Available)
            return false;

        slot.Listing = result.Paths;
        slot.LastSuccessAt = DateTimeOffset.Now;

        return true;
    }

    /// <summary>
    /// The SMB-shaped overload, kept because a share's answer is already an
    /// <see cref="SmbScanResult"/> at the call site and wrapping it there would put the
    /// same conversion in three places.
    /// </summary>
    internal bool Record(Guid id, string root, SmbScanResult result) =>
        result is null || !Record(id, root, RemoteScanResult.From(result))
            ? false
            : true;

    /// <summary>
    /// Marks a source as "asked, and the answer replaces everything" without a new
    /// listing - used when a scan is started so the UI can say "scanning".
    ///
    /// <para>Deliberately not a state the cache reports: the page owns "in
    /// progress", because the cache describes answers. This only exists so a
    /// repointed source's old status cannot outlive the repoint.</para>
    /// </summary>
    internal void Forget(Guid id)
    {
        if (!_slots.TryGetValue(id, out var slot))
            return;

        slot.Listing = [];
        slot.HasAnswer = false;
        slot.Status = RemoteScanStatus.Unavailable;
        slot.LastSuccessAt = null;
    }

    /// <summary>The files cached for one source, or empty.</summary>
    internal IReadOnlyList<string> ListingOf(Guid id) =>
        _slots.TryGetValue(id, out var slot) ? slot.Listing : [];

    /// <summary>One source's state, or null when the cache does not hold it.</summary>
    internal RemoteSourceState? StateOf(Guid id)
    {
        if (!_slots.TryGetValue(id, out var slot))
            return null;

        return new RemoteSourceState(
            slot.Id,
            slot.Name,
            slot.Root,
            slot.Kinds,
            slot.Status,
            slot.HasAnswer,
            slot.Listing.Count,
            slot.LastSuccessAt);
    }

    /// <summary>
    /// The source a path belongs to, when exactly one claims it.
    ///
    /// <para>Compared case-insensitively and on the separator boundary (see
    /// <see cref="RemoteMediaSource.Contains"/>). Ambiguity - two sources where one
    /// root is inside the other - resolves to the LONGEST matching root, because
    /// that is the more specific statement.</para>
    /// </summary>
    internal Guid? SourceOf(string? path)
    {
        Guid? found = null;
        var longest = -1;

        foreach (var source in Sources)
        {
            if (!source.Contains(path))
                continue;

            if (source.Root.Length <= longest)
                continue;

            longest = source.Root.Length;
            found = source.Id;
        }

        return found;
    }

    /// <summary>True when any source that feeds the given library is offline.</summary>
    internal bool AnyOffline(RemoteMediaKinds kinds)
    {
        foreach (var source in Sources)
        {
            if ((source.Kinds & kinds) == RemoteMediaKinds.None)
                continue;

            if (!_slots.TryGetValue(source.Id, out var slot))
                continue;

            if (slot.HasAnswer && slot.Status != RemoteScanStatus.Available)
                return true;
        }

        return false;
    }
}
