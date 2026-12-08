namespace mpv_winui.Domains.SettingsModel;

public partial class AppSettings
{
    private const string DefaultMusicMetadataSources = "musicbrainz,lastfm";

    public bool MusicAutoLookup
    {
        get => _dataSetting.GetValue(nameof(MusicAutoLookup), true);
        set => _dataSetting.SetValue(nameof(MusicAutoLookup), value);
    }

    public string MusicMetadataSources
    {
        get => NormalizeMusicMetadataSources(_dataSetting.GetValue(nameof(MusicMetadataSources), DefaultMusicMetadataSources));
        set => _dataSetting.SetValue(nameof(MusicMetadataSources), NormalizeMusicMetadataSources(value));
    }

    public string MusicLyricsSources => "lrclib";

    public string MusicFingerprintTool
    {
        get => _dataSetting.GetValue(nameof(MusicFingerprintTool), string.Empty);
        set => _dataSetting.SetValue(nameof(MusicFingerprintTool), value);
    }

    private static string NormalizeMusicMetadataSources(string? value) => value switch
    {
        "musicbrainz" or "lastfm" or "lastfm,musicbrainz" => value,
        _ => DefaultMusicMetadataSources,
    };
}
