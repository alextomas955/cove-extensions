using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Linking;

public sealed class ReachingRootTests
{
    // A hard link cannot cross a filesystem. A Whisparr that reaches two of the library's volumes
    // has each under its own first folder, so the root that shares that folder is the one to use.
    [Fact]
    public void AFolderIsRegisteredOnTheRootThatReachesItsOwnVolume()
    {
        OfferedRootFolder[] roots =
            [new("/disk1/whisparr", true), new("/disk2/whisparr", true)];

        Assert.Equal(
            "/disk2/whisparr",
            ReachingRoot.From("/disk2/library/Studio", roots));
        Assert.Equal(
            "/disk1/whisparr",
            ReachingRoot.From("/disk1/library/Studio", roots));
    }

    // Nothing is registered where a link would copy the file instead.
    [Fact]
    public void AFolderNoRootReachesAnswersNone()
    {
        Assert.Null(
            ReachingRoot.From(
                "/elsewhere/videos", [new("/disk1/whisparr", true)]));
    }
}
