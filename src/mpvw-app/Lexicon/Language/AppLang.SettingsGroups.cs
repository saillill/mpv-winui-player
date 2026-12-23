namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// Group captions for the UI16 dense detail pages. English is the
    /// declared default and zh-CN carries the authored translation; the
    /// other seven language files omit these 25 keys. ApplyJson restores
    /// just this family to the English defaults before overlaying a file,
    /// so switching away from zh-CN cannot retain Chinese captions.
    /// Presentation-only copy: no option key, getter, setter, default or
    /// config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellGroupWindowStartup { get; set; } = "Startup & full screen";

        public string ShellGroupWindowSize { get; set; } = "Size & position";

        public string ShellGroupWindowLook { get; set; } = "Window appearance";

        public string ShellGroupWindowTitle { get; set; } = "Title text";

        public string ShellGroupPointerDrag { get; set; } = "Pointer & dragging";

        public string ShellGroupTaskbarCapture { get; set; } = "Taskbar & capture";

        public string ShellGroupWindowLimits { get; set; } = "Scaling & limits";

        public string ShellGroupWindowState { get; set; } = "Window creation & state";

        public string ShellGroupDiscs { get; set; } = "Discs";

        public string ShellGroupPlaybackTime { get; set; } = "Playback timing";

        public string ShellGroupExtraFiles { get; set; } = "Extra files";

        public string ShellGroupArchives { get; set; } = "Archives";

        public string ShellGroupTitleCover { get; set; } = "Title & cover art";

        public string ShellGroupColorLevels { get; set; } = "Color & levels";

        public string ShellGroupAspectRotation { get; set; } = "Aspect & rotation";

        public string ShellGroupZoomAlign { get; set; } = "Zoom & alignment";

        public string ShellGroupBackgroundOverlay { get; set; } = "Background & overlay";

        public string ShellGroupAspectDetails { get; set; } = "Aspect ratio details";

        public string ShellGroupCropMargins { get; set; } = "Crop & margins";

        public string ShellGroupFrameLatency { get; set; } = "Frame processing & latency";

        public string ShellGroupHdrOutput { get; set; } = "HDR output";

        public string ShellGroupIccCalibration { get; set; } = "ICC calibration";

        public string ShellGroupIccDetails { get; set; } = "ICC details";

        public string ShellGroupPeakDetection { get; set; } = "Peak detection";

        public string ShellGroupOutputTuning { get; set; } = "Output tuning";

        /// <summary>
        /// Restores only the UI16 group captions to the English defaults
        /// declared in this partial. ApplyJson calls it before a language
        /// file overlays its own values; zh-CN supplies authored captions,
        /// while the seven files that omit them correctly fall back to
        /// English even after a switch from zh-CN.
        /// </summary>
        internal void RestoreSettingsGroupFallback()
        {
            var defaults = new AppLang();
            ShellGroupWindowStartup = defaults.ShellGroupWindowStartup;
            ShellGroupWindowSize = defaults.ShellGroupWindowSize;
            ShellGroupWindowLook = defaults.ShellGroupWindowLook;
            ShellGroupWindowTitle = defaults.ShellGroupWindowTitle;
            ShellGroupPointerDrag = defaults.ShellGroupPointerDrag;
            ShellGroupTaskbarCapture = defaults.ShellGroupTaskbarCapture;
            ShellGroupWindowLimits = defaults.ShellGroupWindowLimits;
            ShellGroupWindowState = defaults.ShellGroupWindowState;
            ShellGroupDiscs = defaults.ShellGroupDiscs;
            ShellGroupPlaybackTime = defaults.ShellGroupPlaybackTime;
            ShellGroupExtraFiles = defaults.ShellGroupExtraFiles;
            ShellGroupArchives = defaults.ShellGroupArchives;
            ShellGroupTitleCover = defaults.ShellGroupTitleCover;
            ShellGroupColorLevels = defaults.ShellGroupColorLevels;
            ShellGroupAspectRotation = defaults.ShellGroupAspectRotation;
            ShellGroupZoomAlign = defaults.ShellGroupZoomAlign;
            ShellGroupBackgroundOverlay = defaults.ShellGroupBackgroundOverlay;
            ShellGroupAspectDetails = defaults.ShellGroupAspectDetails;
            ShellGroupCropMargins = defaults.ShellGroupCropMargins;
            ShellGroupFrameLatency = defaults.ShellGroupFrameLatency;
            ShellGroupHdrOutput = defaults.ShellGroupHdrOutput;
            ShellGroupIccCalibration = defaults.ShellGroupIccCalibration;
            ShellGroupIccDetails = defaults.ShellGroupIccDetails;
            ShellGroupPeakDetection = defaults.ShellGroupPeakDetection;
            ShellGroupOutputTuning = defaults.ShellGroupOutputTuning;
        }
    }
}
