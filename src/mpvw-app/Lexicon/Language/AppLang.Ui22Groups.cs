namespace mpv_winui.Lexicon.Language
{
    /// <summary>
    /// UI22 short captions for the remaining audio, subtitle and network detail
    /// pages: audio output, subtitle placement, ASS, subtitle filtering/timing,
    /// HTTP and the libcurl backend. English is the declared default and zh-CN
    /// carries the authored copy; the other seven language files omit these 24
    /// keys. ApplyJson restores just this family before overlay, so switching
    /// away from zh-CN cannot retain Chinese. Presentation-only: no option key,
    /// getter, setter, default or config scope depends on these strings.
    /// </summary>
    public partial class AppLang
    {
        public string ShellUi22GroupAudioDeviceExclusive { get; set; } = "Device & exclusive mode";

        public string ShellUi22GroupAudioChannelsPassthrough { get; set; } = "Channels & passthrough";

        public string ShellUi22GroupAudioSampleFormat { get; set; } = "Sample format";

        public string ShellUi22GroupAudioWasapiReporting { get; set; } = "WASAPI buffer & reporting";

        public string ShellUi22GroupSubtitlePlacement { get; set; } = "Position & alignment";

        public string ShellUi22GroupSubtitleDelay { get; set; } = "Subtitle delay";

        public string ShellUi22GroupSubtitleMargins { get; set; } = "Margins & offset";

        public string ShellUi22GroupSubtitleTimingRepair { get; set; } = "Timing repair";

        public string ShellUi22GroupSubtitleSecondaryLayout { get; set; } = "Second track layout";

        public string ShellUi22GroupAssRenderingBlending { get; set; } = "ASS rendering & blending";

        public string ShellUi22GroupAssFontsScalingAlignment { get; set; } = "Fonts, scaling & alignment";

        public string ShellUi22GroupAssStyleCustomization { get; set; } = "ASS overrides & extra styles";

        public string ShellUi22GroupAssLibassDetails { get; set; } = "libass rendering details";

        public string ShellUi22GroupSubtitleRegexFilter { get; set; } = "Regex filtering";

        public string ShellUi22GroupSubtitleTimingRate { get; set; } = "Timeline & frame rate";

        public string ShellUi22GroupSubtitleTextDetails { get; set; } = "Text handling & compatibility";

        public string ShellUi22GroupSubtitleDurationEnd { get; set; } = "Duration & end behavior";

        public string ShellUi22GroupHttpRequestHeaders { get; set; } = "Request headers";

        public string ShellUi22GroupHttpCookiesSignin { get; set; } = "Cookies & sign-in";

        public string ShellUi22GroupHttpTlsCertificates { get; set; } = "TLS checks & certificates";

        public string ShellUi22GroupCurlBackendProtocol { get; set; } = "Backend & protocol";

        public string ShellUi22GroupCurlProxyTimeouts { get; set; } = "Proxy & timeouts";

        public string ShellUi22GroupCurlRedirectsRetries { get; set; } = "Redirects & retries";

        public string ShellUi22GroupCurlBuffersRanges { get; set; } = "Buffers & range requests";

        /// <summary>Restores only the UI22 caption family before a language file is overlaid.</summary>
        internal void RestoreUi22GroupFallback()
        {
            var defaults = new AppLang();
            ShellUi22GroupAudioDeviceExclusive = defaults.ShellUi22GroupAudioDeviceExclusive;
            ShellUi22GroupAudioChannelsPassthrough = defaults.ShellUi22GroupAudioChannelsPassthrough;
            ShellUi22GroupAudioSampleFormat = defaults.ShellUi22GroupAudioSampleFormat;
            ShellUi22GroupAudioWasapiReporting = defaults.ShellUi22GroupAudioWasapiReporting;
            ShellUi22GroupSubtitlePlacement = defaults.ShellUi22GroupSubtitlePlacement;
            ShellUi22GroupSubtitleDelay = defaults.ShellUi22GroupSubtitleDelay;
            ShellUi22GroupSubtitleMargins = defaults.ShellUi22GroupSubtitleMargins;
            ShellUi22GroupSubtitleTimingRepair = defaults.ShellUi22GroupSubtitleTimingRepair;
            ShellUi22GroupSubtitleSecondaryLayout = defaults.ShellUi22GroupSubtitleSecondaryLayout;
            ShellUi22GroupAssRenderingBlending = defaults.ShellUi22GroupAssRenderingBlending;
            ShellUi22GroupAssFontsScalingAlignment = defaults.ShellUi22GroupAssFontsScalingAlignment;
            ShellUi22GroupAssStyleCustomization = defaults.ShellUi22GroupAssStyleCustomization;
            ShellUi22GroupAssLibassDetails = defaults.ShellUi22GroupAssLibassDetails;
            ShellUi22GroupSubtitleRegexFilter = defaults.ShellUi22GroupSubtitleRegexFilter;
            ShellUi22GroupSubtitleTimingRate = defaults.ShellUi22GroupSubtitleTimingRate;
            ShellUi22GroupSubtitleTextDetails = defaults.ShellUi22GroupSubtitleTextDetails;
            ShellUi22GroupSubtitleDurationEnd = defaults.ShellUi22GroupSubtitleDurationEnd;
            ShellUi22GroupHttpRequestHeaders = defaults.ShellUi22GroupHttpRequestHeaders;
            ShellUi22GroupHttpCookiesSignin = defaults.ShellUi22GroupHttpCookiesSignin;
            ShellUi22GroupHttpTlsCertificates = defaults.ShellUi22GroupHttpTlsCertificates;
            ShellUi22GroupCurlBackendProtocol = defaults.ShellUi22GroupCurlBackendProtocol;
            ShellUi22GroupCurlProxyTimeouts = defaults.ShellUi22GroupCurlProxyTimeouts;
            ShellUi22GroupCurlRedirectsRetries = defaults.ShellUi22GroupCurlRedirectsRetries;
            ShellUi22GroupCurlBuffersRanges = defaults.ShellUi22GroupCurlBuffersRanges;
        }
    }
}
