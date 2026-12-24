namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// Strings for the shell chrome - the navigation pane and the tab strip -
    /// which did not exist before the window gained a library skeleton.
    ///
    /// Kept in its own partial, the way <c>AppLang.MpvConfEditor.cs</c> keeps the
    /// strings for one feature together, so it is obvious which keys belong to
    /// the shell rather than being scattered through the alphabetical body of
    /// AppLang.cs.
    ///
    /// These are the only strings in the app whose translations are authored for
    /// Chinese and English only. The other seven language files deliberately
    /// carry no entry for them, so those languages fall back to the English
    /// default declared here - which is what a missing key already does at
    /// runtime - rather than shipping machine-translated chrome.
    /// </summary>
    public partial class AppLang
    {
        public string LibraryMusic { get; set; } = "Music";

        public string LibraryVideos { get; set; } = "Videos";

        public string LibraryPlaylists { get; set; } = "Playlists";

        public string LibraryRecent { get; set; } = "Recently played";

        /// <summary>
        /// The Home section's page title. A separate key from
        /// <see cref="ShellNavHome"/> on purpose: the pane's label and the
        /// page's own heading are allowed to read differently, the way
        /// 音乐库 (pane) and 音乐 (page) already do.
        /// </summary>
        public string LibraryHome { get; set; } = "Home";

        /// <summary>The short heading above Home's grid of recent media.</summary>
        public string LibraryHomeRecent { get; set; } = "Recently used media";

        public string LibraryAddFolder { get; set; } = "Add folder";

        /// <summary>The video library's two tabs.</summary>
        public string LibraryTabAllVideos { get; set; } = "All videos";

        public string LibraryTabVideoFolders { get; set; } = "Video folders";

        /// <summary>The video library's toolbar.</summary>
        public string LibraryPlayAll { get; set; } = "Play all";

        public string LibrarySortBy { get; set; } = "Sort by";

        public string LibrarySortNameAsc { get; set; } = "A-Z";

        /// <summary>Sort the music library by the artist tag.</summary>
        public string LibrarySortArtist { get; set; } = "Artist";

        /// <summary>Sort by the release year from the tag.</summary>
        public string LibrarySortYear { get; set; } = "Release year";

        /// <summary>Sort by when the file arrived in the library.</summary>
        public string LibrarySortAdded { get; set; } = "Date added";

        /// <summary>The line under the heading picker. Says how to leave it.</summary>
        public string LibraryGroupPickerHint { get; set; } = "Pick a heading to jump to it";

        /// <summary>The dismiss target of the heading picker.</summary>
        public string LibraryGroupPickerClose { get; set; } = "Close the heading picker";

        /// <summary>
        /// The music library's fallback group for a file with no album tag.
        ///
        /// A group, not an error: an untagged file still belongs in the library,
        /// and every reference player shows one "unknown" bucket rather than
        /// hiding those tracks.
        /// </summary>
        public string LibraryUnknownAlbum { get; set; } = "Unknown album";

        /// <summary>The genre dropdown's "no filter" entry.</summary>
        public string LibraryGenreAll { get; set; } = "All genres";

        /// <summary>The genre dropdown's bucket for tracks with no genre tag.</summary>
        public string LibraryUnknownGenre { get; set; } = "Unknown genre";

        /// <summary>See <see cref="LibraryUnknownAlbum"/>.</summary>
        public string LibraryUnknownArtist { get; set; } = "Unknown artist";

        /// <summary>
        /// The track-count fragment on an album card's subtitle: {0} tracks.
        ///
        /// A format string rather than a whole sentence: the card appends it to
        /// the artist, and a sentence would have to know about the separator.
        /// </summary>
        public string LibraryTrackCountFormat { get; set; } = "{0} tracks";

        // ---- album page --------------------------------------------------

        /// <summary>The album page's action row, alongside <see cref="LibraryPlayAll"/>.</summary>
        public string LibraryShufflePlay { get; set; } = "Shuffle";

        /// <summary>"Add to" on the album page, same meaning as the queue's.</summary>
        public string LibraryAlbumAddTo { get; set; } = "Add to";

        /// <summary>Back from an album to the library list.</summary>
        public string LibraryAlbumBack { get; set; } = "Back to music";

        /// <summary>
        /// Back from an album to the artist it was opened from.
        ///
        /// Its own string rather than reusing <see cref="LibraryAlbumBack"/>: the two
        /// land on different surfaces, and a button that says "Back to music" while
        /// returning to one artist's albums is a wrong statement, not a shorthand.
        /// </summary>
        public string LibraryBackToArtist { get; set; } = "Back to artist";

        /// <summary>
        /// "{0} songs \u00b7 12:59 length" - the count, the running time, and what
        /// that number means.
        ///
        /// <para><b>Three parts, not two.</b> It used to be "{0} songs, {1}" with the
        /// duration bare; the reference puts a word after the clock, because a
        /// number alone beside a count reads as a second count.</para>
        ///
        /// <para>The caption is its own key (<see cref="LibraryAlbumLengthCaption"/>)
        /// rather than baked in here, so a translator can inflect it freely without
        /// having to rebuild the whole format.</para>
        /// </summary>
        public string LibraryAlbumSummary { get; set; } = "{0} \u2022 {1} {2}";

        /// <summary>What the number in <see cref="LibraryAlbumSummary"/> counts.</summary>
        public string LibraryAlbumLengthCaption { get; set; } = "length";

        /// <summary>The track table's column headings.</summary>
        public string LibraryColumnTitle { get; set; } = "Title";

        /// <summary>See <see cref="LibraryColumnTitle"/>.</summary>
        public string LibraryColumnArtist { get; set; } = "Artist";

        /// <summary>See <see cref="LibraryColumnTitle"/>.</summary>
        public string LibraryColumnGenre { get; set; } = "Genre";

        /// <summary>See <see cref="LibraryColumnTitle"/>.</summary>
        public string LibraryColumnLength { get; set; } = "Length";

        /// <summary>Shown when an album's files cannot be listed any more.</summary>
        public string LibraryAlbumEmpty { get; set; } = "These files are no longer in the library.";

        public string LibrarySortNameDesc { get; set; } = "Z-A";

        public string LibrarySortNewest { get; set; } = "Newest first";

        public string LibrarySortOldest { get; set; } = "Oldest first";

        /// <summary>
        /// The card hover overlay and its overflow menu. "More" is the overflow
        /// button's accessible name; the rest are menu items.
        /// </summary>
        public string LibraryCardPlay { get; set; } = "Play";

        public string LibraryCardMore { get; set; } = "More";

        public string LibraryCardAddToQueue { get; set; } = "Add to play queue";

        public string LibraryCardOpenLocation { get; set; } = "Open file location";

        public string LibraryCardCopyPath { get; set; } = "Copy file path";

        public string LibraryCardCopyTitle { get; set; } = "Copy title";

        // ---- library folders ----------------------------------------------

        /// <summary>The video library's list of bound folders.</summary>
        public string SettingsVideoLibraryFolders { get; set; } = "Video library folders";

        /// <summary>The music library's list of bound folders.</summary>
        public string SettingsMusicLibraryFolders { get; set; } = "Music library folders";

        public string SettingsLibraryFoldersNone { get; set; } = "No folders added.";
        public string SettingsHelpVideoLibraryFolders { get; set; } = "Add or remove video folders without deleting any files.";
        public string SettingsHelpMusicLibraryFolders { get; set; } = "Add or remove music folders without deleting any files.";
        public string PageHelpLanguage { get; set; } = "After changing languages, you can still search in Chinese, English or by mpv option name.";
        public string PageHelpAssociations { get; set; } = "If files still open in another player, check Default apps in Windows Settings.";
        public string PageHelpShell { get; set; } = "For window position and always-on-top options, open Playback window.";
        public string PageHelpConfig { get; set; } = "Manual entries in mpv.conf take precedence. Check the matching entry if a setting is unavailable.";
        public string PageHelpTroubleshooting { get; set; } = "To troubleshoot playback, enable debug logging, reproduce the issue, then turn logging off.";
        public string PageHelpPreview { get; set; } = "The preview uses a built-in sample. You can arrange buttons separately in Playback controls.";
        public string PageHelpControls { get; set; } = "You can add hidden buttons back in the playback control layout.";
        public string PageHelpWindow { get; set; } = "Choose the full-screen display and picture-in-picture position separately in Full screen and picture-in-picture.";
        public string PageHelpOsd { get; set; } = "On-screen display controls player messages and media information. Adjust subtitle position and fonts in Subtitles.";
        public string PageHelpRepeat { get; set; } = "A–B repeat loops a segment. To repeat the entire list, use Play queue.";
        public string PageHelpSeeking { get; set; } = "Precise seeking can take longer to decode. You can turn off seek bar thumbnails separately.";
        public string PageHelpQueue { get; set; } = "The automatic playlist option determines whether opening one file also queues others from the same folder.";
        public string PageHelpHistory { get; set; } = "Resuming requires a saved position. Check whether positions are saved on exit.";
        public string PageHelpTracks { get; set; } = "If a track is missing, check the loading rules for external audio or subtitles.";
        public string PageHelpDecode { get; set; } = "If the picture looks wrong, try the same segment with hardware decoding turned off.";
        public string PageHelpOutput { get; set; } = "If the screen goes black after changing output, try automatic selection for both the graphics API and window backend.";
        public string PageHelpPicture { get; set; } = "To compare scaling, use the same video, playback position and window size.";
        public string PageHelpHDR { get; set; } = "When checking HDR, verify the HDR settings on your display and in Windows.";
        public string PageHelpNvidia { get; set; } = "Check NVIDIA status first. Open Components to check local DLSS 5 files.";
        public string PageHelpMotion { get; set; } = "If playback stutters, turn off frame interpolation and compare synchronization on the same segment.";
        public string PageHelpScreenshot { get; set; } = "For image file output, see Output. To check screenshot bindings, see Manage shortcuts.";
        public string PageHelpEncode { get; set; } = "Encoding output is configured separately from video and audio playback devices.";
        public string PageHelpSound { get; set; } = "Match the channel layout to your output device. Check it again after switching devices.";
        public string PageHelpGain { get; set; } = "Volume above 100% amplifies the signal. If you hear distortion, lower the volume and gain.";
        public string PageHelpExternal { get; set; } = "Automatic loading depends on file names and search paths. Check both if an external track is missing.";
        public string PageHelpSync { get; set; } = "Before adjusting audio delay, check whether the sound or only the subtitles are out of sync.";
        public string PageHelpSubStyle { get; set; } = "ASS subtitles can specify fonts and positions. If changes have no effect, check ASS style overrides.";
        public string PageHelpSubTiming { get; set; } = "Adjust primary and secondary subtitle delays separately. Values are in seconds.";
        public string PageHelpBitmap { get; set; } = "Bitmap subtitles contain rendered text. Changing the subtitle font will not change the lettering.";
        public string PageHelpMusic { get; set; } = "Song lookup and audio fingerprinting use different sources. Check the service and tool settings separately.";
        public string PageHelpCover { get; set; } = "To load artwork from the song folder, check local cover search, file names and extensions.";
        public string PageHelpConnection { get; set; } = "If a connection fails, check the proxy and timeout settings. Remove credentials before sharing logs.";
        public string PageHelpBuffer { get; set; } = "Reading ahead can smooth out network interruptions but uses more memory or disk space.";
        public string PageHelpNetwork { get; set; } = "If streaming stops, check both connection timeouts and buffering.";
        public string PageHelpKeys { get; set; } = "Look up bindings by action in Manage shortcuts. Check for an existing assignment before changing a key.";
        public string PageHelpPointer { get; set; } = "Mouse settings also apply when touch or pen input emulates a mouse.";
        public string PageHelpUpdates { get; set; } = "The player and optional components are managed separately. Open Components to check local installations.";
        public string BrowseApp { get; set; } = "Application";
        public string BrowseAppHint { get; set; } = "Language";
        public string BrowseAssociations { get; set; } = "File associations";
        public string BrowseAssociationsHint { get; set; } = "Choose or remove file types";
        public string BrowseSystem { get; set; } = "System integration";
        public string BrowseSystemHint { get; set; } = "Taskbar, clipboard and media controls";
        public string BrowseConfig { get; set; } = "Configuration and scripts";
        public string BrowseConfigHint { get; set; } = "Configuration files, scripts, import and export";
        public string BrowseDiagnostics { get; set; } = "Diagnostics and tools";
        public string BrowseDiagnosticsHint { get; set; } = "Logs, test signals and IPC";
        public string BrowseTheme { get; set; } = "Theme and interface";
        public string BrowseThemeHint { get; set; } = "Theme, accent color, backdrop and font";
        public string BrowseControls { get; set; } = "Playback controls";
        public string BrowseControlsHint { get; set; } = "Style and layout";
        public string BrowseWindow { get; set; } = "Playback window";
        public string BrowseWindowHint { get; set; } = "Size, position, title and pointer";
        public string BrowseFullscreen { get; set; } = "Full screen and picture-in-picture";
        public string BrowseFullscreenHint { get; set; } = "Display, startup and picture-in-picture window";
        public string BrowseOsd { get; set; } = "On-screen display";
        public string BrowseOsdHint { get; set; } = "OSD behavior, style, position and content";
        public string BrowseBehavior { get; set; } = "Playback behavior";
        public string BrowseBehaviorHint { get; set; } = "Speed, looping and reverse playback";
        public string BrowseQueue { get; set; } = "Play queue";
        public string BrowseQueueHint { get; set; } = "Queue order, shuffle and repeat";
        public string BrowseHistory { get; set; } = "Playback history";
        public string BrowseHistoryHint { get; set; } = "Resume playback, progress and history files";
        public string BrowseChapters { get; set; } = "Chapters and media";
        public string BrowseChaptersHint { get; set; } = "Chapters, discs and media options";
        public string BrowseOutput { get; set; } = "Output";
        public string BrowseOutputHint { get; set; } = "Video output, GPU backend and image files";
        public string BrowseScreenshot { get; set; } = "Screenshots";
        public string BrowseScreenshotHint { get; set; } = "Format, quality, file name and folder";
        public string BrowseChannels { get; set; } = "Channels";
        public string BrowseChannelsHint { get; set; } = "Channel layout and downmix";
        public string BrowseAudioSync { get; set; } = "Audio sync";
        public string BrowseAudioSyncHint { get; set; } = "Delay and automatic synchronization";
        public string BrowsePosition { get; set; } = "Position and alignment";
        public string BrowsePositionHint { get; set; } = "Alignment, margins and offsets";
        public string BrowseTiming { get; set; } = "Timing and filters";
        public string BrowseTimingHint { get; set; } = "Primary and secondary delays, timing and filters";
        public string BrowseInfo { get; set; } = "Song information";
        public string BrowseInfoHint { get; set; } = "Metadata sources, lookup and cache";
        public string BrowseRecognition { get; set; } = "Song recognition";
        public string BrowseRecognitionHint { get; set; } = "Audio fingerprint tool and service keys";
        public string BrowseCover { get; set; } = "Cover art";
        public string BrowseCoverHint { get; set; } = "Embedded covers, image files and search rules";
        public string BrowseKeyboard { get; set; } = "Keyboard";
        public string BrowseKeyboardHint { get; set; } = "Input method, key repeat and media keys";
        public string BrowseMouse { get; set; } = "Mouse";
        public string BrowseMouseHint { get; set; } = "Pointer, dragging, double-click and wheel";
        public string BrowseTouch { get; set; } = "Touch";
        public string BrowseTouchHint { get; set; } = "Touch input and mouse emulation";
        public string BrowseBindings { get; set; } = "Manage shortcuts";
        public string BrowseBindingsHint { get; set; } = "Key bindings and input configuration";
        public string BrowseUpdates { get; set; } = "Version and updates";
        public string BrowseUpdatesHint { get; set; } = "Check for updates";
        public string QuickPin { get; set; } = "Pin panel";
        public string QuickUnpin { get; set; } = "Unpin panel";
        public string QueueWiden { get; set; } = "Expand window to the right";
        public string QueueFloat { get; set; } = "Float over video";
        public string QueueNoRoom { get; set; } = "Using the floating queue while the window cannot expand to the right.";
        public string ListNewName { get; set; } = "New playlist";
        public string ListCreateAction { get; set; } = "Create";
        public string ListNameMissing { get; set; } = "Enter a playlist name.";
        public string ListNameIllegal { get; set; } = "Avoid invalid filename characters, leading or trailing spaces, a trailing period, or Windows reserved names.";
        public string ListWriteFailed { get; set; } = "Could not save the playlist. Check its name and folder permissions.";
        public string LibraryFolderAddFailed { get; set; } = "Could not add the folder. Check access permissions.";
        public string ComponentSourceInvalid { get; set; } = "Use an HTTPS URL without credentials or a fragment, or leave it blank to use the official source.";
        public string ComponentRemovePrompt { get; set; } = "Remove the installed files? Presets and settings will be kept.";
        public string ComponentsFind { get; set; } = "Search components";
        public string ComponentsAvailableGroup { get; set; } = "Available components";
        public string ComponentsNoMatch { get; set; } = "No matching components.";
        public string LibraryFoldersHelp { get; set; } = "Removing a folder from a library leaves its files on disk.";

        // ---- selection ----------------------------------------------------

        /// <summary>The card menu's entry into selection mode.</summary>
        public string LibraryCardSelect { get; set; } = "Select";

        /// <summary>"{0} selected" - the count on the selection bar.</summary>
        public string LibrarySelectionCount { get; set; } = "{0} selected";

        /// <summary>Clears the ticks and leaves selection mode.</summary>
        public string LibrarySelectionClear { get; set; } = "Clear";

        /// <summary>Plays the ticked files.</summary>
        public string LibrarySelectionPlay { get; set; } = "Play";

        /// <summary>Appends the ticked files to the play queue.</summary>
        public string LibrarySelectionQueue { get; set; } = "Add to play queue";

        /// <summary>Shows the one ticked file in Explorer.</summary>
        public string LibrarySelectionProperties { get; set; } = "Show in folder";

        /// <summary>
        /// The bar's queue action: brings the play queue on screen.
        ///
        /// Not <see cref="ShellNavQueue"/>: that one is the navigation pane's label and
        /// the queue page's heading ("Play queue"), while the bar says the short word
        /// the reference uses, because five actions have to fit on one line.
        /// </summary>
        public string LibrarySelectionShowQueue { get; set; } = "Queue";

        /// <summary>
        /// The last item of the selection bar's 添加到 menu, and the title and
        /// primary button of the dialog it opens. The same words serve both: the
        /// dialog it summons is asking for exactly what the menu item named.
        /// </summary>
        public string PlaylistCreate { get; set; } = "New playlist…";

        // PlaylistPlay already exists: AppLang.cs has it for the queue's own row
        // menu, and a named list's rows are the same verb. Adding a second one
        // here was a duplicate declaration, not a second string.

        /// <summary>The row menu's verb that asks for a new name.</summary>
        public string PlaylistRename { get; set; } = "Rename";

        /// <summary>The row menu's verb that removes the file, after asking.</summary>
        public string PlaylistDelete { get; set; } = "Delete";

        /// <summary>"{0}" is the list's name.</summary>
        public string PlaylistDeleteConfirm { get; set; } = "Delete \"{0}\"? Its entries go with it, and there is no undo.";

        /// <summary>The row's overflow button.</summary>
        public string PlaylistMore { get; set; } = "More";

        /// <summary>The naming field's hint.</summary>
        public string PlaylistNamePlaceholder { get; set; } = "Name";

        /// <summary>Shown while the typed name is one a list already uses.</summary>
        public string PlaylistNameTaken { get; set; } = "A list with that name already exists.";

        /// <summary>"{0}" is the number of entries.</summary>
        public string PlaylistItemCount { get; set; } = "{0} items";

        public string LibraryHomeRecentWatched { get; set; } = "Recently watched";

        public string LibraryHomeRecentListened { get; set; } = "Recently listened";

        public string LibraryEmptyHomeTitle { get; set; } = "No recent media";

        public string LibraryEmptyHomeDescription { get; set; } = "Media you play shows up here.";

        public string LibraryEmptyMusicTitle { get; set; } = "Can't find any music";

        public string LibraryEmptyMusicDescription { get; set; } = "Your music library doesn't contain any music.";

        public string LibraryEmptyVideosTitle { get; set; } = "Can't find any videos";

        public string LibraryEmptyVideosDescription { get; set; } = "Your video library doesn't contain any videos.";

        public string LibraryEmptyPlaylistsTitle { get; set; } = "You don't have any playlists";

        public string LibraryEmptyPlaylistsDescription { get; set; } = "Playlists show up here.";

        public string ShellNavHome { get; set; } = "Home";

        public string ShellNavMusic { get; set; } = "Music library";

        public string ShellNavVideos { get; set; } = "Video library";

        /// <summary>
        /// The play queue section, between the libraries and the playlists.
        /// Doubles as the queue page's own heading, since the pane's label and
        /// the page's title read the same for this one.
        /// </summary>
        public string ShellNavQueue { get; set; } = "Play queue";

        public string ShellNavPlaylists { get; set; } = "Playlists";

        public string LibraryQueueClear { get; set; } = "Clear";

        public string LibraryQueueAddTo { get; set; } = "Add to";

        public string LibraryEmptyTitle { get; set; } = "Nothing is playing";

        public string LibraryEmptyDescription { get; set; } = "Open a file to start playback. What you play shows up here.";

        /// <summary>
        /// Shown when a search matched nothing. Distinct from
        /// <see cref="LibraryEmptyTitle"/>, because being told to go and play
        /// something when the list is empty only because of the filter is the
        /// wrong instruction.
        /// </summary>
        public string LibraryNoResults { get; set; } = "No matching media";

        public string LibraryNoResultsHint { get; set; } = "Try a different word, or clear the search to see everything.";

        public string LibraryOpenFile { get; set; } = "Open file";

        public string ShellSearchPlaceholder { get; set; } = "Search";

        /// <summary>
        /// The shell's back-to-home button while the video is on screen. A
        /// house, because the action takes you to the library.
        /// </summary>
        public string ShellBackToLibrary { get; set; } = "Back to home";

        /// <summary>
        /// The same button once the library is covering a playing file. The
        /// button points both ways, so it needs a word for each direction.
        /// </summary>
        public string ShellBackToPlaying { get; set; } = "Back to playing";

        // ---- artist page -------------------------------------------------

        /// <summary>
        /// "1 album / 2 songs / 4 minutes 25 seconds" - the line under an artist's
        /// name on their own page.
        ///
        /// Three placeholders and two separators: a translator may want a different
        /// mark. The three fragments are built by the caller, so pluralisation stays
        /// outside this string.
        ///
        /// <para>The mark is a BULLET (U+2022), not the middle dot (U+00B7) this used
        /// to hold. Measured off the reference: at the wide tier the separator is 10x9
        /// physical px inside a 34 px line, which is a bullet's body; a middle dot is
        /// under half that. A middle dot has no bold face, so "make the separator
        /// heavier" can only be answered by the glyph.</para>
        /// </summary>
        public string LibraryArtistStats { get; set; } = "{0} \u2022 {1} \u2022 {2}";

        /// <summary>"{0} albums" - the first fragment of <see cref="LibraryArtistStats"/>.</summary>
        public string LibraryArtistAlbumCountFormat { get; set; } = "{0} albums";

        /// <summary>"{0} songs" - the second fragment of <see cref="LibraryArtistStats"/>.</summary>
        public string LibraryArtistTrackCountFormat { get; set; } = "{0} songs";

        /// <summary>
        /// "4 minutes 25 seconds" - the third fragment of <see cref="LibraryArtistStats"/>.
        ///
        /// Spelled out rather than 4:25, because the line is a sentence about how
        /// much music this artist has, not a table cell.
        /// </summary>
        public string LibraryArtistDurationFormat { get; set; } = "{0} {1} {2} {3}";

        /// <summary>The unit words the duration fragment needs, singular then plural.</summary>
        public string LibraryDurationMinuteUnit { get; set; } = "minute";

        /// <summary>See <see cref="LibraryDurationMinuteUnit"/>.</summary>
        public string LibraryDurationMinuteUnitPlural { get; set; } = "minutes";

        /// <summary>See <see cref="LibraryDurationMinuteUnit"/>.</summary>
        public string LibraryDurationSecondUnit { get; set; } = "second";

        /// <summary>See <see cref="LibraryDurationMinuteUnit"/>.</summary>
        public string LibraryDurationSecondUnitPlural { get; set; } = "seconds";

        /// <summary>
        /// "Artist \u2022 Unknown genre" - the third line of the artist header card.
        /// The separator is a bullet for the reason given on
        /// <see cref="LibraryArtistStats"/>.
        /// </summary>
        public string LibraryArtistKindLine { get; set; } = "{0} \u2022 {1}";

        /// <summary>The word before the genre on the artist page.</summary>
        public string LibraryArtistKind { get; set; } = "Artist";

        /// <summary>
        /// "In library" - the heading over an artist page's own contents.
        ///
        /// Its own string rather than a reuse of LibraryMusic: this names the
        /// SECTION of the page that the cards sit in.
        /// </summary>
        public string LibraryInLibrary { get; set; } = "In library";

        /// <summary>The card / list switch: show rows.</summary>
        public string LibraryViewList { get; set; } = "List";

        /// <summary>See <see cref="LibraryViewList"/>.</summary>
        public string LibraryViewGrid { get; set; } = "Grid";

        // ---- selection extras ---------------------------------------------

        /// <summary>The single-selection bar's "show this song's album".</summary>
        public string LibrarySelectionShowAlbum { get; set; } = "Show album";

        /// <summary>The single-selection bar's "show this song's artist".</summary>
        public string LibrarySelectionShowArtist { get; set; } = "Show artist";

        /// <summary>The single-selection bar's "edit this file's tags".</summary>
        public string LibrarySelectionEditInfo { get; set; } = "Edit info";

        /// <summary>
        /// The single-selection bar's "properties". A real property sheet now;
        /// see SelectionDetails_Click.
        /// </summary>
        public string LibrarySelectionDetails { get; set; } = "Properties";

        // ---- shell: the title bar's now-playing key ------------------------

        /// <summary>
        /// The title-bar key that returns to the playing page, when nothing has
        /// a name to show yet - a file is still loading.
        /// </summary>
        public string ShellNowPlaying { get; set; } = "Now playing";

        // ---- tag editor --------------------------------------------------

        public string TagEditDialogTitle { get; set; } = "Edit song info";

        public string TagEditTitle { get; set; } = "Title *";

        public string TagEditArtist { get; set; } = "Artist *";

        public string TagEditAlbum { get; set; } = "Album *";

        public string TagEditAlbumArtist { get; set; } = "Album artist *";

        public string TagEditTrack { get; set; } = "Track";

        public string TagEditGenre { get; set; } = "Genre";

        public string TagEditYear { get; set; } = "Year";

        public string TagEditPath { get; set; } = "File location";

        public string TagEditOpenLocation { get; set; } = "Open file location";

        public string TagEditSave { get; set; } = "Save";

        public string TagEditCancel { get; set; } = "Cancel";

        public string TagEditSaved { get; set; } = "Song info saved.";

        public string TagEditUnreadable { get; set; } = "This file's tags cannot be read, so they cannot be edited.";

        public string TagEditMissingFile { get; set; } = "The file is no longer where the library said it was.";

        public string TagEditAccessDenied { get; set; } = "Windows would not let the app write this file.";

        public string TagEditWriteFailed { get; set; } = "The tags could not be written. The file was left unchanged.";

        public string TagEditTitleRequired { get; set; } = "A title is required.";

        public string TagEditArtistRequired { get; set; } = "At least one artist is required.";

        public string TagEditAlbumRequired { get; set; } = "An album is required.";

        public string TagEditAlbumArtistRequired { get; set; } = "An album artist is required.";

        public string TagEditNumberInvalid { get; set; } = "Track and year must be whole numbers.";

        public string TabCloseTooltip { get; set; } = "Close tab";

        public string ShellDesktopWindowCaption { get; set; } = "Window & full screen";

        public string ShellDesktopWindowDescription { get; set; } = "Full screen, always on top, borders, sizing, and window behavior";

        public string ShellDesktopSystemCaption { get; set; } = "Taskbar & system integration";

        public string ShellDesktopSystemDescription { get; set; } = "Taskbar, media controls, clipboard, and system behavior";

        public string ShellDesktopApplicationCaption { get; set; } = "App & files";

        public string ShellDesktopApplicationDescription { get; set; } = "Language, updates, library folders, and file associations";

        public string ShellDesktopPlaybackCaption { get; set; } = "Playback behavior & history";

        public string ShellDesktopPlaybackDescription { get; set; } = "Pause, order, stepping, watch history, and resume data";

        public string ShellDesktopMediaCaption { get; set; } = "Media, chapters & cover art";

        public string ShellDesktopMediaDescription { get; set; } = "Chapters, disc and title bounds, auto-loading, and cover art";

        public string ShellDesktopColourGpuCaption { get; set; } = "Color & GPU backend";

        public string ShellDesktopColourGpuDescription { get; set; } = "Color management, GPU backend, and rendering diagnostics";

        public string ShellDesktopConfigCaption { get; set; } = "Configuration & scripts";

        public string ShellDesktopConfigDescription { get; set; } = "Profiles, include files, startup scripts, and script modules";
        // B01 home and navigation preferences. Authored in zh-CN/en-US with
        // English sample defaults for the other seven language files.
        public string BrowseHomeNavigation { get; set; } = "Home and navigation";
        public string BrowseHomeNavigationHint { get; set; } = "Home sections, shortcuts and sidebar destinations";
        public string PageHelpHomeNavigation { get; set; } = "Changes apply immediately. Home and Settings always remain available.";
        public string HomeSettingsSectionsTitle { get; set; } = "Home sections";
        public string HomeSettingsVisible { get; set; } = "Show";
        public string HomeSettingsRows { get; set; } = "Rows";
        public string HomeSettingsRowsAll { get; set; } = "All";
        public string HomeSettingsRowFormat { get; set; } = "{0} row";
        public string HomeSettingsRowsFormat { get; set; } = "{0} rows";
        public string HomeSettingsSource { get; set; } = "Source";
        public string HomeSettingsSourceLocal { get; set; } = "Local media";
        public string HomeSettingsSourceAll { get; set; } = "All sources";
        public string HomeSettingsSourceMissing { get; set; } = "Removed source";
        public string HomeSettingsMoveUp { get; set; } = "Move up";
        public string HomeSettingsMoveDown { get; set; } = "Move down";
        public string HomeSettingsQuickActionsTitle { get; set; } = "Home shortcuts";
        public string HomeSettingsQuickActionsNote { get; set; } = "Buttons appear in this order. On narrow windows, extra actions move into More.";
        public string HomeSettingsNavigationTitle { get; set; } = "Navigation";
        public string HomeSettingsNavigationNote { get; set; } = "Home and Settings always stay available; Settings remains at the bottom of the sidebar.";
        public string HomeSettingsHomeRequired { get; set; } = "Home always stays visible";
        public string HomeSettingsRestoreDefaults { get; set; } = "Restore defaults";
    }
}
