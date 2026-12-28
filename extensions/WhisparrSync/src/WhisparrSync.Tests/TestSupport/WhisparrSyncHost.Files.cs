using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.LinkTree;

namespace WhisparrSync.Tests.TestSupport;

// The library on this machine's disk. The extension's own file calls run, so a link is a real one.
internal sealed partial class WhisparrSyncHost
{
    // A filesystem of its own on Linux. No other platform gives a test one without setting it up.
    private const string SharedMemory = "/dev/shm";

    private readonly List<string> _folders = [];

    public string LibraryFolder => Configuration.CovePaths[0].Path;

    /// <summary>
    /// Gives Cove a library folder on this disk, which Whisparr reaches at <paramref name="instancePath"/>.
    /// </summary>
    /// <remarks>
    /// Whisparr starts with one root folder, at <see cref="WhisparrDouble.RootFolder"/>. A case that
    /// gives the folder another path adds a root folder there itself. <paramref name="prefix"/> starts the
    /// folder's name, for a case that depends on the order of two library folders.
    /// </remarks>
    public string AddLibraryFolder(
        string instancePath = WhisparrDouble.RootFolder, string prefix = "whisparrsync-")
    {
        var folder = Directory.CreateTempSubdirectory(prefix).FullName.Replace('\\', '/');
        _folders.Add(folder);
        Configuration.CovePaths.Add(new CovePath { Path = folder });
        Whisparr.Mount(instancePath, folder);
        return folder;
    }

    /// <summary>
    /// Spells a library path in capitals in Cove's settings. The files in it stay recorded as they were.
    /// </summary>
    /// <remarks>Where names differ by case, a link stands in for a disk where they do not.</remarks>
    public string SpellInCapitals(string libraryFolder)
    {
        var spelled = InCapitals(libraryFolder);
        if (!Directory.Exists(spelled))
        {
            Directory.CreateSymbolicLink(spelled, libraryFolder);
            _folders.Insert(0, spelled);
        }

        Configuration.CovePaths.Single(one => one.Path == libraryFolder).Path = spelled;
        return spelled;
    }

    /// <summary>
    /// Gives Cove a second library folder, whose path differs from <paramref name="libraryFolder"/> only in
    /// case. Skips the case where the disk makes them one folder.
    /// </summary>
    public string AddCapitalsOf(string libraryFolder, string instancePath)
    {
        var folder = InCapitals(libraryFolder);
        Assert.SkipWhen(Directory.Exists(folder), "this disk does not tell names apart by case");
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        Configuration.CovePaths.Add(new CovePath { Path = folder });
        Whisparr.Mount(instancePath, folder);
        return folder;
    }

    private static string InCapitals(string folder)
    {
        var parent = folder.LastIndexOf('/') + 1;
        return folder[..parent] + folder[parent..].ToUpperInvariant();
    }

    /// <summary>Gives Cove one library folder a second time, under another path to it.</summary>
    /// <remarks>Windows does not tell case apart, and makes no symbolic link for every user.</remarks>
    public void NameTwice(string libraryFolder)
    {
        var again = OperatingSystem.IsWindows() ? InCapitals(libraryFolder) : libraryFolder + "-again";
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(again, libraryFolder);
            _folders.Insert(0, again);
        }

        Configuration.CovePaths.Add(new CovePath { Path = again });
    }

    /// <summary>
    /// Puts <paramref name="path"/>, a folder that is not there yet, on another device than the library
    /// folder it is in, as a mounted drive would be. Skips the case where this machine has none.
    /// </summary>
    public void PutOnAnotherDevice(string path)
    {
        Assert.SkipUnless(Directory.Exists(SharedMemory), $"needs {SharedMemory} as a second device");
        var elsewhere = Directory.CreateDirectory($"{SharedMemory}/whisparrsync-{Guid.NewGuid():N}").FullName;
        _folders.Add(elsewhere);
        Directory.CreateSymbolicLink(path, elsewhere);
    }

    /// <summary>Writes a small file into the library folder and records it, as a scan would.</summary>
    /// <remarks>What it holds names the path, so no two files are alike.</remarks>
    public async Task<string> AddFileAsync(string path, int? videoId = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "an invented scene, first at " + path, Ct);
        await Library.FileAsync(path, videoId, new FileInfo(path).Length);
        return path;
    }

    /// <summary>Every link kept for Whisparr in the library folder, by its whole path.</summary>
    public static IReadOnlyList<string> LinksIn(string libraryFolder)
    {
        var tree = TreeIn(libraryFolder);
        return Directory.Exists(tree)
            ? [.. Directory.EnumerateFiles(tree, "*", SearchOption.AllDirectories)
                .Where(path => Path.GetFileName(path) != TreePathGuard.IgnoreFileName)
                .Select(path => path.Replace('\\', '/'))
                .Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>Whether the two paths are two names of one file. A copy is not.</summary>
    /// <remarks>Read by writing through one name. What the file held is put back.</remarks>
    public static bool IsOneFile(string one, string other)
    {
        var held = File.ReadAllBytes(one);
        File.WriteAllText(one, Guid.NewGuid().ToString());
        var same = File.ReadAllBytes(one).AsSpan().SequenceEqual(File.ReadAllBytes(other));
        File.WriteAllBytes(one, held);
        return same;
    }

    public static void LinkAgain(string file, string at)
        => Assert.Equal(
            LinkOutcome.Linked, TreeLinkPort.Link(file, at, new(NullLogger<FileRefusalLog>.Instance)));

    /// <summary>Puts a name in the folder that has the form of a link, and whose file cannot be read.</summary>
    /// <remarks>Windows opens no folder as a file. Elsewhere, a symbolic link to nothing is not
    /// followed.</remarks>
    public static string PutALinkCoveCannotRead(string folder)
    {
        var path = folder + "/1-2.mp4";
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            File.CreateSymbolicLink(path, path + ".gone");
        }

        return path;
    }

    /// <summary>Gives the file every further name the disk allows it, so no other link to it can be made.</summary>
    /// <remarks>The names go in the folder of the file. Skips the case where the disk has no such limit.</remarks>
    public static void UseUpTheNamesOf(string path)
    {
        var refusals = new FileRefusalLog(NullLogger<FileRefusalLog>.Instance);
        for (var names = 1; TreeLinkPort.Link(path, $"{path}.{names}", refusals) is LinkOutcome.Linked; names++)
        {
            Assert.SkipWhen(names == 100_000, "this disk gives one file any number of names");
        }
    }

    /// <summary>
    /// Leaves a file where the folder for links goes, so no link can be made. The rest of the library
    /// folder takes new files as before.
    /// </summary>
    public static void BlockLinksIn(string libraryFolder)
    {
        if (Directory.Exists(TreeIn(libraryFolder)))
        {
            Directory.Delete(TreeIn(libraryFolder), recursive: true);
        }

        File.WriteAllText(TreeIn(libraryFolder), "in the way");
    }

    public static void AllowLinksIn(string libraryFolder) => File.Delete(TreeIn(libraryFolder));

    /// <summary>As a program that has the file open does on Windows, and a folder closed to Cove does
    /// elsewhere.</summary>
    public static IDisposable KeptFromRemoval(string path)
        => OperatingSystem.IsWindows()
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            : new ClosedFolder(Path.GetDirectoryName(path)!);

    private static string TreeIn(string libraryFolder) => libraryFolder + "/" + TreePathGuard.TreeFolder;

    private void RemoveFolders()
    {
        foreach (var folder in _folders)
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class ClosedFolder : IDisposable
    {
        private readonly string _folder;
        private readonly UnixFileMode _mode;

        public ClosedFolder(string folder)
        {
            _folder = folder;
            _mode = OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(folder);
            Set(UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        public void Dispose() => Set(_mode);

        private void Set(UnixFileMode mode)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_folder, mode);
            }
        }
    }
}
