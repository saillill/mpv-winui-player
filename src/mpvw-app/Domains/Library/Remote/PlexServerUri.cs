using System;
using System.Diagnostics.CodeAnalysis;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>A Plex Media Server address: the canonical URI plus the path everything sits under.</summary>
/// <remarks>
/// <para><b>Why this is not <see cref="JellyfinServer"/> or <see cref="EmbyServer"/>.</b> All
/// three take an <c>http(s)://host:port</c> address, and none of them puts the API in the same
/// place: Jellyfin serves its routes at the Base URL itself, Emby under <c>/emby/</c>, and PMS
/// at the address root - <c>/library/sections</c>, <c>/library/metadata/{ratingKey}</c>,
/// <c>/library/parts/{id}/{file}</c> are all measured from the server's own root, with no
/// product segment in front. So a route here is a path under the Base URL and nothing more,
/// and reusing Emby's API root would compose every request one segment too deep.</para>
///
/// <para><b>The address a person types is the SERVER address.</b> PMS listens on 32400 by
/// default, and <c>http://192.168.1.10:32400</c> is what its own settings page shows. A reverse
/// proxy under a sub-path keeps working because the sub-path is part of the address and is
/// carried here unchanged: <c>https://host/plex</c> puts <c>/library/sections</c> at
/// <c>https://host/plex/library/sections</c>.</para>
///
/// <para><b>What a Plex address must NOT carry, beyond every other protocol's rules.</b> PMS
/// accepts <c>X-Plex-Token</c> as a QUERY argument as well as a header, so a URL copied out of
/// a browser is very often <c>...?X-Plex-Token=...</c>. That address is already refused by the
/// shared rule (a server address has no query), and it is refused here for the sharper reason:
/// a live token pasted into the root would be written to the JSON file, the log, the queue and
/// the window title. The token belongs in the credential store and in one request header.</para>
/// </remarks>
internal sealed record PlexServer(Uri Uri, string Path)
{
    /// <summary>
    /// The Base URL sub-path with both ends anchored, or "/" when the server is at the root.
    ///
    /// <para>Composing a route is a concatenation onto this, never a resolution, so a route
    /// cannot escape the server's root.</para>
    /// </summary>
    internal string BaseUrlPath => Path.EndsWith('/') ? Path : Path + "/";

    /// <summary>
    /// <c>scheme://host:port</c>, which is the part that must match exactly.
    ///
    /// <para>The port is written only when it is not the scheme's default, because
    /// <see cref="Uri"/> drops a default port from its own text and this string has to be the
    /// one the stored root and the credential are compared as. <c>https://host:443/plex/</c>
    /// and <c>https://host/plex/</c> are one server, and they produce one string.</para>
    ///
    /// <para><b>An IPv6 literal keeps its brackets.</b> <see cref="Uri.IdnHost"/> answers
    /// <c>::1</c> for <c>http://[::1]:32400/</c> - <see cref="Uri.Host"/> answers
    /// <c>[::1]</c> for the same value - so a host built from the IDN form and concatenated
    /// with <c>:</c> and a port produced <c>http://::1:32400</c>, which is not an authority at
    /// all: it parses as the host <c>::1:32400</c> and it is what would have been written to the
    /// configuration file, filed as the credential's identity and printed in the window. The
    /// brackets are therefore put back explicitly, because the IDN form is still the right
    /// source for a NAME (<c>b&#252;cher.example</c> must keep its punycode spelling so two
    /// spellings of one host do not become two servers).</para>
    /// </summary>
    internal string Authority
    {
        get
        {
            // IdnHost, not Host: the IDN form is the only one that folds a unicode name to one
            // spelling, and a lower-cased IPv6 address is the same address.
            var idnHost = Uri.IdnHost.ToLowerInvariant();

            // IdnHost strips the brackets an IPv6 literal needs; Host keeps them but does not
            // fold IDN. Neither alone is the authority, so the bracket is decided by host type.
            var host = Uri.HostNameType == UriHostNameType.IPv6
                ? "[" + idnHost + "]"
                : idnHost;

            return Uri.IsDefaultPort
                ? Uri.Scheme + "://" + host
                : string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{Uri.Scheme}://{host}:{Uri.Port}");
        }
    }

    /// <summary>
    /// The one canonical spelling of this server: <c>scheme://host:port/basePath/</c>.
    ///
    /// <para>Derived from the same two pieces the credential identity uses
    /// (<see cref="Authority"/> and <see cref="BaseUrlPath"/>), so what is stored as the
    /// source's root, what a credential is filed under, and what <see cref="ToString"/> prints
    /// cannot disagree.</para>
    /// </summary>
    internal string CanonicalPath => Authority + BaseUrlPath;

    /// <summary>True when <paramref name="other"/> names the same scheme, host and port.</summary>
    internal bool IsSameOrigin(Uri other) =>
        other.Scheme == Uri.Scheme
        && string.Equals(other.IdnHost, Uri.IdnHost, StringComparison.OrdinalIgnoreCase)
        && other.Port == Uri.Port;

    /// <summary>
    /// The absolute URL of one route under this server's Base URL.
    ///
    /// <para><paramref name="route"/> is relative: no leading slash and no scheme. Both are
    /// refused rather than repaired, because either one would replace the Base URL and send the
    /// request somewhere this source does not name.</para>
    ///
    /// <para>The result is checked with <see cref="Contains"/> before it is returned, so a
    /// composition that <see cref="Uri"/>'s own normalisation rewrote is refused rather than
    /// sent.</para>
    /// </summary>
    internal Uri Route(string route)
    {
        ArgumentException.ThrowIfNullOrEmpty(route);

        if (route.StartsWith('/') || route.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("A route is relative to the server root.", nameof(route));

        // A dot segment is refused rather than folded. `./library` happens to resolve back
        // inside the root, but the same sentence applies to it as to `../`: a route is a name
        // under the server's Base URL, and a value that has to be resolved first is a value
        // this type cannot check without trusting the resolver.
        foreach (var segment in route.Split('/'))
        {
            if (segment is "." or "..")
                throw new ArgumentException("A route is relative to the server root.", nameof(route));
        }

        var composed = new Uri(Uri, BaseUrlPath + route);

        if (!Contains(composed))
            throw new ArgumentException("The route left the server's root.", nameof(route));

        return composed;
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is a route under this server's Base URL.
    ///
    /// <para><b>Case matters in the path and not in the host.</b> A Base URL prefix check that
    /// folded case would accept <c>/Plex/library/…</c> for a proxy configured at
    /// <c>/plex/library/…</c>. The comparison is on the segment boundary, so a Base URL of
    /// <c>/plex/</c> does not claim <c>/plexextra/</c>.</para>
    ///
    /// <para><b>The candidate's own path is compared, not its escaped spelling.</b>
    /// <see cref="Uri.AbsolutePath"/> re-quotes what the URI parser already accepted, so a
    /// prefix typed literally and the same prefix inside a composed route are the same string.
    /// </para>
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

    /// <summary>
    /// The canonical text of this server, which is what the source record stores.
    /// </summary>
    public override string ToString() => CanonicalPath;
}

/// <summary>
/// The rules for a Plex Media Server address.
///
/// <para><b>Where the rules live, and why they are shared.</b> "Is this a usable server
/// address" is the same question for every reverse-proxied media server, and this app has
/// answered it twice - in <see cref="JellyfinServerUri"/> and again in
/// <see cref="EmbyServerUri"/>, which delegates to the first. Reusing that answer is what keeps
/// three protocols from disagreeing about whether <c>/plex/</c> and <c>/plex</c> are one
/// address, and it is what already refuses the shapes that were measured to matter:
/// <c>user:pass@</c>, a fragment, a query string, dot segments, empty segments, and any scheme
/// other than <c>http</c>/<c>https</c>.</para>
///
/// <para><b>What is Plex's own.</b> Deciding the API root. Jellyfin's normaliser states the
/// Base URL and Emby's folds a trailing <c>emby</c>; PMS has no product segment to fold and no
/// segment to add, so the Base URL is the API root - but the TYPE is still Plex's own, because
/// a route composed through the wrong one lands under a prefix that does not exist and answers
/// 404, which is the one status a browser cannot tell from "the library is empty".</para>
///
/// <para><b>Not folded: a pasted <c>/library/...</c> path.</b> Emby folds a trailing
/// <c>emby</c> because its own documentation hands people that string, so it names the same
/// server. PMS's documentation hands people <c>?X-Plex-Token=…</c> URLs instead, and a
/// <c>/library/metadata/…</c> tail is an ITEM, not a server address - folding it would guess at
/// which prefix the person meant, so it is refused as an ambiguous path like any other
/// unprefixable extra segment.</para>
/// </summary>
internal static class PlexServerUri
{
    /// <summary>Longest accepted address, the same cap the other two servers use.</summary>
    internal const int MaxLength = JellyfinServerUri.MaxLength;

    /// <summary>PMS's default port, used only to build a placeholder and to label it in the UI.</summary>
    internal const int DefaultPort = 32400;

    /// <summary>
    /// True when <paramref name="text"/> is an acceptable PMS address, and the canonical form
    /// to store when it is.
    /// </summary>
    internal static bool TryNormalize(
        string? text,
        [NotNullWhen(true)] out PlexServer? server,
        out RemoteRootParse reason)
    {
        server = null;

        if (!JellyfinServerUri.TryNormalize(text, out var baseServer, out reason))
            return false;

        // The shared normaliser already produced a parsed Base URL with both ends anchored and
        // a trailing slash made explicit. Nothing is folded off it and nothing is added: PMS's
        // API sits at the server's own root, so the Base URL IS the API root. The value is
        // copied rather than shared so the type says which product's routes a caller may
        // compose - see the class notes.
        server = new PlexServer(baseServer!.Uri, baseServer.Path);
        reason = RemoteRootParse.Accepted;

        return true;
    }
}
