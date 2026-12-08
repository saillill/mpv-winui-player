using Microsoft.UI.Xaml;
using mpv_winui.Domains.Library;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// One card in the library: a real file, from the player's own watch
    /// history.
    ///
    /// The previous version of this type was an empty placeholder - the grid
    /// drew a fixed number of grey blocks per section so the layout could be
    /// seen. That was honest while there was no source behind it and is exactly
    /// what the cards are named after: they looked like content while being
    /// none, and the first thing anyone asked on seeing them was why the music
    /// and video libraries were blank.
    /// </summary>
    public sealed partial class LibraryEntry : INotifyPropertyChanged
    {
        /// <summary>Absolute path, and the identity of the card.</summary>
        public string Path { get; init; } = string.Empty;

        /// <summary>
        /// The network source this entry came from, or empty for a local file.
        ///
        /// <para>Data, like every other caption: the card prints it from here so a
        /// data template never reaches for a global. Empty is the answer for every
        /// local file, and the card draws no badge for it - "Local" is not a source
        /// a person needs labelling, it is what the library was before shares
        /// existed.</para>
        ///
        /// <para>Carried across the rebuild methods below for the same reason
        /// <see cref="Year"/> is: they construct a NEW object, so a field they forget
        /// is emptied rather than kept.</para>
        /// </summary>
        public string SourceName { get; init; } = string.Empty;

        /// <summary>True when this card came from a network source.</summary>
        public bool IsRemoteSource => !string.IsNullOrEmpty(SourceName);

        /// <summary>
        /// True when this entry's file lives somewhere that is not the local disk, and
        /// the passes that read the file itself must skip it.
        ///
        /// <para>Three passes ask this - thumbnails, music tags and video lengths - and
        /// every one of them would open the file per card with no cap and no
        /// cancellation, which is the uncapped I/O this feature must not do over a
        /// network. Computed from the path rather than from
        /// <see cref="SourceName"/> so it also holds for an entry built by the local
        /// scan of a share's UNC path, which is a thing a person can do by binding
        /// <c>\\nas\media</c> as a library folder.</para>
        ///
        /// <para><b>An HTTP URL counts.</b> A WebDAV entry's path is an absolute URL,
        /// and opening one per card is the same unbounded burst over a slower protocol
        /// with a credential attached to every request. The URL test is on the scheme
        /// prefix so it cannot be fooled by a local path that happens to contain
        /// <c>http</c>.</para>
        /// </summary>
        public bool IsNetworkPath =>
            Path.StartsWith(@"\\", StringComparison.Ordinal)
            || Path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || Path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || JellyfinIdentity.IsJellyfinPath(Path)
            || EmbyIdentity.IsEmbyPath(Path)
            || PlexIdentity.IsPlexPath(Path);

        /// <summary>
        /// The same test as <see cref="IsNetworkPath"/>, for a bare string.
        ///
        /// <para>Exists because the caption rules are decided from a path in places that do
        /// not hold an entry - the card's own <c>FileNameOf</c> is one - and asking the same
        /// question two ways is how the two answers drift. A path is a path on this machine
        /// only when it is none of these five shapes.</para>
        /// </summary>
        internal static bool IsNetworkPathShape(string? path) =>
            !string.IsNullOrEmpty(path)
            && (path.StartsWith(@"\\", StringComparison.Ordinal)
                || path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || JellyfinIdentity.IsJellyfinPath(path)
                || EmbyIdentity.IsEmbyPath(path)
                || PlexIdentity.IsPlexPath(path));

        /// <summary>
        /// The entry's own name: the media title mpv recorded, or the file name
        /// when the file carried no title.
        ///
        /// Not necessarily what a card prints - the card's caption has its own
        /// rule and reads <see cref="TagTitle"/> first. This is the name the
        /// now-playing peek shows, and the one the library is searched and
        /// sorted by.
        /// </summary>
        public string Title { get; init; } = string.Empty;

        /// <summary>
        /// The title tag a tag pass actually read out of the file, or empty.
        ///
        /// Separate from <see cref="Title"/> because a card has to tell "this file
        /// carries a title" from "the player had some name for it": a media title
        /// can be a date string, a tag title is the song. Only the tag one belongs
        /// on a music card.
        ///
        /// Filled only by the music tag pass (<see cref="FromFileWithTags"/> and
        /// <see cref="WithTags"/>), which never visits a video, so a video cannot
        /// reach it and keeps its file name.
        /// </summary>
        public string TagTitle { get; init; } = string.Empty;

        /// <summary>
        /// The folder the file lives in.
        ///
        /// Not the duration. The watch history records no duration, and the
        /// only way to get one is to open the file - which for a grid of a
        /// hundred cards means opening a hundred files to draw a caption. The
        /// folder is free, and it is the thing that actually distinguishes two
        /// files with similar names.
        /// </summary>
        public string Subtitle { get; init; } = string.Empty;

        public bool IsVideo { get; init; }

        /// <summary>
        /// The album tag, or empty.
        ///
        /// Read from the shell property store (<c>System.Music.AlbumTitle</c>),
        /// which is the indexed service the thumbnails already come from. The
        /// music library's "Albums" tab groups on this; an empty value is a real
        /// answer and becomes the single "unknown album" group rather than
        /// dropping the file.
        /// </summary>
        public string Album { get; init; } = string.Empty;

        /// <summary>
        /// The artist tag, album artist as the fallback.
        ///
        /// "Albums" groups on <see cref="Album"/> and "Artists" on this. The
        /// fallback matters for compilations: a track whose <c>Artist</c> is
        /// "Various Artists" but whose album artist is one performer belongs
        /// under that performer in an artist list, which is what every reference
        /// player does.
        /// </summary>
        public string Artist { get; init; } = string.Empty;

        /// <summary>
        /// The genre tag, or empty. The album page's track table has a genre
        /// column, as the reference player's does.
        /// </summary>
        public string Genre { get; init; } = string.Empty;

        /// <summary>
        /// The release year from the tag, or null when the file carries none.
        ///
        /// Null rather than 0: the Albums and Songs tabs group by this value, and a
        /// zero-year group would collect every untagged file under a heading that is
        /// not a year. Those files are reachable through the single "unknown" bucket
        /// instead, which is the same rule the artist and album groupings follow.
        /// </summary>
        public int? Year { get; init; }

        /// <summary>
        /// When this file first entered the library, as the file system reports it.
        ///
        /// The file CREATION time, not <see cref="Time"/>: Time is when the watch
        /// history last recorded a play, so sorting by it answers "what did I listen to
        /// most recently", which is a different question from "what did I add most
        /// recently". A file copied in with its original timestamps keeps them, which
        /// is the honest answer for a library assembled from existing folders.
        /// </summary>
        public DateTimeOffset? AddedAt { get; init; }

        /// <summary>
        /// True only for the pseudo-entry that stands for a directory.
        ///
        /// <para>A separate flag rather than "has no duration": an untagged file has no
        /// duration either, and treating that as a folder would turn it into a card that
        /// opens a directory listing when clicked.</para>
        /// </summary>
        public bool IsFolderEntry { get; init; }

        /// <summary>
        /// True for the synthetic card that leaves a WebDAV collection and returns to
        /// the one above it.
        ///
        /// <para>It is also <see cref="IsFolderEntry"/>, so every existing folder rule
        /// still applies to how it is drawn. What it adds is the fact that it has no
        /// path: a card that looks like a folder but names no target must not reach the
        /// branches that open a path, and this is how those branches tell.</para>
        /// </summary>
        public bool RemoteUp { get; init; }

        /// <summary>
        /// True for the synthetic card that asks a Jellyfin source for the NEXT page of the
        /// level it is showing.
        ///
        /// <para>Also <see cref="IsFolderEntry"/>, so it is drawn like a folder and every
        /// existing folder rule applies. What it adds is that it names no path and no target:
        /// a click has to become "one more page request", and <see cref="RemoteMore"/> is how
        /// the click handler tells that from "open this folder".</para>
        /// </summary>
        public bool RemoteMore { get; init; }

        /// <summary>
        /// The network source this entry came from, or <see cref="Guid.Empty"/> for a
        /// local file.
        ///
        /// <para><b>Why the id and not the name.</b> Two sources may be called the
        /// same thing - the manager only refuses two sources with the same ROOT, not
        /// the same name - and a card that routed its click by display name would
        /// sometimes open the other one. The id is what the cache, the filter and the
        /// credential store are keyed by, so it is what a click needs.</para>
        /// </summary>
        public Guid RemoteSourceId { get; set; } = Guid.Empty;

        /// <summary>
        /// How many tracks its album holds, once the tags have been read.
        ///
        /// Null means UNKNOWN - the tag pass has not run, or the file is not in a
        /// group. It is not zero: an album with no tracks is not a thing this
        /// library can produce, and a caption saying "0 tracks" would be a lie
        /// about a file that exists. The rule lives in AlbumTrackCount so it can
        /// be asserted without WinUI.
        /// </summary>
        public int? TrackCount { get; init; }

        /// <summary>
        /// Playing time, when the shell reports one.
        ///
        /// Null rather than zero for "unknown": the track table shows the length
        /// column only when there is one, and a 00:00 row is a lie the grid would
        /// otherwise tell about every file the index skipped.
        /// </summary>
        public TimeSpan? Duration { get; init; }

        /// <summary>The duration as the table prints it, or empty.</summary>
        public string DurationText => Duration is { } d
            ? d.TotalHours >= 1
                ? $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}"
                : $"{d.Minutes}:{d.Seconds:00}"
            : string.Empty;

        /// <summary>True when the row has a length to show.</summary>
        public Visibility DurationVisibility =>
            Duration is null ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>
        /// When the watch history last recorded this file being played.
        ///
        /// The video library's "newest / oldest" sort reads this. It comes from
        /// the history file's own <c>time</c> field (unix seconds), which
        /// <see cref="History.WatchHistoryParser"/> already parses; null only
        /// for a line that carried no usable timestamp, which the parser
        /// tolerates. Nothing here reads the file system's timestamps.
        /// </summary>
        public DateTimeOffset? Time { get; init; }

        /// <summary>
        /// The path data for this entry's media-kind icon: a film frame for
        /// video, a quaver pair for audio, a plain list for a file whose
        /// extension this app does not claim to know. A STRING rather than a
        /// Geometry on purpose: a Geometry in WinUI belongs to a single
        /// PathIcon for its lifetime, and a recycled card bound to a second
        /// PathIcon would throw on the second assignment. The template binds
        /// <see cref="MediaIcon"/>, which parses a fresh instance per binding
        /// - on the UI thread, which is the only thread a Geometry may be
        /// created on. See FluentIcons for the full rule.
        /// </summary>
        public string MediaIconPath { get; init; } = FluentIcons.List;

        /// <summary>
        /// The album card's first caption: the album, or the localized "unknown".
        ///
        /// Plain data, filled by <see cref="FromFileWithTags"/>, NOT a computed
        /// property reaching for AppLang. x:Bind compiles against the declared
        /// property, and a property whose body calls into a static global crashes this
        /// XAML compiler with an internal error whose own message fails to load -
        /// which is why this looks like an arbitrary failure. Every other caption the
        /// card binds (Title, Subtitle) is data for the same reason.
        ///
        /// Empty at construction and filled by the builder, so the fallback is decided
        /// where AppContext is reachable rather than inside a data template.
        /// </summary>
        public string AlbumTitle { get; init; } = string.Empty;

        /// <summary>The album card's second caption: the artist, or the localized "unknown".</summary>
        public string AlbumArtistText { get; init; } = string.Empty;

        /// <summary>
        /// A fresh Geometry for the media-kind icon, parsed per access.
        /// x:Bind evaluates this once per template application, which is what
        /// keeps every PathIcon holding a geometry of its own.
        /// </summary>
        public Geometry MediaIcon => FluentIcons.Geometry(MediaIconPath);

        /// <summary>
        /// True when the file could not be found on disk any more. The card
        /// still shows - a history entry is a record of something the user did,
        /// and silently dropping it would make the list disagree with the
        /// player's own history dialog - but it is dimmed, because clicking it
        /// will fail.
        /// </summary>
        public bool IsMissing { get; init; }

        private ImageSource? _thumbnail;

        /// <summary>
        /// The real thumbnail, filled in after the card is already on screen.
        /// Null until then, and null for good when the shell has no thumbnail
        /// provider for the file - in which case the card shows the media-kind
        /// icon instead, which is a designed state and not a failure.
        /// </summary>
        public ImageSource? Thumbnail
        {
            get => _thumbnail;
            private set
            {
                if (ReferenceEquals(_thumbnail, value))
                {
                    return;
                }

                _thumbnail = value;
                Raise();
                Raise(nameof(ThumbnailVisibility));
                Raise(nameof(IconVisibility));
            }
        }

        public Visibility ThumbnailVisibility => _thumbnail is null ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>
        /// The fallback glyph is hidden while a thumbnail is up, and hidden
        /// outright for a missing file so the card cannot look playable.
        /// </summary>
        public Visibility IconVisibility =>
            _thumbnail is null && !IsMissing ? Visibility.Visible : Visibility.Collapsed;

        private bool _isNowPlaying;

        /// <summary>
        /// True for the card whose file is playing.
        ///
        /// On the ENTRY, not on the card element, for the same reason the tick is:
        /// a card is a recycled container, so a bit stored on it follows the
        /// container to a different file after a scroll. The entry is what the
        /// fact is about.
        ///
        /// Notified, because the card subscribes: the page can set this while the
        /// card is already realised, and a rebuild is not always what happens next.
        /// </summary>
        public bool IsNowPlaying
        {
            get => _isNowPlaying;
            private set
            {
                if (_isNowPlaying == value)
                {
                    return;
                }

                _isNowPlaying = value;
                Raise();
            }
        }

        /// <summary>Called by the page when playback moves to or away from this entry.</summary>
        internal void SetNowPlaying(bool playing) => IsNowPlaying = playing;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Called from the thumbnail loader once a frame has decoded.</summary>
        internal void SetThumbnail(ImageSource image) => Thumbnail = image;

        /// <summary>
        /// The same entry, with its album's track count filled in.
        ///
        /// A copy rather than a setter because TrackCount is init-only and the
        /// entry is otherwise immutable: the count is a fact about the album that
        /// is only known after every file in it has been read, so it arrives after
        /// the entry was built.
        ///
        /// The MUTABLE state comes across too, and that is not tidiness: the caller
        /// has usually just put the thumbnail on this entry (the tag pass copies it
        /// once), and building a fresh instance without it drops the cover that the
        /// decode already paid for. Measured: the album group header showed a glyph
        /// where the sleeve should be, because Cover reads Items[0].Thumbnail and
        /// the instance it read was this copy.
        /// </summary>
        internal LibraryEntry WithTrackCount(int? count)
        {
            var copy = new LibraryEntry
                {
                Path = Path,
                Title = Title,
                TagTitle = TagTitle,
                Subtitle = Subtitle,
                IsVideo = IsVideo,
                Time = Time,
                IsMissing = IsMissing,
                MediaIconPath = MediaIconPath,
                Album = Album,
                Artist = Artist,
                AlbumTitle = AlbumTitle,
                AlbumArtistText = AlbumArtistText,
                Genre = Genre,
                SourceName = SourceName,

                // Carried explicitly, like every other field here. This method builds a
                // NEW object, so a field it forgets is silently EMPTIED rather than kept -
                // which is how Year reached the Albums tab as null and filed every album
                // under "unknown": the tag pass filled it in, and this pass replaced the
                // entry without it a moment later.
                Year = Year,

                AddedAt = AddedAt,

                Duration = Duration,
                    TrackCount = count,
            };

            copy._thumbnail = _thumbnail;
            copy._isSelected = _isSelected;
            copy._selectionMode = _selectionMode;
            copy._isNowPlaying = _isNowPlaying;

            return copy;
        }

        /// <summary>
        /// A copy carrying a length, for a VIDEO entry.
        ///
        /// <para>Videos never went through a tag pass, so <c>Duration</c> was always
        /// null on them and the card's second line never appeared - 「视频没有显示
        /// 秒数」. The caption format was never the problem; the number was never
        /// read.</para>
        ///
        /// <para>Same contract as <see cref="WithTrackCount"/>: the MUTABLE state comes
        /// across, because the caller has usually just set the thumbnail and the tick,
        /// and a fresh instance would drop both - the cover and the user's selection
        /// would vanish on a card that had just been prepared.</para>
        /// </summary>
        internal LibraryEntry WithDuration(TimeSpan? duration)
        {
            var copy = new LibraryEntry
            {
                Path = Path,
                Title = Title,
                TagTitle = TagTitle,
                Subtitle = Subtitle,
                IsVideo = IsVideo,
                Time = Time,
                IsMissing = IsMissing,
                MediaIconPath = MediaIconPath,
                Album = Album,
                Artist = Artist,
                AlbumTitle = AlbumTitle,
                AlbumArtistText = AlbumArtistText,
                Genre = Genre,
                Year = Year,
                AddedAt = AddedAt,
                Duration = duration,
                TrackCount = TrackCount,
                SourceName = SourceName,
            };

            copy._thumbnail = _thumbnail;
            copy._isSelected = _isSelected;
            copy._selectionMode = _selectionMode;
            copy._isNowPlaying = _isNowPlaying;

            return copy;
        }

        /// <summary>
        /// A copy carrying the tags that were just written to the file.
        ///
        /// <para><b>Why a copy.</b> Every tag on this type is <c>init</c>, deliberately:
        /// an entry is an immutable description of a file at a moment, and the code that
        /// rebuilds the library relies on that. Editing a tag therefore replaces the
        /// description the same way the tag pass already does.</para>
        ///
        /// <para><b>The mutable state comes across.</b> The thumbnail, the tick and the
        /// playing marker belong to the element the user is looking at, not to the file -
        /// dropping them would make a saved edit also clear the selection and blank the
        /// cover, which is a defect this class has already had once (see WithDuration).
        /// </para>
        ///
        /// <para>The captions are recomputed from the same two strings the tag pass uses,
        /// so an album renamed here groups under its new name immediately.</para>
        /// </summary>
        internal LibraryEntry WithTags(SongTagEdit tags)
        {
            var album = tags.Album ?? Album;
            var artist = tags.Artist ?? Artist;

            var copy = new LibraryEntry
            {
                Path = Path,
                Title = tags.Title ?? Title,
                TagTitle = tags.Title ?? TagTitle,
                Subtitle = Subtitle,
                IsVideo = IsVideo,
                Time = Time,
                IsMissing = IsMissing,
                MediaIconPath = MediaIconPath,
                Album = album,
                Artist = artist,
                AlbumTitle = string.IsNullOrWhiteSpace(album)
                    ? global::mpv_winui.AppContext.AppLang.LibraryUnknownAlbum
                    : album,
                AlbumArtistText = string.IsNullOrWhiteSpace(artist)
                    ? global::mpv_winui.AppContext.AppLang.LibraryUnknownArtist
                    : artist,
                Genre = tags.Genre ?? Genre,
                Year = tags.Year,
                AddedAt = AddedAt,
                Duration = Duration,
                TrackCount = TrackCount,
                SourceName = SourceName,
            };

            copy._thumbnail = _thumbnail;
            copy._isSelected = _isSelected;
            copy._selectionMode = _selectionMode;
            copy._isNowPlaying = _isNowPlaying;

            return copy;
        }

        private void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        /// <summary>
        /// Announces a property from the selection half.
        ///
        /// The selection file is a separate partial of this class, and `Raise` is
        /// private to this one - a partial class shares its members, so this exists only
        /// to keep the selection file readable rather than to bridge anything.
        /// </summary>
        internal void RaiseSelectionChanged(string name) => Raise(name);

        /// <summary>Called by the page when selection mode turns on or off.</summary>
        internal void SetSelectionMode(bool on) => SelectionMode = on;

        /// <summary>Called by the page when a card is ticked or unticked.</summary>
        internal void SetSelected(bool selected) => IsSelected = selected;

        /// <summary>
        /// Builds a card from a history entry, or null when the entry has no
        /// usable path.
        /// </summary>
        /// <summary>
        /// A file found by scanning a bound folder.
        ///
        /// Same shape as a history entry with no timestamp: the file has not been
        /// played yet, so it has no history time to sort by. The caption is the
        /// file name, because a scan deliberately does not open the files - doing
        /// so for a thousand-track folder would take minutes and is what the watch
        /// history avoids too.
        /// </summary>
        /// <summary>
        /// A pseudo-entry standing for a DIRECTORY, so a folder can be drawn by the same
        /// card control every other item uses.
        ///
        /// <para>The card is built around an entry - it reads a path, a title and a
        /// subtitle - and a folder has all three. Inventing a second item type would mean
        /// a second template, a second prepare handler and a second set of caption rules
        /// for a card that looks and behaves exactly like the rest.</para>
        ///
        /// <para><see cref="IsFolderEntry"/> is what tells the page to mark the card as a
        /// folder and to open on click instead of playing. It is never true for a file,
        /// because nothing else constructs an entry through this method.</para>
        /// </summary>
        internal static LibraryEntry FromFolder(string path, string name, int videoCount)
        {
            return new LibraryEntry
            {
                Path = path,
                Title = name,
                Subtitle = path,
                IsFolderEntry = true,

                // The count rides in the field the card already prints for an album's
                // track count, so a folder says how many videos are inside it without a
                // fourth caption line.
                TrackCount = videoCount,

                MediaIconPath = FluentIcons.Folder,
            };
        }

        internal static LibraryEntry? FromFile(string path) => FromHistory(path, mediaTitle: null, time: null);

        /// <summary>
        /// A file found by scanning a network source.
        ///
        /// <para>Same shape as a folder-scan entry, plus the source's display name,
        /// with the two file-system reads turned off: a share that has just answered
        /// still answers slowly for a thousand stat calls, and
        /// <see cref="LibraryEntry.IsMissing"/> here would mark every file missing the
        /// moment the share is unreachable - which is exactly the state the cache is
        /// built to survive. Reachability is the source's status, shown once, not a
        /// per-card guess.</para>
        ///
        /// <para><paramref name="sourceId"/> is carried so a click can find the source
        /// that owns the card without matching on its name - two sources may share a
        /// name, and the credential a WebDAV playback needs is keyed by the id.</para>
        /// </summary>
        internal static LibraryEntry? FromRemoteFile(string path, string sourceName, Guid sourceId = default)
        {
            var entry = FromHistory(path, mediaTitle: null, time: null, readFileSystem: false, sourceName: sourceName);

            if (entry is null)
            {
                return null;
            }

            return new LibraryEntry
            {
                Path = entry.Path,
                Title = entry.Title,
                Subtitle = entry.Subtitle,
                IsVideo = entry.IsVideo,
                Time = entry.Time,
                IsMissing = entry.IsMissing,
                MediaIconPath = entry.MediaIconPath,
                AlbumTitle = entry.AlbumTitle,
                AlbumArtistText = entry.AlbumArtistText,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
            };
        }

        /// <summary>
        /// A WebDAV collection among a source's children: a card that opens the next
        /// level instead of playing.
        ///
        /// <para><b>Why it is not <see cref="FromFolder"/>.</b> That one carries a count
        /// of videos the LOCAL scan already knows, and a folder tree the page derives
        /// from the paths it holds. A collection over WebDAV has neither: its contents
        /// have not been requested, and the page shows it as a place whose children
        /// arrive when it is opened. Claiming a count here would be a number invented
        /// before the request that could answer it.</para>
        ///
        /// <para>The path is the collection's absolute URL, trailing slash included,
        /// so a click can be routed back to the source that owns it without a second
        /// lookup and without ambiguity with a local folder of the same name.</para>
        /// </summary>
        internal static LibraryEntry? FromRemoteFolder(string path, string sourceName, Guid sourceId = default)
        {
            var folder = FromFolder(path, DisplayFolderName(path), videoCount: 0);

            // Both are init-only, so they are set in one more initialiser rather than
            // assigned afterwards. FromFolder builds the card; this stamps where it came
            // from.
            return new LibraryEntry
            {
                Path = folder.Path,
                Title = folder.Title,
                Subtitle = folder.Subtitle,
                IsFolderEntry = folder.IsFolderEntry,
                TrackCount = folder.TrackCount,
                MediaIconPath = folder.MediaIconPath,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
            };
        }

        /// <summary>
        /// The last path segment of a collection URL, percent-decoded for display.
        ///
        /// <para>Decoded here and only here: the entry's PATH keeps its escapes all the
        /// way to the request, because re-encoding a decoded name is how a file whose
        /// name contains <c>%</c> or <c>#</c> stops being reachable.</para>
        /// </summary>
        private static string DisplayFolderName(string path)
        {
            var trimmed = path.TrimEnd('/');
            var slash = trimmed.LastIndexOf('/');

            var segment = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;

            // A collection at the server's root has no segment of its own; the host is
            // the most truthful name it has.
            if (segment.Length == 0)
                segment = trimmed;

            try
            {
                return Uri.UnescapeDataString(segment);
            }
            catch (UriFormatException)
            {
                return segment;
            }
        }

        /// <summary>
        /// The card that goes back up one collection.
        ///
        /// <para>A separate factory rather than a flag on
        /// <see cref="FromRemoteFolder"/> because its Path is not a request target: it
        /// is the empty string, and every caller that treats a path as one has to be
        /// able to tell the difference. <see cref="RemoteUp"/> is that difference, and
        /// it is read before any of the branches that would otherwise try to open the
        /// path.</para>
        /// </summary>
        internal static LibraryEntry FromRemoteUp(string sourceName, Guid sourceId = default) =>
            new()
            {
                // No path: this card is an action, not a file. Every caller that would
                // treat a path as a request target checks RemoteUp first.
                Path = string.Empty,
                Title = AppContext.AppLang.RemoteLibraryFolderUp,
                Subtitle = sourceName,
                IsFolderEntry = true,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
                MediaIconPath = FluentIcons.Folder,
                RemoteUp = true,
            };

        /// <summary>
        /// A card for one Jellyfin item: a library view, a folder, a film, an episode or a
        /// track.
        ///
        /// <para><b>The path is an item identity, not a file path.</b> It is
        /// <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c> (see <see cref="JellyfinIdentity"/>),
        /// which is what makes it possible for every existing path-shaped decision to be
        /// right: <see cref="IsNetworkPath"/> recognises it so the three per-card file reads
        /// skip it, the search filter can match on it, and the recent list cannot mistake it
        /// for a file on this machine. The server's own file path is deliberately NOT used -
        /// it is a path on another computer, and it would make a local scan try to stat it.
        /// </para>
        ///
        /// <para><b>The caption is the server's own name.</b> A Jellyfin library entry
        /// already carries the title the server resolved from the file name and its
        /// metadata, which is better than this app could do by reading an extension off a
        /// string that has none.</para>
        ///
        /// <para><b>An episode says which one it is.</b> The series name and the number ride
        /// in the subtitle and the tag title, because a list of "Episode 1..10" from ten
        /// different series would otherwise be unreadable.</para>
        /// </summary>
        internal static LibraryEntry? FromJellyfinItem(
            Guid sourceId,
            string sourceName,
            string itemId,
            string name,
            bool isFolder,
            JellyfinMediaKind kind,
            TimeSpan? duration,
            string collectionType,
            string seriesName,
            int? indexNumber)
        {
            string path;

            try
            {
                path = JellyfinIdentity.Format(sourceId, itemId);
            }
            catch (ArgumentException)
            {
                // A malformed id from a response body: no card rather than a card that
                // cannot be routed.
                return null;
            }

            // The kind the card claims decides its icon and which tab it groups under. A
            // folder claims neither: it has not said what is inside it until it is opened.
            return BuildRemoteItemCard(
                path,
                sourceId,
                sourceName,
                name,
                itemId,
                isFolder,
                isAudio: kind == JellyfinMediaKind.Audio,
                isVideo: kind == JellyfinMediaKind.Video,
                duration,
                collectionType,
                seriesName,
                indexNumber);
        }

        /// <summary>
        /// The card that continues a Jellyfin level: one page is a page, not the level.
        ///
        /// <para>Like the "up" card it is an action rather than a file: its path is empty and
        /// <see cref="RemoteMore"/> is what tells a click to ask for the next page instead of
        /// trying to open anything. It carries the source and the parent so the request needs
        /// nothing from the grid.</para>
        /// </summary>
        internal static LibraryEntry FromJellyfinMore(string sourceName, Guid sourceId) =>
            new()
            {
                Path = string.Empty,
                Title = AppContext.AppLang.RemoteLibraryJellyfinMore,
                Subtitle = sourceName,
                IsFolderEntry = true,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
                MediaIconPath = FluentIcons.List,
                RemoteMore = true,
            };

        /// <summary>
        /// A card for one Emby item, built by exactly the rules the Jellyfin card uses.
        ///
        /// <para><b>Why this is a second factory and not a shared one with a scheme
        /// parameter.</b> The caption rules, the episode line and the icon choice are the ones
        /// <see cref="FromJellyfinItem"/> documents, and a shared helper would have to take the
        /// scheme, the kind enum and the collection caption as arguments - three parameters
        /// that exist only to be different, in a method whose whole body is one record
        /// initialiser. Two small factories that call one private builder keep the scheme
        /// decision at the type level (a card cannot be built with the wrong one) while the
        /// caption logic stays stated once. The private builder is where a change belongs.</para>
        /// </summary>
        internal static LibraryEntry? FromEmbyItem(
            Guid sourceId,
            string sourceName,
            string itemId,
            string name,
            bool isFolder,
            EmbyMediaKind kind,
            TimeSpan? duration,
            string collectionType,
            string seriesName,
            int? indexNumber)
        {
            string path;

            try
            {
                path = EmbyIdentity.Format(sourceId, itemId);
            }
            catch (ArgumentException)
            {
                return null;
            }

            var isAudio = kind == EmbyMediaKind.Audio;
            var isVideo = kind == EmbyMediaKind.Video;

            return BuildRemoteItemCard(
                path,
                sourceId,
                sourceName,
                name,
                itemId,
                isFolder,
                isAudio,
                isVideo,
                duration,
                collectionType,
                seriesName,
                indexNumber);
        }

        /// <summary>
        /// The card that continues an Emby level: one page is a page, not the level.
        /// </summary>
        internal static LibraryEntry FromEmbyMore(string sourceName, Guid sourceId) =>
            new()
            {
                Path = string.Empty,
                Title = AppContext.AppLang.RemoteLibraryJellyfinMore,
                Subtitle = sourceName,
                IsFolderEntry = true,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
                MediaIconPath = FluentIcons.List,
                RemoteMore = true,
            };

        /// <summary>
        /// A card for one Plex level: a library section, or an item below one.
        ///
        /// <para><b>Why this takes a finished path rather than the server ids.</b> A Plex level is
        /// one of two id shapes (a section key or a ratingKey), and the letter that tells them
        /// apart is carried by the identity (see <see cref="PlexIdentity"/>). Building the path
        /// here would mean this factory had to know which shape it was handed; taking the path
        /// instead keeps that decision in <c>PlexLevel</c>, which is the type that owns it, and
        /// keeps every caption rule in the one private builder below.</para>
        ///
        /// <para><b>The caption is the server's own name.</b> A Plex library entry already carries
        /// the title the server resolved from the file name and its metadata, which is better than
        /// this app could do by reading an extension off a string that has none.</para>
        /// </summary>
        internal static LibraryEntry? FromPlexLevel(
            Guid sourceId,
            string sourceName,
            string path,
            string name,
            bool isFolder,
            bool isAudio,
            bool isVideo,
            TimeSpan? duration,
            string seriesName,
            int? indexNumber)
        {
            // The path arrives already validated by the identity formatter, but it is re-checked
            // because a card that cannot be routed is worse than no card: an empty one here would
            // be drawn and would do nothing when clicked.
            if (!PlexIdentity.TryParse(path, out var owner, out var id, out _) || owner != sourceId)
                return null;

            return BuildRemoteItemCard(
                path,
                sourceId,
                sourceName,
                name,
                id,
                isFolder,
                isAudio,
                isVideo,
                duration,
                collectionType: string.Empty,
                seriesName,
                indexNumber);
        }

        /// <summary>
        /// The card that continues a Plex level: one page is a page, not the level.
        /// </summary>
        internal static LibraryEntry FromPlexMore(string sourceName, Guid sourceId) =>
            new()
            {
                Path = string.Empty,
                Title = AppContext.AppLang.RemoteLibraryJellyfinMore,
                Subtitle = sourceName,
                IsFolderEntry = true,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
                MediaIconPath = FluentIcons.List,
                RemoteMore = true,
            };

        /// <summary>
        /// One media-server item as a card: the caption, kind and icon rules both protocols
        /// share, stated once.
        ///
        /// <para><b>The caption is the server's own name</b>, because a media-server card's
        /// path is an identity with no file name in it. <b>An episode says which one it is</b>:
        /// the series name and the number ride in the subtitle and the tag title, because a
        /// list of "Episode 1..10" from ten different series would otherwise be unreadable.
        /// <b>A folder claims neither library</b>: it has not said what is inside it until it
        /// is opened, which is the exception the two libraries already make for every other
        /// collection.</para>
        /// </summary>
        private static LibraryEntry BuildRemoteItemCard(
            string path,
            Guid sourceId,
            string sourceName,
            string name,
            string itemId,
            bool isFolder,
            bool isAudio,
            bool isVideo,
            TimeSpan? duration,
            string collectionType,
            string seriesName,
            int? indexNumber)
        {
            var subtitle = !string.IsNullOrEmpty(seriesName)
                ? seriesName
                : isFolder
                    ? AppContext.AppLang.RemoteLibraryJellyfinLibraryKind(collectionType)
                    : sourceName;

            var title = !string.IsNullOrEmpty(name) ? name : itemId;

            var tagTitle = indexNumber is { } number && number > 0
                ? $"{number:00} · {title}"
                : string.Empty;

            return new LibraryEntry
            {
                Path = path,
                Title = title,
                TagTitle = tagTitle,
                Subtitle = subtitle,
                IsVideo = isVideo,
                IsFolderEntry = isFolder,
                SourceName = sourceName,
                RemoteSourceId = sourceId,
                Duration = duration,
                MediaIconPath = isFolder ? FluentIcons.Folder
                    : isVideo ? FluentIcons.Filmstrip
                    : isAudio ? FluentIcons.Music
                    : FluentIcons.List,
                AlbumTitle = AppContext.AppLang.LibraryUnknownAlbum,
                AlbumArtistText = AppContext.AppLang.LibraryUnknownArtist,
            };
        }

        /// <summary>
        /// One entry with its album, artist and length filled in.
        ///
        /// Separate from <see cref="FromHistory"/> because the tags come from the
        /// shell property store, which is slower per file than reading the path -
        /// and the watch history's entries never need them. The music library
        /// calls this in bulk off the UI thread (see LibraryTagsReader).
        /// </summary>
        internal static LibraryEntry? FromFileWithTags(
            string path,
            string? mediaTitle,
            DateTimeOffset? time,
            MusicTags tags)
        {
            var entry = FromHistory(path, mediaTitle, time);

            if (entry is null)
            {
                return null;
            }

            return new LibraryEntry
            {
                Path = entry.Path,

                // The tag wins over the name the file happens to carry. A track
                // whose frames say "i Love" and whose file is called
                // "001-i Love_29224152.flac" is the tag's, not the directory's;
                // FromHistory could only ever offer the file name because it
                // reads no tags at all. Untagged files keep that name.
                Title = string.IsNullOrWhiteSpace(tags.Title) ? entry.Title : tags.Title,
                TagTitle = tags.Title ?? string.Empty,
                Subtitle = entry.Subtitle,
                IsVideo = entry.IsVideo,
                Time = entry.Time,
                IsMissing = entry.IsMissing,
                MediaIconPath = entry.MediaIconPath,
                Album = tags.Album,
                Artist = string.IsNullOrWhiteSpace(tags.Artist) ? tags.AlbumArtist : tags.Artist,
                AlbumTitle = string.IsNullOrWhiteSpace(tags.Album)
                    ? global::mpv_winui.AppContext.AppLang.LibraryUnknownAlbum
                    : tags.Album,
                AlbumArtistText = string.IsNullOrWhiteSpace(tags.Artist) && string.IsNullOrWhiteSpace(tags.AlbumArtist)
                    ? global::mpv_winui.AppContext.AppLang.LibraryUnknownArtist
                    : (string.IsNullOrWhiteSpace(tags.Artist) ? tags.AlbumArtist : tags.Artist),
                Genre = tags.Genre,
                Duration = tags.Duration,
                Year = tags.Year,
            };
        }

        /// <summary>
        /// When the file system says this file was created, or null when it will not say.
        ///
        /// Read here, at the one place every entry is constructed, so a file found by the
        /// scan and a file found by the history agree about when it arrived. Swallowed
        /// rather than thrown: a file can vanish between the enumeration and this call,
        /// and a library must not fail to load over a timestamp that only drives a sort.
        ///
        /// Creation time is what Windows reports for "when this appeared here". A file
        /// copied in from elsewhere carries its original timestamps, which is the honest
        /// answer for a library assembled out of folders that already existed.
        /// </summary>
        private static DateTimeOffset? CreatedAt(string path)
        {
            try
            {
                return File.GetCreationTime(path);
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static LibraryEntry? FromHistory(string path, string? mediaTitle, DateTimeOffset? time = null, bool readFileSystem = true, string sourceName = "")
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            string fileName;
            string folder;
            try
            {
                fileName = System.IO.Path.GetFileName(path);
                folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? string.Empty);
            }
            catch (ArgumentException)
            {
                return null;
            }

            // The history stores an mpv media-title, which for a tagged file is
            // the tag and for an untagged one is often the full path. Showing a
            // path as a caption is worse than showing the file name, so a title
            // that looks like a path is discarded.
            var title = string.IsNullOrWhiteSpace(mediaTitle) || mediaTitle.Contains('\\') || mediaTitle.Contains('/')
                ? System.IO.Path.GetFileNameWithoutExtension(fileName)
                : mediaTitle;

            var isVideo = MediaKinds.IsVideo(path);
            var isAudio = MediaKinds.IsAudio(path);

            return new LibraryEntry
            {
                Path = path,
                Title = string.IsNullOrWhiteSpace(title) ? fileName : title,
                Subtitle = folder,
                IsVideo = isVideo,
                Time = time,
                AddedAt = readFileSystem ? CreatedAt(path) : null,
                IsMissing = readFileSystem && !File.Exists(path),
                // An extension this app does not recognise still gets a card -
                // it came out of the player's own history, so it is something
                // that really played - but it cannot claim to be video or audio,
                // so it takes the neutral icon rather than a wrong one. Video
                // takes the film frame the official player draws for a
                // poster-less video, not the camera glyph.
                MediaIconPath = isVideo ? FluentIcons.Filmstrip
                    : isAudio ? FluentIcons.Music
                    : FluentIcons.List,

                // Nothing has been read from the file yet, and saying so is better than
                // saying nothing: an album card with two empty caption lines reads as
                // broken rather than as untagged, and these are the same buckets the
                // grouping already files such tracks under. FromFileWithTags replaces
                // both with the real tags when the pass runs.
                AlbumTitle = global::mpv_winui.AppContext.AppLang.LibraryUnknownAlbum,
                AlbumArtistText = global::mpv_winui.AppContext.AppLang.LibraryUnknownArtist,
                SourceName = sourceName,
            };
        }
    }
}
