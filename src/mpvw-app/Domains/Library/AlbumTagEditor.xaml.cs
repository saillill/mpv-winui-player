using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Platform.FileSystem;

namespace mpv_winui.Domains.Library;

/// <summary>
/// The "Edit album info" dialog's fields, and the rules for turning them into one
/// <see cref="SongTagEdit"/> per file.
///
/// <para><b>The control owns the FORM, not the files.</b> Reading, writing and the
/// backups all live in <see cref="SongTagWriter"/> and <see cref="AlbumTagWriter"/>,
/// because that is the part that can destroy data and it must be testable without a
/// window on screen. This class decides only what the user meant.</para>
///
/// <para><b>Only changed fields are sent.</b> Every album-level box is compared with
/// what the files said when the dialog opened, and every per-track box with its own
/// file, so saving an untouched dialog writes nothing - and a field the user never
/// looked at cannot be clobbered.</para>
/// </summary>
internal sealed partial class AlbumTagEditor : UserControl
{
    /// <summary>One album-level field set, plus the per-file edits it produced.</summary>
    internal sealed record CollectedAlbumEdit(
        IReadOnlyList<SongTagEdit> Tracks,
        byte[]? Cover,
        bool CoverChanged);

    private readonly List<TrackRow> _rows = [];

    private string? _album;
    private string? _albumArtist;
    private string? _genre;
    private int? _year;

    private byte[]? _originalCover;
    private byte[]? _cover;

    /// <summary>Raised when Save is pressed and the form parses.</summary>
    public event Action<CollectedAlbumEdit>? SaveRequested;

    /// <summary>Raised by Cancel.</summary>
    public event Action? CancelRequested;

    /// <summary>Raised by the online command.</summary>
    public event Action? OnlineRequested;

    /// <summary>Raised when the pencil is pressed and a file was chosen.</summary>
    public event Action<byte[]>? CoverChosen;

    /// <summary>One editable track, plus the values its file had when the dialog opened.</summary>
    private sealed record TrackRow(
        string Path,
        int Number,
        string OriginalTitle,
        string OriginalArtists,
        TextBox TitleBox,
        TextBox ArtistsBox);

    public AlbumTagEditor()
    {
        InitializeComponent();

        ApplyStrings();
    }

    /// <summary>
    /// Fills the dialog from the album's tracks.
    ///
    /// <para><paramref name="tracks"/> is the album page's own set, in page order. Each
    /// entry's tags are read by the caller because that is disk work and belongs off the
    /// UI thread; this method only lays out what it is given.</para>
    /// </summary>
    internal void Initialize(IReadOnlyList<SongTagEdit> tracks, byte[]? cover)
    {
        _rows.Clear();
        TrackRows.Children.Clear();

        var first = tracks.FirstOrDefault();

        _album = first?.Album;
        _albumArtist = first?.AlbumArtist;
        _genre = first?.Genre;
        _year = first?.Year;

        AlbumBox.Text = _album ?? string.Empty;
        AlbumArtistBox.Text = _albumArtist ?? string.Empty;
        GenreBox.Text = _genre ?? string.Empty;
        YearBox.Text = _year is { } year ? year.ToString(CultureInfo.CurrentCulture) : string.Empty;

        foreach (var track in tracks)
        {
            var row = new Grid { ColumnSpacing = (double)Application.Current.Resources["MpvSpaceS"] };

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var number = new TextBlock
            {
                Text = track.Track is { } n && n > 0
                    ? n.ToString(CultureInfo.CurrentCulture)
                    : string.Empty,

                // A read-only cell rather than a disabled box: a greyed TextBox invites a
                // click that will never do anything.
                VerticalAlignment = VerticalAlignment.Center,
            };

            row.Children.Add(number);

            var titleBox = new TextBox { Text = track.Title ?? string.Empty };

            Grid.SetColumn(titleBox, 1);

            row.Children.Add(titleBox);

            var artistsBox = new TextBox { Text = track.Artist ?? string.Empty };

            Grid.SetColumn(artistsBox, 2);

            row.Children.Add(artistsBox);

            TrackRows.Children.Add(row);

            _rows.Add(new TrackRow(
                track.Path,
                track.Track ?? 0,
                (track.Title ?? string.Empty).Trim(),
                (track.Artist ?? string.Empty).Trim(),
                titleBox,
                artistsBox));
        }

        _originalCover = cover;
        _cover = cover;

        ShowCover(cover);
    }

    /// <summary>
    /// Replaces the whole form from an online lookup.
    ///
    /// <para>Everything the service returned overwrites what is on screen, including the
    /// per-track titles and artists - that is the point of the command. Nothing is
    /// written until Save, so this is still only a change to the form.</para>
    ///
    /// <para>Track rows are matched by POSITION against the store's ordering, because the
    /// two lists are the same album read by two systems that number tracks differently.
    /// Rows the lookup has no entry for keep what they had rather than being cleared.</para>
    /// </summary>
    internal void ApplyOnline(AlbumMetadata album)
    {
        AlbumBox.Text = album.Title;
        AlbumArtistBox.Text = album.AlbumArtist;
        GenreBox.Text = album.Genre;
        YearBox.Text = album.Year is { } year ? year.ToString(CultureInfo.CurrentCulture) : string.Empty;

        var byNumber = album.Tracks.ToDictionary(t => t.Number);

        foreach (var row in _rows)
        {
            if (row.Number > 0 && byNumber.TryGetValue(row.Number, out var match))
            {
                row.TitleBox.Text = match.Title;
                row.ArtistsBox.Text = match.Artists;

                continue;
            }

            // No number on the track, or no match for it: fall back to position, which is
            // what the two lists agree on when the numbering does not.
            var index = _rows.IndexOf(row);

            if (index < album.Tracks.Count)
            {
                row.TitleBox.Text = album.Tracks[index].Title;
                row.ArtistsBox.Text = album.Tracks[index].Artists;
            }
        }

        if (album.Cover is { Length: > 0 })
        {
            _cover = album.Cover;

            ShowCover(_cover);
        }
    }

    /// <summary>Shows a newly picked cover without writing anything yet.</summary>
    internal void SetCover(byte[] bytes)
    {
        _cover = bytes;

        ShowCover(bytes);
    }

    /// <summary>
    /// Turns the form into one edit per file, or explains why it cannot.
    ///
    /// <para><b>Album-level values go to EVERY file; the grid's title and artists go only
    /// to their own.</b> That split is the whole reason this dialog exists - an album is
    /// one record, and a track's own words are its own.</para>
    /// </summary>
    internal bool TryCollect(out CollectedAlbumEdit? edit, out string? error)
    {
        edit = null;

        error = null;

        var lang = AppContext.AppLang;

        if (!TryParseOptionalNumber(YearBox.Text, out var year, out error))
        {
            return false;
        }

        var album = AlbumBox.Text.Trim();
        var albumArtist = AlbumArtistBox.Text.Trim();
        var genre = GenreBox.Text.Trim();

        var edits = new List<SongTagEdit>(_rows.Count);

        foreach (var row in _rows)
        {
            var title = row.TitleBox.Text.Trim();
            var artists = row.ArtistsBox.Text.Trim();

            edits.Add(new SongTagEdit
            {
                Path = row.Path,

                // Album-level: null when unchanged, so N files do not all spend a backup
                // on a field nobody touched.
                Album = Differs(album, _album) ? album : null,
                AlbumArtist = Differs(albumArtist, _albumArtist) ? albumArtist : null,
                Genre = Differs(genre, _genre) ? genre : null,
                Year = year != _year ? year : null,

                // Per-track: only its own file.
                Title = Differs(title, row.OriginalTitle) ? title : null,
                Artist = Differs(artists, row.OriginalArtists) ? artists : null,
            });
        }

        // A cover replacement writes every file even when no field changed, because the
        // album's artwork is being replaced everywhere.
        var coverChanged = _cover is not null && !BytesEqual(_cover, _originalCover);

        if (coverChanged)
        {
            // An empty edit would short-circuit the writer, which is right for a field
            // change and wrong here: the picture alone is the reason to write.
            edits = edits
                .Select(e => e.IsEmpty ? e with { Album = album } : e)
                .ToList();
        }

        if (edits.All(e => e.IsEmpty) && !coverChanged)
        {
            error = lang.TagEditSaved;

            return false;
        }

        edit = new CollectedAlbumEdit(edits, coverChanged ? _cover : null, coverChanged);

        return true;
    }

    /// <summary>Shows a result in the dialog rather than closing it.</summary>
    internal void ShowResult(string message, bool isError)
    {
        ResultBar.Message = message;
        ResultBar.Severity = isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
        ResultBar.IsOpen = true;
    }

    internal void ClearResult() => ResultBar.IsOpen = false;

    /// <summary>
    /// Disables the form while a write is in flight.
    ///
    /// <para>Not cosmetic: a second Save pressed mid-write would start a second batch over
    /// the same files, which is the one thing this dialog must never do.</para>
    /// </summary>
    internal void SetBusy(bool busy)
    {
        SaveButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        OnlineButton.IsEnabled = !busy;
        ChangeCoverButton.IsEnabled = !busy;

        AlbumBox.IsEnabled = !busy;
        AlbumArtistBox.IsEnabled = !busy;
        GenreBox.IsEnabled = !busy;
        YearBox.IsEnabled = !busy;

        foreach (var row in _rows)
        {
            row.TitleBox.IsEnabled = !busy;
            row.ArtistsBox.IsEnabled = !busy;
        }
    }

    private void ShowCover(byte[]? cover)
    {
        var lang = AppContext.AppLang;

        if (cover is { Length: > 0 })
        {
            // SetSourceAsync is async and this is not: the image appears when it decodes,
            // which is the ordinary path for a BitmapImage bound to a source.
            var bitmap = new BitmapImage();

            _ = SetBitmapAsync(bitmap, cover);

            CoverImage.Source = bitmap;
            CoverImage.Visibility = Visibility.Visible;
            CoverEmptyText.Visibility = Visibility.Collapsed;
        }
        else
        {
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            CoverEmptyText.Text = lang.AlbumEditNoCover;
            CoverEmptyText.Visibility = Visibility.Visible;
        }
    }

    private static async Task SetBitmapAsync(BitmapImage bitmap, byte[] bytes)
    {
        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();

        using var writer = new Windows.Storage.Streams.DataWriter(stream);

        writer.WriteBytes(bytes);

        await writer.StoreAsync();

        stream.Seek(0);

        await bitmap.SetSourceAsync(stream);
    }

    private static bool BytesEqual(byte[]? a, byte[]? b)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        return a.AsSpan().SequenceEqual(b);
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

    /// <summary>The words, on every language change.</summary>
    internal void ApplyStrings()
    {
        var lang = AppContext.AppLang;

        AlbumLabel.Text = lang.AlbumEditAlbum;
        AlbumArtistLabel.Text = lang.AlbumEditAlbumArtist;
        GenreLabel.Text = lang.TagEditGenre;
        YearLabel.Text = lang.TagEditYear;

        TrackColumnHeader.Text = lang.AlbumEditColumnTrack;
        TitleColumnHeader.Text = lang.AlbumEditColumnTitle;
        ArtistsColumnHeader.Text = lang.AlbumEditColumnArtists;

        OnlineText.Text = lang.AlbumEditOnline;

        SaveText.Text = lang.TagEditSave;
        CancelText.Text = lang.TagEditCancel;

        // Every box carries its label's words: a TextBox with no name is announced as
        // "edit", which tells a screen-reader user nothing about the field.
        AutomationProperties.SetName(AlbumBox, lang.AlbumEditAlbum);
        AutomationProperties.SetName(AlbumArtistBox, lang.AlbumEditAlbumArtist);
        AutomationProperties.SetName(GenreBox, lang.TagEditGenre);
        AutomationProperties.SetName(YearBox, lang.TagEditYear);

        // The two icon-only controls take theirs here, for the reason
        // check-ui-tooltips exists: a glyph with a child TextBlock is named, a bare one
        // is not.
        AutomationProperties.SetName(ChangeCoverButton, lang.AlbumEditChangeCover);
        ToolTipService.SetToolTip(ChangeCoverButton, lang.AlbumEditChangeCover);

        AutomationProperties.SetName(OnlineButton, lang.AlbumEditOnline);
        ToolTipService.SetToolTip(OnlineButton, lang.AlbumEditOnline);

        AutomationProperties.SetName(SaveButton, lang.TagEditSave);
        AutomationProperties.SetName(CancelButton, lang.TagEditCancel);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ClearResult();

        if (!TryCollect(out var edit, out var error))
        {
            if (error is not null)
            {
                ShowResult(error, isError: true);
            }

            return;
        }

        SaveRequested?.Invoke(edit!);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => CancelRequested?.Invoke();

    private void Online_Click(object sender, RoutedEventArgs e) => OnlineRequested?.Invoke();

    private async void ChangeCover_Click(object sender, RoutedEventArgs e)
    {
        var picked = await FilePickerHelper.PickSingleFileAsync(picker =>
        {
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".png");
        });

        if (picked is null)
        {
            // Cancelled: change nothing, and say nothing.
            return;
        }

        try
        {
            var bytes = await System.IO.File.ReadAllBytesAsync(picked.Path);

            CoverChosen?.Invoke(bytes);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "album editor: cover not read");

            ShowResult(AppContext.AppLang.AlbumEditNoCover, isError: true);
        }
    }
}
