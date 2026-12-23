using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// The on-disk shape of <c>menus.scenes.json</c>: one section per scene.
///
/// <para>An array of sections rather than an object keyed by scene, so the file
/// reads top-to-bottom in the order the editor lists the scenes and a diff of a
/// hand edit shows which scene moved. The scene is named by
/// <see cref="SceneMenuSection.Id"/>, which is a
/// <see cref="SceneKindNames"/> wire value.</para>
/// </summary>
public sealed class SceneMenuDocument
{
    public int SchemaVersion { get; set; } = 1;

    public List<SceneMenuSection> Scenes { get; set; } = [];
}

/// <summary>One scene's entries, in render order.</summary>
public sealed class SceneMenuSection
{
    /// <summary><see cref="SceneKindNames"/> wire value.</summary>
    public string Id { get; set; } = "";

    public List<SceneMenuItem> Items { get; set; } = [];
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true)]
[JsonSerializable(typeof(SceneMenuDocument))]
internal partial class SceneMenuJsonContext : JsonSerializerContext
{
}
