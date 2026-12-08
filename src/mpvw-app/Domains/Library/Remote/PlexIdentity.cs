using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// What a Plex library card's path IS: a source id plus the server's own identifier for a level,
/// written as one opaque string.
///
/// <para><b>The form is <c>plex:&lt;sourceId&gt;/s&lt;sectionId&gt;</c> for a library section and
/// <c>plex:&lt;sourceId&gt;/i&lt;ratingKey&gt;</c> for a metadata item.</b> The same reasoning
/// <see cref="JellyfinIdentity"/> and <see cref="EmbyIdentity"/> record applies unchanged - a
/// Plex item's own <c>file</c> attribute is a path on the SERVER's disk, which this machine
/// cannot open - but the two halves are Plex's own and are NOT shared with the other two
/// schemes: a ratingKey means nothing to an Emby server, and the client that can resolve a card
/// is chosen by its scheme.</para>
///
/// <para><b>Why the level letter, and why it is not decoration.</b> PMS identifies a library
/// section by a <c>key</c> on its <c>Directory</c> element ("1", "2", …) and identifies an item
/// by a <c>ratingKey</c>, and the two id spaces are separate namespaces that OVERLAP in their
/// spelling: a real server answers section <c>1</c> and, in the same install, items whose
/// ratingKeys are also short numbers. A path that carried only the id would therefore be
/// ambiguous - <c>plex:&lt;source&gt;/1</c> could be the first library or the first film in it -
/// and the ambiguous resolution would compose a request for the wrong level. The one-letter
/// prefix makes "which kind of level is this" a fact in the string, so every route decision is
/// still a prefix test and needs no lookup that may not have run yet.</para>
///
/// <para><b>A ratingKey is not a GUID and not necessarily a number.</b> PMS documents the
/// ratingKey as a string matching <c>[a-zA-Z0-9_-]</c>: a modern local library answers short
/// decimals, and a library matched against Plex's own metadata answers 24-hex strings. Both
/// reach a route as a path segment, so the rule here is the documented character set with a
/// length cap rather than either protocol's GUID rule - reusing Jellyfin's "32 hex" would have
/// refused every real item on a plain local library, which is exactly the defect the Emby round
/// measured on its own id shape.</para>
///
/// <para>Nothing in it is secret: a source id is in the configuration file and both server ids
/// are primary keys the server hands to any authenticated client.</para>
/// </summary>
internal static class PlexIdentity
{
    /// <summary>The scheme every Plex card's path begins with.</summary>
    internal const string Scheme = "plex:";

    /// <summary>The level letter for a library section (<c>Directory</c> key).</summary>
    internal const char SectionLevel = 's';

    /// <summary>The level letter for a metadata item (<c>ratingKey</c>).</summary>
    internal const char ItemLevel = 'i';

    /// <summary>
    /// Longest accepted server identifier. A ratingKey is short in practice (a 24-hex
    /// metadata key is the longest real shape); anything longer is a pasted document rather
    /// than an id, and it is refused before it can reach a route.
    /// </summary>
    internal const int MaxIdLength = 64;

    /// <summary>
    /// The path string for one library section of one source.
    /// </summary>
    internal static string FormatSection(Guid sourceId, string? sectionId)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A Plex section needs a source.", nameof(sourceId));

        if (!IsSectionId(sectionId))
            throw new ArgumentException("A Plex section id must be digits.", nameof(sectionId));

        return Scheme + sourceId.ToString("N") + "/" + SectionLevel + sectionId;
    }

    /// <summary>
    /// The path string for one metadata item of one source.
    /// </summary>
    internal static string FormatItem(Guid sourceId, string? ratingKey)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A Plex item needs a source.", nameof(sourceId));

        if (!IsRatingKey(ratingKey))
            throw new ArgumentException("A Plex ratingKey must be [A-Za-z0-9_-].", nameof(ratingKey));

        return Scheme + sourceId.ToString("N") + "/" + ItemLevel + ratingKey;
    }

    /// <summary>
    /// Splits a path built by either formatter, or false for anything else.
    ///
    /// <para>Strict on the whole shape, not just the prefix: a string that begins with the
    /// scheme but does not parse is a bug or a hand-edited value, and treating it as a file
    /// path instead would hand it to the player.</para>
    /// </summary>
    internal static bool TryParse(string? path, out Guid sourceId, out string id, out bool isSection)
    {
        sourceId = Guid.Empty;
        id = string.Empty;
        isSection = false;

        if (path is null || !path.StartsWith(Scheme, StringComparison.Ordinal))
            return false;

        var body = path[Scheme.Length..];
        var slash = body.IndexOf('/');

        if (slash <= 0 || slash == body.Length - 1)
            return false;

        // Parsed into a LOCAL first: Guid.TryParseExact writes its result even when it returns
        // false, and "returned false but filled in the source" is the shape a later caller
        // would branch on.
        if (!Guid.TryParseExact(body[..slash], "N", out var parsedSource))
            return false;

        var rest = body[(slash + 1)..];

        if (rest.Length < 2)
            return false;

        var level = rest[0];
        var candidate = rest[1..];

        var section = level == SectionLevel;

        if (section ? !IsSectionId(candidate) : level != ItemLevel || !IsRatingKey(candidate))
            return false;

        sourceId = parsedSource;
        id = candidate;
        isSection = section;

        return true;
    }

    /// <summary>True when <paramref name="path"/> is a Plex level identity.</summary>
    internal static bool IsPlexPath(string? path) =>
        path is not null && path.StartsWith(Scheme, StringComparison.Ordinal);

    /// <summary>
    /// True when the text is a library-section id: digits only.
    ///
    /// <para>PMS's own documentation types the section identifier as a string, and every sample
    /// it publishes uses a decimal ("1", "26"). Digits-only is therefore what the server is
    /// known to issue, and it is also the narrowest rule that keeps a separator out of a route.
    /// </para>
    /// </summary>
    internal static bool IsSectionId(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxIdLength)
            return false;

        foreach (var ch in value)
        {
            if (ch is < '0' or > '9')
                return false;
        }

        return true;
    }

    /// <summary>
    /// True when the text is a ratingKey as PMS documents it: ASCII letters, digits, dashes and
    /// underscores.
    ///
    /// <para><b>The rule is the documentation's, not this app's preference.</b> "The ratingKey
    /// can consist of ASCII letters, numbers, dashes and underscores (regex
    /// <c>[a-zA-Z0-9_-]</c>)", and the value is concatenated into a route
    /// (<c>/library/metadata/{ratingKey}/children</c>) and into a card path separated by
    /// <c>/</c>. Anything outside that set - a slash, a dot, a space, a percent escape - is
    /// refused, because accepting it would let a server's answer compose a request that names
    /// another route.</para>
    /// </summary>
    internal static bool IsRatingKey(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxIdLength)
            return false;

        foreach (var ch in value)
        {
            var ok = ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')
                or '-' or '_';

            if (!ok)
                return false;
        }

        return true;
    }
}
