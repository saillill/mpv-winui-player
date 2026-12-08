using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The source-generated serializer for the one request body this client sends.
///
/// <para><b>Why a context and not <c>JsonSerializer.Serialize(object)</c>.</b> The app is
/// published trimmed and marked <c>IsAotCompatible</c>, and in that configuration
/// reflection-based serialization is unavailable: the call throws
/// <see cref="System.InvalidOperationException"/> the first time it runs in a Release build.
/// That is not a hypothesis - the Jellyfin client hit exactly that, and its sign-in's catch
/// block reported it as "the server refused this user name or password" while the server had
/// received nothing at all. A second client that repeated the mistake would produce the same
/// wrong sentence on a server nobody could reach.</para>
///
/// <para><b>Why one small type rather than a dictionary.</b> A
/// <c>Dictionary&lt;string, object?&gt;</c> is not serializable by the source generator: the
/// generator has to know the concrete type of every value, and <c>object</c> is precisely the
/// information it does not have. Two nullable members with the server's own property names are
/// what the generator needs.</para>
///
/// <para><b>Why there is no playback-report body here.</b> The Jellyfin client sends
/// <c>/Sessions/Playing</c> reports because that round's scope included them. This round's does
/// not: the task keeps "complete progress synchronisation" out of scope and asks for the
/// original bytes to play. A report type with no caller would be dead surface that a future
/// round has to guess the semantics of.</para>
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = false,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EmbySignInBody))]
internal sealed partial class EmbyJsonContext : JsonSerializerContext;

/// <summary>
/// The sign-in body: the two fields <c>AuthenticateByName</c> documents.
///
/// <para>The property names are the server's own - <c>Username</c> and <c>Pw</c> - which is
/// why the class spells them that way rather than following this project's naming rule.</para>
/// </summary>
internal sealed class EmbySignInBody
{
    public string Username { get; set; } = string.Empty;

    public string Pw { get; set; } = string.Empty;
}
