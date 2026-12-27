using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Linking;

public sealed class ReachingRootTests
{
    // A hard link cannot cross a filesystem. An instance reaching two of the library's volumes mounts
    // each under its own leading segment, so a folder is registered on the root sharing that segment
    // rather than on whichever root the instance happened to list first.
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

    // A folder on a volume no declared root sits on answers none, so nothing is registered where a
    // link would copy the file instead.
    [Fact]
    public void AFolderNoRootReachesAnswersNone()
    {
        Assert.Null(
            ReachingRoot.From(
                "/elsewhere/videos", [new("/disk1/whisparr", true)]));
    }
}
