namespace mpv_winui.Lexicon.Language;

public partial class AppLang
{
    public string MusicRecognitionSetupTool { get; set; } = "Fingerprint tool";
    public string MusicRecognitionSetupToolDescription { get; set; } = "Select the official Chromaprint fpcalc.exe for manual song identification.";
    public string MusicRecognitionSetupDownload { get; set; } = "Chromaprint downloads";
    public string MusicRecognitionSetupChoose { get; set; } = "Choose file";
    public string MusicRecognitionSetupToolMissing { get; set; } = "No fpcalc.exe is configured.";
    public string MusicRecognitionSetupToolMoved { get; set; } = "The configured fpcalc.exe could not be found.";
    public string MusicRecognitionSetupToolInvalid { get; set; } = "Choose a local fpcalc.exe file.";
    public string MusicRecognitionSetupAppKey { get; set; } = "AcoustID application key";
    public string MusicRecognitionSetupAppKeyDescription { get; set; } = "Register mpvw with AcoustID to get an application key.";
    public string MusicRecognitionSetupAppKeyLink { get; set; } = "Register an application";
    public string MusicRecognitionSetupUserKey { get; set; } = "AcoustID user key";
    public string MusicRecognitionSetupUserKeyDescription { get; set; } = "Provide your own key when AcoustID requires it for lookup.";
    public string MusicRecognitionSetupUserKeyLink { get; set; } = "Open your AcoustID key";
    public string MusicRecognitionSetupKeyFailed { get; set; } = "Windows could not access the AcoustID key.";
}
