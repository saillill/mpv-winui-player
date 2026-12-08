using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// The source-generated serializer for the three request bodies this client sends.
///
/// <para><b>Why a context and not <c>JsonSerializer.Serialize(object)</c>.</b> The app is
/// published trimmed and marked <c>IsAotCompatible</c>, and in that configuration
/// reflection-based serialization is unavailable: the call throws
/// <see cref="System.InvalidOperationException"/> - "Reflection-based serialization has been
/// disabled for this application" - the first time it runs in a Release build. Measured: this
/// client hit exactly that, and the sign-in's catch block reported it as "the server refused
/// this user name or password" while the server had received nothing at all.</para>
///
/// <para><b>Why three small types rather than dictionaries.</b> A
/// <c>Dictionary&lt;string, object?&gt;</c> is not serializable by the source generator either:
/// the generator has to know the concrete type of every value, and <c>object</c> is precisely
/// the information it does not have. The first version of this file tried it and threw at run
/// time. Three types with nullable members are what the generator needs, and their property
/// names are the server's own.</para>
///
/// <para>Nothing else in this feature writes JSON.</para>
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JellyfinSignInBody))]
[JsonSerializable(typeof(JellyfinPlayStartBody))]
[JsonSerializable(typeof(JellyfinPlayStopBody))]
internal sealed partial class JellyfinJsonContext : JsonSerializerContext;

/// <summary>The sign-in body: the two fields <c>AuthenticateByName</c> requires.</summary>
internal sealed class JellyfinSignInBody
{
    public string Username { get; set; } = string.Empty;

    public string Pw { get; set; } = string.Empty;
}

/// <summary>
/// The play-start report.
///
/// <para>Every member that can be absent is nullable and omitted when null: the measured
/// server accepts a report without a play session id, and sending <c>null</c> where the
/// schema says "string" is a validation error on some versions.</para>
/// </summary>
internal sealed class JellyfinPlayStartBody
{
    public string ItemId { get; set; } = string.Empty;

    public string? PlaySessionId { get; set; }

    public string? MediaSourceId { get; set; }

    public long PositionTicks { get; set; }

    public bool CanSeek { get; set; }

    public bool IsPaused { get; set; }

    public bool IsMuted { get; set; }

    public string PlayMethod { get; set; } = "DirectPlay";
}

/// <summary>The play-stop report.</summary>
internal sealed class JellyfinPlayStopBody
{
    public string ItemId { get; set; } = string.Empty;

    public string? PlaySessionId { get; set; }

    public long PositionTicks { get; set; }
}
