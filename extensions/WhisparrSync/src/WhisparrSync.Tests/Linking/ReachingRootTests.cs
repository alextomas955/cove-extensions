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
            [new("/i/cove-dev/whisparr/library", true), new("/g/tmp/whisparr-library", true)];

        Assert.Equal(
            "/g/tmp/whisparr-library",
            ReachingRoot.From("/g/Downloads/P/videos/Studio", roots));
        Assert.Equal(
            "/i/cove-dev/whisparr/library",
            ReachingRoot.From("/i/Downloads/P/videos/Studio", roots));
    }

    // A folder on a volume no declared root sits on answers none, so nothing is registered where a
    // link would copy the file instead.
    [Fact]
    public void AFolderNoRootReachesAnswersNone()
    {
        Assert.Null(
            ReachingRoot.From(
                "/elsewhere/videos", [new("/i/cove-dev/whisparr/library", true)]));
    }
}
