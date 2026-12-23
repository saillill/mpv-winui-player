using System;
using System.IO;
using System.Text;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>
/// Small UI preference outside the mpv configuration folder: the last valid
/// settings category. It is deliberately not part of settings-layout.json, so
/// simply opening settings or choosing a category never rewrites or migrates a
/// user's customization file; older builds ignore it and keep their behaviour.
/// </summary>
internal static class SettingsLastCategoryStore
{
    internal static string LoadFrom(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    internal static bool TrySaveTo(string path, string? categoryKey)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(categoryKey))
        {
            return false;
        }

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            AtomicFile.WriteAllText(path, categoryKey.Trim(), new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }
}
