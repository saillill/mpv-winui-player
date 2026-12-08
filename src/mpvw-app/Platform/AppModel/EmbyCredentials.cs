using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace mpv_winui.Platform.AppModel;

/// <summary>
/// The Emby session for one network source, in the Windows credential store under the current
/// user.
///
/// <para><b>A separate namespace from Jellyfin's, on purpose.</b> The target name is
/// <c>mpvw/emby/&lt;id&gt;</c>, and the Jellyfin one is <c>mpvw/jellyfin/&lt;id&gt;</c>. Two
/// protocols, two entries: a source switched from Jellyfin to Emby must not read the Jellyfin
/// token as its own - and the tokens are not even the same kind of value, because a Jellyfin
/// token is presented to a Jellyfin server and an Emby token to an Emby one. Keying both
/// protocols under one prefix would have made "which credential belongs to this record"
/// depend on the record's protocol being read correctly at every call site, which is exactly
/// the assumption a protocol switch breaks.</para>
///
/// <para><b>What is stored, and what is not.</b> The user name, the user id, the access token,
/// the server's own id, and the server identity (<c>scheme://host:port/basePath/</c>) the token
/// was minted for. The PASSWORD is never written here: it exists for exactly one call -
/// <c>AuthenticateByName</c> - and the token that comes back stands for it afterwards. A
/// credential file copied from this profile therefore cannot sign in as the account, only act
/// as an already-issued session, and revoking the session on the server ends it.</para>
///
/// <para><b>Why the server identity carries the Base URL path.</b> Emby's API is namespaced by
/// <c>/emby/</c> under that path, so two deployments on one host are two servers with two
/// separate token populations. Carrying only <c>scheme://host:port</c> - which is what the
/// Jellyfin entry does - would offer a token minted at <c>https://host/media/emby/</c> to
/// <c>https://host/other/emby/</c> after a repoint, and the honest answer there is "sign in
/// again".</para>
///
/// <para><b>Keyed by source id, not by host.</b> Two sources on one server - an administrator
/// account and a restricted one, the common shape - keep two sessions, and deleting a source
/// deletes its own. Keying by host would have made the second source's token overwrite the
/// first's.</para>
///
/// <para><b>Nothing here is ever logged.</b> These methods return values and throw exceptions
/// that name the operation, never the secret: a <see cref="Win32Exception"/> carries a Win32
/// code, and the callers do not interpolate the token into a message.</para>
/// </summary>
public static partial class EmbyCredentials
{
    /// <summary>Target-name prefix; the source id is appended.</summary>
    private const string TargetPrefix = "mpvw/emby/";

    /// <summary>
    /// Separator between the stored halves.
    ///
    /// <para>A unit separator rather than a newline, for the reason the Jellyfin entry
    /// records: an access token is opaque to this app and the server identity contains
    /// <c>:</c> and <c>/</c>, so the separators have to be characters none of them can
    /// contain. <c>\u001f</c> is a control character, which no user name, id, token or
    /// authority may carry.</para>
    /// </summary>
    private const char Separator = '\u001f';

    /// <summary>How many fields one stored blob carries, in the order they are written.</summary>
    private const int FieldCount = 5;

    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private const int ErrorNoSuchLogonSession = 1312;

    /// <summary>Upper bound on any one field. Longer than any real value, short of abuse.</summary>
    public const int MaxFieldLength = 512;

    /// <summary>One stored session: who, where, and the token that stands for them.</summary>
    public readonly record struct Session(
        string User,
        string UserId,
        string Token,
        string ServerId,
        string ServerPath)
    {
        /// <summary>True when everything a request needs is present.</summary>
        public bool IsUsable =>
            !string.IsNullOrEmpty(User)
            && !string.IsNullOrEmpty(UserId)
            && !string.IsNullOrEmpty(Token)
            && !string.IsNullOrEmpty(ServerPath);
    }

    /// <summary>
    /// The session stored for one source, or null when there is none.
    ///
    /// <para>A blob that does not split into five parts is "no session" rather than a partial
    /// one: a token without a server identity cannot be checked against a server, and offering
    /// it would send a credential to whatever the record now names.</para>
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

            var session = new Session(parts[0], parts[1], parts[2], parts[3], parts[4]);

            return session.IsUsable ? session : null;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <summary>
    /// Stores one source's session, or deletes it when <paramref name="session"/> is null or
    /// incomplete.
    ///
    /// <para>Deleting on null is what makes "sign out" and "remove this source" a single call,
    /// and what makes it impossible to leave a token behind for a source that no longer names
    /// its server.</para>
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
            || usable.UserId.Length > MaxFieldLength
            || usable.Token.Length > MaxFieldLength
            || usable.ServerId.Length > MaxFieldLength
            || usable.ServerPath.Length > MaxFieldLength)
        {
            throw new ArgumentOutOfRangeException(nameof(session));
        }

        if (usable.User.Contains(Separator)
            || usable.UserId.Contains(Separator)
            || usable.Token.Contains(Separator)
            || usable.ServerId.Contains(Separator)
            || usable.ServerPath.Contains(Separator))
        {
            // A value carrying the separator would read back as a different session, and the
            // most likely source of one is a pasted document. Refused rather than stored,
            // because the failure would be silent until the next request.
            throw new ArgumentException("A session field may not contain the separator.", nameof(session));
        }

        var blob = string.Join(
            Separator,
            usable.User,
            usable.UserId,
            usable.Token,
            usable.ServerId,
            usable.ServerPath);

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
    /// The target name for one source. Exposed for the tests that assert the naming rule and
    /// for nothing else.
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
