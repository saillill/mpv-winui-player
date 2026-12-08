using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Layout;

internal sealed record SettingsBrowseRow(string Key, string GroupId, string Caption, bool IsAdvanced, bool KeepPage = false, bool IsApplicable = true);

internal sealed record SettingsBrowsePage(string Caption, bool IsAdvanced, IReadOnlyList<string> Keys, bool IsDirect = false)
{
    internal string AnchorKey => Keys[0];
}

/// <summary>A presentation-only partition. Stable option keys keep an open page
/// addressable after localization, reordering or a layout rebuild.</summary>
internal static class SettingsBrowsePages
{
    /// <summary>The browse group of the 视频 → 滤镜与着色器 leaf.</summary>
    internal const string VideoFiltersShadersGroup = "filters-shaders";

    /// <summary>
    /// Rows that leaf owns: the RTX Video rows plus the shader chain they are
    /// ordered against. Listed rather than derived from a section id because
    /// the two families keep their own stable sections (<c>SectionVideoFilters</c>
    /// and <c>SectionGpuShaders</c>) -- those ids are what a stored layout and
    /// the content grouping inside the leaf key on -- while the page they now
    /// share is one browse group.
    /// </summary>
    internal static readonly HashSet<string> VideoFiltersShadersKeys = new(StringComparer.Ordinal)
    {
        "VsrAutoEnabled",
        "HdrAutoMode",
        "HdrAutoLog",
        "NvidiaEnhanceStatus",
        "GlslShaders",
        "GlslShadersAppend",
        "GlslShaderOpts",
        "GpuShaderCache",
        "GpuShaderCacheDir",
    };

    /// <summary>
    /// Partitions rows into browse leaves.
    ///
    /// A page is one group, and a group that the user has to reach through the
    /// advanced branch is a separate page from the same group's ordinary rows.
    /// The 滤镜与着色器 leaf is the one exception, and it is stated here rather
    /// than left to whichever row happens to sort first: its shader half is
    /// filed under an advanced section, and splitting the leaf on that flag is
    /// what turned one page into a card plus a hidden advanced page with no way
    /// to reach it. The rows keep their own <c>AdvancedSection</c> flag -- that
    /// is what the advanced row grouping inside the leaf is -- but the leaf
    /// itself is one ordinary page.
    /// </summary>
    internal static List<SettingsBrowsePage> Build(IEnumerable<SettingsBrowseRow> rows) => rows
        .Select(leaf => string.Equals(leaf.GroupId, VideoFiltersShadersGroup, StringComparison.Ordinal)
            ? leaf with { IsAdvanced = false }
            : leaf)
        .GroupBy(row => (row.GroupId, row.IsAdvanced))
        .Where(group => group.Any(row => row.IsApplicable))
        .Select(group =>
        {
            var keys = group.Select(row => row.Key).ToList();
            return new SettingsBrowsePage(group.First().Caption, group.Key.IsAdvanced, keys,
                keys.Count == 1 && !group.Any(row => row.KeepPage));
        })
        .ToList();

    internal static string? GroupOverride(string? category, string key, string? sectionId) => category switch
    {
        // One leaf for the RTX rows and the shader chain they have to be
        // ordered against. Two stable sections keep their own ids -- that is
        // what the content groups inside the leaf and any stored layout key
        // on -- while the page they share is this one browse group.
        "video" when VideoFiltersShadersKeys.Contains(key) => VideoFiltersShadersGroup,
        "desktop" when sectionId == "SectionPlayerAppearance"
            || key is "ThemeType" or "BackdropType" or "UiFont" or "AccentColorMode" or "AccentColor"
                or "ControlBarLayout" or "PlayerStyle" => "appearance",
        "network" => key switch
        {
            "CacheEnabled" or "CacheSecs" or "CacheOnDisk" or "CachePause" or "CachePauseInitial"
                or "CachePauseWait" or "DemuxerReadahead" or "DemuxerMaxBytes" or "DemuxerMaxBackBytes"
                or "DemuxerHysteresisSecs" or "DemuxerCacheDir" or "PrefetchPlaylist"
                or "Mpv_demuxer_seekable_cache" or "Mpv_stream_buffer_size" => "cache",
            "UserAgent" or "Referrer" or "HttpHeaderFields" or "CookiesFile" or "TlsVerify"
                or "Mpv_cookies" or "Mpv_tls_ca_file" or "Mpv_tls_cert_file" or "Mpv_tls_key_file" => "http",
            "HttpProxy" or "NetworkTimeout" or "CurlMaxRedirects" or "CurlMaxRetries"
                or "CurlConnectTimeout" or "CurlBufferSize" or "CurlMaxRequestSize"
                or "Mpv_curl_enabled" or "Mpv_curl_http_version" => "connection",
            "Mpv_hls_bitrate" or "Mpv_rtsp_transport" => "stream",
            _ => null,
        },
        _ => null,
    };

    internal static bool ChangesCategory(string? currentKey, string? selectedKey) =>
        selectedKey is not null && !string.Equals(currentKey, selectedKey, StringComparison.Ordinal);

    internal static SettingsBrowsePage? Find(IEnumerable<SettingsBrowsePage> pages, string? optionKey) =>
        optionKey is null ? null : pages.FirstOrDefault(page => page.Keys.Contains(optionKey, StringComparer.Ordinal));
}
