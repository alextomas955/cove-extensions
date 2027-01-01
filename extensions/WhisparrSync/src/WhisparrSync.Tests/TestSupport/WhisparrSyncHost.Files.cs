using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Tests.TestSupport;

// The library on this machine's disk. The extension's own file calls run, so what Whisparr moves or deletes is a real file.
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

    private void RemoveFolders()
    {
        foreach (var folder in _folders)
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Renames or moves the only file of the video, or the one at <paramref name="from"/>, and reports
    /// the video as Cove does.</summary>
    public async Task MoveInCoveAsync(int video, string to, string? from = null)
    {
        var folder = to[..to.LastIndexOf('/')];
        Directory.CreateDirectory(folder);
        await using (var db = NewContext())
        {
            var file = await db.VideoFiles.SingleAsync(
                one => one.VideoId == video && (from == null || one.Path == from), Ct);
            File.Move(file.Path, to);
            file.Basename = to[(to.LastIndexOf('/') + 1)..];
            file.ParentFolder = await db.Set<Folder>().FirstOrDefaultAsync(row => row.Path == folder, Ct)
                ?? new Folder { Path = folder };
            await db.SaveChangesAsync(Ct);
        }

        await Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);
    }
}
