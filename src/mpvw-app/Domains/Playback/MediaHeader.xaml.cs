using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace mpv_winui.Domains.Playback;

public sealed partial class MediaHeader : UserControl
{
    public MediaHeader()
    {
        InitializeComponent();
        ApplyPresentation();
    }

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(
        nameof(IsCompact), typeof(bool), typeof(MediaHeader),
        new PropertyMetadata(false, (sender, _) => ((MediaHeader)sender).ApplyPresentation()));

    internal TextBlock TitleElement => SongTitleLabel;
    internal TextBlock ArtistElement => SongArtistLabel;

    private void ApplyPresentation()
    {
        var resources = Application.Current.Resources;
        InlineArtwork.Visibility = IsCompact ? Visibility.Visible : Visibility.Collapsed;
        if (IsCompact)
        {
            Labels.VerticalAlignment = VerticalAlignment.Center;
            Labels.Spacing = (double)resources["MpvSpaceXs"];
            SongTitleLabel.FontSize = (double)resources["MpvPanelTitleFontSize"];
            SongArtistLabel.FontSize = (double)resources["MpvPopupLabelFontSize"];
            AutomationProperties.SetAutomationId(SongTitleLabel, "MiniSongTitle");
            AutomationProperties.SetAutomationId(SongArtistLabel, "MiniSongArtist");
        }
        else
        {
            SongTitleLabel.FontSize = (double)resources["MpvMusicHeaderTitleSize"];
            SongArtistLabel.FontSize = (double)resources["MpvMusicHeaderArtistSize"];
            AutomationProperties.SetAutomationId(SongTitleLabel, "MusicTitle");
            AutomationProperties.SetAutomationId(SongArtistLabel, "MusicArtist");
        }
    }

    internal void SetCompactSong(string title, string artist, ImageSource? cover)
    {
        SongTitleLabel.Text = title;
        SongArtistLabel.Text = artist;
        InlineArtwork.SetCompactSource(cover, title);
    }

    internal void ShowOutputLevel(bool visible, double? level)
    {
        OutputLevel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        // Preserve a visible response to quiet signals on the short bar.
        OutputLevel.Value = System.Math.Sqrt(System.Math.Clamp(level ?? 0, 0, 1));
        var lang = AppContext.AppLang;
        var label = level.HasValue ? lang.AudioMiniOutputLevel : $"{lang.AudioMiniOutputLevel} ({lang.UnknownValue})";
        AutomationProperties.SetName(OutputLevel, label);
        ToolTipService.SetToolTip(OutputLevel, label);
    }
}
