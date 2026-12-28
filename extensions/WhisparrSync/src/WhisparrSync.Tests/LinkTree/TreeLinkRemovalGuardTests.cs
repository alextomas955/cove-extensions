using WhisparrSync.LinkTree;

namespace WhisparrSync.Tests.LinkTree;

// A wrong answer here would delete the user's media.
public sealed class TreeLinkRemovalGuardTests
{
    private const string CoveRoot = "/data";
    private const string RemoteId = "tt1234567";
    private const string LibraryFile = "/data/Blue Harbor/a scene the reader named.mp4";

    private static readonly FileIdentity Identity = new(114, 544903);

    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // Long enough ago that a case about the name is never also a case about the time.
    private static readonly DateTimeOffset LongSettled =
        Now - TimeSpan.FromDays(30);

    [Fact]
    public void ANameThisExtensionComposedWhoseFileCarriesNoOtherNameMayBeRemoved()
    {
        var verdict = Decide(Read(names: 1));

        Assert.Null(verdict);
    }

    // A file Whisparr downloaded into the folder, and one the user put there. The name in the
    // folder is the only one the file has.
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

    // Two names say that the library's own name is still there, whoever renamed the file.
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

    // A pass that composed the wrong folder would otherwise empty the folder beside it.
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

    // Windows cannot read a folder in there as a file.
    [Theory]
    [InlineData("Extras")]
    [InlineData("Studio-Name.mp4")]
    [InlineData("72-.mp4")]
    public void ANameThatIsNoLinksIsNotSaidToWaitWhereItCouldNotBeRead(string name)
        => Assert.Equal(
            TreeNameKept.NotComposedHere,
            TreeLinkRemovalGuard.Decide(EntityFolder, EntityFolder + "/" + name, read: null, Now));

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
