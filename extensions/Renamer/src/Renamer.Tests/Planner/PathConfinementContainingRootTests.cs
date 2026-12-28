using Renamer.Planner;

namespace Renamer.Tests.Planner;

public sealed class PathConfinementContainingRootTests
{
    [Fact]
    public void PathUnderARoot_ReturnsThatRoot()
        => Assert.Equal("/media", PathConfinement.ContainingRoot("/media/a/b.mkv", ["/media"]));

    [Theory]
    [InlineData("/media", "/media/video")]
    [InlineData("/media/video", "/media")]
    public void NestedRoots_LongestWins_InEitherDeclarationOrder(string first, string second)
        => Assert.Equal(
            "/media/video",
            PathConfinement.ContainingRoot("/media/video/a.mkv", [first, second]));

    [Theory]
    [MemberData(nameof(PathsWithNoContainingRoot))]
    public void NoContainingRoot_ReturnsNull(string path, string[] roots)
        => Assert.Null(PathConfinement.ContainingRoot(path, roots));

    public static TheoryData<string, string[]> PathsWithNoContainingRoot() => new()
    {
        { "/elsewhere/a.mkv", ["/media"] },
        { "/media/a.mkv", [] },
        { "/elsewhere/a.mkv", ["", "   "] }, // blank entries are ignored
        { "/mediaEvil/a.mkv", ["/media"] }, // a sibling with the same prefix
    };

    [Fact]
    public void TheAnswerIsTheNormalizedEntry_NotTheOneSupplied()
    {
        // The options conversion stores this, and the panel looks it up in Cove's list of library paths.
        Assert.Equal(
            "D:/media",
            PathConfinement.ContainingRoot("D:/media/a.mkv", [@"D:\media\"]));
    }
}
