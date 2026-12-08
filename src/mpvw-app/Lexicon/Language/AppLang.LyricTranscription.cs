namespace mpv_winui.Lexicon.Language;

public partial class AppLang
{
    public string LyricTranscriptionTitle { get; set; } = "Transcribe lyrics locally";
    public string LyricTranscriptionDescription { get; set; } = "Creates timed lyrics on this device. Review the words and timestamps before using them.";
    public string LyricTranscriptionModel { get; set; } = "Model";
    public string LyricTranscriptionLanguage { get; set; } = "Song language";
    public string LyricTranscriptionAutomatic { get; set; } = "Detect automatically";
    public string LyricTranscriptionStart { get; set; } = "Start transcription";
    public string LyricTranscriptionChecking { get; set; } = "Checking local transcription components…";
    public string LyricTranscriptionCheckFailed { get; set; } = "Could not check the local components. Open Components to check their status.";
    public string LyricTranscriptionNeedsComponents { get; set; } = "Install or reinstall the local transcription runtime and selected model in Components.";
    public string LyricTranscriptionPreparing { get; set; } = "Preparing audio…";
    public string LyricTranscriptionRunning { get; set; } = "Transcribing lyrics…";
    public string LyricTranscriptionEmpty { get; set; } = "No timed lyrics were detected. Try a different model or song language.";
    public string LyricTranscriptionReview { get; set; } = "Review the draft lyrics and timestamps.";
    public string LyricTranscriptionFailed { get; set; } = "Transcription failed. Check the audio file and local components, then retry.";
    public string LyricTranscriptionUnavailableFile { get; set; } = "Choose a supported local audio file.";
    public string LyricTranscriptionTrackChanged { get; set; } = "The track changed. Reopen transcription for the desired song.";
    public string LyricTranscriptionUsed { get; set; } = "Transcribed lyrics selected for this song.";
}
