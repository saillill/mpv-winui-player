using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Playback;

internal enum BarMode { Video, Music, Fullscreen }
internal enum BarBackground { Default, Solid, Gradient }

internal sealed record BarOptions(
    bool AutoHide = true, int DelayMs = 1500, bool Remaining = false,
    bool Preview = true, bool Chapters = true, bool Buffering = true, bool AbLoop = true,
    BarBackground Background = BarBackground.Default, int Opacity = 100);

internal sealed record BarLayout(string Order = "", string Hidden = "", string Zones = "")
{
    // Only replace ids owned by this editor. Preserve disabled features and
    // keys from newer releases, including their relative order.
    internal BarLayout WithRows(IReadOnlyList<BarRow> rows)
    {
        var ids = rows.Select(row => row.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> Other(string raw) =>
            raw.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !ids.Contains(token.Split(':')[0]));

        return new(
            string.Join(',', rows.Select(row => row.Id).Concat(Other(Order))),
            string.Join(',', rows.Where(row => row.Hidden).Select(row => row.Id).Concat(Other(Hidden))),
            string.Join(',', rows.Select(row => $"{row.Id}:{row.Zone}").Concat(Other(Zones))));
    }
}

internal sealed record BarRow(string Id, int Zone, bool Hidden);

internal sealed record BarProfile(string Layout, BarLayout Classic, BarLayout Modern, BarOptions Options)
{
    internal static readonly BarProfile Default = new("classic", new(), new(), new());
    internal BarLayout Active => Layout == "modernx" ? Modern : Classic;
    internal BarProfile WithActive(BarLayout value) =>
        Layout == "modernx" ? this with { Modern = value } : this with { Classic = value };

    internal bool Valid => Layout is "classic" or "modernx"
        && Classic is { Order: not null, Hidden: not null, Zones: not null }
        && Modern is { Order: not null, Hidden: not null, Zones: not null }
        && Options is { DelayMs: >= 500 and <= 10000, Opacity: >= 0 and <= 100 }
        && Enum.IsDefined(Options.Background);
}

internal sealed record BarProfiles(BarProfile Video, BarProfile Music, BarProfile? Fullscreen)
{
    internal BarProfile For(BarMode mode) => mode switch
    {
        BarMode.Music => Music,
        BarMode.Fullscreen => Fullscreen ?? Video,
        _ => Video,
    };

    internal BarProfiles Replace(BarMode mode, BarProfile draft, bool inherit) => mode switch
    {
        BarMode.Music => this with { Music = draft },
        BarMode.Fullscreen => this with { Fullscreen = inherit ? null : draft },
        _ => this with { Video = draft },
    };

    // Existing video layout keys stay authoritative. Seed music from the
    // original layout before the first video edit, without writing on read.
    internal static BarProfiles Read(BarProfile legacy, string json)
    {
        if (string.IsNullOrEmpty(json)) return new(legacy, legacy, null);
        var stored = JsonSerializer.Deserialize(json, BarJson.Default.BarSettings);
        if (stored is not { Version: 1, Music.Valid: true, Video: not null }
            || stored.Fullscreen is { Valid: false })
            throw new JsonException("Invalid or unsupported control bar profile.");
        var video = legacy with { Options = stored.Video };
        if (!video.Valid) throw new JsonException("Invalid video bar options.");
        return new(video, stored.Music, stored.Fullscreen);
    }

    internal string Serialize() => JsonSerializer.Serialize(
        new BarSettings(1, Video.Options, Music, Fullscreen), BarJson.Default.BarSettings);
}

internal sealed record BarSettings(int Version, BarOptions Video, BarProfile Music, BarProfile? Fullscreen);

[JsonSerializable(typeof(BarSettings))]
internal partial class BarJson : JsonSerializerContext { }
