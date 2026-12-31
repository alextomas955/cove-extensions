using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WhisparrSync.Paths;

/// <summary>
/// A number is unique only within its volume. The pair stays when the folder is renamed or moved within the
/// volume.
/// </summary>
internal readonly record struct FolderIdentity(ulong Volume, ulong Number);

/// <summary>
/// What is known of a folder that a drive can be mounted at. Members answer rather than throw, and a folder
/// that cannot be read answers as one that is not there.
/// </summary>
// Interop, because System.IO reports no identity.
internal static partial class FolderPort
{
    // FILE_FLAG_BACKUP_SEMANTICS, without which Windows opens no folder.
    private const uint BackupSemantics = 0x02000000;

    // struct stat as the C library lays it out. The volume and the number come first on Linux, on every
    // architecture, and on macOS, where the volume is four bytes.
    private const int StatBufferBytes = 256;
    private const int NumberOffset = 8;

    /// <summary>
    /// Null where that could not be read. Two paths to one folder, through a symbolic link or a
    /// second mount, answer the same.
    /// </summary>
    public static FolderIdentity? Identify(string path)
    {
        try
        {
            return OperatingSystem.IsWindows() ? IdentifyOnWindows(path) : IdentifyOnUnix(path);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// The folder's number on its drive. Null where it could not be read, and where the drive gives no
    /// numbers.
    /// </summary>
    /// <remarks>
    /// Without the drive's own number, because Linux can give one drive another number each time it is
    /// mounted.
    /// </remarks>
    public static long? NumberOf(string path)
        => Identify(path) is { Number: not 0 and var number } ? unchecked((long)number) : null;

    /// <summary>
    /// What the folder a drive is mounted at is while the drive is not. Cove keeps the records of the
    /// videos in such a folder, until anything is put in it.
    /// </summary>
    public static bool IsMissingOrEmpty(string folder) => HasAnEntry(folder) is not true;

    /// <summary>False for a folder that is not there or that Cove may not read.</summary>
    public static bool CanBeListed(string folder) => HasAnEntry(folder) is not null;

    // Null where the folder could not be listed.
    private static bool? HasAnEntry(string folder)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return null;
        }
    }

    private static bool Unreadable(Exception ex)
        => ex is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or DllNotFoundException
            or EntryPointNotFoundException;

    private static FolderIdentity? IdentifyOnUnix(string path)
    {
        var buffer = new byte[StatBufferBytes];
        if (Stat(path, buffer) != 0)
        {
            return null;
        }

        var volume = OperatingSystem.IsMacOS() ? BitConverter.ToUInt32(buffer) : BitConverter.ToUInt64(buffer);
        return new FolderIdentity(volume, BitConverter.ToUInt64(buffer, NumberOffset));
    }

    // File.OpenHandle refuses a folder.
    private static FolderIdentity? IdentifyOnWindows(string path)
    {
        using var handle = CreateFile(
            path,
            access: 0,
            FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero,
            FileMode.Open,
            BackupSemantics,
            IntPtr.Zero);

        return !handle.IsInvalid && GetFileInformationByHandle(handle, out var information)
            ? new FolderIdentity(
                information.VolumeSerialNumber,
                ((ulong)information.FileIndexHigh << 32) | information.FileIndexLow)
            : null;
    }

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, [Out] byte[] buffer);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(
        string path,
        uint access,
        FileShare share,
        IntPtr securityAttributes,
        FileMode mode,
        uint flags,
        IntPtr template);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);

    // BY_HANDLE_FILE_INFORMATION. Each half of the three times is its own field, because one wider
    // field would be aligned differently and move everything after it.
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
