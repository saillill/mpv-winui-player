using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace mpv_winui.Platform.AppModel;

/// <summary>Stores the optional service key under the current Windows user on this computer.</summary>
public static partial class MusicServiceCredentials
{
    private const string LastFmTarget = "mpvw/music/lastfm";
    private const string AcoustIdAppTarget = "mpvw/music/acoustid-app";
    private const string AcoustIdUserTarget = "mpvw/music/acoustid-user";
    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private const int MaxKeyLength = 128;

    public static string? ReadLastFmKey() => ReadKey(LastFmTarget);
    public static string? ReadAcoustIdAppKey() => ReadKey(AcoustIdAppTarget);
    public static string? ReadAcoustIdUserKey() => ReadKey(AcoustIdUserTarget);

    internal static void SetLastFmKey(string? value) => SetKey(LastFmTarget, value);
    internal static void SetAcoustIdAppKey(string? value) => SetKey(AcoustIdAppTarget, value);
    internal static void SetAcoustIdUserKey(string? value) => SetKey(AcoustIdUserTarget, value);

    private static string? ReadKey(string target)
    {
        if (CredRead(target, Generic, 0, out var pointer) == 0)
        {
            int error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(pointer);
            if (credential.Blob == 0 || credential.BlobBytes is 0 or > MaxKeyLength * sizeof(char)
                || credential.BlobBytes % sizeof(char) != 0)
            {
                return null;
            }

            return Marshal.PtrToStringUni(credential.Blob, (int)credential.BlobBytes / sizeof(char));
        }
        finally
        {
            CredFree(pointer);
        }
    }

    private static unsafe void SetKey(string targetName, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            if (CredDelete(targetName, Generic, 0) == 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != NotFound) throw new Win32Exception(error);
            }
            return;
        }

        if (value.Length > MaxKeyLength) throw new ArgumentOutOfRangeException(nameof(value));
        fixed (char* target = targetName, username = "api-key", key = value)
        {
            var credential = new NativeCredential
            {
                Type = Generic,
                TargetName = (nint)target,
                Blob = (nint)key,
                BlobBytes = (uint)(value.Length * sizeof(char)),
                Persist = PersistLocalMachine,
                UserName = (nint)username,
            };
            if (CredWrite(in credential, 0) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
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
