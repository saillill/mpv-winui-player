using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>A normalised WebDAV collection: the absolute URI plus its path boundary.</summary>
/// <remarks>
/// <para><b>Why the pieces and not just the string.</b> Every containment question
/// this feature asks - "is this href inside the root" - is about the BOUNDARY
/// between one collection and another, and the boundary lives in the path, not in
/// the scheme or the host. Keeping the path separately, already normalised, is what
/// makes that comparison answerable without re-parsing on every href of a response.</para>
/// </remarks>
internal sealed record WebDavRoot(Uri Uri, string Path)
{
    /// <summary>The path the root collection lives at, always ending in '/'.</summary>
    internal string CollectionPath => Path.EndsWith('/') ? Path : Path + "/";

    /// <summary>Host and port, lower-cased, the part that must match exactly.</summary>
    internal string Authority =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{Uri.IdnHost.ToLowerInvariant()}:{Uri.Port}");

    /// <summary>True when <paramref name="other"/> names the same scheme, host and port.</summary>
    internal bool IsSameOrigin(Uri other) =>
        other.Scheme == Uri.Scheme
        && string.Equals(other.IdnHost, Uri.IdnHost, StringComparison.OrdinalIgnoreCase)
        && other.Port == Uri.Port;

    public override string ToString() => Uri.AbsoluteUri;
}

/// <summary>
/// How a WebDAV source's root was accepted or refused. Split out of
/// <see cref="RemoteSourceError"/> because the two protocols refuse for different
/// reasons, and a dialog that says "enter a Windows share path" when the field is
/// an HTTP URI is telling the user to do the wrong thing.
/// </summary>
internal enum RemoteRootParse
{
    Accepted = 0,

    /// <summary>Empty, or only whitespace.</summary>
    Empty,

    /// <summary>Not an absolute URI, or not http/https.</summary>
    NotHttp,

    /// <summary>Carries <c>user:pass@</c> - a credential that must not be stored here.</summary>
    UserInfo,

    /// <summary>Carries a query string, which no collection URI needs.</summary>
    Query,

    /// <summary>Carries a fragment, which is never sent to a server.</summary>
    Fragment,

    /// <summary>A path segment is <c>.</c>, <c>..</c>, or contains a rejected character.</summary>
    AmbiguousPath,

    /// <summary>A host that is not a host: no dots needed, but nothing usable either.</summary>
    BadHost,
}

/// <summary>
/// The rules for a WebDAV root, kept apart from the record, the store and the
/// browser: all three must agree, and the only way to make them agree is to give
/// the rule one home.
///
/// <para><b>Why this is not the SMB rule with a scheme attached.</b> A UNC root is
/// compared case-insensitively because SMB share names are. An HTTP path is
/// compared case-SENSITIVELY, because many WebDAV servers distinguish
/// <c>/Media</c> from <c>/media</c>, and folding them would send a request to a
/// collection that may not exist - or worse, to a different one. Nothing in this
/// file folds case in a path.</para>
///
/// <para><b>What is refused, and why each one is a real hazard rather than a
/// strictness preference:</b></para>
/// <list type="bullet">
/// <item><c>userinfo</c> (<c>https://user:pass@host/dav</c>): a credential in the
/// address is a credential in the JSON file, in the log, in the queue and in the
/// window title. The project stores credentials in the Windows credential store
/// under the source id; the address must not be a second, worse copy.</item>
/// <item>A fragment: it is never sent, so a root that has one silently names a
/// different collection than the one the user believes they typed.</item>
/// <item>A query string: collections do not have one, and a server that ignores it
/// would answer for a different set of children than the address suggests.</item>
/// <item><c>.</c> and <c>..</c> segments, and empty segments other than a single
/// trailing slash: whether the server resolves these, and against what, is
/// server-defined. Two servers would answer with two different collections from the
/// same string.</item>
/// </list>
///
/// <para><b>What is preserved exactly:</b> percent-encoding (a <c>%2F</c> in a name
/// is not a separator and must not become one), case, and the trailing slash on a
/// collection.</para>
/// </summary>
internal static class WebDavUri
{
    /// <summary>Longest accepted root. Longer than any real collection, short of a mistake.</summary>
    internal const int MaxRootLength = 2048;

    /// <summary>
    /// True when <paramref name="text"/> is an acceptable WebDAV collection root, and
    /// the canonical form to store when it is.
    ///
    /// <para>The canonical form is <c>AbsoluteUri</c> of the parsed value with the
    /// collection's trailing slash made explicit. Everything else the user typed -
    /// upper-case scheme or host, a default port, a missing trailing slash - is
    /// folded by <see cref="Uri"/>, which is the one place in this app that knows
    /// the URI rules. The path keeps its case and its escapes.</para>
    /// </summary>
    internal static bool TryNormalize(
        string? text,
        [NotNullWhen(true)] out WebDavRoot? root,
        out RemoteRootParse reason)
    {
        root = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            reason = RemoteRootParse.Empty;

            return false;
        }

        var candidate = text.Trim();

        if (candidate.Length > MaxRootLength)
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        // The RAW text is checked for dot segments before Uri sees it. Measured: Uri
        // canonicalises "http://nas/dav/a/../b/" to "http://nas/dav/b/" without
        // complaint, so a check on the canonical form can never see the ambiguity the
        // person typed. A root the client silently resolves differently from what was
        // written is exactly the case this refuses.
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

        // The path is validated on the ESCAPED form, because a real file name may
        // legitimately contain any of these after decoding - the encoding is what
        // keeps it a name rather than a rule.
        var escaped = parsed.GetComponents(UriComponents.Path, UriFormat.UriEscaped);

        if (!IsAcceptablePath(escaped))
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        Uri normalized;

        try
        {
            normalized = new Uri(parsed.GetComponents(
                UriComponents.SchemeAndServer | UriComponents.Path,
                UriFormat.UriEscaped), UriKind.Absolute);
        }
        catch (UriFormatException)
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        var path = normalized.AbsolutePath;

        if (!path.EndsWith('/'))
        {
            // A collection root ends in a slash, and adding it here rather than
            // requiring it from the user is what makes "https://host/dav" and
            // "https://host/dav/" one source instead of two.
            normalized = new Uri(normalized.AbsoluteUri + "/", UriKind.Absolute);
            path += "/";
        }

        // A bare authority with no path is the server's root collection; the path
        // is "/" and everything above holds.
        root = new WebDavRoot(normalized, path);
        reason = RemoteRootParse.Accepted;

        return true;
    }

    /// <summary>
    /// True when the text carries a <c>.</c> or <c>..</c> segment before Uri folds it.
    ///
    /// <para>Only the PATH half of the address is examined: <c>host</c> and the scheme
    /// cannot carry one, and a dot inside a file name (<c>a.mp4</c>) is not a segment.
    /// The check runs on the raw text because that is the only form in which the
    /// original segments still exist.</para>
    /// </summary>
    private static bool HasDotSegment(string candidate)
    {
        // Everything after the authority, which begins after the "://". A candidate
        // without one has already failed the scheme check below, so an empty path is
        // fine here.
        var schemeEnd = candidate.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
            return false;

        var pathStart = candidate.IndexOf('/', schemeEnd + 3);

        if (pathStart < 0)
            return false;

        var path = candidate[pathStart..];

        // A query or fragment may contain a slash, and its segments are not path
        // segments. Both are refused separately, so what remains here is the path.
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
    /// a collection. A segment that is a bare escape or contains a raw space or a
    /// control character is refused too: those are the shapes a server and a client
    /// disagree about.</para>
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

            // The escaped form: only %XX escapes, nothing the URI grammar would
            // have had to quote. A raw '%' not followed by two hex digits would
            // already have failed parsing, but a lone '%' can survive some paths.
            //
            // Note what is NOT refused here: %2E is the escape for '.', and RFC 3986
            // says an unreserved character's escape is equivalent to the character
            // itself - so Uri canonicalises "%2E" to "." before this sees it. That is
            // correct, and it is why the dot-segment refusal above runs on the RAW
            // text instead of on this canonical form.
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

            // What survives escaping as a literal character. Anything else here
            // means Uri did not quote a character it should have.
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

    /// <summary>
    /// True when <paramref name="href"/> resolves to the root itself or to something
    /// under it, and the resolved value is reported.
    ///
    /// <para><b>Three shapes of href are all legal in a PROPFIND response</b>, and a
    /// server picks one. A path (<c>/dav/a.mp4</c>) resolves against the request
    /// origin; an absolute URI (<c>http://host/dav/a.mp4</c>) carries its own; and a
    /// path that already contains the encoding must not be decoded twice. This method
    /// is the single place that decides, so the browser, the media list and the
    /// playback URL cannot disagree about which file an entry is.</para>
    ///
    /// <para>Containment is decided on the decoded PATH, compared ordinally, on the
    /// separator boundary: <c>/dav/media2</c> is not inside <c>/dav/media</c>. Case
    /// matters: HTTP paths are case-sensitive and folding them is how a request
    /// leaves the collection the user configured.</para>
    /// </summary>
    internal static bool TryResolve(
        WebDavRoot root,
        string? href,
        [NotNullWhen(true)] out Uri? resolved,
        out bool isCollection)
    {
        resolved = null;
        isCollection = false;

        if (root is null || string.IsNullOrWhiteSpace(href))
            return false;

        var text = href.Trim();

        Uri combined;

        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute))
        {
            combined = absolute;
        }
        else
        {
            // A relative reference resolves against the ROOT's collection, which is
            // the collection the PROPFIND was sent to. Using the root rather than
            // the response's own base keeps this independent of redirects: a server
            // that answered from somewhere else still cannot move the boundary.
            combined = new Uri(root.Uri, text);
        }

        if (!root.IsSameOrigin(combined))
            return false;

        if (!IsUnderRoot(root, combined.AbsolutePath))
            return false;

        resolved = combined;
        isCollection = combined.AbsolutePath.EndsWith('/');

        return true;
    }

    /// <summary>
    /// True when <paramref name="path"/> is the root collection or a descendant.
    ///
    /// <para>Both sides are the ESCAPED path, so a decoded separator inside a name
    /// (<c>%2F</c>) can never be read as a directory boundary.</para>
    /// </summary>
    internal static bool IsUnderRoot(WebDavRoot root, string? path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        var collection = root.CollectionPath;

        if (path.Equals(collection, StringComparison.Ordinal))
            return true;

        // The root collection with its trailing slash dropped is still the root: a
        // server may answer the request for /dav/ with an href of /dav.
        if (path.Length == collection.Length - 1
            && collection.StartsWith(path, StringComparison.Ordinal))
        {
            return true;
        }

        return path.Length > collection.Length
            && path.StartsWith(collection, StringComparison.Ordinal);
    }

    /// <summary>
    /// The file name a collection entry is displayed by: the last path segment,
    /// percent-decoded once.
    ///
    /// <para>Decoded for DISPLAY only. The href keeps its escapes all the way to the
    /// request, because re-encoding a decoded name is how a file with a literal
    /// <c>%</c> or <c>#</c> in its name stops being reachable.</para>
    /// </summary>
    internal static string DisplayName(Uri entry)
    {
        var path = entry.AbsolutePath;
        var trimmed = path.EndsWith('/') ? path[..^1] : path;
        var slash = trimmed.LastIndexOf('/');
        var segment = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;

        if (segment.Length == 0)
            return entry.IdnHost;

        try
        {
            return Uri.UnescapeDataString(segment);
        }
        catch (UriFormatException)
        {
            return segment;
        }
    }

    /// <summary>
    /// A filesystem extension for kind detection, taken from the ESCAPED path.
    ///
    /// <para>Escaped on purpose: a name ending in <c>%2Emp4</c> is a name whose last
    /// characters are not an extension, and decoding it first would classify a file
    /// the server would refuse to play. The extension check never needs the decoded
    /// name - the media kinds are all ASCII.</para>
    /// </summary>
    internal static string ExtensionOf(Uri entry)
    {
        var path = entry.AbsolutePath;
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = name.LastIndexOf('.');

        return dot <= 0 ? string.Empty : name[dot..];
    }
}
