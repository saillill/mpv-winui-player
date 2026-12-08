namespace mpv_winui.Lexicon.Language
{
    public partial class AppLang
    {
        public string SectionComponents { get; set; } = "Components";
        public string SectionDescComponents { get; set; } = "Install optional components and manage processing chains and presets.";
        public string ComponentsRefreshCatalog { get; set; } = "Update component catalog";
        public string ComponentsCatalogHelp { get; set; } = "Catalog updates do not replace downloaded components or models.";
        public string ComponentsInstall { get; set; } = "Download and install";
        public string ComponentsUpdate { get; set; } = "Download new version";
        public string ComponentsRepair { get; set; } = "Reinstall";
        public string ComponentsUninstall { get; set; } = "Uninstall";
        public string ComponentsEnable { get; set; } = "Enable";
        public string ComponentsPreset { get; set; } = "Preset";
        public string ComponentsMirror { get; set; } = "Mirror URL (optional)";
        public string ComponentsMirrorHelp { get; set; } = "Leave blank to use the official source. Enter a full file URL or a mirror directory ending in /. Official checksums are still verified.";
        public string ComponentsSaveSource { get; set; } = "Save source";
        public string ComponentsRetry { get; set; } = "Retry";
        public string ComponentsInstalled { get; set; } = "Installed";
        public string ComponentsNotInstalled { get; set; } = "Not installed";
        public string ComponentsDamaged { get; set; } = "Installation files are missing or damaged";
        public string ComponentsDownloading { get; set; } = "Downloading";
        public string ComponentsVerifying { get; set; } = "Verifying";
        public string ComponentsInstalling { get; set; } = "Installing";
        public string ComponentsCancelled { get; set; } = "Cancelled; you can retry";
        public string ComponentsApplyFailed { get; set; } = "Processing chain was not applied";
        public string ComponentsActive { get; set; } = "Added to the processing chain";
        public string ComponentsInactive { get; set; } = "Disabled";
        public string ComponentsChainHelp { get; set; } = "Whether a shader runs depends on the media, scaling ratio and rendering backend.";
        public string ComponentsUnavailable { get; set; } = "Currently unavailable";
        public string ComponentsConfigOwned { get; set; } = "glsl-shaders is managed by a manual mpv.conf entry. Change it in the configuration first.";
        public string ComponentsNeedsPlayer { get; set; } = "The player is not ready";
        public string ComponentsUnknownAdapter { get; set; } = "This app does not support this adapter yet";
        public string ComponentsWrongPlatform { get; set; } = "This component does not support the current platform";
        public string ComponentsMissingDependency { get; set; } = "Missing dependency";
        public string ComponentsOfficial { get; set; } = "Official project";
        public string ComponentsVersion { get; set; } = "Version";
        public string ComponentsSize { get; set; } = "Download size";
        public string ComponentsLatest { get; set; } = "Catalog version";
        public string ComponentsRemoved { get; set; } = "Uninstalled; presets and parameters were kept";
        public string ComponentsBusy { get; set; } = "A task is already running";
        public string ComponentsCheck { get; set; } = "Check again";
        public string ComponentsTasksContinue { get; set; } = "Downloads continue after leaving this page. Use Cancel to stop a task.";
        public string ComponentsAnime4K { get; set; } = "Anime restoration and upscaling with official A/B/C modes and speed/quality presets.";
        public string ComponentsFsrcnnx { get; set; } = "Neural network video upscaling shader with 8/16 variants. Runs when both scale ratios exceed 1.3.";
        public string ComponentsBackend { get; set; } = "Requires the gpu or gpu-next rendering backend.";
    }
}
