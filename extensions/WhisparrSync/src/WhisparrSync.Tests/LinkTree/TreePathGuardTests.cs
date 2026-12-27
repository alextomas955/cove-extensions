using WhisparrSync.LinkTree;

namespace WhisparrSync.Tests.LinkTree;

// Pure throughout, so every branch is reachable here and none of it needs a disk.
public sealed class TreePathGuardTests
{
    private const string CoveRoot = "/data";
    private static readonly FileIdentity Scene = new(114, 544903);

    [Fact]
    public void TheTreeIsAtTheTopOfACoveRoot()
        => Assert.Equal("/data/.wsync", TreePathGuard.TreeRootUnder(CoveRoot));

    [Fact]
    public void AnIdentifierAFolderNameCanCarryIsTheFolderName()
    {
        Assert.Equal(
            "/data/.wsync/tt1234567",
            TreePathGuard.EntityFolderIn("/data/.wsync", "tt1234567"));
    }

    [Fact]
    public void AnIdentifierAFolderNameCannotCarryIsReplacedAndMarked()
    {
        var folder = TreePathGuard.EntityFolderIn("/data/.wsync", "studio/one:two");

        Assert.NotNull(folder);
        var name = folder["/data/.wsync/".Length..];
        Assert.StartsWith("studio-one-two-", name, StringComparison.Ordinal);
        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain(':', name);
    }

    // Two entities sharing a folder would attach each other's files to each other.
    [Theory]
    [InlineData("studio/one", "studio:one")]
    [InlineData("a.b", "a b")]
    public void TwoIdentifiersThatSpellAlikeOnceReplacedStillLandApart(string first, string second)
        => Assert.NotEqual(
            TreePathGuard.EntityFolderIn("/data/.wsync", first),
            TreePathGuard.EntityFolderIn("/data/.wsync", second));

    [Fact]
    public void TwoLongIdentifiersDifferingPastTheCapStillLandApart()
    {
        var shared = new string('a', 200);

        Assert.NotEqual(
            TreePathGuard.EntityFolderIn("/data/.wsync", shared + "one"),
            TreePathGuard.EntityFolderIn("/data/.wsync", shared + "two"));
    }

    // A folder name the platform reads as the folder above or as the folder itself would put an
    // entity's links loose in the tree root, where nothing identifies whose they are.
    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public void AnIdentifierNamingAFolderRatherThanASpellingGetsOneOfItsOwn(string remoteId)
    {
        var folder = TreePathGuard.EntityFolderIn("/data/.wsync", remoteId);

        Assert.NotNull(folder);
        Assert.StartsWith("/data/.wsync/", folder, StringComparison.Ordinal);
        Assert.NotEqual("/data/.wsync", folder);
    }

    [Fact]
    public void ALinkIsNamedForTheIdentityOfTheFileAndKeepsItsExtension()
    {
        var first = TreePathGuard.LinkPathIn(
            "/data/.wsync/tt1234567", Scene, "/data/studio/Scene Title (2019).mp4");
        var renamed = TreePathGuard.LinkPathIn(
            "/data/.wsync/tt1234567", Scene, "/data/elsewhere/Something Else.mp4");

        Assert.Equal("/data/.wsync/tt1234567/72-85087.mp4", first);
        Assert.Equal(first, renamed);
    }

    [Fact]
    public void ALinkPathThatWouldLeaveItsFolderIsRefused()
        => Assert.Null(TreePathGuard.LinkPathIn("..", Scene, "/data/studio/scene.mp4"));

    [Fact]
    public void ANameSpellingTheIdentityOfTheFileAtItIsOneThisExtensionComposed()
        => Assert.True(TreePathGuard.IsComposedName("72-85087.mp4", Scene));

    // A filesystem that reports a new volume number after a restart leaves every earlier link
    // spelling the old one. Such a link is still removed once it is the file's only name.
    [Fact]
    public void ANameSpellingAnEarlierVolumeNumberIsStillOneThisExtensionComposed()
        => Assert.True(TreePathGuard.IsComposedName("3d-85087.mp4", Scene));

    // The spelling cannot be forged, because it is checked against the identity of the file the
    // name actually holds. This is what decides whether a name may be removed.
    [Theory]
    [InlineData("72-85088.mp4")]
    [InlineData("Scene Title (2019).mp4")]
    [InlineData("72-85087")]
    public void ANameAnythingElseLeftIsNotOneThisExtensionComposed(string name)
        => Assert.False(TreePathGuard.IsComposedName(name, Scene));

    [Theory]
    [InlineData("/data/.wsync/tt1234567/72-85087.mp4")]
    [InlineData("/data2/.wsync/studio/72-85087.mp4")]
    public void APathBelowATreeIsInsideATree(string path)
        => Assert.True(TreePathGuard.IsInsideATree(path, ["/data", "/data2"]));

    // A tree is at the top of a Cove root and nowhere else, so a reader's own folder of that name
    // is a library folder like any other.
    [Theory]
    [InlineData("/data/studio/.wsync/scene.mp4")]
    [InlineData("/data/studio/scene.mp4")]
    [InlineData("/elsewhere/.wsync/scene.mp4")]
    [InlineData("/data/.wsync-other/scene.mp4")]
    public void APathAnywhereElseIsNotInsideATree(string path)
        => Assert.False(TreePathGuard.IsInsideATree(path, ["/data", "/data2"]));

    [Fact]
    public void TheIgnoreFileSitsAtTheTreeRoot()
        => Assert.Equal("/data/.wsync/.coveignore", TreePathGuard.IgnoreFileIn("/data/.wsync"));
}
