using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace mpv_winui.Platform.AppModel;

/// <summary>
/// The Jellyfin session for one network source, in the Windows credential store under the
/// current user.
///
/// <para><b>What is stored, and what is not.</b> The user name, the session token, and the
/// authority (<c>scheme://host:port</c>) the token was minted for. The PASSWORD is never
/// written here: it exists for exactly one call - <c>AuthenticateByName</c> - and the
/// token that comes back stands for it afterwards. That is the task's "prefer a per-user
/// session token over the password, minimum necessary privilege", made mechanical: a
/// credential file copied from this profile cannot be used to sign in as the account, only
/// to act as an already-issued session, and revoking the session on the server ends it.
/// </para>
///
/// <para><b>Why the authority is stored with the token.</b> A token is only meaningful to
/// the server that issued it. Repointing a source at a different address is a normal edit,
/// and carrying the old token to the new host would be a credential offered to somewhere it
/// was never issued - 401 at best, and a silent cross-server session at worst. Storing the
/// authority makes <c>JellyfinCredential.AppliesTo</c> able to refuse it without a network
/// round trip.</para>
///
/// <para><b>Keyed by source id, not by host.</b> The target name is
/// <c>mpvw/jellyfin/&lt;id&gt;</c>. Two sources on one server - an administrator account
/// and a restricted one, the common shape - therefore keep two sessions, and deleting a
/// source deletes its own. Keying by host would have made the second source's token
/// overwrite the first's.</para>
///
/// <para><b>Nothing here is ever logged.</b> These methods return values and throw
/// exceptions that name the operation, never the secret: a
/// <see cref="Win32Exception"/> carries a Win32 code, and the callers do not interpolate
/// the token into a message.</para>
/// </summary>
public static partial class JellyfinCredentials
{
    /// <summary>Target-name prefix; the source id is appended.</summary>
    private const string TargetPrefix = "mpvw/jellyfin/";

    /// <summary>
    /// Separator between the three stored halves.
    ///
    /// <para>A unit separator rather than a newline, unlike the WebDAV entry. A Jellyfin
    /// token is opaque to this app and the authority contains <c>:</c> and <c>/</c>, so
    /// the separators have to be characters none of the three can contain. <c>\u001f</c>
    /// is a control character, which no user name, token or authority may carry.</para>
    /// </summary>
    private const char Separator = '\u001f';

    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private const int ErrorNoSuchLogonSession = 1312;

    /// <summary>Upper bound on any half. Longer than any real value, short of abuse.</summary>
    public const int MaxFieldLength = 512;

    /// <summary>One stored session: who, the token, and the server it belongs to.</summary>
    public readonly record struct Session(string User, string Token, string Authority)
    {
        /// <summary>True when all three are present.</summary>
        public bool IsUsable =>
            !string.IsNullOrEmpty(User) && !string.IsNullOrEmpty(Token) && !string.IsNullOrEmpty(Authority);
    }

    /// <summary>
    /// The session stored for one source, or null when there is none.
    ///
    /// <para>A blob that does not split into three parts is "no session" rather than a
    /// partial one: a token without an authority cannot be checked against a server, and
    /// offering it would send a credential to whatever the record now names.</para>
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

            if (native.Blob == 0 || native.BlobBytes is 0 or > MaxFieldLength * 3 * sizeof(char))
                return null;

            if (native.BlobBytes % sizeof(char) != 0)
                return null;

            var blob = Marshal.PtrToStringUni(native.Blob, (int)native.BlobBytes / sizeof(char))
                ?? string.Empty;

            var parts = blob.Split(Separator);

            if (parts.Length != 3)
                return null;

            var session = new Session(parts[0], parts[1], parts[2]);

            return session.IsUsable ? session : null;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <summary>
    /// Stores one source's session, or deletes it when <paramref name="session"/> is null
    /// or incomplete.
    ///
    /// <para>Deleting on null is what makes "sign out" and "remove this source" a single
    /// call, and what makes it impossible to leave a token behind for a source that no
    /// longer names its server.</para>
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

        if (usable.User.Length > MaxFieldLength
            || usable.Token.Length > MaxFieldLength
            || usable.Authority.Length > MaxFieldLength)
        {
            throw new ArgumentOutOfRangeException(nameof(session));
        }

        if (usable.User.Contains(Separator)
            || usable.Token.Contains(Separator)
            || usable.Authority.Contains(Separator))
        {
            // A value carrying the separator would read back as a different session, and
            // the most likely source of one is a pasted document. Refused rather than
            // stored, because the failure would be silent until the next request.
            throw new ArgumentException("A session field may not contain the separator.", nameof(session));
        }

        var blob = usable.User + Separator + usable.Token + Separator + usable.Authority;

        WriteBlob(TargetFor(sourceId), usable.User, blob);
    }

    /// <summary>Removes one source's session. Absent is success.</summary>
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

    /// <summary>True when a usable session is stored for <paramref name="sourceId"/>.</summary>
    public static bool Exists(Guid sourceId) => Read(sourceId) is { IsUsable: true };

    /// <summary>
    /// The target name for one source. Exposed for the tests that assert the naming rule
    /// and for nothing else.
    /// </summary>
    public static string TargetFor(Guid sourceId) => TargetPrefix + sourceId.ToString("D");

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
