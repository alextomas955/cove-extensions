using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// The only class that changes the file system. It hard-links and never copies, because a copy uses
/// disk space again and the two files then differ.
/// </summary>
/// <remarks>
/// A removal takes the tree root beside the path and is refused outside it. The call site checks
/// that too, because a removal cannot be undone.
/// <para>
/// Members answer rather than throw, and a path that cannot be read answers as one with nothing at
/// it. An act the file system refuses is logged with its cause.
/// </para>
/// </remarks>
// Interop, because System.IO makes no hard link and reports no file identity. A symbolic link is no
// substitute: it points at a name, so it breaks when the user renames the file.
internal static partial class TreeLinkPort
{
    // Keeps Cove's scan out of everything below the tree.
    private const string IgnoreEverything = "*\n";

    private const string HardLink = "a hard link";
    private const string NewFolder = "a new folder";
    private const string IgnoreFile = "the ignore file";
    private const string Removal = "the removal of a link";

    // errno values, which are the same numbers on every platform this runs on.
    private const int Eexist = 17;
    private const int Enoent = 2;
    private const int Exdev = 18;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorNotSameDevice = 17;
    private const int ErrorAlreadyExists = 183;

    // FILE_FLAG_BACKUP_SEMANTICS, without which Windows opens no folder.
    private const uint BackupSemantics = 0x02000000;

    // struct stat as the C library on Linux lays it out. The volume and the file number come first
    // on every architecture. The number of names and the file mode change places between
    // architectures, and the name count is four bytes where it follows the mode. A wrong name count
    // would let a removal take a file's last name.
    private const int StatBufferBytes = 256;
    private const int VolumeOffset = 0;
    private const int NumberOffset = 8;
    private const int NameCountOffset = 16;
    private const int NarrowNameCountOffset = 20;
    private const int ChangedSecondsOffset = 88;
    private const int ChangedNanosecondsOffset = 96;

    // struct stat as macOS lays it out. The volume is four bytes there and the name count two.
    private const int MacNameCountOffset = 6;
    private const int MacChangedSecondsOffset = 48;
    private const int MacChangedNanosecondsOffset = 56;

    /// <summary>
    /// Null where nothing could be read. One call, because the identity and the number of names
    /// have to describe one moment.
    /// </summary>
    public static ProbedLink? Identify(string path)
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
    /// Null where that could not be read. Two paths to one folder, through a symbolic link or a
    /// second mount, answer the same.
    /// </summary>
    public static FileIdentity? IdentifyFolder(string path)
    {
        try
        {
            return (OperatingSystem.IsWindows() ? IdentifyFolderOnWindows(path) : IdentifyOnUnix(path))?.Identity;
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
    public static long? FolderNumber(string path)
        => IdentifyFolder(path) is { Number: not 0 and var number } ? unchecked((long)number) : null;

    /// <summary>Never overwrites. The folder above the new name has to be there already.</summary>
    public static LinkOutcome Link(string existingPath, string newPath, FileRefusalLog refusals)
    {
        try
        {
            // Neither platform's call follows a symbolic link, so the new name would be for the
            // symbolic link and not for the file.
            var file = Behind(existingPath);

            return OperatingSystem.IsWindows()
                ? LinkOnWindows(file, newPath, refusals)
                : LinkOnUnix(file, newPath, refusals);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            refusals.Note(HardLink, Path.GetDirectoryName(newPath), ex);
            return LinkOutcome.Refused;
        }
    }

    /// <summary>
    /// The path itself, or the file that a symbolic link there leads to. Null where that could not be read.
    /// </summary>
    public static string? FileBehind(string path)
    {
        try
        {
            return Behind(path);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// A new folder gets the permissions of the folder above it, which has to be there already.
    /// </summary>
    public static FolderEnsured EnsureFolder(string path, FileRefusalLog refusals)
    {
        try
        {
            if (Directory.Exists(path))
            {
                return FolderEnsured.AlreadyThere;
            }

            MakeWithItsParentsPermissions(path);
            if (Directory.Exists(path))
            {
                return FolderEnsured.Created;
            }

            refusals.Note(NewFolder, Path.GetDirectoryName(path), "the folder is not there");
            return FolderEnsured.NotThere;
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            refusals.Note(NewFolder, Path.GetDirectoryName(path), ex);
            return FolderEnsured.NotThere;
        }
    }

    /// <summary>
    /// Leaf names, streamed. Empty for a folder that is not there or cannot be read.
    /// </summary>
    public static IEnumerable<string> NamesIn(string folder)
        => Streamed(() => Directory.EnumerateFileSystemEntries(folder));

    /// <summary>
    /// What the folder a drive is mounted at is while the drive is not. Cove keeps the records of the
    /// videos in such a folder, until anything is put in it.
    /// </summary>
    public static bool IsMissingOrEmpty(string folder) => !NamesIn(folder).Any();

    /// <summary>False for a folder that is not there or that Cove may not read.</summary>
    public static bool CanBeListed(string folder)
    {
        using var walk = Opened(() => Directory.EnumerateFileSystemEntries(folder));
        return walk is not null;
    }

    /// <summary>
    /// Leaf names, streamed. Empty for a folder that is not there or cannot be read.
    /// </summary>
    public static IEnumerable<string> FoldersIn(string folder)
        => Streamed(() => Directory.EnumerateDirectories(folder));

    /// <summary>
    /// Removes a name, not a file: the bytes stay while another name points at them. A path that is
    /// not below
    /// <paramref name="treeRoot"/> is refused.
    /// </summary>
    /// <returns>Whether this call removed the name.</returns>
    public static bool Remove(string treeRoot, string path, FileRefusalLog refusals)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(treeRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (PathText.TailBelow(path, treeRoot) is null)
        {
            return false;
        }

        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            refusals.Note(Removal, treeRoot, ex);
            return false;
        }
    }

    /// <summary>
    /// Writes the file that keeps Cove's scan out of the tree, and answers whether it is there
    /// after.
    /// </summary>
    public static bool WriteIgnore(string treeRoot, FileRefusalLog refusals)
    {
        if (TreePathGuard.IgnoreFileIn(treeRoot) is not { } ignoreFile)
        {
            return false;
        }

        try
        {
            if (File.Exists(ignoreFile)
                && string.Equals(File.ReadAllText(ignoreFile), IgnoreEverything, StringComparison.Ordinal))
            {
                return true;
            }

            if (!Directory.Exists(treeRoot))
            {
                MakeWithItsParentsPermissions(treeRoot);
            }

            File.WriteAllText(ignoreFile, IgnoreEverything);
            return File.Exists(ignoreFile);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            refusals.Note(IgnoreFile, treeRoot, ex);
            return false;
        }
    }

    private static string Behind(string path)
        => new FileInfo(path) is { LinkTarget: not null } symbolic
            && symbolic.ResolveLinkTarget(returnFinalTarget: true) is { } target
                ? target.FullName
                : path;

    // Whisparr replaces and deletes the files in these folders, and it often runs as another user.
    // A new folder on Linux keeps group and other write off, whatever the library folder allows.
    private static void MakeWithItsParentsPermissions(string path)
    {
        // The drive is not mounted, and the folder it is mounted at is missing or empty. If the
        // folder were made here, Cove would see a library folder whose files are all gone, and its
        // Clean would delete the records of every video on that drive.
        var parent = Path.GetDirectoryName(path);
        if (parent is null || IsMissingOrEmpty(parent))
        {
            return;
        }

        Directory.CreateDirectory(path);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // Others can write in the parent, so the new folder can be swapped for a symbolic link
        // before this line. File.SetUnixFileMode would change the folder that link points to.
        //
        // The answer is not read. Some network mounts refuse to set permissions, and the folder is
        // usable there.
        _ = ChangeModeUnix(path, (uint)File.GetUnixFileMode(parent));
    }

    // A folder that cannot be read raises at the call that opens the walk, and one that goes away
    // part way through raises on a later step.
    private static IEnumerable<string> Streamed(Func<IEnumerable<string>> entries)
    {
        var walk = Opened(entries);
        if (walk is null)
        {
            yield break;
        }

        using (walk)
        {
            while (Advanced(walk) is { } entry)
            {
                yield return Path.GetFileName(entry);
            }
        }
    }

    private static IEnumerator<string>? Opened(Func<IEnumerable<string>> entries)
    {
        try
        {
            return entries().GetEnumerator();
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return null;
        }
    }

    private static string? Advanced(IEnumerator<string> walk)
    {
        try
        {
            return walk.MoveNext() ? walk.Current : null;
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

    private static ProbedLink? IdentifyOnUnix(string path)
    {
        var buffer = new byte[StatBufferBytes];
        if (Stat(path, buffer) != 0)
        {
            return null;
        }

        if (OperatingSystem.IsMacOS())
        {
            return new ProbedLink(
                new FileIdentity(
                    BitConverter.ToUInt32(buffer, VolumeOffset),
                    BitConverter.ToUInt64(buffer, NumberOffset)),
                BitConverter.ToUInt16(buffer, MacNameCountOffset),
                ChangedAt(buffer, MacChangedSecondsOffset, MacChangedNanosecondsOffset));
        }

        var names = RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.X86
            ? BitConverter.ToUInt64(buffer, NameCountOffset)
            : BitConverter.ToUInt32(buffer, NarrowNameCountOffset);

        return new ProbedLink(
            new FileIdentity(
                BitConverter.ToUInt64(buffer, VolumeOffset),
                BitConverter.ToUInt64(buffer, NumberOffset)),
            (int)names,
            ChangedAt(buffer, ChangedSecondsOffset, ChangedNanosecondsOffset));
    }

    private static DateTimeOffset ChangedAt(byte[] buffer, int secondsOffset, int nanosecondsOffset)
        => DateTimeOffset
            .FromUnixTimeSeconds(BitConverter.ToInt64(buffer, secondsOffset))
            .AddTicks(BitConverter.ToInt64(buffer, nanosecondsOffset) / 100);

    private static LinkOutcome LinkOnUnix(
        string existingPath, string newPath, FileRefusalLog refusals)
    {
        if (LinkAt(existingPath, newPath) == 0)
        {
            return LinkOutcome.Linked;
        }

        var error = Marshal.GetLastPInvokeError();
        switch (error)
        {
            case Eexist:
                return LinkOutcome.NameAlreadyThere;

            // Also the answer for a missing folder above the new name.
            case Enoent:
                return LinkOutcome.SourceNotThere;
            case Exdev:
                return LinkOutcome.OnAnotherDevice;
            default:
                refusals.Note(HardLink, Path.GetDirectoryName(newPath), error);
                return LinkOutcome.Refused;
        }
    }

    private static ProbedLink? IdentifyOnWindows(string path)
    {
        using var handle = File.OpenHandle(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        return ReadOnWindows(handle);
    }

    // File.OpenHandle refuses a folder.
    private static ProbedLink? IdentifyFolderOnWindows(string path)
    {
        using var handle = CreateFile(
            path,
            access: 0,
            FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero,
            FileMode.Open,
            BackupSemantics,
            IntPtr.Zero);

        return handle.IsInvalid ? null : ReadOnWindows(handle);
    }

    private static ProbedLink? ReadOnWindows(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var information))
        {
            return null;
        }

        return new ProbedLink(
            new FileIdentity(
                information.VolumeSerialNumber,
                ((ulong)information.FileIndexHigh << 32) | information.FileIndexLow),
            (int)information.NumberOfLinks,
            DateTimeOffset.FromFileTime(
                ((long)information.LastWriteTimeHigh << 32) | information.LastWriteTimeLow));
    }

    private static LinkOutcome LinkOnWindows(
        string existingPath, string newPath, FileRefusalLog refusals)
    {
        if (CreateHardLink(newPath, existingPath, IntPtr.Zero))
        {
            return LinkOutcome.Linked;
        }

        var error = Marshal.GetLastPInvokeError();
        switch (error)
        {
            case ErrorAlreadyExists:
                return LinkOutcome.NameAlreadyThere;
            case ErrorFileNotFound or ErrorPathNotFound:
                return LinkOutcome.SourceNotThere;
            case ErrorNotSameDevice:
                return LinkOutcome.OnAnotherDevice;
            default:
                refusals.Note(HardLink, Path.GetDirectoryName(newPath), error);
                return LinkOutcome.Refused;
        }
    }

    [LibraryImport("libc", EntryPoint = "link", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LinkAt(string existingPath, string newPath);

    [LibraryImport("libc", EntryPoint = "lchmod", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int ChangeModeUnix(string path, uint mode);

    [LibraryImport("libc", EntryPoint = "stat", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, [Out] byte[] buffer);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLink(
        string newPath, string existingPath, IntPtr securityAttributes);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(
        string path,
        uint access,
        FileShare share,
        IntPtr securityAttributes,
        FileMode mode,
        uint flags,
        IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(
        SafeFileHandle file, out FileInformation information);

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
