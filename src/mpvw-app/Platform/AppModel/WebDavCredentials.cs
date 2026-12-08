using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace mpv_winui.Platform.AppModel;

/// <summary>
/// The WebDAV credentials, one entry per network source, in the Windows credential
/// store under the current user.
///
/// <para><b>Why the credential store and not the JSON file.</b> The source file is
/// readable text that ends up in backups, in a support bundle and in a diff. A
/// password in it would be readable by anything that can read the user's profile.
/// Windows already keeps per-user secrets behind DPAPI; this is the same facility
/// the app's music-service keys already use
/// (<see cref="MusicServiceCredentials"/>), so there is one mechanism to explain
/// rather than two.</para>
///
/// <para><b>Keyed by source id, not by host.</b> The target name is
/// <c>mpvw/webdav/&lt;id&gt;</c>. Two sources on the same host - the common shape
/// when one server serves two collections under two accounts - therefore keep two
/// credentials, and deleting a source deletes its own. Keying by host would have made
/// the second source's password overwrite the first's, and would have left a
/// credential behind for a host no source mentions.</para>
///
/// <para><b>The user name is stored here too, deliberately.</b> The task allows the
/// user name to live in the credential layer, and keeping the two halves in one entry
/// is what makes "which account is this source using" answerable without reading the
/// source file. <see cref="Credential.User"/> is the field the Windows UI shows for
/// the entry.</para>
///
/// <para><b>Nothing here is ever logged.</b> These methods return values and throw
/// exceptions that name the operation, never the secret: a
/// <see cref="Win32Exception"/> carries a Win32 code, and the callers do not
/// interpolate the password into a message.</para>
/// </summary>
public static partial class WebDavCredentials
{
    /// <summary>Target-name prefix; the source id is appended.</summary>
    private const string TargetPrefix = "mpvw/webdav/";

    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private const int ErrorNoSuchLogonSession = 1312;

    /// <summary>Upper bound on either half. Longer than any real value, short of abuse.</summary>
    public const int MaxFieldLength = 512;

    /// <summary>One stored credential: the account and its secret.</summary>
    public readonly record struct Credential(string User, string Password)
    {
        /// <summary>True when both halves are present.</summary>
        public bool IsUsable => !string.IsNullOrEmpty(User) && !string.IsNullOrEmpty(Password);
    }

    /// <summary>
    /// The credential stored for one source, or null when it has none.
    ///
    /// <para><b>Both halves are in the same entry, separated by a newline.</b> That is
    /// what makes a read one call and keeps the two from being edited apart. A stored
    /// blob without the separator is treated as a password with no user rather than
    /// as a corrupt entry, so a value written by hand through the Windows UI still
    /// does something predictable.</para>
    /// </summary>
    public static Credential? Read(Guid sourceId)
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

            if (native.Blob == 0 || native.BlobBytes is 0 or > MaxFieldLength * 2 * sizeof(char) / 2)
                return null;

            if (native.BlobBytes % sizeof(char) != 0)
                return null;

            var blob = Marshal.PtrToStringUni(native.Blob, (int)native.BlobBytes / sizeof(char))
                ?? string.Empty;

            var separator = blob.IndexOf('\n');

            if (separator < 0)
                return new Credential(string.Empty, blob);

            var user = blob[..separator];
            var password = blob[(separator + 1)..];

            return new Credential(user, password);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    /// <summary>
    /// Stores one source's credential, or deletes it when <paramref name="credential"/>
    /// is null or unusable.
    ///
    /// <para>Deleting on null is what makes "switch this source to anonymous" a single
    /// call and what makes removing a source able to take its secret with it: a
    /// caller cannot forget a second method, and there is no state where a source has
    /// no credential but the store still holds one under its id.</para>
    /// </summary>
    public static void Write(Guid sourceId, Credential? credential)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException("A credential needs a source.", nameof(sourceId));

        if (credential is not { IsUsable: true } usable)
        {
            Delete(sourceId);

            return;
        }

        if (usable.User.Length > MaxFieldLength || usable.Password.Length > MaxFieldLength)
            throw new ArgumentOutOfRangeException(nameof(credential));

        var blob = usable.User + "\n" + usable.Password;

        WriteBlob(TargetFor(sourceId), usable.User, blob);
    }

    /// <summary>Removes one source's credential. Absent is success.</summary>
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

    /// <summary>True when a credential is stored for <paramref name="sourceId"/>.</summary>
    public static bool Exists(Guid sourceId) => Read(sourceId) is { IsUsable: true };

    /// <summary>
    /// The target name for one source. Exposed for the tests that assert the naming
    /// rule and for nothing else.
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
