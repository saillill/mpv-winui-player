using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace mpv_winui.Domains.Playback;

public sealed partial class MediaArtwork : UserControl
{
    public MediaArtwork() => InitializeComponent();

    internal Image Primary => PrimaryImage;
    internal Image Alternate => AlternateImage;
    internal FontIcon Fallback => FallbackIcon;

    internal void SetCompactSource(ImageSource? source, string title)
    {
        FallbackIcon.FontSize = (double)Application.Current.Resources["MpvCompactArtworkIconSize"];
        PrimaryImage.Source = source;
        PrimaryImage.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
        FallbackIcon.Visibility = source is null ? Visibility.Visible : Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(PrimaryImage, "MiniSongArtwork");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PrimaryImage, title);
    }
}
