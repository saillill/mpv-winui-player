using System;
using System.Globalization;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What an Emby library card's path IS: a source id plus an item id, written as one opaque
/// string.
///
/// <para><b>The form is <c>emby:&lt;sourceId&gt;/&lt;itemId&gt;</c>.</b> The same reasoning
/// <see cref="JellyfinIdentity"/> records applies unchanged - an Emby item's own
/// <c>Path</c> is a path on the SERVER's file system, which this machine cannot open and
/// which may name something else entirely here - but the scheme is NOT shared, and neither is
/// the SHAPE of the id. A card must say which protocol can resolve it: a Jellyfin item id is
/// meaningless to an Emby server, and one build talking to both would otherwise have to look
/// the source up to find out which client to ask. The prefix makes that a string test, which is
/// what every path-shaped decision in the library already does.</para>
///
/// <para><b>An Emby item id is an opaque string, not a GUID.</b> Emby's <c>BaseItemDto.Id</c> is
/// documented as a <c>string</c>, and real installations issue DECIMAL ids (<c>12345</c>) while
/// older or bridged ones answer a GUID in the 32-hex form Jellyfin uses. Reusing
/// <see cref="JellyfinIdentity.IsServerId"/> - which is exactly "32 hex" - refused every real
/// Emby item and turned a working server into an empty library. So the shape is stated here, on
/// its own: a positive decimal integer, or a GUID in either of the two forms a .NET server
/// writes.</para>
///
/// <para>Both halves are the server's own spelling for the id, kept verbatim so a round
/// trip cannot change which item is meant. Nothing in it is secret: a source id is in the
/// configuration file and an item id is a server-side primary key.</para>
/// </summary>
internal static class EmbyIdentity
{
    /// <summary>The scheme every Emby card's path begins with.</summary>
    internal const string Scheme = "emby:";

    /// <summary>
    /// Longest accepted item id. A decimal Emby id is an <see cref="long"/>, so at most 19
    /// digits; a GUID in the dashed form is 36 characters. Anything longer is a pasted document
    /// rather than an id, and it is refused before it can reach a route.
    /// </summary>
    internal const int MaxItemIdLength = 36;

    /// <summary>
    /// Longest accepted account id. Emby reports user ids as GUIDs, in the 32-hex form.
    /// </summary>
    internal const int MaxUserIdLength = 36;

    /// <summary>
    /// The path string for one item of one source.
    ///
    /// <para>Ids are validated rather than trusted: they arrive from a JSON document this
    /// app does not control, and a value carrying a <c>/</c> would parse back as a
    /// different item - or as a path that leaves the source.</para>
    /// </summary>
    internal static string Format(Guid sourceId, string? itemId)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("An Emby item needs a source.", nameof(sourceId));

        if (!IsItemId(itemId))
            throw new ArgumentException("An Emby item id must be a decimal id or a GUID.", nameof(itemId));

        return Scheme + sourceId.ToString("N") + "/" + itemId;
    }

    /// <summary>
    /// Splits a path built by <see cref="Format"/>, or false for anything else.
    ///
    /// <para>Strict on the whole shape, not just the prefix: a string that begins with the
    /// scheme but does not parse is a bug or a hand-edited value, and treating it as a file
    /// path instead would hand it to the player.</para>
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

        // Parsed into a LOCAL first: Guid.TryParseExact writes its result even when it
        // returns false, and "returned false but filled in the source" is the shape a later
        // caller would branch on.
        if (!Guid.TryParseExact(body[..slash], "N", out var parsedSource))
            return false;

        var candidate = body[(slash + 1)..];

        if (!IsItemId(candidate))
            return false;

        sourceId = parsedSource;
        itemId = candidate;

        return true;
    }

    /// <summary>True when <paramref name="path"/> is an Emby item identity.</summary>
    internal static bool IsEmbyPath(string? path) =>
        path is not null && path.StartsWith(Scheme, StringComparison.Ordinal);

    /// <summary>
    /// True when the text is an item id an Emby route can take: a positive decimal integer, or a
    /// GUID in either of the forms a .NET server writes.
    ///
    /// <para><b>Why the two shapes and not "any string".</b> The id is concatenated into a route
    /// (<c>/emby/Items/{Id}/PlaybackInfo</c>) and into a card path separated by <c>/</c>, so the
    /// one thing it must never contain is a separator. Refusing everything except the two shapes
    /// the server is known to issue is what keeps a hostile or damaged answer from composing a
    /// request that names another route - and it costs nothing, because both shapes are what
    /// Emby actually answers.</para>
    /// </summary>
    internal static bool IsItemId(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxItemIdLength)
            return false;

        if (IsGuidShaped(value))
            return true;

        return TryParseDecimal(value, out var numeric) && numeric > 0;
    }

    /// <summary>
    /// True when the text is an Emby ACCOUNT id.
    ///
    /// <para><b>Deliberately a different question from <see cref="IsItemId"/>.</b> Emby reports
    /// both in the same DTO family, but it issues user ids as GUIDs, and a route names the user
    /// in its PATH (<c>/emby/Users/{UserId}/Items</c>). Accepting a decimal user id would be
    /// permissive without evidence, so the account rule stays the GUID shape the server is known
    /// to write while the item rule admits the decimal ids real libraries carry.</para>
    /// </summary>
    internal static bool IsUserId(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxUserIdLength
        && IsGuidShaped(value);

    /// <summary>
    /// True when the text is a decimal id that a JSON number would have written: digits only, and
    /// it fits <see cref="long"/>.
    ///
    /// <para>Read through <c>JsonElement.GetRawText()</c> when the answer carried a NUMBER, so the
    /// value is the server's own spelling and is not rounded through a double.</para>
    /// </summary>
    internal static bool IsDecimalItemId(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxItemIdLength
        && TryParseDecimal(value, out var numeric)
        && numeric > 0;

    private static bool TryParseDecimal(string value, out long numeric)
    {
        numeric = 0;

        foreach (var ch in value)
        {
            if (ch is < '0' or > '9')
                return false;
        }

        // Digits only, so the parse is exact - no sign, no decimal point, no exponent, no
        // culture. Anything that does not fit a long is not an Emby id.
        return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out numeric);
    }

    /// <summary>
    /// True when the text is a GUID in the 32-hex (<c>N</c>) or 8-4-4-4-12 (<c>D</c>) form, in
    /// either case.
    /// </summary>
    private static bool IsGuidShaped(string value) =>
        Guid.TryParseExact(value, "N", out _) || Guid.TryParseExact(value, "D", out _);

    /// <summary>
    /// The same question as <see cref="IsUserId"/>, kept under the name the credential and store
    /// code reads better with.
    /// </summary>
    internal static bool IsServerId(string? value) => IsUserId(value);
}
