namespace mpv_winui.Lexicon.Language;

public partial class AppLang
{
    public string WebMediaAddress { get; set; } = "URL";
    public string WebMediaAddressPlaceholder { get; set; } = "File, stream, or playlist URL";
    public string HomeOpenFileDescription { get; set; } = "Browse for a file to play";
    public string HomeOpenFolderDescription { get; set; } = "Play media from a folder";
    public string HomeOpenUrlDescription { get; set; } = "Play a stream or media link";
    public string HomeOpenMenuLabel { get; set; } = "More ways to open media";
    public string WebMediaResolve { get; set; } = "Resolve webpage";
    public string WebMediaOpenDirect { get; set; } = "Open directly";
    public string WebMediaQuality { get; set; } = "Video quality";
    public string WebMediaAudio { get; set; } = "Audio track";
    public string WebMediaSubtitles { get; set; } = "Subtitles";
    public string WebMediaAutomatic { get; set; } = "Automatic";
    public string WebMediaNoSubtitles { get; set; } = "Off";
    public string WebMediaAutoSubtitle { get; set; } = "{0} (automatic)";
    public string WebMediaResolving { get; set; } = "Resolving webpage…";
    public string WebMediaNeedsComponent { get; set; } = "Install or repair yt-dlp in Components to resolve webpages.";
    public string WebMediaInvalidAddress { get; set; } = "Enter an HTTP or HTTPS webpage URL without a username or password.";
    public string WebMediaNoStreams { get; set; } = "The webpage did not provide any playable streams.";
    public string WebMediaCancelled { get; set; } = "Webpage resolution canceled.";
    public string WebMediaYouTubeFailed { get; set; } = "YouTube resolution failed. Check the link and network. Some videos require a supported JavaScript runtime or sign-in.";
    public string WebMediaFailed { get; set; } = "Could not resolve the webpage. Check the link, network, and site availability, then retry.";
    public string WebMediaPlaybackFailed { get; set; } = "Could not open the selected streams. Reopen the webpage to refresh its available streams.";
}
