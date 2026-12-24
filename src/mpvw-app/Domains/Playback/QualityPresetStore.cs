using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Storage for independent user quality presets, beside playlists and the
/// player's other user data rather than inside mpv.conf. A broken file is
/// reported and yields an empty list; it is never rewritten until the user
/// saves a preset.
/// </summary>
internal static class QualityPresetStore
{
    private const string FolderName = "presets";
    private const string FileName = "quality-presets.json";

    internal static string FilePath =>
        Path.Combine(AppData.Current.ResolveLocalData(FolderName), FileName);

    internal static IReadOnlyList<QualityPreset> Load()
    {
        try
        {
            var path = FilePath;
            if (!File.Exists(path)) return [];
            return QualityPresetCodec.ParseLibrary(File.ReadAllText(path, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            AppContext.AppLogger.Warn(ex, "Cannot read quality presets");
            return [];
        }
    }

    internal static void Save(IReadOnlyList<QualityPreset> presets)
    {
        var json = QualityPresetCodec.SerializeLibrary(presets);
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        AtomicFile.WriteAllText(FilePath, json, new UTF8Encoding(false));
    }

    /// <summary>Writes one sanitized preset export to the chosen path.</summary>
    internal static void Export(QualityPreset preset, string path)
    {
        AtomicFile.WriteAllText(path, QualityPresetCodec.Export(preset), new UTF8Encoding(false));
    }
}
