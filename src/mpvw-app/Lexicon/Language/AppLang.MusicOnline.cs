namespace mpv_winui.Lexicon.Language;

public partial class AppLang
{
    public string SectionMusicOnline { get; set; } = "Online music lookup";
    public string SectionDescMusicOnline { get; set; } = "Find lyrics, song details, and cover art.";
    public string MusicOnlineAuto { get; set; } = "Search online automatically";
    public string MusicOnlineAutoDescription { get; set; } = "Look up missing lyrics and cover art during playback using song tags and duration.";
    public string MusicOnlineSourceOrder { get; set; } = "Song information sources";
    public string MusicOnlineSourceDescription { get; set; } = "Choose the order for song details and cover art. Lyrics use LRCLIB.";
    public string MusicOnlineMusicBrainzFirst { get; set; } = "MusicBrainz first";
    public string MusicOnlineLastFmFirst { get; set; } = "Last.fm first";
    public string MusicOnlineMusicBrainzOnly { get; set; } = "MusicBrainz only";
    public string MusicOnlineLastFmOnly { get; set; } = "Last.fm only";
    public string MusicOnlineLastFmKey { get; set; } = "Last.fm API key";
    public string MusicOnlineKeyDescription { get; set; } = "Optional. The key is stored in Windows on this computer.";
    public string MusicOnlineManage { get; set; } = "Manage";
    public string MusicOnlineKeyConfigured { get; set; } = "A key is saved. Enter a new key to replace it.";
    public string MusicOnlineKeyMissing { get; set; } = "No API key is saved.";
    public string MusicOnlineKeyFailed { get; set; } = "Windows could not access the Last.fm API key.";
    public string MusicOnlineCache { get; set; } = "Music lookup cache";
    public string MusicOnlineCacheDescription { get; set; } = "View storage used by recent searches and cover art.";
    public string MusicOnlineCacheSize { get; set; } = "Cache size: {0} KiB";
    public string MusicOnlineClearDescription { get; set; } = "Clear cached searches and downloaded covers. Your selected matches and music files are kept.";
    public string MusicOnlineClearCache { get; set; } = "Clear cache";
    public string MusicOnlineCacheCleared { get; set; } = "Music lookup cache cleared.";
    public string MusicOnlineCacheFailed { get; set; } = "The music lookup cache could not be accessed.";
}
