namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// Strings for the album-level "Edit album info" dialog.
    ///
    /// <para>Its own partial rather than more keys inside <c>AppLang.Shell.cs</c>: that
    /// file already carries the shell, the library and the single-song editor, and this
    /// dialog adds a dozen more. One feature, one file, as
    /// <c>AppLang.MpvConfEditor.cs</c> does for the configuration editor.</para>
    ///
    /// <para><b>Field labels do NOT reuse the single-song editor's.</b> Those carry a
    /// trailing asterisk (<c>"Title *"</c>) because that dialog refuses to save without
    /// them. This dialog's per-track title and artist cells are not required - a track
    /// may legitimately have no performing artist - so borrowing the asterisk would
    /// promise a refusal that never comes.</para>
    /// </summary>
    public partial class AppLang
    {
        /// <summary>The album hero's fourth action, and the dialog's own title.</summary>
        public string AlbumEditInfo { get; set; } = "Edit info";

        public string AlbumEditDialogTitle { get; set; } = "Edit album info";

        /// <summary>The four album-level field labels. No asterisks: see the class note.</summary>
        public string AlbumEditAlbum { get; set; } = "Album";

        public string AlbumEditAlbumArtist { get; set; } = "Album artist";

        /// <summary>Reuses <see cref="TagEditGenre"/> and <see cref="TagEditYear"/>
        /// rather than duplicating them - the words are the same and a translator
        /// should not have to keep two copies in step.</summary>

        /// <summary>The grid's three column headers.</summary>
        public string AlbumEditColumnTrack { get; set; } = "Track";

        public string AlbumEditColumnTitle { get; set; } = "Title";

        public string AlbumEditColumnArtists { get; set; } = "Performing artists";

        /// <summary>The online lookup command, above the cover.</summary>
        public string AlbumEditOnline { get; set; } = "Update album info online";

        /// <summary>The online lookup's own dialog, and its failure sentence.</summary>
        public string AlbumEditOnlineTitle { get; set; } = "Update album info online";

        public string AlbumEditOffline { get; set; } =
            "Cannot reach the service. Check your Internet connection and try again.";

        /// <summary>"No match" is a different sentence from "no connection": one is the
        /// user's search, the other is their network, and telling them apart is the
        /// difference between retyping an album name and checking Wi-Fi.</summary>
        public string AlbumEditNoMatch { get; set; } =
            "No album matching this name was found online.";

        /// <summary>The back key of the online dialog.</summary>
        public string AlbumEditBack { get; set; } = "Back";

        /// <summary>Replaces the cover, via the pencil over it.</summary>
        public string AlbumEditChangeCover { get; set; } = "Change cover";

        /// <summary>
        /// The partial-write summary: "{0} of {1} files written", then the names.
        ///
        /// <para>Two keys rather than one sentence with the names baked in, because the
        /// names are a LIST and a translator cannot lay that out from inside a format
        /// string. The caller joins the names and appends <see cref="AlbumEditSaveFailures"/>.</para>
        /// </summary>
        public string AlbumEditSavedCount { get; set; } = "{0} of {1} files written.";

        public string AlbumEditSaveFailures { get; set; } = "These files could not be written:";

        /// <summary>Shown when every file was written.</summary>
        public string AlbumEditSavedAll { get; set; } = "Album info saved.";

        /// <summary>The cover could not be read out of the album's files.</summary>
        public string AlbumEditNoCover { get; set; } = "No cover";
    }
}
