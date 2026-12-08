using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What a Jellyfin library card's path IS: a source id plus an item id, written as one
/// opaque string.
///
/// <para><b>Why the path cannot be a file path.</b> Jellyfin reports the path its own
/// file system uses - <c>C:\Media\x.mkv</c> on the server, which is a path on a machine
/// this app cannot open, and may be a path that means something entirely different
/// here. Using it as <see cref="Domains.Playback.LibraryEntry.Path"/> would make every
/// existing path-shaped decision wrong at once: a local scan would try to stat it, the
/// recent list would offer a file that does not exist on this machine, and two different
/// servers with similar layouts would collide. So the item's identity is a Jellyfin item
/// id, qualified by the source that can resolve it.</para>
///
/// <para><b>Why a scheme and not a bare GUID pair.</b> <see cref="Domains.Playback.LibraryEntry"/>
/// is consumed by code that classifies by path - <c>MediaKinds</c>, <c>IsNetworkPath</c>,
/// the search filter - and every one of those has to be able to tell "this is not a file
/// on this machine" from the string alone, without a lookup that may not have run yet.
/// A scheme makes that a prefix test, and it also makes a log line readable.</para>
///
/// <para><b>The form is <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c>.</b> Both halves
/// are the server's own spelling for the id (32 lowercase hex characters), kept verbatim
/// so a round trip cannot change which item is meant. Nothing in it is secret: a source
/// id is in the configuration file and an item id is a server-side primary key.</para>
/// </summary>
internal static class JellyfinIdentity
{
    /// <summary>The scheme every Jellyfin card's path begins with.</summary>
    internal const string Scheme = "jellyfin:";

    /// <summary>
    /// The path string for one item of one source.
    ///
    /// <para>Ids are validated rather than trusted: they arrive from a JSON document this
    /// app does not control, and a value carrying a <c>/</c> would produce a string that
    /// parses back as a different item - or as a path that leaves the source.</para>
    /// </summary>
    internal static string Format(Guid sourceId, string? itemId)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A Jellyfin item needs a source.", nameof(sourceId));

        if (!IsServerId(itemId))
            throw new ArgumentException("A Jellyfin item id must be 32 hex characters.", nameof(itemId));

        return Scheme + sourceId.ToString("N") + "/" + itemId;
    }

    /// <summary>
    /// Splits a path built by <see cref="Format"/>, or false for anything else.
    ///
    /// <para>Strict on the whole shape, not just the prefix: a string that begins with the
    /// scheme but does not parse is a bug or a hand-edited value, and treating it as a
    /// file path instead would hand it to the player.</para>
    /// </summary>
    internal static bool TryParse(string? path, out Guid sourceId, out string itemId)
    {
        sourceId = Guid.Empty;
        itemId = string.Empty;

        if (path is null || !path.StartsWith(Scheme, StringComparison.Ordinal))
            return false;

        var body = path[Scheme.Length..];
        var slash = body.IndexOf('/');

        if (slash <= 0 || slash == body.Length - 1)
            return false;

        // Parsed into a LOCAL first. Guid.TryParseExact writes its result even when it
        // returns false, so assigning the out parameter directly would leave a caller that
        // also rejected the id holding half an identity - and "returned false but filled in
        // the source" is exactly the shape a later caller would branch on.
        if (!Guid.TryParseExact(body[..slash], "N", out var parsedSource))
            return false;

        var candidate = body[(slash + 1)..];

        if (!IsServerId(candidate))
            return false;

        sourceId = parsedSource;
        itemId = candidate;

        return true;
    }

    /// <summary>True when <paramref name="path"/> is a Jellyfin item identity.</summary>
    internal static bool IsJellyfinPath(string? path) =>
        path is not null && path.StartsWith(Scheme, StringComparison.Ordinal);

    /// <summary>
    /// True when the text is a Jellyfin id as the server spells it: 32 hex characters,
    /// any case.
    ///
    /// <para>Both cases are accepted because the server has returned both across versions
    /// and the comparison against a stored id is done with
    /// <see cref="StringComparison.OrdinalIgnoreCase"/> for that reason. The check exists
    /// to keep separators and whitespace out, not to police case.</para>
    /// </summary>
    internal static bool IsServerId(string? value)
    {
        if (value is not { Length: 32 })
            return false;

        foreach (var ch in value)
        {
            var hex = ch is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

            if (!hex)
                return false;
        }

        return true;
    }
}
