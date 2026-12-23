using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The source-generated serializer for <see cref="Dlss5BridgeSettings"/>.
///
/// <para>**Why a context and not <c>JsonSerializer.Serialize(value, options)</c>.**
/// This app publishes with <c>PublishAot</c> and <c>PublishTrimmed</c>, and in
/// that configuration reflection-based serialization is switched off: the
/// parameterless serializer overloads throw <c>InvalidOperationException</c>
/// (0x80131509) at run time. H12 round 17 measured exactly that on the failure
/// path -- the exception escaped a dispatcher callback and became a stowed
/// exception (0xC000027B), killing the player after the helper was killed. Every
/// other JSON use in this app already names a context; this one did not.</para>
///
/// <para>The generated metadata also keeps the file's existing shape: PascalCase
/// property names, indented, case-insensitive on read, and <c>Enabled</c> still
/// ignored because it is session-only.</para>
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Dlss5BridgeSettings))]
internal sealed partial class Dlss5BridgeSettingsJsonContext : JsonSerializerContext
{
}
