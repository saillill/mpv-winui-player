using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace mpv_winui.Platform.AppModel;

/// <summary>
/// The Plex token for one network source, in the Windows credential store under the current user.
///
/// <para><b>A third namespace, on purpose.</b> The target name is
/// <c>mpvw/plex/&lt;id&gt;</c>, beside <c>mpvw/webdav/&lt;id&gt;</c>,
/// <c>mpvw/jellyfin/&lt;id&gt;</c> and <c>mpvw/emby/&lt;id&gt;</c>. Four protocols, four
/// entries: a source switched from Emby to Plex must not read the Emby token as its own - and the
/// values are not even the same kind of secret, because an Emby token is presented to an Emby
/// server and a Plex token to a PMS. Keying all protocols under one prefix would have made "which
/// credential belongs to this record" depend on the record's protocol being read correctly at
/// every call site, which is exactly the assumption a protocol switch breaks.</para>
///
/// <para><b>What is stored, and what is not.</b> The token, the server identity
/// (<c>scheme://host:port/basePath/</c>) the token was configured against, the server's own
/// <c>machineIdentifier</c> the identity answer reported, and a random REVISION id minted with
/// that configuration. There is no user name, because a PMS token answers nothing about whose
/// account it is - inventing one would be a claim this app cannot support. And there is no
/// PASSWORD, because this round's entry point is "paste a token the account already authorised":
/// the PMS login flow that would exchange a password for one is documented as out of scope.</para>
///
/// <para><b>Why a revision and not a digest of the token.</b> The revision exists so a relay, a
/// snapshot or a save can tell "this is a different token configuration" without anything ever
/// writing a value derived from the secret. A digest of a live credential is credential-shaped:
/// stable, derived from the secret, and a second way to recognise a token that survives its
/// revocation. <see cref="PlexCredential.NewRevision"/> makes a random non-secret id instead, and
/// token equality is only ever compared between two values that are both in memory.</para>
///
/// <para><b>Why the server identity carries the Base URL path AND the machine identifier.</b> A
/// Plex token is bound to a deployment: the account authorised it FOR one server. Two deployments
/// on one host are two servers (a reverse proxy sub-path), and one deployment replaced behind one
/// hostname is a different server with the same address. The identity string covers the first;
/// the machine identifier covers the second. Offering a token across either is the crossover this
/// type exists to refuse.</para>
///
/// <para><b>Keyed by source id, not by host.</b> Two sources on one server - an owner's token and
/// a restricted friend's - keep two entries, and deleting a source deletes its own. Keying by
/// host would have made the second source's token overwrite the first's.</para>
///
/// <para><b>Nothing here is ever logged.</b> These methods return values and throw exceptions
/// that name the operation, never the secret: a <see cref="Win32Exception"/> carries a Win32 code,
/// and the callers do not interpolate the token into a message.</para>
/// </summary>
public static partial class PlexCredentials
{
    /// <summary>Target-name prefix; the source id is appended.</summary>
    private const string TargetPrefix = "mpvw/plex/";

    /// <summary>
    /// Separator between the stored halves.
    ///
    /// <para>A unit separator rather than a newline, for the reason the other three entries
    /// record: a token is opaque to this app and the server identity contains <c>:</c> and
    /// <c>/</c>, so the separator has to be a character none of them can contain.
    /// <c>\u001f</c> is a control character, which no token, identifier or authority may carry.
    /// </para>
    /// </summary>
    private const char Separator = '\u001f';

    /// <summary>How many fields one stored blob carries, in the order they are written.</summary>
    private const int FieldCount = 4;

    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private const int ErrorNoSuchLogonSession = 1312;

    /// <summary>Upper bound on any one field. Longer than any real value, short of abuse.</summary>
    public const int MaxFieldLength = 4096;

    /// <summary>One stored token configuration: the secret, where it applies, and which revision.</summary>
    public readonly record struct Session(
        string Token,
        string ServerPath,
        string MachineIdentifier,
        string Revision)
    {
        /// <summary>True when everything a request needs is present.</summary>
        public bool IsUsable =>
            !string.IsNullOrEmpty(Token)
            && !string.IsNullOrEmpty(ServerPath)
            && !string.IsNullOrEmpty(Revision);
    }

    /// <summary>
    /// The token configuration stored for one source, or null when there is none.
    ///
    /// <para>A blob that does not split into four parts is "no token" rather than a partial one: a
    /// token without a server identity cannot be checked against a server, and offering it would
    /// send a credential to whatever the record now names.</para>
    /// </summary>
    public static Session? Read(Guid sourceId)
    {
        if (sourceId == Guid.Empty)
            return null;

        if (CredRead(TargetFor(sourceId), Generic, 0, out var pointer) == 0)
        {
            var error = Marshal.GetLastPInvokeError();

            if (error is NotFound or ErrorNoSuchLogonSession)
                return null;

            throw new Win32Exception(error);
        }

        try
        {
            var native = Marshal.PtrToStructure<NativeCredential>(pointer);

            if (native.Blob == 0 || native.BlobBytes is 0 or > MaxFieldLength * FieldCount * sizeof(char))
                return null;

            if (native.BlobBytes % sizeof(char) != 0)
                return null;

            var blob = Marshal.PtrToStringUni(native.Blob, (int)native.BlobBytes / sizeof(char))
                ?? string.Empty;

            var parts = blob.Split(Separator);

            if (parts.Length != FieldCount)
                return null;

            var session = new Session(parts[0], parts[1], parts[2], parts[3]);

            return session.IsUsable ? session : null;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <summary>
    /// Stores one source's token configuration, or deletes it when <paramref name="session"/> is
    /// null or incomplete.
    ///
    /// <para>Deleting on null is what makes "clear this token" and "remove this source" a single
    /// call, and what makes it impossible to leave a token behind for a source that no longer
    /// names its server.</para>
    /// </summary>
    public static void Write(Guid sourceId, Session? session)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A session needs a source.", nameof(sourceId));

        if (session is not { IsUsable: true } usable)
        {
            Delete(sourceId);

            return;
        }

        if (usable.Token.Length > MaxFieldLength
            || usable.ServerPath.Length > MaxFieldLength
            || usable.MachineIdentifier.Length > MaxFieldLength
            || usable.Revision.Length > MaxFieldLength)
        {
            throw new ArgumentOutOfRangeException(nameof(session));
        }

        if (usable.Token.Contains(Separator)
            || usable.ServerPath.Contains(Separator)
            || usable.MachineIdentifier.Contains(Separator)
            || usable.Revision.Contains(Separator))
        {
            // A value carrying the separator would read back as a different session, and the most
            // likely source of one is a pasted document. Refused rather than stored, because the
            // failure would be silent until the next request.
            throw new ArgumentException("A session field may not contain the separator.", nameof(session));
        }

        var blob = string.Join(
            Separator,
            usable.Token,
            usable.ServerPath,
            usable.MachineIdentifier,
            usable.Revision);

        WriteBlob(TargetFor(sourceId), UserLabelFor(usable.ServerPath), blob);
    }

    /// <summary>Removes one source's token. Absent is success.</summary>
    public static void Delete(Guid sourceId)
    {
        if (sourceId == Guid.Empty)
            return;

        if (CredDelete(TargetFor(sourceId), Generic, 0) == 0)
        {
            var error = Marshal.GetLastPInvokeError();

            if (error is NotFound or ErrorNoSuchLogonSession)
                return;

            throw new Win32Exception(error);
        }
    }

    /// <summary>True when a usable token configuration is stored for <paramref name="sourceId"/>.</summary>
    public static bool Exists(Guid sourceId) => Read(sourceId) is { IsUsable: true };

    /// <summary>
    /// The target name for one source. Exposed for the tests that assert the naming rule and for
    /// nothing else.
    /// </summary>
    public static string TargetFor(Guid sourceId) => TargetPrefix + sourceId.ToString("D");

    /// <summary>
    /// The user name shown against the entry in the credential manager's own UI.
    ///
    /// <para><b>Not an account name.</b> A PMS token carries no user, so this is the SERVER
    /// identity - which is what a person looking at their credential list needs in order to tell
    /// two Plex entries apart. Nothing here is a secret, and nothing here is read back as one:
    /// <see cref="Session"/> has no user field at all.</para>
    /// </summary>
    private static string UserLabelFor(string serverPath) => serverPath;

    private static unsafe void WriteBlob(string targetName, string userName, string blob)
    {
        fixed (char* target = targetName, user = userName, secret = blob)
        {
            var credential = new NativeCredential
            {
                Type = Generic,
                TargetName = (nint)target,
                Blob = (nint)secret,
                BlobBytes = (uint)(blob.Length * sizeof(char)),
                Persist = PersistLocalMachine,
                UserName = (nint)user,
            };

            if (CredWrite(in credential, 0) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeCredential
    {
        internal uint Flags;
        internal uint Type;
        internal nint TargetName;
        internal nint Comment;
        internal uint LastWrittenLow;
        internal uint LastWrittenHigh;
        internal uint BlobBytes;
        internal nint Blob;
        internal uint Persist;
        internal uint AttributeCount;
        internal nint Attributes;
        internal nint TargetAlias;
        internal nint UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int CredRead(string target, uint type, uint flags, out nint credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    private static partial int CredWrite(in NativeCredential credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll")]
    private static partial void CredFree(nint credential);
}
