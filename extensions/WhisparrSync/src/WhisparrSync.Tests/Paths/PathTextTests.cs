using WhisparrSync.Paths;

namespace WhisparrSync.Tests.Paths;

public sealed class PathTextTests
{
    // A library keeps files directly in its root as readily as in folders under it. Containment is
    // tested against the root plus a separator, so the root does not contain itself, and a file kept
    // there resolves to no library root at all.
    [Theory]
    [InlineData("G:/Downloads/P", "G:/Downloads/P")]
    [InlineData("G:/Downloads/P/", "G:/Downloads/P")]
    [InlineData("G:/Downloads/P", "G:/Downloads/P/")]
    [InlineData("G:/Downloads/P/videos", "G:/Downloads/P")]
    public void AFolderAtOrUnderARootIsContainedByIt(string folder, string root)
        => Assert.True(PathText.IsAtOrBelow(folder, root));

    [Theory]
    [InlineData("G:/Downloads/Ported", "G:/Downloads/P")]
    [InlineData("G:/Downloads", "G:/Downloads/P")]
    [InlineData("", "G:/Downloads/P")]
    [InlineData("G:/Downloads/P", "")]
    public void AFolderBesideOrAboveARootIsNotContainedByIt(string folder, string root)
        => Assert.False(PathText.IsAtOrBelow(folder, root));

    // A Whisparr on Windows spells its folders with the other separator.
    [Theory]
    [InlineData(@"D:\Media\A Studio", "A Studio")]
    [InlineData("/media/A Studio/", "A Studio")]
    [InlineData("scene.mp4", "scene.mp4")]
    public void TheLastPartOfAPathIsReadFromEitherSpelling(string path, string leaf)
        => Assert.Equal(leaf, PathText.LeafOf(path));
}
