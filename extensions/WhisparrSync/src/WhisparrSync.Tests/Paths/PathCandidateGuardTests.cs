using WhisparrSync.Paths;

namespace WhisparrSync.Tests.Paths;

public sealed class PathCandidateGuardTests
{
    private static readonly string[] HostRoots = ["/data", "/data2"];

    [Fact]
    public void OneTailUnderEachHostRootIsACandidate()
    {
        var reading = PathCandidateGuard.Read(
            "/media/scenes/studio/scene.mp4", ["/media"], HostRoots);

        Assert.Null(reading.Refusal);
        Assert.Equal(
            ["/data/scenes/studio/scene.mp4", "/data2/scenes/studio/scene.mp4"],
            reading.Candidates);
    }

    // Both are kept, because only the disk can settle which one holds the file.
    [Fact]
    public void NestedReportingRootsEachYieldTheirOwnTail()
    {
        var reading = PathCandidateGuard.Read(
            "/media/inner/scene.mp4", ["/media", "/media/inner"], ["/data"]);

        Assert.Null(reading.Refusal);
        Assert.Equal(["/data/inner/scene.mp4", "/data/scene.mp4"], reading.Candidates);
    }

    [Fact]
    public void ASiblingRootWhoseNameExtendsAnothersDoesNotContainIt()
    {
        Assert.Equal(
            PathCandidateRefusal.PathOutsideEveryReportedRoot,
            PathCandidateGuard.Read("/media22/scene.mp4", ["/media"], HostRoots).Refusal);

        // A path below /data is not one below /data2.
        var reading = PathCandidateGuard.Read("/media/scene.mp4", ["/media"], ["/data"]);
        Assert.Equal(["/data/scene.mp4"], reading.Candidates);
    }

    // The parent segments collapse after the join, so a check made before that would see a path
    // that still begins with the root.
    [Theory]
    [InlineData("/media/../../etc/shadow")]
    [InlineData("/media/scenes/../../../etc/shadow")]
    [InlineData("/media/./../etc/shadow")]
    public void ATraversalSegmentInTheTailProducesNoCandidateOutsideItsRoot(string reportedPath)
    {
        var reading = PathCandidateGuard.Read(reportedPath, ["/media"], HostRoots);

        Assert.All(
            reading.Candidates,
            candidate => Assert.True(
                HostRoots.Any(root => candidate.StartsWith(root + "/", StringComparison.Ordinal)),
                $"{candidate} was produced and lies under none of {string.Join(", ", HostRoots)}"));
        Assert.Equal(PathCandidateRefusal.EveryCandidateEscapedItsRoot, reading.Refusal);
        Assert.Empty(reading.Candidates);
    }

    // Without this case, refusing every path with a parent segment would pass the one above.
    [Fact]
    public void AParentSegmentThatStaysInsideItsRootIsKept()
    {
        var reading = PathCandidateGuard.Read(
            "/media/scenes/other/../studio/scene.mp4", ["/media"], ["/data"]);

        Assert.Null(reading.Refusal);
        Assert.Equal(["/data/scenes/studio/scene.mp4"], reading.Candidates);
    }

    [Fact]
    public void AnInstanceDeclaringNoRootIsItsOwnRefusal()
        => Assert.Equal(
            PathCandidateRefusal.NoReportedRoots,
            PathCandidateGuard.Read("/media/scene.mp4", [], HostRoots).Refusal);

    [Fact]
    public void AHostDeclaringNoLibraryPathIsItsOwnRefusal()
        => Assert.Equal(
            PathCandidateRefusal.NoLibraryRoots,
            PathCandidateGuard.Read("/media/scene.mp4", ["/media"], []).Refusal);

    [Fact]
    public void ABlankEntryIsNotARoot()
    {
        Assert.Equal(
            PathCandidateRefusal.NoReportedRoots,
            PathCandidateGuard.Read("/media/scene.mp4", ["", "   "], HostRoots).Refusal);
        Assert.Equal(
            PathCandidateRefusal.NoLibraryRoots,
            PathCandidateGuard.Read("/media/scene.mp4", ["/media"], ["  "]).Refusal);
    }

    // The two systems need not run on the same platform.
    [Fact]
    public void ABackslashSpelledReportResolvesAgainstAForwardSlashRoot()
    {
        var reading = PathCandidateGuard.Read(
            @"C:\Media\scenes\scene.mp4", [@"C:\media"], ["/data"]);

        Assert.Null(reading.Refusal);
        Assert.Equal(["/data/scenes/scene.mp4"], reading.Candidates);
    }

    [Fact]
    public void ALibraryOnAWindowsNetworkShareKeepsTheShareInEveryCandidate()
    {
        var reading = PathCandidateGuard.Read(
            "/media/studio/../scene.mp4", ["/media"], [@"\\nas\media"]);

        Assert.Equal(["//nas/media/scene.mp4"], reading.Candidates);
    }

    // The delivery names a path its own Whisparr cannot place, and the page shows it on a line with
    // no root.
    [Fact]
    public void APathUnderNoReportingRootIsCountedUnderNoRoot()
    {
        var reading = PathCandidateGuard.Read("/elsewhere/scene.mp4", ["/media"], HostRoots);

        Assert.Empty(reading.ReportingRoots);
        Assert.Equal("", reading.RefusalRoot);
    }

    [Fact]
    public void TheContainingReportingRootCarriesTheLine()
    {
        var reading = PathCandidateGuard.Read("/media/scenes/scene.mp4", ["/media"], HostRoots);

        Assert.Equal(["/media"], reading.ReportingRoots);
        Assert.Equal("/media", reading.RefusalRoot);
    }

    // The choice groups a count, and settles nothing about which file to import.
    [Fact]
    public void NestedReportingRootsCountUnderTheFirstTheInstanceListed()
    {
        var reading = PathCandidateGuard.Read(
            "/media/inner/scene.mp4", ["/media/inner", "/media"], ["/data"]);

        Assert.Equal(["/media/inner", "/media"], reading.ReportingRoots);
        Assert.Equal("/media/inner", reading.RefusalRoot);
    }

    [Fact]
    public void ACandidateThatIsAbsentIsNotVerified()
        => Assert.Equal(
            ["/data/scene.mp4"],
            PathCandidateGuard.Verified([Found("/data/scene.mp4", 10), Absent("/data2/scene.mp4")], 10));

    // To import one of the two would give the user no sign that the other exists.
    [Fact]
    public void TwoFilesUnderNestedCoveRootsAreBothVerified()
    {
        var reading = PathCandidateGuard.Read(
            "/media/scene.mp4", ["/media"], ["/data", "/data/inner"]);

        Assert.Equal(
            ["/data/scene.mp4", "/data/inner/scene.mp4"],
            PathCandidateGuard.Verified([.. reading.Candidates.Select(path => Found(path, 10))], 10));
    }

    [Fact]
    public void AFileOfAnotherSizeIsNotVerified()
        => Assert.Equal(
            ["/data2/scene.mp4"],
            PathCandidateGuard.Verified([Found("/data/scene.mp4", 11), Found("/data2/scene.mp4", 10)], 10));

    [Fact]
    public void APayloadCarryingNoSizeVerifiesOnPresenceAlone()
        => Assert.Equal(
            ["/data/scene.mp4"],
            PathCandidateGuard.Verified([Found("/data/scene.mp4", 999), Absent("/data2/scene.mp4")], null));

    private static ProbedCandidate Found(string path, long size)
        => new(path, new ProbedPath(true, size));

    private static ProbedCandidate Absent(string path) => new(path, new ProbedPath(false, null));
}
