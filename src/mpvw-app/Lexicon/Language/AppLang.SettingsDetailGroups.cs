namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI17 group captions for the six audio/subtitle/network detail pages.
    /// English is the declared default and zh-CN carries the authored copy;
    /// the other seven language files omit these 39 keys. ApplyJson restores
    /// just this family before overlay, so switching away from zh-CN cannot
    /// retain Chinese captions. Presentation-only: no option key, getter,
    /// setter, default or config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellDetailGroupVolumeMute { get; set; } = "Volume & mute";

        public string ShellDetailGroupLoudnessLeveling { get; set; } = "Loudness leveling";

        public string ShellDetailGroupSpeedSync { get; set; } = "Speed & sync";

        public string ShellDetailGroupGainLimits { get; set; } = "Volume & gain limits";

        public string ShellDetailGroupLoudnessDetails { get; set; } = "Loudness details";

        public string ShellDetailGroupPitchSyncTuning { get; set; } = "Pitch & sync tuning";

        public string ShellDetailGroupBufferGapless { get; set; } = "Buffer & gapless";

        public string ShellDetailGroupDownmixDynamics { get; set; } = "Downmix & dynamics";

        public string ShellDetailGroupStartupFallback { get; set; } = "Startup & fallback";

        public string ShellDetailGroupResampling { get; set; } = "Resampling details";

        public string ShellDetailGroupDecodeQueue { get; set; } = "Decode queue";

        public string ShellDetailGroupThreadsDemuxer { get; set; } = "Threads & demuxer";

        public string ShellDetailGroupSubtitleLanguage { get; set; } = "Language & fallback";

        public string ShellDetailGroupSubtitleLoading { get; set; } = "Loading & files";

        public string ShellDetailGroupSubtitleDisplay { get; set; } = "Display & secondary track";

        public string ShellDetailGroupSubtitleEncoding { get; set; } = "Encoding & matching";

        public string ShellDetailGroupSdhFilter { get; set; } = "SDH filtering";

        public string ShellDetailGroupSubtitleSources { get; set; } = "Source details";

        public string ShellDetailGroupSubtitleFont { get; set; } = "Font & size";

        public string ShellDetailGroupSubtitleEmphasis { get; set; } = "Weight & spacing";

        public string ShellDetailGroupSubtitleColorOutline { get; set; } = "Colors & outline";

        public string ShellDetailGroupSubtitleScalingDetails { get; set; } = "Scaling details";

        public string ShellDetailGroupSubtitleFontDetails { get; set; } = "Font details";

        public string ShellDetailGroupSubtitleBorderBlur { get; set; } = "Border & blur";

        public string ShellDetailGroupSubtitleBitmapCache { get; set; } = "Bitmap & glyph cache";

        public string ShellDetailGroupNetworkCache { get; set; } = "Network cache";

        public string ShellDetailGroupBufferWait { get; set; } = "Buffering & waits";

        public string ShellDetailGroupReadaheadPrefetch { get; set; } = "Read-ahead & prefetch";

        public string ShellDetailGroupResumeThresholds { get; set; } = "Resume thresholds";

        public string ShellDetailGroupCacheFilesShutdown { get; set; } = "Cache files & shutdown";

        public string ShellDetailGroupCachePlayback { get; set; } = "Startup, seek & reverse";

        public string ShellDetailGroupBuffersThreads { get; set; } = "Buffers & threads";

        public string ShellDetailGroupDemuxerBasics { get; set; } = "Basic selection";

        public string ShellDetailGroupFormatProbing { get; set; } = "Probing & timestamps";

        public string ShellDetailGroupLavfReadForwarding { get; set; } = "Read buffer & forwarding";

        public string ShellDetailGroupMatroskaCompat { get; set; } = "Matroska compatibility";

        public string ShellDetailGroupSubtitlePreroll { get; set; } = "Subtitle preroll";

        public string ShellDetailGroupRawAudio { get; set; } = "Raw audio format";

        public string ShellDetailGroupRawVideo { get; set; } = "Raw video parameters";

        /// <summary>
        /// Restores only the UI17 detail-group captions to the English defaults
        /// declared in this partial. ApplyJson calls it before a language file
        /// overlays its own values; zh-CN supplies authored captions, while the
        /// seven files that omit them fall back to English after a language switch.
        /// </summary>
        internal void RestoreSettingsDetailGroupFallback()
        {
            var defaults = new AppLang();
            ShellDetailGroupVolumeMute = defaults.ShellDetailGroupVolumeMute;
            ShellDetailGroupLoudnessLeveling = defaults.ShellDetailGroupLoudnessLeveling;
            ShellDetailGroupSpeedSync = defaults.ShellDetailGroupSpeedSync;
            ShellDetailGroupGainLimits = defaults.ShellDetailGroupGainLimits;
            ShellDetailGroupLoudnessDetails = defaults.ShellDetailGroupLoudnessDetails;
            ShellDetailGroupPitchSyncTuning = defaults.ShellDetailGroupPitchSyncTuning;
            ShellDetailGroupBufferGapless = defaults.ShellDetailGroupBufferGapless;
            ShellDetailGroupDownmixDynamics = defaults.ShellDetailGroupDownmixDynamics;
            ShellDetailGroupStartupFallback = defaults.ShellDetailGroupStartupFallback;
            ShellDetailGroupResampling = defaults.ShellDetailGroupResampling;
            ShellDetailGroupDecodeQueue = defaults.ShellDetailGroupDecodeQueue;
            ShellDetailGroupThreadsDemuxer = defaults.ShellDetailGroupThreadsDemuxer;
            ShellDetailGroupSubtitleLanguage = defaults.ShellDetailGroupSubtitleLanguage;
            ShellDetailGroupSubtitleLoading = defaults.ShellDetailGroupSubtitleLoading;
            ShellDetailGroupSubtitleDisplay = defaults.ShellDetailGroupSubtitleDisplay;
            ShellDetailGroupSubtitleEncoding = defaults.ShellDetailGroupSubtitleEncoding;
            ShellDetailGroupSdhFilter = defaults.ShellDetailGroupSdhFilter;
            ShellDetailGroupSubtitleSources = defaults.ShellDetailGroupSubtitleSources;
            ShellDetailGroupSubtitleFont = defaults.ShellDetailGroupSubtitleFont;
            ShellDetailGroupSubtitleEmphasis = defaults.ShellDetailGroupSubtitleEmphasis;
            ShellDetailGroupSubtitleColorOutline = defaults.ShellDetailGroupSubtitleColorOutline;
            ShellDetailGroupSubtitleScalingDetails = defaults.ShellDetailGroupSubtitleScalingDetails;
            ShellDetailGroupSubtitleFontDetails = defaults.ShellDetailGroupSubtitleFontDetails;
            ShellDetailGroupSubtitleBorderBlur = defaults.ShellDetailGroupSubtitleBorderBlur;
            ShellDetailGroupSubtitleBitmapCache = defaults.ShellDetailGroupSubtitleBitmapCache;
            ShellDetailGroupNetworkCache = defaults.ShellDetailGroupNetworkCache;
            ShellDetailGroupBufferWait = defaults.ShellDetailGroupBufferWait;
            ShellDetailGroupReadaheadPrefetch = defaults.ShellDetailGroupReadaheadPrefetch;
            ShellDetailGroupResumeThresholds = defaults.ShellDetailGroupResumeThresholds;
            ShellDetailGroupCacheFilesShutdown = defaults.ShellDetailGroupCacheFilesShutdown;
            ShellDetailGroupCachePlayback = defaults.ShellDetailGroupCachePlayback;
            ShellDetailGroupBuffersThreads = defaults.ShellDetailGroupBuffersThreads;
            ShellDetailGroupDemuxerBasics = defaults.ShellDetailGroupDemuxerBasics;
            ShellDetailGroupFormatProbing = defaults.ShellDetailGroupFormatProbing;
            ShellDetailGroupLavfReadForwarding = defaults.ShellDetailGroupLavfReadForwarding;
            ShellDetailGroupMatroskaCompat = defaults.ShellDetailGroupMatroskaCompat;
            ShellDetailGroupSubtitlePreroll = defaults.ShellDetailGroupSubtitlePreroll;
            ShellDetailGroupRawAudio = defaults.ShellDetailGroupRawAudio;
            ShellDetailGroupRawVideo = defaults.ShellDetailGroupRawVideo;
        }
    }
}
