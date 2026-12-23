namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI20 short captions for the five video detail pages: hardware decoding,
    /// video output and compositing, scaling and sampling, video sync, and
    /// screenshots and thumbnails. English is the declared default and zh-CN
    /// carries the authored copy; the other seven language files omit these 29
    /// keys. ApplyJson restores just this family before overlay, so switching
    /// away from zh-CN cannot retain Chinese. Presentation-only: no option key,
    /// getter, setter, default or config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellUi20GroupDecodeMode { get; set; } = "Decode mode";

        public string ShellUi20GroupDecodeThreads { get; set; } = "Threads & reserved frames";

        public string ShellUi20GroupDecodeMemory { get; set; } = "VRAM & formats";

        public string ShellUi20GroupDecoderBehavior { get; set; } = "Decoder behavior";

        public string ShellUi20GroupFrameDrop { get; set; } = "Frame drop & skip";

        public string ShellUi20GroupDecodeQueue { get; set; } = "Decode queue";

        public string ShellUi20GroupGraphicsApi { get; set; } = "Graphics API";

        public string ShellUi20GroupPresentation { get; set; } = "Presentation & sync";

        public string ShellUi20GroupBackgroundComposition { get; set; } = "Background & composition";

        public string ShellUi20GroupD3d11Details { get; set; } = "D3D11 details";

        public string ShellUi20GroupColorLut { get; set; } = "Color LUTs";

        public string ShellUi20GroupLegacyDirect3d { get; set; } = "Legacy Direct3D";

        public string ShellUi20GroupScheduleTags { get; set; } = "Scheduling & display tags";

        public string ShellUi20GroupScaleAlgorithms { get; set; } = "Scaling algorithms";

        public string ShellUi20GroupColorDither { get; set; } = "Color & dithering";

        public string ShellUi20GroupAntiRingPrecision { get; set; } = "Anti-ringing & precision";

        public string ShellUi20GroupTimingImage { get; set; } = "Timing & image sequences";

        public string ShellUi20GroupDisplayScale { get; set; } = "Display scale";

        public string ShellUi20GroupSyncInterpolation { get; set; } = "Sync & interpolation";

        public string ShellUi20GroupFrameLatency { get; set; } = "Frame drop & latency";

        public string ShellUi20GroupFpsOverride { get; set; } = "Frame rate overrides";

        public string ShellUi20GroupSyncTuning { get; set; } = "Sync tuning";

        public string ShellUi20GroupShotSave { get; set; } = "Save & naming";

        public string ShellUi20GroupShotFormat { get; set; } = "Format & options";

        public string ShellUi20GroupShotBehavior { get; set; } = "Output behavior";

        public string ShellUi20GroupLegacyShotPaths { get; set; } = "Legacy paths & formats";

        public string ShellUi20GroupLegacyJpegPng { get; set; } = "Legacy JPEG/PNG";

        public string ShellUi20GroupLegacyWebpJxl { get; set; } = "Legacy WebP/JXL";

        public string ShellUi20GroupLegacyAvif { get; set; } = "Legacy AVIF";

        /// <summary>Restores only the UI20 caption family before a language file is overlaid.</summary>
        internal void RestoreUi20GroupFallback()
        {
            var defaults = new AppLang();
            ShellUi20GroupDecodeMode = defaults.ShellUi20GroupDecodeMode;
            ShellUi20GroupDecodeThreads = defaults.ShellUi20GroupDecodeThreads;
            ShellUi20GroupDecodeMemory = defaults.ShellUi20GroupDecodeMemory;
            ShellUi20GroupDecoderBehavior = defaults.ShellUi20GroupDecoderBehavior;
            ShellUi20GroupFrameDrop = defaults.ShellUi20GroupFrameDrop;
            ShellUi20GroupDecodeQueue = defaults.ShellUi20GroupDecodeQueue;
            ShellUi20GroupGraphicsApi = defaults.ShellUi20GroupGraphicsApi;
            ShellUi20GroupPresentation = defaults.ShellUi20GroupPresentation;
            ShellUi20GroupBackgroundComposition = defaults.ShellUi20GroupBackgroundComposition;
            ShellUi20GroupD3d11Details = defaults.ShellUi20GroupD3d11Details;
            ShellUi20GroupColorLut = defaults.ShellUi20GroupColorLut;
            ShellUi20GroupLegacyDirect3d = defaults.ShellUi20GroupLegacyDirect3d;
            ShellUi20GroupScheduleTags = defaults.ShellUi20GroupScheduleTags;
            ShellUi20GroupScaleAlgorithms = defaults.ShellUi20GroupScaleAlgorithms;
            ShellUi20GroupColorDither = defaults.ShellUi20GroupColorDither;
            ShellUi20GroupAntiRingPrecision = defaults.ShellUi20GroupAntiRingPrecision;
            ShellUi20GroupTimingImage = defaults.ShellUi20GroupTimingImage;
            ShellUi20GroupDisplayScale = defaults.ShellUi20GroupDisplayScale;
            ShellUi20GroupSyncInterpolation = defaults.ShellUi20GroupSyncInterpolation;
            ShellUi20GroupFrameLatency = defaults.ShellUi20GroupFrameLatency;
            ShellUi20GroupFpsOverride = defaults.ShellUi20GroupFpsOverride;
            ShellUi20GroupSyncTuning = defaults.ShellUi20GroupSyncTuning;
            ShellUi20GroupShotSave = defaults.ShellUi20GroupShotSave;
            ShellUi20GroupShotFormat = defaults.ShellUi20GroupShotFormat;
            ShellUi20GroupShotBehavior = defaults.ShellUi20GroupShotBehavior;
            ShellUi20GroupLegacyShotPaths = defaults.ShellUi20GroupLegacyShotPaths;
            ShellUi20GroupLegacyJpegPng = defaults.ShellUi20GroupLegacyJpegPng;
            ShellUi20GroupLegacyWebpJxl = defaults.ShellUi20GroupLegacyWebpJxl;
            ShellUi20GroupLegacyAvif = defaults.ShellUi20GroupLegacyAvif;
        }
    }
}
