using WhisparrSync.Paths;

namespace WhisparrSync.Tests.Paths;

public sealed class PathTextTests
{
    // Containment is tested against the root plus a separator, so a file kept in the root itself
    // needs a rule of its own.
    [Theory]
    [InlineData("D:/Media", "D:/Media")]
    [InlineData("D:/Media/", "D:/Media")]
    [InlineData("D:/Media", "D:/Media/")]
    [InlineData("D:/Media/videos", "D:/Media")]
    public void AFolderAtOrUnderARootIsContainedByIt(string folder, string root)
        => Assert.True(PathText.IsAtOrBelow(folder, root));

    [Theory]
    [InlineData("D:/Mediated", "D:/Media")]
    [InlineData("D:/", "D:/Media")]
    [InlineData("", "D:/Media")]
    [InlineData("D:/Media", "")]
    public void AFolderBesideOrAboveARootIsNotContainedByIt(string folder, string root)
        => Assert.False(PathText.IsAtOrBelow(folder, root));

    [Theory]
    [InlineData(@"D:\Media\Blue Harbor", "d:/media/blue harbor", true)]
    [InlineData(@"\\NAS\Media", "//nas/media", true)]
    [InlineData("//nas/media", @"\\NAS\Media", true)]
    [InlineData("/data/Blue Harbor", "/data/blue harbor", false)]
    public void LetterCaseTellsTwoFoldersApartOnlyOffWindows(string path, string other, bool same)
        => Assert.Equal(same, PathText.IsSame(path, other));

    // A Whisparr on Windows spells its folders with the other separator.
    [Theory]
    [InlineData(@"D:\Media\A Studio", "A Studio")]
    [InlineData("/media/A Studio/", "A Studio")]
    [InlineData("scene.mp4", "scene.mp4")]
    public void TheLastPartOfAPathIsReadFromEitherSpelling(string path, string leaf)
        => Assert.Equal(leaf, PathText.LeafOf(path));
}
