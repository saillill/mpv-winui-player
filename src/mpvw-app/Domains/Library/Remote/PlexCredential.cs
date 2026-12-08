using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One Plex token as the client needs it: the token itself, the server it may be presented to,
/// the server's own identity, and the revision of this token configuration.
///
/// <para><b>No password, and no exchange.</b> This round ships the product entry the user asked
/// for - "a PMS address plus a token the account has already authorised" - so the value a person
/// types is a token and nothing else. The password exchange Jellyfin and Emby have does not
/// exist here, which is why this type has no <c>User</c>: with a PMS token the server answers
/// nothing about whose account it is, and inventing an account name from the token would be a
/// claim this app cannot support. PMS's own JWT/PIN login, which would answer it, is documented
/// in the design notes as OUT OF SCOPE for this round and is not implemented.</para>
///
/// <para><b>The identity is the whole server, including its Base URL path, plus the server's
/// own id, plus a revision.</b> Four separate crossovers are refused by
/// <see cref="AppliesTo"/> and <see cref="MatchesServer"/>:</para>
/// <list type="bullet">
/// <item>editing the source to another ADDRESS - the token is not offered to the new host,
/// because a PMS token is only meaningful to a server that trusts the account behind it;</item>
/// <item>editing the source to another BASE PATH on the same host - a different PMS behind a
/// reverse proxy is a different deployment, and its routes are namespaced by that path;</item>
/// <item>a DIFFERENT SERVER answering on the same address - a container rebuilt behind one
/// hostname has a different <c>machineIdentifier</c> and knows nothing about the old token.
/// The recorded id is what tells those apart without a request;</item>
/// <item>a REPLACED TOKEN - <see cref="Revision"/> is a fresh random identifier minted with
/// every token configuration, so a relay or a snapshot taken under the previous token can tell
/// it is looking at a different one without this app ever computing a digest of the
/// secret.</item>
/// </list>
///
/// <para><b>Why a revision and not a hash of the token.</b> A digest of a live credential is a
/// credential-shaped value: it is stable, it is derived from the secret, and writing it to disk
/// would create a second way to recognise the token that survives revocation. The revision is
/// random, contains nothing of the token, and its only job is "are these the same
/// configuration". Token equality is still checked where both halves are in memory
/// (<see cref="PlexRelayAuthority"/>); it is never persisted.</para>
///
/// <para><b>This value never reaches a log, a file or a URL.</b> It is built from the credential
/// store when a request is about to be made, becomes one header on one message, and is retained
/// only for the length of one playback session inside the relay closure. This record's generated
/// <c>ToString</c> is never called on a live value.</para>
/// </summary>
internal readonly record struct PlexCredential(
    string Token,
    string ServerPath,
    string MachineIdentifier,
    string Revision)
{
    /// <summary>
    /// Longest accepted field. A PMS token is a 20-character random string from older servers
    /// and a JWT from the newer login flow, which is far longer; this is generous for a field a
    /// hand-written entry might carry and short enough that a pasted document is refused rather
    /// than stored.
    /// </summary>
    internal const int MaxFieldLength = 4096;

    /// <summary>Longest accepted machine identifier. PMS writes a 32-hex value; a GUID fits too.</summary>
    internal const int MaxMachineIdLength = 64;

    /// <summary>True when everything a request needs is present, which is what "configured" means.</summary>
    internal bool IsUsable =>
        !string.IsNullOrEmpty(Token)
        && !string.IsNullOrEmpty(ServerPath)
        && !string.IsNullOrEmpty(Revision);

    /// <summary>True when every stored field fits the limit.</summary>
    internal bool IsWithinLimits =>
        Token.Length <= MaxFieldLength
        && ServerPath.Length <= MaxFieldLength
        && MachineIdentifier.Length <= MaxMachineIdLength
        && Revision.Length <= MaxMachineIdLength;

    /// <summary>
    /// A fresh, non-secret revision identifier for one token configuration.
    ///
    /// <para>Generated when a token is stored and never derived from it: see the class notes for
    /// why a digest would be the wrong shape. 32 hex characters, the same spelling as the
    /// machine identifier it sits beside, so a stored blob has one shape of id in it.</para>
    /// </summary>
    internal static string NewRevision() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// The server identity this token was configured for: scheme, host, port and Base URL path.
    ///
    /// <para>Derived from the server VALUE rather than hand-assembled at the call site, so the
    /// string compared here is the string stored, character for character. It is
    /// <see cref="PlexServer.CanonicalPath"/> - the same composition the stored root uses - which
    /// is what keeps a default port from making two spellings of one server compare unequal.
    /// </para>
    /// </summary>
    internal static string IdentityOf(PlexServer? server) =>
        server is null ? string.Empty : server.CanonicalPath;

    /// <summary>
    /// True when this token may be presented to the server at <paramref name="server"/>.
    ///
    /// <para><b>Compared ordinally, after the host is folded.</b> The authority is already
    /// lower-cased by <see cref="PlexServer.Authority"/>, because DNS is case-insensitive, so
    /// the only case left in the string belongs to the PATH - and an HTTP path is
    /// case-sensitive. <see cref="StringComparison.OrdinalIgnoreCase"/> here would mix
    /// <c>https://host/Plex/</c> with <c>https://host/plex/</c>, which are two deployments
    /// behind a case-sensitive proxy, and would offer one's token to the other.</para>
    /// </summary>
    internal bool AppliesTo(PlexServer? server) =>
        server is not null
        && !string.IsNullOrEmpty(ServerPath)
        && string.Equals(ServerPath, IdentityOf(server), StringComparison.Ordinal);

    /// <summary>
    /// True when the server that answered this token's configuration is still the one the record
    /// names.
    ///
    /// <para><b>Why an address match is not enough.</b> A container rebuilt behind one hostname
    /// answers on the same address with a different <c>machineIdentifier</c> and knows nothing
    /// about the previous token population. The record keeps the identifier the identity answer
    /// reported (see <see cref="RemoteMediaSource.PlexMachineIdentifier"/>), so the two can be
    /// compared without a request.</para>
    ///
    /// <para>The check passes when the record has not recorded an identifier: an older record, a
    /// hand-written one and a server that declined to report one must not be turned into "enter
    /// a token again" by a field that is only informational.</para>
    /// </summary>
    internal bool MatchesServer(string? recordedMachineIdentifier) =>
        string.IsNullOrEmpty(recordedMachineIdentifier)
        || (MachineIdentifier.Length > 0
            && string.Equals(MachineIdentifier, recordedMachineIdentifier, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True when this configuration is the one a record currently stands for.
    ///
    /// <para><b>The machine identifier alone cannot answer that, and the case that proves it is
    /// ordinary.</b> Two accounts can each hold a token for one PMS: one machine, one address,
    /// one <c>machineIdentifier</c>, two different sets of libraries. Saving the second account's
    /// token therefore leaves every field this type used to compare unchanged, and everything
    /// keyed on "same server" - the record's binding, the listing cache, the relay grant - kept
    /// treating the OLD account's answer as current. <see cref="Revision"/> is what tells those
    /// apart, which is why it is recorded on the source and compared here.</para>
    ///
    /// <para><b>A record with no revision is not "unchanged".</b> It is a record this build has
    /// not verified, and the caller turns that into "check the token again" rather than into a
    /// silent yes. There is no earlier Plex deployment to migrate, so the cost of that sentence
    /// is one check per record, once.</para>
    ///
    /// <para><b>Stricter than <see cref="MatchesServer"/> on the identifier, on purpose.</b> That
    /// method tolerates an absent identifier because moving a token is not what it decides; this
    /// one is the whole binding, and half a binding is not one. A record with a revision but no
    /// identifier cannot say which server it belongs to, so it is answered with "verify" rather
    /// than with a permission.</para>
    /// </summary>
    internal bool MatchesRecord(string? recordedMachineIdentifier, string? recordedRevision) =>
        !string.IsNullOrEmpty(recordedMachineIdentifier)
        && MatchesServer(recordedMachineIdentifier)
        && IsRevision(recordedRevision)
        && string.Equals(Revision, recordedRevision, StringComparison.Ordinal);

    /// <summary>
    /// True when the text is usable as a stored revision identifier.
    ///
    /// <para><see cref="NewRevision"/> writes 32 hex characters, and the value is compared
    /// ordinally against the record - so the shape rule is what keeps a hand-edited value from
    /// parking a separator, a control character or a pasted document in a field the store and
    /// the log both print.</para>
    /// </summary>
    internal static bool IsRevision(string? value)
    {
        if (value is not { Length: > 0 } candidate || candidate.Length > MaxMachineIdLength)
            return false;

        foreach (var ch in candidate)
        {
            var ok = ch is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

            if (!ok)
                return false;
        }

        return true;
    }

    /// <summary>
    /// The revision a just-checked token configuration gets: the stored one when this is the SAME
    /// secret for the SAME server, and a fresh one otherwise.
    ///
    /// <para><b>Why an unchanged token keeps its revision, and why that is not an optimisation.</b>
    /// The revision is what a running playback relay's grant is compared against and what
    /// invalidates a listing cache. The editor's Check is also the row's Test, so pressing it on a
    /// token that has not changed must not look like a replacement: minting per press would cut a
    /// playback short and throw away a listing for a check that changed nothing the person can
    /// see.</para>
    ///
    /// <para><b>Why a different token on one server gets a fresh one.</b> That is the case the
    /// revision exists for - two accounts on one <c>machineIdentifier</c> - so the token comparison
    /// is the only place the change is visible. It is ordinal, on two values that are both in
    /// memory; nothing derived from the secret is computed or stored.</para>
    /// </summary>
    internal static string RevisionForCheckedToken(
        PlexCredential? stored,
        string? token,
        PlexServer? server,
        string? machineIdentifier)
    {
        if (stored is not { IsUsable: true } previous
            || string.IsNullOrEmpty(token)
            || !IsRevision(previous.Revision))
        {
            return NewRevision();
        }

        var unchanged = string.Equals(previous.Token, token, StringComparison.Ordinal)
            && previous.AppliesTo(server)
            && !string.IsNullOrEmpty(machineIdentifier)
            && string.Equals(previous.MachineIdentifier, machineIdentifier, StringComparison.OrdinalIgnoreCase);

        return unchanged ? previous.Revision : NewRevision();
    }

    /// <summary>
    /// True when the text is usable as a Plex server identifier.
    ///
    /// <para><b>A shape rule, not a format rule.</b> PMS documents <c>machineIdentifier</c> as an
    /// opaque string, and its own sample happens to be 32 hex characters - but a tighter rule
    /// than "printable, bounded, no separator" would drop the identifier of a server this app has
    /// never met, which is the one thing the field exists to record. What IS refused is what
    /// could break the STORE: a value over the cap, a control character, or a separator shape
    /// that would make the value ambiguous wherever it is printed.</para>
    /// </summary>
    internal static bool IsMachineIdentifier(string? value)
    {
        if (value is not { Length: > 0 } candidate || candidate.Length > MaxMachineIdLength)
            return false;

        foreach (var ch in candidate)
        {
            if (char.IsControl(ch) || ch is ' ' or '/' or '\\')
                return false;
        }

        return true;
    }
}
