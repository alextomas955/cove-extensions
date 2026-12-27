using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// The one class through which this extension changes the host's filesystem.
/// </summary>
/// <remarks>
/// Narrow on purpose. It copies nothing, moves nothing, renames nothing, opens no file's contents
/// and walks nothing below the folder it was given, so no call site can express any of those.
/// <para>
/// A file reaches a second folder by being given a second name there, never by being copied: a copy
/// is a second set of a reader's bytes on their disk, and the two then drift apart. That is why
/// there is no copy member and why a link across devices is refused rather than served some other
/// way.
/// </para>
/// <para>
/// Nothing here renames, because a name this extension made carries the identity of the file it
/// names, and that identity does not change. A file needing a different name needs a new one made
/// and the old one removed, which are two acts a caller has to write out.
/// </para>
/// <para>
/// The listing answers the names directly inside one folder and never descends, so no caller can
/// walk a reader's library with this class, and it is streamed so that a folder's contents are
/// never held whole.
/// </para>
/// <para>
/// Every path handed in is one <see cref="PathText"/> composed. A removal takes
/// the tree root beside the path and is refused outside it, checked here as well as at the call
/// site, because a removal is the one act here that cannot be undone.
/// </para>
/// <para>
/// Members answer rather than throw. A path that cannot be read and a path with nothing at it are
/// the same thing to act on. An act that the file system refuses is logged with its cause.
/// </para>
/// </remarks>
// Interop on both platforms, because the runtime offers neither act: System.IO can create a
// symbolic link and not a hard one, and it reports no file identity at all. A symbolic link is not
// a substitute; it points at a name, so it dangles the moment the reader renames the file.
internal static partial class TreeLinkPort
{
    // The one line the host's scan needs to leave everything below the tree alone.
    private const string IgnoreEverything = "*\n";

    // What was refused, as the log names it.
    private const string HardLink = "a hard link";
    private const string NewFolder = "a new folder";
    private const string IgnoreFile = "the ignore file";
    private const string Removal = "the removal of a link";

    // errno values, which are the same numbers on every platform this runs on.
    private const int Eexist = 17;
    private const int Enoent = 2;
    private const int Exdev = 18;

    // Win32 error codes.
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorNotSameDevice = 17;
    private const int ErrorAlreadyExists = 183;

    // FILE_FLAG_BACKUP_SEMANTICS, without which Windows opens no folder.
    private const uint BackupSemantics = 0x02000000;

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

    /// <summary>What the file at <paramref name="path"/> is, or null where nothing could be read.</summary>
    /// <remarks>
    /// One call, because the identity and the number of names it carries have to describe one
    /// moment: a second reading for the count would answer about a file that may have gained or
    /// lost a name since.
    /// </remarks>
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

    /// <summary>Which folder is at <paramref name="path"/>, or null where that could not be read.</summary>
    /// <remarks>Two paths to one folder, through a symbolic link or a second mount, answer the same.</remarks>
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
    /// Gives the file at <paramref name="existingPath"/> a second name at <paramref name="newPath"/>.
    /// </summary>
    /// <remarks>
    /// Never overwrites: a name already held answers <see cref="LinkOutcome.NameAlreadyThere"/> and
    /// whatever holds it is left alone. The folder above the new name has to be there already.
    /// </remarks>
    public static LinkOutcome Link(string existingPath, string newPath, FileRefusalLog refusals)
    {
        try
        {
            // Neither platform's call follows a symbolic link, so one given here would get a second
            // name for the symbolic link instead of the file.
            var file = new FileInfo(existingPath) is { LinkTarget: not null } symbolic
                && symbolic.ResolveLinkTarget(returnFinalTarget: true) is { } target
                    ? target.FullName
                    : existingPath;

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

    /// <summary>Makes the folder at <paramref name="path"/>, and answers whether it is there after.</summary>
    /// <remarks>
    /// A folder already there is not an error. It answers <see cref="FolderEnsured.AlreadyThere"/>,
    /// so a run counts only the folders it made.
    /// A folder it makes gets the permissions of the folder above it, which has to be there already.
    /// </remarks>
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

    /// <summary>The names directly inside <paramref name="folder"/>.</summary>
    /// <remarks>
    /// Leaf names rather than paths, streamed as the platform answers them, and empty for a folder
    /// that is not there or cannot be read.
    /// </remarks>
    public static IEnumerable<string> NamesIn(string folder)
        => Streamed(() => Directory.EnumerateFileSystemEntries(folder));

    /// <summary>The folders directly inside <paramref name="folder"/>.</summary>
    /// <remarks>
    /// Leaf names rather than paths, streamed as the platform answers them, and empty for a folder
    /// that is not there or cannot be read. Folders alone, because a tree root holds the file that
    /// keeps the host's scan out beside the folders the entities are kept in, and a pass over the
    /// entities has no business with the file.
    /// </remarks>
    public static IEnumerable<string> FoldersIn(string folder)
        => Streamed(() => Directory.EnumerateDirectories(folder));

    /// <summary>Removes the name at <paramref name="path"/>, which must be below <paramref name="treeRoot"/>.</summary>
    /// <remarks>
    /// Removes a name and never a file: the bytes survive as long as another name points at them.
    /// A path that is not below the root is refused with nothing touched.
    /// </remarks>
    /// <returns>
    /// Whether this call removed the name. False where nothing held it, and where it is still there: it
    /// lies outside the tree, or the platform refused.
    /// </returns>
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

    /// <summary>Writes the file that keeps the host's own scan out of the tree at <paramref name="treeRoot"/>.</summary>
    /// <remarks>
    /// Answers whether that file is there afterwards. A file already saying what it should is left
    /// untouched, so a run does not rewrite a reader's disk to change nothing.
    /// </remarks>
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

    // Whisparr replaces and deletes the files in these folders, and it often runs as another user. A
    // new folder on Linux keeps group and other write off, whatever the library folder allows.
    private static void MakeWithItsParentsPermissions(string path)
    {
        // A drive that is not mounted. Made here, the library folder would look to Cove like one whose
        // files are all gone.
        var parent = Path.GetDirectoryName(path);
        if (!Directory.Exists(parent))
        {
            return;
        }

        Directory.CreateDirectory(path);
        if (OperatingSystem.IsWindows())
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

            // Also what a missing folder above the new name answers. Both are a path the caller
            // composed that is not on disk, and the caller makes the folder before it links.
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
