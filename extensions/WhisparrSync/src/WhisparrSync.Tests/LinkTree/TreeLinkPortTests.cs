using System.Text;
using Microsoft.Extensions.Logging;
using WhisparrSync.LinkTree;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.LinkTree;

// Against the real filesystem, because every removal depends on what the platform answers about a
// second name for one file.
public sealed class TreeLinkPortTests : IDisposable
{
    private static readonly byte[] Bytes = Encoding.UTF8.GetBytes("a scene the reader owns");

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "whisparrsync-linking-" + Guid.NewGuid().ToString("n"));

    private readonly CapturedLog _log = new();

    private readonly FileRefusalLog _refusals;

    public TreeLinkPortTests()
    {
        Directory.CreateDirectory(_root);
        _refusals = new FileRefusalLog(new LoggerFactory([_log]).CreateLogger<FileRefusalLog>());
    }

    [Fact]
    public void TwoNamesOfOneFileReportOneIdentity()
    {
        var file = Place("scene.mp4");
        var link = At("link.mp4");

        Assert.Equal(LinkOutcome.Linked, TreeLinkPort.Link(file, link, _refusals));

        var probed = TreeLinkPort.Identify(file);
        Assert.NotNull(probed);
        Assert.Equal(probed.Identity, TreeLinkPort.Identify(link)?.Identity);
    }

    [Fact]
    public void ACopyOfAFileReportsADifferentIdentity()
    {
        var file = Place("scene.mp4");
        var copy = Place("copy.mp4");

        Assert.NotEqual(TreeLinkPort.Identify(file)?.Identity, TreeLinkPort.Identify(copy)?.Identity);
    }

    [Fact]
    public void AFolderIsToldFromAnotherAndFromOneThatIsNotThere()
    {
        Directory.CreateDirectory(At("one"));
        Directory.CreateDirectory(At("other"));

        var one = TreeLinkPort.IdentifyFolder(At("one"));

        Assert.NotNull(one);
        Assert.Equal(one, TreeLinkPort.IdentifyFolder(At("one")));
        Assert.NotEqual(one, TreeLinkPort.IdentifyFolder(At("other")));
        Assert.Null(TreeLinkPort.IdentifyFolder(At("absent")));
    }

    [Fact]
    public void AFolderReachedThroughASymbolicLinkIsTheSameFolder()
    {
        Directory.CreateDirectory(At("one"));
        try
        {
            Directory.CreateSymbolicLink(At("again"), At("one"));
        }
        catch (IOException)
        {
            Assert.Skip("the platform does not let this account make a symbolic link");
        }

        Assert.NotNull(TreeLinkPort.IdentifyFolder(At("one")));
        Assert.Equal(TreeLinkPort.IdentifyFolder(At("one")), TreeLinkPort.IdentifyFolder(At("again")));
    }

    [Fact]
    public void AFileReportsOneNameUntilASecondIsMade()
    {
        var file = Place("scene.mp4");
        Assert.Equal(1, TreeLinkPort.Identify(file)?.Names);

        Assert.Equal(LinkOutcome.Linked, TreeLinkPort.Link(file, At("link.mp4"), _refusals));

        Assert.Equal(2, TreeLinkPort.Identify(file)?.Names);
    }

    [Fact]
    public void RemovingOneOfTwoNamesLeavesTheOtherHoldingTheBytes()
    {
        var file = Place("scene.mp4");
        var link = At("link.mp4");
        Assert.Equal(LinkOutcome.Linked, TreeLinkPort.Link(file, link, _refusals));

        Assert.True(TreeLinkPort.Remove(_root, link, _refusals));

        Assert.Equal(Bytes, File.ReadAllBytes(file));
        Assert.Equal(1, TreeLinkPort.Identify(file)?.Names);
        Assert.Null(TreeLinkPort.Identify(link));
    }

    [Fact]
    public void ALinkOntoANameAlreadyThereLeavesWhatIsThere()
    {
        var file = Place("scene.mp4");
        var taken = At("taken.mp4");
        File.WriteAllText(taken, "something else");

        Assert.Equal(LinkOutcome.NameAlreadyThere, TreeLinkPort.Link(file, taken, _refusals));

        Assert.Equal("something else", File.ReadAllText(taken));
        Assert.NotEqual(TreeLinkPort.Identify(file)?.Identity, TreeLinkPort.Identify(taken)?.Identity);
    }

    [Fact]
    public void ALinkFromASourceThatIsNotThereMakesNoName()
    {
        var link = At("link.mp4");

        Assert.Equal(LinkOutcome.SourceNotThere, TreeLinkPort.Link(At("absent.mp4"), link, _refusals));

        Assert.False(File.Exists(link));
    }

    // Cove scans a symbolic link as a file, so one reaches the link as a library path.
    [Fact]
    public void ALinkToASymbolicLinkIsASecondNameForTheFileItPointsAt()
    {
        var file = Place("scene.mp4");
        var symbolic = At("symbolic.mp4");
        try
        {
            File.CreateSymbolicLink(symbolic, file);
        }
        catch (IOException)
        {
            Assert.Skip("the platform does not let this account make a symbolic link");
        }

        Assert.Equal(LinkOutcome.Linked, TreeLinkPort.Link(symbolic, At("link.mp4"), _refusals));

        Assert.Equal(2, TreeLinkPort.Identify(file)?.Names);
        Assert.Null(new FileInfo(At("link.mp4")).LinkTarget);
    }

    // Linux only: /dev/shm is a filesystem of its own there, and no other platform gives a test a
    // second device without setting one up.
    [Fact]
    public void ALinkOntoAnotherDeviceSaysSoAndMakesNoName()
    {
        const string sharedMemory = "/dev/shm";
        Assert.SkipUnless(Directory.Exists(sharedMemory), "needs /dev/shm as a second device");

        var file = Place("scene.mp4");
        Assert.SkipWhen(
            TreeLinkPort.Identify(file)?.Identity.Volume == TreeLinkPort.Identify(sharedMemory)?.Identity.Volume,
            "the temporary directory and /dev/shm are one device");

        var link = Path.Combine(sharedMemory, Path.GetFileName(_root) + ".mp4");

        Assert.Equal(LinkOutcome.OnAnotherDevice, TreeLinkPort.Link(file, link, _refusals));

        Assert.False(File.Exists(link));
    }

    [Fact]
    public void AFolderAlreadyOnDiskIsAnsweredAsThereRatherThanCreated()
    {
        Directory.CreateDirectory(At("made-earlier"));

        Assert.Equal(FolderEnsured.AlreadyThere, TreeLinkPort.EnsureFolder(At("made-earlier"), _refusals));
        Assert.Equal(FolderEnsured.Created, TreeLinkPort.EnsureFolder(At("made-now"), _refusals));
        Assert.True(Directory.Exists(At("made-now")));
    }

    // A run over a library can be refused at every file.
    [Fact]
    public void ALinkTheFileSystemRefusesIsLoggedOnceWithItsCause()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Assert.Skip("needs a folder that this account cannot write in");
            return;
        }

        var file = Place("scene.mp4");
        var closed = Directory.CreateDirectory(At("closed")).FullName;
        File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        Assert.Equal(LinkOutcome.Refused, TreeLinkPort.Link(file, Path.Combine(closed, "one.mp4"), _refusals));
        Assert.Equal(LinkOutcome.Refused, TreeLinkPort.Link(file, Path.Combine(closed, "two.mp4"), _refusals));

        Assert.Equal(
            [$"[WhisparrSync] the file system refused a hard link in {closed}: Permission denied"],
            _log.Lines.Select(line => line.Message));
    }

    // What a library folder on a drive that is not connected answers.
    [Fact]
    public void AFolderBelowOneThatIsNotThereIsLoggedWithItsCause()
    {
        Assert.Equal(FolderEnsured.NotThere, TreeLinkPort.EnsureFolder(At("absent/below"), _refusals));
        Assert.False(TreeLinkPort.WriteIgnore(At("absent/tree"), _refusals));

        Assert.Collection(
            _log.Lines,
            line => Assert.EndsWith(": the folder is not there", line.Message, StringComparison.Ordinal),
            line => Assert.EndsWith(": DirectoryNotFoundException", line.Message, StringComparison.Ordinal));
    }

    // What the folder a drive is mounted at answers while the drive is not. Cove protects the videos
    // of an empty library folder, and takes them for deleted once anything is in it.
    [Fact]
    public void NothingIsMadeInALibraryFolderThatHoldsNothing()
    {
        Assert.False(TreeLinkPort.WriteIgnore(At("tree"), _refusals));
        Assert.Equal(FolderEnsured.NotThere, TreeLinkPort.EnsureFolder(At("scene"), _refusals));

        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
        Assert.Equal(2, _log.Lines.Count);
    }

    [Fact]
    public void AFolderMadeUnderAFolderOthersCanWriteInLetsThemWriteInItToo()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows folders take their permissions from the folder above by themselves");
            return;
        }

        const UnixFileMode Shared = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(_root, Shared);
        Place("scene.mp4");
        var tree = At("tree");

        Assert.True(TreeLinkPort.WriteIgnore(tree, _refusals));
        Assert.Equal(FolderEnsured.Created, TreeLinkPort.EnsureFolder(Path.Combine(tree, "scene"), _refusals));

        Assert.Equal(Shared, File.GetUnixFileMode(tree));
        Assert.Equal(Shared, File.GetUnixFileMode(Path.Combine(tree, "scene")));
    }

    [Fact]
    public void AListingAnswersTheNamesDirectlyInsideTheFolder()
    {
        Place("scene.mp4");
        Place("other.mp4");
        Assert.Equal(FolderEnsured.Created, TreeLinkPort.EnsureFolder(At("below"), _refusals));
        File.WriteAllBytes(Path.Combine(At("below"), "buried.mp4"), Bytes);

        Assert.Equal(["below", "other.mp4", "scene.mp4"], TreeLinkPort.NamesIn(_root).Order(StringComparer.Ordinal));
        Assert.Empty(TreeLinkPort.NamesIn(At("absent")));
    }

    [Fact]
    public void ARemovalOutsideTheTreeRootIsRefusedWithTheFileStillThere()
    {
        var file = Place("scene.mp4");

        Assert.False(TreeLinkPort.Remove(At("tree"), file, _refusals));

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void TheIgnoreFileIsWrittenOnceAndNotRewritten()
    {
        Place("scene.mp4");
        var tree = At("tree");
        Assert.True(TreeLinkPort.WriteIgnore(tree, _refusals));

        var ignoreFile = Path.Combine(tree, ".coveignore");
        Assert.Equal("*\n", File.ReadAllText(ignoreFile));

        // Stamped into the past, so a second write shows even where the platform's timestamps are
        // coarse.
        var stamped = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(ignoreFile, stamped);

        Assert.True(TreeLinkPort.WriteIgnore(tree, _refusals));
        Assert.Equal(stamped, File.GetLastWriteTimeUtc(ignoreFile));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temporary folder the platform will not delete fails no case.
        }
    }

    private string At(string name) => Path.Combine(_root, name);

    private string Place(string name)
    {
        var path = At(name);
        File.WriteAllBytes(path, Bytes);
        return path;
    }
}
