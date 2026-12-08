namespace mpv_winui.Lexicon.Language;

public partial class AppLang
{
    public string MusicRecognitionTitle { get; set; } = "Identify song";
    public string MusicRecognitionStart { get; set; } = "Start identification";
    public string MusicRecognitionDescription { get; set; } = "Creates a fingerprint on this computer. AcoustID receives only the fingerprint and duration.";
    public string MusicRecognitionCandidates { get; set; } = "Identification candidates";
    public string MusicRecognitionFindLyrics { get; set; } = "Find lyrics for this match";
    public string MusicRecognitionSearching { get; set; } = "Creating fingerprint and looking up the song…";
    public string MusicRecognitionPick { get; set; } = "Choose the recording that matches your file. The percentage is the AcoustID match score.";
    public string MusicRecognitionNoMatch { get; set; } = "AcoustID found no recording for this fingerprint.";
    public string MusicRecognitionToolMissing { get; set; } = "Choose fpcalc.exe in Audio settings to identify a song.";
    public string MusicRecognitionToolFailed { get; set; } = "The fingerprint could not be created. Check the file and fpcalc.";
    public string MusicRecognitionInputUnavailable { get; set; } = "This audio file is unavailable.";
    public string MusicRecognitionKeyRequired { get; set; } = "Enter an AcoustID application key in Audio settings.";
    public string MusicRecognitionKeyRejected { get; set; } = "AcoustID rejected a key. Check the values in Audio settings.";
    public string MusicRecognitionUserKeyRequired { get; set; } = "AcoustID requires a user key. Enter it in Audio settings.";
    public string MusicRecognitionOffline { get; set; } = "AcoustID is unreachable. Try again later.";
    public string MusicRecognitionInvalidResponse { get; set; } = "AcoustID sent an unreadable response. Try again later.";
}
