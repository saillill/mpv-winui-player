using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace mpv_winui.Domains.Library;

public sealed partial class SongIdentityFields : UserControl
{
    public SongIdentityFields() => InitializeComponent();

    internal string SongTitle => TitleBox.Text.Trim();
    internal string Artist => ArtistBox.Text.Trim();
    internal string Album => AlbumBox.Text.Trim();
    internal string AlbumArtist => AlbumArtistBox.Text.Trim();

    internal void SetValues(string? title, string? artist, string? album, string? albumArtist = null)
    {
        TitleBox.Text = title ?? string.Empty;
        ArtistBox.Text = artist ?? string.Empty;
        AlbumBox.Text = album ?? string.Empty;
        AlbumArtistBox.Text = albumArtist ?? string.Empty;
    }

    internal void Configure(bool required, bool showAlbumArtist, bool readOnly = false)
    {
        var lang = AppContext.AppLang;
        SetField(TitleBox, lang.TagEditTitle, required, readOnly);
        SetField(ArtistBox, lang.TagEditArtist, required, readOnly);
        SetField(AlbumBox, lang.TagEditAlbum, required, readOnly);
        SetField(AlbumArtistBox, lang.TagEditAlbumArtist, required, readOnly);
        AlbumArtistBox.Visibility = showAlbumArtist ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void SetField(TextBox box, string label, bool required, bool readOnly)
    {
        var name = label.TrimEnd('*', ' ');
        box.Header = required ? label : name;
        box.IsReadOnly = readOnly;
        AutomationProperties.SetName(box, name);
        ToolTipService.SetToolTip(box, name);
    }
}
