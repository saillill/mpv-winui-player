using System;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Lexicon.Language;
using mpv_winui.Platform.FileSystem;

namespace mpv_winui.Domains.Library;

/// <summary>
/// The "Edit song info" fields, and the rules for turning them into a
/// <see cref="SongTagEdit"/>.
///
/// <para><b>The dialog owns nothing but the fields.</b> Reading the file, writing it
/// and the backup all live in <see cref="SongTagWriter"/>, because that is the part
/// that can destroy data and it must be readable - and testable - without a window
/// on screen. This control decides only what the user meant.</para>
///
/// <para><b>Only changed fields are sent.</b> <see cref="CollectEdit"/> compares every
/// box against what the file said when the dialog opened and passes null for the rest,
/// so saving an untouched dialog writes nothing at all and a field the user never
/// looked at cannot be clobbered.</para>
/// </summary>
internal sealed partial class SongTagEditor : UserControl
{
    private SongTagEdit? _original;

    /// <summary>Raised when the user pressed Save and the fields parse.</summary>
    public event Action<SongTagEdit>? SaveRequested;

    /// <summary>Raised when a save was attempted and the fields do not parse.</summary>
    public event Action<string>? ValidationFailed;

    public SongTagEditor()
    {
        InitializeComponent();

        ApplyStrings();
    }

    /// <summary>
    /// Fills the dialog from one file.
    ///
    /// <paramref name="tags"/> null means the file could not be parsed: the boxes stay
    /// empty and <see cref="CanSave"/> is false, because guessing a tag layout for a
    /// file TagLib does not understand is how a file gets corrupted.
    /// </summary>
    internal void Initialize(string path, SongTagEdit? tags)
    {
        _original = tags;

        PathText.Text = path;

        var lang = AppContext.AppLang;

        AutomationProperties.SetName(OpenLocationButton, lang.TagEditOpenLocation);

        if (tags is null)
        {
            SetEditable(false);

            ErrorBar.Message = lang.TagEditUnreadable;
            ErrorBar.Severity = InfoBarSeverity.Warning;
            ErrorBar.IsOpen = true;

            return;
        }

        TitleBox.Text = tags.Title ?? string.Empty;
        ArtistBox.Text = tags.Artist ?? string.Empty;
        AlbumBox.Text = tags.Album ?? string.Empty;
        AlbumArtistBox.Text = tags.AlbumArtist ?? string.Empty;
        GenreBox.Text = tags.Genre ?? string.Empty;
        TrackBox.Text = tags.Track is { } track ? track.ToString(CultureInfo.CurrentCulture) : string.Empty;
        YearBox.Text = tags.Year is { } year ? year.ToString(CultureInfo.CurrentCulture) : string.Empty;
    }

    /// <summary>Shows a save failure in the dialog rather than failing silently.</summary>
    internal void ShowError(string message)
    {
        ErrorBar.Message = message;
        ErrorBar.Severity = InfoBarSeverity.Error;
        ErrorBar.IsOpen = true;
    }

    internal void ClearError() => ErrorBar.IsOpen = false;

    /// <summary>
    /// Turns the fields into an edit, or explains why it cannot.
    ///
    /// <para>Required fields follow the reference's own asterisks: a song with no title
    /// or no album cannot be filed, and a blank album artist would split an album into
    /// two groups. The asterisk is a promise that Save will refuse, so this is where
    /// that promise is kept.</para>
    /// </summary>
    internal bool TryCollect(out SongTagEdit edit, out string? error)
    {
        edit = default!;

        error = null;

        if (_original is null)
        {
            error = AppContext.AppLang.TagEditUnreadable;

            return false;
        }

        var lang = AppContext.AppLang;

        var title = TitleBox.Text.Trim();
        var artist = ArtistBox.Text.Trim();
        var album = AlbumBox.Text.Trim();
        var albumArtist = AlbumArtistBox.Text.Trim();
        var genre = GenreBox.Text.Trim();

        if (title.Length == 0)
        {
            error = lang.TagEditTitleRequired;

            return false;
        }

        if (artist.Length == 0)
        {
            error = lang.TagEditArtistRequired;

            return false;
        }

        if (album.Length == 0)
        {
            error = lang.TagEditAlbumRequired;

            return false;
        }

        if (albumArtist.Length == 0)
        {
            error = lang.TagEditAlbumArtistRequired;

            return false;
        }

        if (!TryParseOptionalNumber(TrackBox.Text, out var track, out error)
            || !TryParseOptionalNumber(YearBox.Text, out var year, out error))
        {
            return false;
        }

        // Only what actually changed. Compare against the file, not against empty:
        // an untouched box and a box the user deliberately cleared look the same on
        // screen and mean opposite things on disk.
        edit = new SongTagEdit
        {
            Path = _original.Path,
            Title = Differs(title, _original.Title) ? title : null,
            Artist = Differs(artist, _original.Artist) ? artist : null,
            Album = Differs(album, _original.Album) ? album : null,
            AlbumArtist = Differs(albumArtist, _original.AlbumArtist) ? albumArtist : null,
            Genre = Differs(genre, _original.Genre) ? genre : null,
            Year = year != _original.Year ? year : null,
            Track = track != _original.Track ? track : null,
        };

        return true;
    }

    private static bool Differs(string typed, string? original) =>
        !string.Equals(typed, (original ?? string.Empty).Trim(), StringComparison.Ordinal);

    private static bool TryParseOptionalNumber(string text, out int? value, out string? error)
    {
        error = null;

        value = null;

        var trimmed = text.Trim();

        if (trimmed.Length == 0)
        {
            return true;
        }

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.CurrentCulture, out var parsed))
        {
            value = parsed;

            return true;
        }

        error = AppContext.AppLang.TagEditNumberInvalid;

        return false;
    }

    private void SetEditable(bool editable)
    {
        TitleBox.IsEnabled = editable;
        ArtistBox.IsEnabled = editable;
        AlbumBox.IsEnabled = editable;
        AlbumArtistBox.IsEnabled = editable;
        GenreBox.IsEnabled = editable;
        TrackBox.IsEnabled = editable;
        YearBox.IsEnabled = editable;
    }

    /// <summary>
    /// The labels, once and on every language change.
    ///
    /// The asterisk is part of the LABEL rather than a separate element: it is a word
    /// in the sentence "title is required", and a translator may want to put it
    /// somewhere else or drop it for a language that marks required fields differently.
    /// </summary>
    internal void ApplyStrings()
    {
        var lang = AppContext.AppLang;

        TitleLabel.Text = lang.TagEditTitle;
        ArtistLabel.Text = lang.TagEditArtist;
        AlbumLabel.Text = lang.TagEditAlbum;
        AlbumArtistLabel.Text = lang.TagEditAlbumArtist;
        TrackLabel.Text = lang.TagEditTrack;
        GenreLabel.Text = lang.TagEditGenre;
        YearLabel.Text = lang.TagEditYear;
        PathLabel.Text = lang.TagEditPath;

        OpenLocationButton.Content = lang.TagEditOpenLocation;

        // The boxes carry their label's words too: a TextBox with no name is announced
        // as "edit", which tells a screen-reader user nothing about the field.
        AutomationProperties.SetName(TitleBox, lang.TagEditTitle);
        AutomationProperties.SetName(ArtistBox, lang.TagEditArtist);
        AutomationProperties.SetName(AlbumBox, lang.TagEditAlbum);
        AutomationProperties.SetName(AlbumArtistBox, lang.TagEditAlbumArtist);
        AutomationProperties.SetName(TrackBox, lang.TagEditTrack);
        AutomationProperties.SetName(GenreBox, lang.TagEditGenre);
        AutomationProperties.SetName(YearBox, lang.TagEditYear);
        AutomationProperties.SetName(PathText, lang.TagEditPath);
    }

    /// <summary>Opens the containing folder with the file selected.</summary>
    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(PathText.Text))
        {
            _ = FileLauncher.ShellLaunchFileAsync(PathText.Text);
        }
    }
}
