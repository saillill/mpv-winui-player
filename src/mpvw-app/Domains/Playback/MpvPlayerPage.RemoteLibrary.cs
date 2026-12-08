using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.Playback.Cards;
using mpv_winui.Platform.AppModel;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;

namespace mpv_winui.Domains.Playback;

public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// How long one source may take before the caller stops waiting.
    ///
    /// <para>The enumeration itself cannot be cancelled (see
    /// <see cref="SmbMediaBrowser"/>), so this is the reader's deadline, not a hard
    /// stop: the UI reports "no answer" and the library keeps its previous cards.
    /// Eight seconds is longer than a healthy share needs for a few thousand files
    /// and shorter than a person waits before deciding something is broken.</para>
    /// </summary>
    private static readonly TimeSpan RemoteScanTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long one WebDAV listing may take.
    ///
    /// <para>Longer than the share's deadline because a PROPFIND is two round trips
    /// over TLS where a share's enumeration is one local protocol exchange, and a
    /// collection with a thousand children is a larger body than a directory listing.
    /// Twelve seconds is still shorter than a person waits before deciding something is
    /// broken.</para>
    /// </summary>
    private static readonly TimeSpan RemoteDavTimeout = TimeSpan.FromSeconds(12);

    /// <summary>
    /// How long one media-server request may take.
    ///
    /// <para>Longer than a share's deadline and the same as a PROPFIND's: a server listing is one
    /// HTTP round trip and a JSON body, and a server that is scanning is slow in the same way a
    /// NAS is. Fifteen seconds is still shorter than a person waits before deciding something is
    /// broken, and the browse path is separate so a slow scan never blocks the grid.</para>
    ///
    /// <para><b>One deadline for both media servers, under a name that says so.</b> The constant
    /// was <c>RemoteMediaServerTimeout</c> when Jellyfin was the only one; Emby reuses it because the
    /// shape of the wait is the same, and a second constant with the same value would be two
    /// numbers to keep in step for no benefit.</para>
    /// </summary>
    private static readonly TimeSpan RemoteMediaServerTimeout = TimeSpan.FromSeconds(15);

    // RemoteMediaKinds 的音乐/视频取值集中在此：来源记录的标志位若改名字，只改这两行。
    private const RemoteMediaKinds RemoteAudioKinds = RemoteMediaKinds.Music;
    private const RemoteMediaKinds RemoteVideoKinds = RemoteMediaKinds.Video;

    /// <summary>The last successful listing per source, and every source's status.</summary>
    private readonly RemoteLibraryCache _remoteCache = new();

    /// <summary>
    /// The cards built from the cache, per source.
    ///
    /// <para>Separate from the cache because an entry carries state the cache must
    /// not know about - a thumbnail that has decoded, a tick the user made, the
    /// playing stripe. A successful scan replaces one source's list; a status
    /// change does not touch it, which is what keeps a share going offline from
    /// clearing covers and ticks off the cards that are still on screen.</para>
    /// </summary>
    private readonly Dictionary<Guid, IReadOnlyList<LibraryEntry>> _remoteEntries = new();

    /// <summary>The configured sources, in file order. Replaced on every refresh.</summary>
    private IReadOnlyList<RemoteMediaSource> _remoteSources = [];

    /// <summary>Which sources the grid is filtering to. Survives a rescan.</summary>
    private RemoteFilter _remoteFilter = RemoteFilter.All;

    /// <summary>Why the source file could not be used, or null.</summary>
    private string? _remoteLoadProblem;

    private CancellationTokenSource? _remoteRefresh;

    private static RemoteMediaSourceStore RemoteSourceStore =>
        RemoteMediaSourceStore.At(AppData.Current.ResolveLocalData("remote-media-sources.json"));

    /// <summary>
    /// The stored credential for one source, or null when it has none or is not a
    /// WebDAV source.
    ///
    /// <para>Read at the moment a request is about to be made rather than cached with
    /// the record: the credential store is the only place an account can change, and a
    /// copy held for the life of the page would answer with a password the user has
    /// since replaced. It is never stored on the source record, so it cannot reach the
    /// JSON file, the log or the queue.</para>
    /// </summary>
    private static WebDavCredential? CredentialFor(RemoteMediaSource source)
    {
        if (!source.IsWebDav)
            return null;

        try
        {
            return WebDavCredentials.Read(source.Id) is { } stored && stored.IsUsable
                ? new WebDavCredential(stored.User, stored.Password)
                : null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // A credential store that refuses is "no credential" for this attempt: the
            // request then runs anonymously and the server says yes or no. Raising
            // here would turn a locked profile into an unreachable source.
            _ = ex;

            return null;
        }
    }

    /// <summary>
    /// The stored Jellyfin session for one source, or null when it has none.
    ///
    /// <para><b>Read per request, like the WebDAV credential.</b> The store is the only
    /// place a session can change - a re-sign-in, a sign-out, a new token after the old one
    /// was replaced - and a copy taken at scan time would answer with a token the server has
    /// already revoked. Nothing here is put on the record, so it cannot reach the JSON file,
    /// the log or the queue.</para>
    ///
    /// <para><b>The authority is checked, not assumed.</b> A session is only returned when it
    /// was minted for the server the record currently names. Repointing a source at another
    /// address therefore does not offer the old token to the new host - it reports "sign in
    /// again" instead, which is the honest answer.</para>
    /// </summary>
    private static JellyfinCredential? JellyfinSessionFor(RemoteMediaSource source)
    {
        if (!source.IsJellyfin)
            return null;

        try
        {
            if (JellyfinCredentials.Read(source.Id) is not { IsUsable: true } stored)
                return null;

            var credential = new JellyfinCredential(
                stored.User, stored.Token, stored.Authority, JellyfinClient.DeviceIdFor(source.Id));

            // A token issued for a different server is not offered to this one, and a token
            // whose authority matches but whose record now points elsewhere is treated the
            // same way. Both end at "sign in again".
            return credential.AppliesTo(source.JellyfinServer) ? credential : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // A locked credential store is "no session" for this attempt: the source then
            // reports that it needs a sign-in rather than becoming unreachable.
            return null;
        }
    }

    /// <summary>
    /// The sources that feed one library, in file order.
    ///
    /// <para>Filtered by KIND here rather than at the call site, because three
    /// callers ask the same question: the entries, the filter menu and the offline
    /// banner must agree about which sources the music section is about.</para>
    /// </summary>
    private IEnumerable<RemoteMediaSource> RemoteSourcesFor(RemoteMediaKinds kinds) =>
        _remoteSources.Where(source => (source.Kinds & kinds) != RemoteMediaKinds.None);

    /// <summary>True when either library has at least one source configured.</summary>
    private bool HasAnyRemoteSource => _remoteSources.Count > 0;

    /// <summary>
    /// The network cards to add to one library's list, after the source filter.
    ///
    /// <para>The kind is applied twice on purpose - once per source (which
    /// libraries it feeds) and once per entry (which files it holds). A source can
    /// legitimately feed both, and a `.mkv` inside a music-and-video source must
    /// not appear in the music library.</para>
    ///
    /// <para><b>One card per path, owned by the most specific source.</b> Two
    /// sources may nest - a whole share and one folder inside it, which is the
    /// useful way to give one folder to music and the rest to video - and each
    /// listing then holds the same file. Concatenating the lists drew the file
    /// twice, and no click could tell the two cards apart: measured, a nested pair
    /// put `smb-known` on screen twice. So a path is filed under the LONGEST root
    /// that claims it, which is the more specific statement and the one the person
    /// made deliberately when they added the inner folder.</para>
    /// </summary>
    private IEnumerable<LibraryEntry> RemoteEntriesFor(RemoteMediaKinds kinds)
    {
        var wantAudio = (kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

        var byPath = new Dictionary<string, (int RootLength, LibraryEntry Entry)>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in _remoteSources)
        {
            if ((source.Kinds & kinds) == RemoteMediaKinds.None)
                continue;

            if (!_remoteFilter.IncludesSource(source.Id))
                continue;

            if (!_remoteEntries.TryGetValue(source.Id, out var entries))
                continue;

            foreach (var entry in entries)
            {
                // 同一源可同时含音乐与视频，必须按本次请求的种类再筛，避免串类。
                //
                // A COLLECTION is never filtered by kind, and that exception is not a
                // convenience: a folder has no media extension, so the kind test would
                // drop every collection in a WebDAV source and the person would see a
                // source that scanned fine and produced no cards. Which library a folder
                // belongs to cannot be known until it is opened - the files inside
                // decide - so it is offered to both.
                var isCollection = entry.IsFolderEntry;

                // A Jellyfin item says which library it belongs to itself, and it has to:
                // its path is `jellyfin:<sourceId>/<itemId>`, which has no extension, so the
                // extension test answers "neither" for every film on the server. Measured in
                // the acceptance run: the server listed the film, the browser built the card
                // (the play-chain log said `kind=Video`), and the library drew nothing,
                // because the two extension tests are the only thing that decides here and
                // the path is an identity rather than a file name. The rule is stated once,
                // in RemoteCardKinds, so it can be pinned without a window.
                if (RemoteCardKinds.Belongs(
                    entry.Path, entry.IsVideo, isCollection, wantAudio, wantVideo))
                {
                    if (!byPath.TryGetValue(entry.Path, out var existing)
                        || source.Root.Length > existing.RootLength)
                    {
                        byPath[entry.Path] = (source.Root.Length, entry);
                    }
                }
            }
        }

        return byPath.Values.Select(pair => pair.Entry);
    }

    /// <summary>Applies the source filter to the LOCAL half of a library list.</summary>
    private IEnumerable<LibraryEntry> LocalEntriesAfterSourceFilter(IEnumerable<LibraryEntry> local) =>
        _remoteFilter.IncludesLocal ? local : [];

    /// <summary>
    /// Reads the source file, scans every source and repaints.
    ///
    /// <para><b>One refresh at a time.</b> A second call cancels the first, which is
    /// what makes a save or a rescan land once instead of twice. The generation
    /// check is separate from the cancellation and stays: a scan that has already
    /// returned cannot repaint a library that was rebuilt while it was in flight.</para>
    ///
    /// <para><b>Failures keep the previous state.</b> A damaged or unreadable source
    /// file is reported (see <see cref="_remoteLoadProblem"/>) and the previous
    /// sources and cards stay on screen: an install whose file was hand-edited must
    /// not lose its library in the same breath as the parse error.</para>
    /// </summary>
    private async Task RefreshRemoteLibraryAsync(int generation)
    {
        var cts = new CancellationTokenSource();
        var superseded = Interlocked.Exchange(ref _remoteRefresh, cts);
        superseded?.Cancel(); // 上一轮自己负责释放自己的 CTS

        try
        {
            var load = await RemoteSourceStore.LoadAsync(cts.Token);
            if (!IsRemoteGenerationCurrent(generation, cts.Token))
                return;

            _remoteLoadProblem = load.Problem;

            if (load.IsDamaged)
            {
                // Nothing new to scan, and the old list is the most truthful thing
                // available. The banner explains it.
                ApplyRemoteSourceChrome();
                ApplyRemoteBanner();
                return;
            }

            SyncRemoteSources(load.Sources);

            // The list just changed under any playback that is running. A relay opened for an
            // Emby source that this load no longer describes - removed by another window, or
            // repointed by a hand-edit of the file - is closed here rather than left listening.
            RetireEmbyRelayIfAuthorityGone();

            // The toolbar and the filter depend on the list that was just read, so
            // they are refreshed here rather than only at section-change time: a
            // save can add the FIRST source, and the rescan button and the filter
            // must appear without the person switching sections.
            ApplyRemoteSourceChrome();

            var scans = new List<Task>(_remoteSources.Count);
            foreach (var source in _remoteSources)
                scans.Add(ScanRemoteSourceAsync(source, generation, cts.Token));

            await Task.WhenAll(scans);
            if (!IsRemoteGenerationCurrent(generation, cts.Token))
                return;

            ApplyRemoteBanner();
            ApplyLibraryFilter();
        }
        catch (OperationCanceledException)
        {
            // 被更新的刷新取代，或页面已销毁：正常退出。
        }
        catch (InvalidDataException)
        {
            // 源配置损坏：保留上一轮缓存，界面由 RemoteLibraryOffline/损坏提示说明。
        }
        catch (IOException)
        {
            // 本地源配置读写失败：不上报 UI，保留上一轮缓存。
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "刷新远程媒体库失败");
        }
        finally
        {
            Interlocked.CompareExchange(ref _remoteRefresh, null, cts);
            cts.Dispose();
        }
    }

    private async Task ScanRemoteSourceAsync(RemoteMediaSource source, int generation, CancellationToken ct)
    {
        // A media server is the one protocol whose answer is a set of ITEM IDENTITIES rather
        // than addresses, so its scan produces cards directly and the cache only learns the
        // status and a count. The two are kept together here rather than threaded through
        // RemoteScanResult, whose Paths are strings on purpose - a server item is not a path and
        // pretending it is would be the "treat a URL as a local path" mistake in a new costume.
        IReadOnlyList<LibraryEntry>? serverEntries = null;

        RemoteScanResult? result;

        if (source.IsJellyfin)
        {
            var scan = await ScanJellyfinSourceAsync(source, ct);

            result = scan?.Result;
            serverEntries = scan?.Entries;
        }
        else if (source.IsEmby)
        {
            var scan = await ScanEmbySourceAsync(source, ct);

            result = scan?.Result;
            serverEntries = scan?.Entries;
        }
        else if (source.IsPlex)
        {
            var scan = await ScanPlexSourceAsync(source, ct);

            result = scan?.Result;
            serverEntries = scan?.Entries;
        }
        else
        {
            result = source.IsWebDav
                ? await ScanWebDavSourceAsync(source, ct)
                : await ScanSmbSourceAsync(source, ct);
        }

        if (result is null)
            return;

        if (!IsRemoteGenerationCurrent(generation, ct))
            return;

        // The cache refuses an answer for a root it no longer holds, which is how a
        // scan that finished after the source was repointed cannot file one share's
        // files under another share's name.
        //
        // The Plex revision is passed IN, from the record this scan was started for, and not
        // read off the slot: a token replaced while the request was in flight has to make this
        // an answer about the old account. Comparing the slot with itself would always agree,
        // which is the defect this parameter exists to close.
        if (!_remoteCache.Record(
            source.Id,
            source.Root,
            result,
            source.IsPlex ? source.PlexCredentialRevision : null))
        {
            return;
        }

        if (result.Status != RemoteScanStatus.Available)
        {
            // 未成功（拒绝访问/失联/超时/缺失）：保留同根旧条目。
            return;
        }

        // And the cards are filed under the same binding: a late Plex answer whose revision no
        // longer matches the record must not replace the grid either, or the cache would hold
        // "no answer" while the screen showed the previous account's sections.
        if (source.IsPlex
            && !(_remoteSources.FirstOrDefault(current => current.Id == source.Id)
                is { } latest && latest.HasSameBinding(source)))
        {
            return;
        }

        _remoteEntries[source.Id] = serverEntries ?? BuildRemoteEntries(source, result.Paths);
    }

    /// <summary>
    /// One SMB source: the share's own scan, or null when the attempt ended without an
    /// answer the cache may file.
    /// </summary>
    private async Task<RemoteScanResult?> ScanSmbSourceAsync(RemoteMediaSource source, CancellationToken ct)
    {
        try
        {
            return RemoteScanResult.From(
                await SmbMediaBrowser.ScanAsync(source.Root, true, RemoteScanTimeout, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (InvalidDataException)
        {
            return null; // 数据异常：保留同根旧缓存
        }
        catch (IOException)
        {
            return null; // 失联：保留同根旧缓存
        }
    }

    /// <summary>
    /// One WebDAV source: a single PROPFIND against its root.
    ///
    /// <para><b>Where the traversal lives.</b> Depth: 1 on the configured root only -
    /// the listing is the root's immediate children, and a collection among them is a
    /// card that opens on click. That is the browse model the task offers
    /// ("traversal or browsing, your choice"): the library shows one level, and the
    /// next level is a request the person makes rather than one this app makes for
    /// them, so a library over a slow link costs one round trip and not a walk.</para>
    ///
    /// <para>The credential is read here, per scan, from the credential store.</para>
    /// </summary>
    private async Task<RemoteScanResult?> ScanWebDavSourceAsync(RemoteMediaSource source, CancellationToken ct)
    {
        var root = source.WebDavRoot;

        if (root is null)
            return new RemoteScanResult(RemoteScanStatus.Refused, []);

        try
        {
            var listing = await WebDavBrowser.ListAsync(
                root, root.Uri, CredentialFor(source), RemoteDavTimeout, ct);

            if (listing.Status != WebDavScanStatus.Available)
                return new RemoteScanResult(RemoteScanStatusMap.From(listing.Status), []);

            return new RemoteScanResult(
                RemoteScanStatus.Available,
                listing.Entries.Select(entry => entry.Url.AbsoluteUri).ToList());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// One Jellyfin source: the libraries this account may see, as the first level.
    ///
    /// <para><b>Why the top level is the views.</b> A Jellyfin server has no single root
    /// collection: what exists is a set of libraries, and which of them answer is a fact
    /// about the ACCOUNT rather than about the server. Measured against two accounts on one
    /// instance: the administrator saw three libraries and the restricted account saw one.
    /// Asking <c>/UserViews</c> is therefore the only scan that answers "what may this
    /// person browse", and a recursive walk of anything else would either show libraries they
    /// cannot open or miss ones they can.</para>
    ///
    /// <para><b>Nothing goes into the shared path list.</b> A Jellyfin card's path is an item
    /// identity, so the cards are built here and handed back beside the status. What the
    /// cache records is the count, which is what the manager's row prints.</para>
    ///
    /// <para><b>A source with no session is Refused, not empty.</b> "Sign in again" and "this
    /// library is empty" are different sentences, and a scan that reported success with no
    /// cards would say the second when the first is true.</para>
    /// </summary>
    private async Task<JellyfinScan?> ScanJellyfinSourceAsync(RemoteMediaSource source, CancellationToken ct)
    {
        var root = source.JellyfinServer;

        if (root is null)
            return new JellyfinScan(new RemoteScanResult(RemoteScanStatus.Refused, []), []);

        var credential = JellyfinSessionFor(source);

        if (credential is not { } session)
        {
            // No session, or one minted for a server this record no longer names.
            return new JellyfinScan(
                new RemoteScanResult(RemoteScanStatus.Refused, []), []);
        }

        try
        {
            var listing = await JellyfinBrowser.ListViewsAsync(source, session, RemoteMediaServerTimeout, ct);

            if (listing.Status != JellyfinStatus.Available)
            {
                return new JellyfinScan(
                    new RemoteScanResult(RemoteScanStatusMap.From(listing.Status), []), []);
            }

            var entries = BuildJellyfinEntries(source, listing);

            return new JellyfinScan(
                new RemoteScanResult(RemoteScanStatus.Available, []), entries);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>One Jellyfin scan's answer: the status the cache records, and the cards.</summary>
    private sealed record JellyfinScan(RemoteScanResult Result, IReadOnlyList<LibraryEntry> Entries);

    /// <summary>
    /// One Emby source: the libraries this account may see, as the first level.
    ///
    /// <para><b>Why the top level is the views.</b> An Emby server has no single root
    /// collection: what exists is a set of libraries, and which of them answer is a fact about
    /// the ACCOUNT rather than about the server - Emby's per-user policy decides which folders a
    /// user may see. Asking for this user's views is therefore the only scan that answers "what
    /// may this person browse".</para>
    ///
    /// <para><b>Nothing goes into the shared path list.</b> An Emby card's path is an item
    /// identity, so the cards are built here and handed back beside the status. What the cache
    /// records is the count, which is what the manager's row prints.</para>
    ///
    /// <para><b>A source with no session is Refused, not empty.</b> "Sign in again" and "this
    /// library is empty" are different sentences, and a scan that reported success with no cards
    /// would say the second when the first is true.</para>
    /// </summary>
    private async Task<EmbyScan?> ScanEmbySourceAsync(RemoteMediaSource source, CancellationToken ct)
    {
        var root = source.EmbyServer;

        if (root is null)
            return new EmbyScan(new RemoteScanResult(RemoteScanStatus.Refused, []), []);

        var credential = EmbySessionFor(source);

        if (credential is not { } session)
        {
            // No session, or one minted for another server, path or account.
            return new EmbyScan(new RemoteScanResult(RemoteScanStatus.Refused, []), []);
        }

        try
        {
            var listing = await EmbyBrowser.ListViewsAsync(source, session, RemoteMediaServerTimeout, ct);

            if (listing.Status != EmbyStatus.Available)
            {
                return new EmbyScan(
                    new RemoteScanResult(RemoteScanStatusMap.From(listing.Status), []), []);
            }

            var entries = BuildEmbyEntries(source, listing);

            return new EmbyScan(new RemoteScanResult(RemoteScanStatus.Available, []), entries);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>One Emby scan's answer: the status the cache records, and the cards.</summary>
    private sealed record EmbyScan(RemoteScanResult Result, IReadOnlyList<LibraryEntry> Entries);

    /// <summary>
    /// One Plex source: the library sections this token may see, as the first level.
    ///
    /// <para><b>Why the top level is the sections.</b> A PMS has no single root collection: what
    /// exists is a set of typed libraries, and which of them answer is a fact about the ACCOUNT
    /// behind the token rather than about the server. <c>/library/sections</c> is therefore the
    /// only scan that answers "what may this person browse", and a walk of anything else would
    /// either show libraries the account cannot open or miss ones it can.</para>
    ///
    /// <para><b>Nothing goes into the shared path list.</b> A Plex card's path is a level
    /// identity, so the cards are built here and handed back beside the status. What the cache
    /// records is the count, which is what the manager's row prints.</para>
    ///
    /// <para><b>A source with no token is Refused, not empty.</b> "Paste a token" and "this
    /// library is empty" are different sentences, and a scan that reported success with no cards
    /// would say the second when the first is true.</para>
    /// </summary>
    private async Task<PlexScan?> ScanPlexSourceAsync(RemoteMediaSource source, CancellationToken ct)
    {
        var root = source.PlexServer;

        if (root is null)
            return new PlexScan(new RemoteScanResult(RemoteScanStatus.Refused, []), []);

        var session = PlexSessionFor(source);

        if (session is not { } credential)
        {
            // No token, or one configured for another address, another Base URL path or another
            // server identity.
            return new PlexScan(new RemoteScanResult(RemoteScanStatus.Refused, []), []);
        }

        try
        {
            var listing = await PlexBrowser.ListSectionsAsync(
                source, credential, credential.Token, RemoteMediaServerTimeout, ct);

            if (listing.Status != PlexStatus.Available)
            {
                return new PlexScan(
                    new RemoteScanResult(RemoteScanStatusMap.From(listing.Status), []), []);
            }

            var entries = BuildPlexSectionEntries(source, listing);

            return new PlexScan(
                new RemoteScanResult(RemoteScanStatus.Available, []), entries);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>One Plex scan's answer: the status the cache records, and the cards.</summary>
    private sealed record PlexScan(RemoteScanResult Result, IReadOnlyList<LibraryEntry> Entries);

    private static IReadOnlyList<LibraryEntry> BuildRemoteEntries(
        RemoteMediaSource source,
        IReadOnlyList<string> files)
    {        var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;
        var entries = new List<LibraryEntry>(files.Count);

        foreach (var path in files)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            if (source.IsWebDav)
            {
                // A WebDAV listing reports folders as well as files, and a folder is
                // the way to the next level: it becomes a card that opens rather than
                // one that plays. It is offered to BOTH libraries, because a folder
                // has not said which kind of media is inside it until it is opened.
                if (path.EndsWith('/'))
                {
                    if (LibraryEntry.FromRemoteFolder(path, source.Name, source.Id) is { } folder)
                        entries.Add(folder);

                    continue;
                }
            }

            if ((wantAudio && MediaKinds.IsAudio(path)) || (wantVideo && MediaKinds.IsVideo(path)))
            {
                if (LibraryEntry.FromRemoteFile(path, source.Name, source.Id) is { } entry)
                    entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>
    /// Reconciles the cache and the cards with the records just read.
    ///
    /// <para>The cache owns "which source, which root, which status"; this method
    /// owns the cards. When the cache drops a source - removed, or repointed -
    /// its cards go with it, because they describe files that source no longer
    /// claims.</para>
    /// </summary>
    private void SyncRemoteSources(IReadOnlyList<RemoteMediaSource>? sources)
    {
        var dropped = _remoteCache.Sync(sources);

        _remoteSources = _remoteCache.Sources;

        foreach (var id in dropped)
        {
            _remoteEntries.Remove(id);

            // A dropped slot means the source is gone or was repointed. Either way its
            // WebDAV trail points into a collection that is no longer the one being
            // looked at, and the next "up" press would request the wrong level. A media
            // server's trail has the same problem for the same reason, and its item ids
            // belong to the server that issued them.
            ResetWebDavBrowse(id);
            ResetJellyfinBrowse(id);
            ResetEmbyBrowse(id);
            ResetPlexBrowse(id);
        }

        // A filter pointing at a source that is gone would show an empty library
        // with nothing on screen explaining it.
        if (_remoteFilter.Mode == RemoteFilterMode.Source
            && !_remoteSources.Any(source => source.Id == _remoteFilter.SourceId))
            _remoteFilter = RemoteFilter.All;
    }

    private bool IsRemoteGenerationCurrent(int generation, CancellationToken ct)
        => generation == _libraryGeneration && !_tornDown && !ct.IsCancellationRequested;

    /// <summary>The page's answer to the manager dialog's "which state is this in?".</summary>
    private RemoteSourceState? RemoteStateOf(Guid id) => _remoteCache.StateOf(id);
}
