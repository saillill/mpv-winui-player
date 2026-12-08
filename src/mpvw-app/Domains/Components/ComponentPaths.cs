using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace mpv_winui.Domains.Components;

internal static class ComponentPaths
{
    internal static void Segment(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 80 || value is "." or ".."
            || !char.IsAsciiLetterOrDigit(value[0]) || !char.IsAsciiLetterOrDigit(value[^1])
            || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not '.'))
            throw new InvalidDataException("Invalid component identifier or version.");
        RejectDeviceName(value);
    }

    internal static string Relative(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 1024)
            throw new InvalidDataException("Invalid package path.");
        var normalized = value.Replace('\\', '/');
        foreach (var part in normalized.Split('/'))
        {
            if (part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ')
                || part.Any(c => c < 32 || "<>:\"|?*".Contains(c)))
                throw new InvalidDataException("Package path escapes its installation directory.");
            RejectDeviceName(part);
        }
        return normalized;
    }

    private static void RejectDeviceName(string value)
    {
        var stem = value.Split('.')[0].ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && stem[3] is >= '1' and <= '9')
            throw new InvalidDataException("Reserved package path.");
    }

    internal static string Under(string root, string relative)
    {
        var normalized = Relative(relative);
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(fullRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package path escapes its installation directory.");
        NoLinks(path);
        return path;
    }

    internal static void NoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Component storage cannot traverse symbolic links or reparse points.");
            // File.Exists is false for a dangling link; LinkTarget still exposes it.
            if (new FileInfo(current).LinkTarget is not null || new DirectoryInfo(current).LinkTarget is not null)
                throw new InvalidDataException("Component storage cannot traverse symbolic links or reparse points.");
        }
    }

    internal static void DeleteTree(string root, string path)
    {
        var checkedPath = Under(root, Path.GetRelativePath(root, path));
        if (!Directory.Exists(checkedPath)) return;
        var pending = new Stack<string>(); pending.Push(checkedPath);
        while (pending.Count > 0)
        {
            var directory = pending.Pop(); NoLinks(directory);
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                NoLinks(entry);
                if (Directory.Exists(entry)) pending.Push(entry);
            }
        }
        Directory.Delete(checkedPath, true);
    }
}
