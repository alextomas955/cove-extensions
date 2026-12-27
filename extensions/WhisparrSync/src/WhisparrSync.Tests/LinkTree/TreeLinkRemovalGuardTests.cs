using WhisparrSync.LinkTree;

namespace WhisparrSync.Tests.LinkTree;

// The one check standing between a reader's media and a removal. Every case here is arranged as
// the state it describes on disk, and the one that matters most is the file this extension did not
// compose: a removal would empty its folder if the check read it wrong.
public sealed class TreeLinkRemovalGuardTests
{
    private const string CoveRoot = "/data";
    private const string RemoteId = "tt1234567";
    private const string LibraryFile = "/data/Blue Harbor/a scene the reader named.mp4";

    private static readonly FileIdentity Identity = new(114, 544903);

    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // Well past any window a constant could name, so a case about the name is never also a case
    // about the clock.
    private static readonly DateTimeOffset LongSettled =
        Now - TimeSpan.FromDays(30);

    [Fact]
    public void ANameThisExtensionComposedWhoseFileCarriesNoOtherNameMayBeRemoved()
    {
        var verdict = Decide(Read(names: 1));

        Assert.Null(verdict);
    }

    // The file the instance downloaded into the folder and the one a reader dropped there. Neither
    // carries its own identity as its name, neither has a library row for the tree is invisible to
    // the host's scan, and no amount of waiting makes either safe: this name is the only one its
    // bytes have.
    [Fact]
    public void AFileThisExtensionDidNotComposeIsKeptHoweverLongItHasSatThere()
    {
        var verdict = TreeLinkRemovalGuard.Decide(
            EntityFolder,
            EntityFolder + "/Studio.Name.-.2025-01-01.-.Scene.XXX.1080p.WEBDL.mp4",
            Read(names: 1),
            Now);

        Assert.Equal(TreeNameKept.NotComposedHere, verdict);
    }

    // A rename by the reader, by the Renamer or by the instance, and a move within one drive, all
    // leave the file with its library name and its link. Two names is what says the library's own
    // name is still there.
    [Fact]
    public void ANameWhoseFileStillCarriesAnotherNameIsKept()
    {
        var verdict = Decide(Read(names: 2));

        Assert.Equal(TreeNameKept.StillNamedElsewhere, verdict);
    }

    [Theory]
    [InlineData("/data/.wsync")]
    [InlineData("/data/.wsync/tt1234567")]
    [InlineData("/data/Blue Harbor/a scene the reader named.mp4")]
    public void ANameThatIsNotDirectlyInsideTheEntitysFolderIsKept(string path)
    {
        var verdict = TreeLinkRemovalGuard.Decide(
            EntityFolder, path, Read(names: 1), Now);

        Assert.Equal(TreeNameKept.OutsideTheEntityFolder, verdict);
    }

    // Removable by every other reading, and in the folder of the entity beside this one. A pass
    // that composed the wrong folder would otherwise empty its neighbour.
    [Fact]
    public void AnOtherwiseRemovableNameInAnotherEntitysFolderIsKept()
    {
        var beside = TreePathGuard.EntityFolderIn(
            TreePathGuard.TreeRootUnder(CoveRoot)!, "tt7654321")!;

        var verdict = TreeLinkRemovalGuard.Decide(
            EntityFolder,
            TreePathGuard.LinkPathIn(beside, Identity, LibraryFile)!,
            Read(names: 1),
            Now);

        Assert.Equal(TreeNameKept.OutsideTheEntityFolder, verdict);
    }

    [Fact]
    public void ANameWhoseIdentityCouldNotBeReadIsKept()
    {
        var verdict = Decide(read: null);

        Assert.Equal(TreeNameKept.IdentityCouldNotBeRead, verdict);
    }

    [Fact]
    public void ANameChangedInsideTheSettleWindowIsKeptAndReportedAsWaiting()
    {
        var verdict = Decide(
            new ProbedLink(Identity, 1, Now - TimeSpan.FromMinutes(59)));

        Assert.Equal(TreeNameKept.WaitingToSettle, verdict);
    }

    [Theory]
    [InlineData(3, true, true)]
    [InlineData(2, true, false)]
    [InlineData(3, false, false)]
    public void ASecondLinkIsLeftBehindOnlyBesideTheLinkInUseAndTheNameInTheLibrary(
        int names, bool linkedNow, bool leftBehind)
        => Assert.Equal(leftBehind, IsLeftBehind(ComposedName, names, linkedNow));

    [Theory]
    [InlineData("/data/.wsync/tt1234567/Studio.Name.-.2025-01-01.-.Scene.XXX.1080p.WEBDL.mp4")]
    [InlineData("/data/.wsync/tt7654321/72-85087.mp4")]
    [InlineData("/data/Blue Harbor/72-85087.mp4")]
    public void AnotherNameOfThatFileIsNotOneLeftBehind(string path)
        => Assert.False(IsLeftBehind(path, names: 3, linkedNow: true));

    private static bool IsLeftBehind(string path, int names, bool linkedNow)
        => TreeLinkRemovalGuard.IsLeftBehind(
            EntityFolder, path, Read(names), linkedNow ? new HashSet<FileIdentity> { Identity } : []);

    private static string EntityFolder
        => TreePathGuard.EntityFolderIn(
            TreePathGuard.TreeRootUnder(CoveRoot)!, RemoteId)!;

    private static string ComposedName
        => TreePathGuard.LinkPathIn(EntityFolder, Identity, LibraryFile)!;

    private static ProbedLink Read(int names) => new(Identity, names, LongSettled);

    private static TreeNameKept? Decide(ProbedLink? read)
        => TreeLinkRemovalGuard.Decide(
            EntityFolder, ComposedName, read, Now);
}
