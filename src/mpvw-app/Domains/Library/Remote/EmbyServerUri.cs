using System;
using System.Diagnostics.CodeAnalysis;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>An Emby server address: the canonical URI plus its API root.</summary>
/// <remarks>
/// <para><b>Why this is not <see cref="JellyfinServer"/>.</b> The two servers take the same
/// address SHAPE and put their API in different places: Jellyfin serves its routes at the
/// Base URL itself, Emby serves them under <c>/emby/</c> (measured against the published
/// documentation, not against a running server: "The Emby Server API can be reached via
/// http[s]://hostname:port/emby/{apipath}"). A route composed the Jellyfin way against an
/// Emby server answers 404 for every request - and 404 is the one status a browser cannot
/// tell from "the library is empty". So the difference is a property of the VALUE, and it
/// is answered once, here.</para>
///
/// <para><b>The address a person types is the SERVER address, not the API address.</b>
/// <c>http://192.168.1.10:8096</c> is what the Emby dashboard shows and what people paste.
/// The API root is then <c>http://192.168.1.10:8096/emby/</c>. A reverse proxy that serves
/// Emby under a sub-path keeps working because the sub-path is part of the address and is
/// carried here unchanged: <c>https://host/media</c> puts the API at
/// <c>https://host/media/emby/</c>.</para>
/// </remarks>
internal sealed record EmbyServer(Uri Uri, string Path)
{
    /// <summary>The path segment every Emby API route sits under.</summary>
    internal const string ApiSegment = "emby";

    /// <summary>
    /// The Base URL sub-path with both ends anchored, or "/" when the server is at the root.
    /// </summary>
    internal string BaseUrlPath => Path.EndsWith('/') ? Path : Path + "/";

    /// <summary>
    /// The API root with both ends anchored: the Base URL plus <c>emby/</c>.
    ///
    /// <para>Composing a route is a concatenation onto this, never a resolution, so a route
    /// cannot escape it.</para>
    /// </summary>
    internal string ApiRootPath => BaseUrlPath + ApiSegment + "/";

    /// <summary>
    /// <c>scheme://host:port</c>, which is the part that must match exactly.
    ///
    /// <para>The port is written only when it is not the scheme's default, because
    /// <see cref="Uri"/> drops a default port from its own text and this string has to be the
    /// one the stored root and the credential are compared as. <c>https://host:443/media/</c>
    /// and <c>https://host/media/</c> are one server, and they now produce one string.</para>
    /// </summary>
    internal string Authority
    {
        get
        {
            var host = Uri.Scheme + "://" + Uri.IdnHost.ToLowerInvariant();

            return Uri.IsDefaultPort
                ? host
                : string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{host}:{Uri.Port}");
        }
    }

    /// <summary>
    /// The one canonical spelling of this server: <c>scheme://host:port/basePath/</c>.
    ///
    /// <para><b>Why this exists rather than <see cref="Uri.AbsoluteUri"/>.</b> The three things
    /// that have to agree - what is stored as the source's root, what a credential is filed
    /// under, and what <see cref="ToString"/> prints - were three compositions of the same fact,
    /// and <see cref="Uri"/> normalises some of it away: a default port is dropped, so
    /// <c>https://host:443/media/</c> became <c>https://host/media/</c> while the credential
    /// identity still said <c>:443</c>. Two spellings of one server then differ in exactly the
    /// field the credential compares, which is the shape of "sign in again" for no reason. This
    /// property is derived from the SAME two pieces the credential identity uses
    /// (<see cref="Authority"/> and <see cref="BaseUrlPath"/>), so they cannot disagree.</para>
    /// </summary>
    internal string CanonicalPath => Authority + BaseUrlPath;

    /// <summary>True when <paramref name="other"/> names the same scheme, host and port.</summary>
    internal bool IsSameOrigin(Uri other) =>
        other.Scheme == Uri.Scheme
        && string.Equals(other.IdnHost, Uri.IdnHost, StringComparison.OrdinalIgnoreCase)
        && other.Port == Uri.Port;

    /// <summary>
    /// The absolute URL of one API route under this server's API root.
    ///
    /// <para><paramref name="route"/> is relative: no leading slash and no scheme. Both are
    /// refused rather than repaired, because either one would replace the API root and send
    /// the request somewhere this source does not name.</para>
    ///
    /// <para>The result is checked with <see cref="Contains"/> before it is returned. The
    /// composition is a concatenation, so the check can only fail if <see cref="Uri"/>'s own
    /// normalisation rewrote something - and a caller that composed a route it cannot prove is
    /// inside the source should not send it at all.</para>
    /// </summary>
    internal Uri Route(string route)
    {
        ArgumentException.ThrowIfNullOrEmpty(route);

        if (route.StartsWith('/') || route.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("A route is relative to the server's API root.", nameof(route));

        // A dot segment is refused rather than folded. `./Users` happens to resolve back inside
        // the root, but the same sentence applies to it as to `../`: a route is a name under the
        // API root, and a value that has to be resolved first is a value this type cannot check
        // without trusting the resolver.
        foreach (var segment in route.Split('/'))
        {
            if (segment is "." or "..")
                throw new ArgumentException("A route is relative to the server's API root.", nameof(route));
        }

        var composed = new Uri(Uri, ApiRootPath + route);

        if (!Contains(composed))
            throw new ArgumentException("The route left the server's API root.", nameof(route));

        return composed;
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is a route under this server's API root.
    ///
    /// <para><b>Case matters in the path and not in the host.</b> A Base URL prefix check
    /// that folded case would accept <c>/Media/emby/…</c> for a proxy configured at
    /// <c>/media/emby/…</c>. The comparison is on the segment boundary, so <c>/media/emby/</c>
    /// does not claim <c>/mediaX/emby/</c>.</para>
    ///
    /// <para><b>The candidate's own path is compared, not its escaped spelling.</b>
    /// <see cref="Uri.AbsolutePath"/> re-quotes what the URI parser already accepted, so a
    /// prefix that a person typed literally (<c>/media/</c>) and the same prefix inside a
    /// composed route (<c>/media/…</c>) are the same string. Comparing escapes instead of
    /// paths was how a route under a Base URL with a reserved character could be judged
    /// outside its own server.</para>
    /// </summary>
    internal bool Contains(Uri? candidate)
    {
        if (candidate is null || !candidate.IsAbsoluteUri || !IsSameOrigin(candidate))
            return false;

        return CandidatePathIsUnderApiRoot(candidate.AbsolutePath);
    }

    /// <summary>True when an absolute path is the API root or sits under it.</summary>
    internal bool CandidatePathIsUnderApiRoot(string path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        var prefix = ApiRootPath;

        return path.Length >= prefix.Length
            && path.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// The canonical text of this server, which is what the source record stores.
    ///
    /// <para>Derived from <see cref="CanonicalPath"/> so a round trip through the file cannot
    /// change the spelling, and so the string a credential is filed under is the string printed
    /// here.</para>
    /// </summary>
    public override string ToString() => CanonicalPath;
}

/// <summary>
/// The rules for an Emby server address.
///
/// <para><b>Where the rules live, and why they are shared.</b> "Is this a usable server
/// address" is the same question for every reverse-proxied media server, and this app has
/// already answered it once - in <see cref="JellyfinServerUri"/>, with the refusals that
/// were measured to matter: <c>user:pass@</c>, a fragment, a query string, dot segments,
/// empty segments, and any scheme other than http/https. Reusing that answer is what keeps
/// two servers from disagreeing about whether <c>/jf/</c> and <c>/jf</c> are one address.
/// What is NOT shared is what the address MEANS: see <see cref="EmbyServer.ApiRootPath"/>
/// for the <c>/emby/</c> segment, and the folding rule below for the one shape Emby people
/// paste that Jellyfin people do not.</para>
///
/// <para><b>A pasted API address is folded, not refused.</b> Emby's own documentation gives
/// the API as <c>http[s]://hostname:port/emby/{apipath}</c>, so a person copying from it
/// arrives with <c>http://host:8096/emby</c> in the field. Refusing that would be correct
/// and useless: the address names the same server, and the fix is one trailing segment.
/// A path that ends in <c>emby</c> is therefore dropped, which also means the two spellings
/// normalise to ONE root and the duplicate check refuses a second source for the same
/// server.</para>
/// </summary>
internal static class EmbyServerUri
{
    /// <summary>Longest accepted address, the same cap the Jellyfin address uses.</summary>
    internal const int MaxLength = JellyfinServerUri.MaxLength;

    /// <summary>
    /// True when <paramref name="text"/> is an acceptable Emby server address, and the
    /// canonical form to store when it is.
    /// </summary>
    internal static bool TryNormalize(
        string? text,
        [NotNullWhen(true)] out EmbyServer? server,
        out RemoteRootParse reason)
    {
        server = null;

        if (!JellyfinServerUri.TryNormalize(text, out var baseServer, out reason))
            return false;

        // The path is rebuilt rather than edited: the SERVER's Uri has to be the folded one, or
        // the stored address would still carry the API segment the person pasted and two
        // spellings of one server would be two records.
        var basePath = StripApiSegment(baseServer!.Path);

        Uri uri;

        try
        {
            uri = new Uri(
                baseServer.Uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)
                + basePath,
                UriKind.Absolute);
        }
        catch (UriFormatException)
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        // The rebuilt URI must still say what the folded path says. This is the check that
        // catches a doubled separator or a lost segment: a server whose stored root was
        // "http://host//" would compose every route as "http://host//emby/…", which Uri's own
        // resolution may rewrite to a different host or path. Refused rather than repaired,
        // because the repair would be a guess about what the person meant.
        if (!uri.AbsolutePath.Equals(basePath, StringComparison.Ordinal))
        {
            reason = RemoteRootParse.AmbiguousPath;

            return false;
        }

        server = new EmbyServer(uri, basePath);
        reason = RemoteRootParse.Accepted;

        return true;
    }

    /// <summary>
    /// The Base URL path with a trailing <c>emby</c> segment removed.
    ///
    /// <para>Only a WHOLE trailing segment is folded: <c>/emby</c> goes, <c>/embyserver</c>
    /// stays, because that is a proxy prefix a person deliberately configured. The result
    /// always starts and ends with a slash, so composing onto it is a concatenation.</para>
    ///
    /// <para><paramref name="path"/> arrives from the shared normaliser, so it already starts
    /// with <c>/</c> and the only shapes it can have are <c>/</c>, <c>/a/</c> and
    /// <c>/a/b/</c>.</para>
    /// </summary>
    private static string StripApiSegment(string path)
    {
        var trimmed = path.EndsWith('/') ? path[..^1] : path;

        if (trimmed.Length == 0)
            return "/";

        var slash = trimmed.LastIndexOf('/');
        var last = trimmed[(slash + 1)..];

        if (!last.Equals(EmbyServer.ApiSegment, StringComparison.Ordinal))
            return trimmed + "/";

        var parent = slash <= 0 ? string.Empty : trimmed[..slash];

        return parent.Length == 0 ? "/" : parent + "/";
    }
}
