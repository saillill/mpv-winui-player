using System;
using System.IO;
using System.Text.Json;

namespace mpv_winui.Domains.Interpolation;

/// <summary>
/// The interpolation card's persisted state. A file of its own for the same
/// reason as <c>Dlss5BridgeSettings</c>: none of these are mpv options, and a
/// row in the generated settings table would also mean a schema row and a
/// translation for a value the settings window never edits as free text.
///
/// <para><b>Read before WinUI starts.</b> <see cref="CoreBootstrap"/> needs the
/// core choice before the first <c>mpv_winrt</c> activation, which is earlier
/// than <c>AppContext.Init</c>. The path is therefore computed from the
/// environment instead of through <c>AppData.Current</c>, and the JSON is read
/// with <see cref="JsonDocument"/> rather than reflection-based
/// deserialization: this app publishes with <c>PublishAot</c>, and a startup
/// read must not depend on reflection metadata surviving trimming.</para>
/// </summary>
internal sealed class InterpolationSettings
{
    public bool Enabled { get; set; }

    public string RuntimeFolder { get; set; } = string.Empty;

    /// <summary>Absolute path to the verified 0.42.0 <c>mpv-2.dll</c>, or empty.</summary>
    public string CoreFile { get; set; } = string.Empty;

    public bool UseAlternateCore { get; set; }

    /// <summary>
    /// The directory that mirrors <c>AppData.Current.ResolveLocalData("")</c>.
    /// Kept here because the core choice is read before WinRT is initialized.
    /// </summary>
    internal static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "mpv-winui", "mpv-winui");

    internal static string DefaultPath => Path.Combine(DataDirectory, "interpolation.json");

    internal static InterpolationSettings Load(string? path = null)
    {
        var target = path ?? DefaultPath;
        try
        {
            if (!File.Exists(target))
            {
                return new InterpolationSettings();
            }

            using var document = JsonDocument.Parse(File.ReadAllText(target));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new InterpolationSettings();
            }

            var settings = new InterpolationSettings
            {
                Enabled = ReadBool(root, "enabled"),
                RuntimeFolder = ReadString(root, "runtimeFolder"),
                CoreFile = ReadString(root, "coreFile"),
                UseAlternateCore = ReadBool(root, "useAlternateCore"),
            };
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // No AppContext logger here: this runs before WinUI and before the
            // logger target exists. Defaults keep the player starting.
            return new InterpolationSettings();
        }
    }

    internal void Save()
    {
        Normalize();
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var temp = DefaultPath + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteBoolean("enabled", Enabled);
                writer.WriteString("runtimeFolder", RuntimeFolder);
                writer.WriteString("coreFile", CoreFile);
                writer.WriteBoolean("useAlternateCore", UseAlternateCore);
                writer.WriteEndObject();
            }

            File.Move(temp, DefaultPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Same reason as the read: no logger dependency in this file.
        }
    }

    private void Normalize()
    {
        RuntimeFolder = (RuntimeFolder ?? string.Empty).Trim();
        CoreFile = (CoreFile ?? string.Empty).Trim();
        // CoreFile is kept when the selection is off: it is the import the user
        // already made, so switching back does not mean importing again.
    }

    private static bool ReadBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value)
        && value.ValueKind is JsonValueKind.True or JsonValueKind.False
        && value.GetBoolean();

    private static string ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
