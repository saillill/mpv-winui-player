using System;
using System.Diagnostics.CodeAnalysis;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>A normalised Jellyfin server address: the canonical URI plus its path boundary.</summary>
/// <remarks>
/// <para><b>Why the pieces and not just the string.</b> Three questions are asked of
/// this value constantly, and each of them is arithmetic on the path rather than on the
/// whole URI: "is this URL on the same server", "does this Base URL prefix this path",
/// and "what is the API root". Keeping the normalised path separately is what lets all
/// three be answered without re-parsing, and - more importantly - what makes them answer
/// the same way from the browser, the credential store and the playback path.</para>
/// </remarks>
internal sealed record JellyfinServer(Uri Uri, string Path)
{
    /// <summary>
    /// The Base URL sub-path with both ends anchored, or "/" when the server is at the root.
    ///
    /// <para>A Jellyfin behind a reverse proxy commonly lives under
    /// <c>https://host/jellyfin</c>, and its API is then
    /// <c>https://host/jellyfin/Users/AuthenticateByName</c> - the prefix is part of
    /// every route, not a redirect. This is that prefix, always starting and ending with
    /// a slash, so composing a route is a concatenation and never a resolution.</para>
    /// </summary>
    internal string BaseUrlPath => Path.EndsWith('/') ? Path : Path + "/";

    /// <summary><c>scheme://host:port</c>, which is the part that must match exactly.</summary>
    internal string Authority =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{Uri.Scheme}://{Uri.IdnHost.ToLowerInvariant()}:{Uri.Port}");

    /// <summary>True when <paramref name="other"/> names the same scheme, host and port.</summary>
    internal bool IsSameOrigin(Uri other) =>
        other.Scheme == Uri.Scheme
        && string.Equals(other.IdnHost, Uri.IdnHost, StringComparison.OrdinalIgnoreCase)
        && other.Port == Uri.Port;

    /// <summary>
    /// The absolute URL of one API route under this server's Base URL.
    ///
    /// <para><paramref name="route"/> is a path with no leading slash and no query, e.g.
    /// <c>Users/AuthenticateByName</c>. It is concatenated rather than resolved: a
    /// route beginning with <c>/</c> would replace the Base URL, and that is exactly the
    /// shape that silently escapes a sub-path deployment.</para>
    /// </summary>
    internal Uri Route(string route)
    {
        ArgumentException.ThrowIfNullOrEmpty(route);

        if (route.StartsWith('/') || route.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("A route is relative to the server root.", nameof(route));

        return new Uri(Uri, BaseUrlPath + route);
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is this server, under its Base URL.
    ///
    /// <para><b>Case matters in the path and not in the host.</b> HTTP paths are
    /// case-sensitive by the grammar, and a prefix check that folded case would accept
    /// <c>/Jellyfin/…</c> for a server configured at <c>/jellyfin/…</c> - a different
    /// path on a case-sensitive proxy. The host is folded because DNS is. The
    /// comparison is on the segment boundary, so a Base URL of <c>/jf/</c> does not
    /// claim <c>/jfextra/</c>.</para>
    /// </summary>
    internal bool Contains(Uri? candidate)
    {
        if (candidate is null || !candidate.IsAbsoluteUri || !IsSameOrigin(candidate))
            return false;

        var path = candidate.AbsolutePath;
        var prefix = BaseUrlPath;

        return path.Length >= prefix.Length
            && path.StartsWith(prefix, StringComparison.Ordinal);
    }

    public override string ToString() => Uri.AbsoluteUri;
}

/// <summary>
/// The rules for a Jellyfin server address, kept apart from the record, the store and
/// the client: all three must agree, and the only way to make them agree is to give the
/// rule one home.
///
/// <para><b>What is refused, and why each one is a real hazard rather than a strictness
/// preference:</b></para>
/// <list type="bullet">
/// <item><c>userinfo</c> (<c>https://user:pass@host/</c>): a credential in the address
/// is a credential in the JSON file, in the log, in the queue and in the window title.
/// Jellyfin credentials live in the Windows credential store under the source id; the
/// address must not be a second, worse copy.</item>
/// <item>A fragment: it is never sent, so a root that has one silently names a
/// different server than the one the user believes they typed.</item>
/// <item>A query string: no server address has one, and the token travels in a header
/// precisely so that it never appears in a URL.</item>
/// <item><c>.</c> and <c>..</c> segments, and empty segments other than a single
/// trailing slash: whether the server or a proxy resolves these, and against what, is
/// deployment-defined - and a Base URL that two layers resolve differently is a Base
/// URL that reaches the wrong route.</item>
/// <item>Anything that is not <c>http</c> or <c>https</c>.</item>
/// </list>
///
/// <para><b>What is preserved exactly:</b> percent-encoding, case, and the Base URL
/// sub-path. A server at <c>https://host/jellyfin</c> and one at <c>https://host/</c>
/// are two different sources; folding the first into the second would send every
/// request to a 404 and call it "unreachable".</para>
/// </summary>
internal static class JellyfinServerUri
{
    /// <summary>Longest accepted address. Longer than any real deployment, short of a mistake.</summary>
    internal const int MaxLength = 2048;

    /// <summary>
    /// True when <paramref name="text"/> is an acceptable Jellyfin server address, and
    /// the canonical form to store when it is.
    ///
    /// <para>The canonical form is <c>AbsoluteUri</c> of the parsed value with a single
    /// trailing slash made explicit. Everything else the user typed - upper-case scheme
    /// or host, a default port, a missing trailing slash - is folded by <see cref="Uri"/>,
    /// which is the one place in this app that knows the URI rules. The path keeps its
    /// case and its escapes.</para>
    /// </summary>
    internal static bool TryNormalize(
        string? text,
        [NotNullWhen(true)] out JellyfinServer? server,
        out RemoteRootParse reason)
    {
        server = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            reason = RemoteRootParse.Empty;

            return false;
        }

        var candidate = text.Trim();

        if (candidate.Length > MaxLength)
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        // The RAW text is checked for dot segments before Uri sees it. Measured in the
        // WebDAV round: Uri canonicalises "http://nas/dav/a/../b/" to "http://nas/dav/b/"
        // without complaint, so a check on the canonical form can never see the ambiguity
        // the person typed.
        if (HasDotSegment(candidate))
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var parsed))
        {
            reason = RemoteRootParse.NotHttp;

            return false;
        }

        if (parsed.Scheme is not ("http" or "https"))
        {
            reason = RemoteRootParse.NotHttp;

            return false;
        }

        if (parsed.UserInfo.Length != 0)
        {
            reason = RemoteRootParse.UserInfo;

            return false;
        }

        if (parsed.Fragment.Length != 0)
        {
            reason = RemoteRootParse.Fragment;

            return false;
        }

        // A server address carries no query. Refused separately from the fragment
        // because the two mean different mistakes: a query is usually a copied API URL
        // (with a token in it), and a fragment is usually a copied web-client link.
        if (parsed.Query.Length != 0)
        {
            reason = RemoteRootParse.Query;

            return false;
        }

        if (string.IsNullOrEmpty(parsed.Host))
        {
            reason = RemoteRootParse.BadHost;

            return false;
        }

        // Validated on the ESCAPED form: a real name may legitimately contain any of
        // these after decoding, and the encoding is what keeps it a name rather than a
        // rule.
        var escaped = parsed.GetComponents(UriComponents.Path, UriFormat.UriEscaped);

        if (!IsAcceptablePath(escaped))
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        Uri normalized;

        try
        {
            normalized = new Uri(
                parsed.GetComponents(
                    UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped),
                UriKind.Absolute);
        }
        catch (UriFormatException)
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        var path = normalized.AbsolutePath;

        if (!path.EndsWith('/'))
        {
            // A Base URL ends in a slash, and adding it here rather than requiring it
            // is what makes "https://host/jellyfin" and "https://host/jellyfin/" one
            // source instead of two.
            normalized = new Uri(normalized.AbsoluteUri + "/", UriKind.Absolute);
            path += "/";
        }

        server = new JellyfinServer(normalized, path);
        reason = RemoteRootParse.Accepted;

        return true;
    }

    /// <summary>
    /// True when the text carries a <c>.</c> or <c>..</c> segment before Uri folds it.
    ///
    /// <para>Only the PATH half of the address is examined: <c>host</c> and the scheme
    /// cannot carry one, and a dot inside a name is not a segment. The check runs on the
    /// raw text because that is the only form in which the original segments still
    /// exist.</para>
    /// </summary>
    private static bool HasDotSegment(string candidate)
    {
        var schemeEnd = candidate.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
            return false;

        var pathStart = candidate.IndexOf('/', schemeEnd + 3);

        if (pathStart < 0)
            return false;

        var path = candidate[pathStart..];

        var cut = path.IndexOfAny(['?', '#']);

        if (cut >= 0)
            path = path[..cut];

        foreach (var segment in path.Split('/'))
        {
            if (segment is "." or "..")
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when an escaped path is unambiguous.
    ///
    /// <para>Empty segments are refused (<c>/a//b</c>) except the one that terminates
    /// the address. A segment that is a bare escape or contains a raw space or a control
    /// character is refused too: those are the shapes two HTTP layers disagree
    /// about.</para>
    /// </summary>
    private static bool IsAcceptablePath(string escaped)
    {
        if (escaped.Length == 0)
            return true;

        var trimmed = escaped.EndsWith('/') ? escaped[..^1] : escaped;

        if (trimmed.Length == 0)
            return true;

        foreach (var segment in trimmed.Split('/'))
        {
            if (segment.Length == 0)
                return false;

            if (segment is "." or "..")
                return false;

            if (!IsValidEscapedSegment(segment))
                return false;
        }

        return true;
    }

    private static bool IsValidEscapedSegment(string segment)
    {
        for (var i = 0; i < segment.Length; i++)
        {
            var ch = segment[i];

            if (ch == '%')
            {
                if (i + 2 >= segment.Length
                    || !Uri.IsHexDigit(segment[i + 1])
                    || !Uri.IsHexDigit(segment[i + 2]))
                {
                    return false;
                }

                i += 2;

                continue;
            }

            // What survives escaping as a literal character. Anything else here means
            // Uri did not quote a character it should have.
            if (ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')
                or '-' or '.' or '_' or '~' or '!' or '$' or '&' or '\'' or '(' or ')'
                or '*' or '+' or ',' or ';' or '=' or ':' or '@')
            {
                continue;
            }

            return false;
        }

        return true;
    }
}
