using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WhisparrSync.Import;

namespace WhisparrSync.Linking;

// Interop on both platforms, because the runtime offers neither act: System.IO can create a
// symbolic link and not a hard one, and it reports no file identity at all. A symbolic link is not
// a substitute; it points at a name, so it dangles the moment the reader renames the file.
internal sealed partial class TreeLinkPort : ITreeLinkPort
{
    // The one line the host's scan needs to leave everything below the tree alone.
    private const string IgnoreEverything = "*\n";

    // errno values, which are the same numbers on every platform this runs on.
    private const int Eexist = 17;
    private const int Enoent = 2;
    private const int Exdev = 18;

    // Win32 error codes.
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorNotSameDevice = 17;
    private const int ErrorAlreadyExists = 183;

    // struct stat as the C library on Linux lays it out. The volume and the file number lead on
    // every architecture; the number of names and the file mode swap places between them, and the
    // name count narrows to four bytes where it follows the mode. Reading a wrong name count is
    // what would let a removal take a file's last name, so the architecture decides the offset
    // rather than one layout being assumed.
    private const int StatBufferBytes = 256;
    private const int VolumeOffset = 0;
    private const int NumberOffset = 8;
    private const int NameCountOffset = 16;
    private const int NarrowNameCountOffset = 20;
    private const int ChangedSecondsOffset = 88;
    private const int ChangedNanosecondsOffset = 96;

    // struct stat as macOS lays it out. The volume there is four bytes and the name count two.
    private const int MacNameCountOffset = 6;
    private const int MacChangedSecondsOffset = 48;
    private const int MacChangedNanosecondsOffset = 56;

    public ProbedLink? Identify(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            return OperatingSystem.IsWindows() ? IdentifyOnWindows(path) : IdentifyOnUnix(path);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return null;
        }
    }

    public LinkOutcome Link(string existingPath, string newPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(existingPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(newPath);

        try
        {
            // Neither platform's call follows a symbolic link, so one given here would get a second
            // name for the symbolic link instead of the file.
            var file = new FileInfo(existingPath) is { LinkTarget: not null } symbolic
                && symbolic.ResolveLinkTarget(returnFinalTarget: true) is { } target
                    ? target.FullName
                    : existingPath;

            return OperatingSystem.IsWindows()
                ? LinkOnWindows(file, newPath)
                : LinkOnUnix(file, newPath);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return LinkOutcome.Refused;
        }
    }

    public FolderEnsured EnsureFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            if (Directory.Exists(path))
            {
                return FolderEnsured.AlreadyThere;
            }

            MakeWithItsParentsPermissions(path);
            return Directory.Exists(path) ? FolderEnsured.Created : FolderEnsured.NotThere;
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return FolderEnsured.NotThere;
        }
    }

    public IEnumerable<string> NamesIn(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        return Streamed(() => Directory.EnumerateFileSystemEntries(folder));
    }

    public IEnumerable<string> FoldersIn(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        return Streamed(() => Directory.EnumerateDirectories(folder));
    }

    public NameRemoval Remove(string treeRoot, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(treeRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (PathCandidateGuard.TailBelow(path, treeRoot) is null)
        {
            return NameRemoval.Refused;
        }

        try
        {
            if (!File.Exists(path))
            {
                return NameRemoval.NotThere;
            }

            File.Delete(path);
            return NameRemoval.Removed;
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return NameRemoval.Refused;
        }
    }

    public bool WriteIgnore(string treeRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(treeRoot);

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
                // A drive that is not mounted. Made here, the library folder would look to Cove like
                // one whose files are all gone.
                if (!Directory.Exists(Path.GetDirectoryName(treeRoot)))
                {
                    return false;
                }

                MakeWithItsParentsPermissions(treeRoot);
            }

            File.WriteAllText(ignoreFile, IgnoreEverything);
            return File.Exists(ignoreFile);
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return false;
        }
    }

    // Whisparr replaces and deletes the files in these folders, and it often runs as another user. A
    // new folder on Linux keeps group and other write off, whatever the library folder allows.
    private static void MakeWithItsParentsPermissions(string path)
    {
        Directory.CreateDirectory(path);
        if (OperatingSystem.IsWindows() || Path.GetDirectoryName(path) is not { Length: > 0 } parent)
        {
            return;
        }

        // Others can write in the parent, so the new folder can be swapped for a symbolic link before
        // this line. File.SetUnixFileMode would change the folder that link points to.
        //
        // The answer is not read. Some network mounts keep no permissions and refuse to set any, and the
        // folder is usable there.
        _ = ChangeModeUnix(path, (uint)File.GetUnixFileMode(parent));
    }

    // A folder that cannot be read raises at the call that opens the walk, and one that goes away
    // part way through raises on a later step, so both are caught. Ending the stream answers what
    // an absent folder answers, which is what every caller here acts on.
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

    private static LinkOutcome LinkOnUnix(string existingPath, string newPath)
    {
        if (LinkAt(existingPath, newPath) == 0)
        {
            return LinkOutcome.Linked;
        }

        return Marshal.GetLastPInvokeError() switch
        {
            Eexist => LinkOutcome.NameAlreadyThere,

            // Also what a missing folder above the new name answers. Both are a path the caller
            // composed that is not on disk, and the caller makes the folder before it links.
            Enoent => LinkOutcome.SourceNotThere,
            Exdev => LinkOutcome.OnAnotherDevice,
            _ => LinkOutcome.Refused,
        };
    }

    private static ProbedLink? IdentifyOnWindows(string path)
    {
        using var handle = File.OpenHandle(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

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

    private static LinkOutcome LinkOnWindows(string existingPath, string newPath)
    {
        if (CreateHardLink(newPath, existingPath, IntPtr.Zero))
        {
            return LinkOutcome.Linked;
        }

        return Marshal.GetLastPInvokeError() switch
        {
            ErrorAlreadyExists => LinkOutcome.NameAlreadyThere,
            ErrorFileNotFound or ErrorPathNotFound => LinkOutcome.SourceNotThere,
            ErrorNotSameDevice => LinkOutcome.OnAnotherDevice,
            _ => LinkOutcome.Refused,
        };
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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(
        SafeFileHandle file, out FileInformation information);

    // BY_HANDLE_FILE_INFORMATION. Every member is four bytes wide, including each half of the three
    // times, so the pairs are spelled out rather than declared as one wider field: a wider field
    // would take a wider alignment and move everything after it.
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
