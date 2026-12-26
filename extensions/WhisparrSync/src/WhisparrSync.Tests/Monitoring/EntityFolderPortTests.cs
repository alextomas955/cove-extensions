using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// A library reaches millions of files, so the answers are checked at a size larger than a plausible
// row cap. A capped read would drop folders and answer with no error.
public sealed class EntityFolderPortTests
{
    // A library root spelled the way the host stores one.
    private const string FirstRoot = "G:/Downloads/P";

    private const string SecondRoot = "I:/Downloads/P";

    // Larger than a row cap would plausibly be written at.
    private const int FolderCount = 64;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AStudioSplitAcrossTwoRootsAnswersEachRootsOwnCount()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFileAsync(studioId, FirstRoot + "/Vixen/2025");
        await host.SeedStudioFileAsync(studioId, FirstRoot + "/Vixen/2026");
        await host.SeedStudioFileAsync(studioId, SecondRoot + "/Vixen/2026");

        Assert.Equal(2, await CountUnder(host, WhisparrEntityKind.Studio, studioId, FirstRoot));
        Assert.Equal(1, await CountUnder(host, WhisparrEntityKind.Studio, studioId, SecondRoot));
    }

    // The two roots share a name prefix on purpose: a count taken without the root's trailing
    // separator answers three for the shorter root.
    [Fact]
    public async Task ASiblingSharingTheRootsNamePrefixCountsUnderNeitherRoot()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFileAsync(studioId, "/library/vixen/2026");
        await host.SeedStudioFileAsync(studioId, "/library/vixen-classics/2026");
        await host.SeedStudioFileAsync(studioId, "/library/vixen-classics/2025");

        Assert.Equal(
            1, await CountUnder(host, WhisparrEntityKind.Studio, studioId, "/library/vixen"));
        Assert.Equal(
            2,
            await CountUnder(host, WhisparrEntityKind.Studio, studioId, "/library/vixen-classics"));
    }

    // The library stores the forward-slash form, and a host configured on Windows names its roots
    // the other way, so a count comparing the two as typed would answer zero for every studio.
    [Fact]
    public async Task ARootSpelledWithBackslashesStillCountsItsFiles()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFileAsync(studioId, FirstRoot + "/Vixen/2026");

        Assert.Equal(
            1,
            await CountUnder(host, WhisparrEntityKind.Studio, studioId, @"G:\Downloads\P"));
    }

    // The accented letters are ones the database's upper() can leave as they are.
    [Fact]
    public async Task OnlyACountThatIgnoresCaseReachesAFolderSpelledInAnotherCase()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedVideoWithFilesAsync(studioId, FirstRoot + "/Vidéos à voir/2026");
        var typed = FirstRoot + "/vidéos à voir";

        Assert.Equal(0, await CountUnder(host, WhisparrEntityKind.Studio, studioId, typed));
        Assert.Equal(0, await CountVideoUnder(host, videoId, typed));
        Assert.Equal(
            1, await CountUnder(host, WhisparrEntityKind.Studio, studioId, typed, ignoreCase: true));
        Assert.Equal(1, await CountVideoUnder(host, videoId, typed, ignoreCase: true));
    }

    // Both kinds are seeded in one library under one root, so an arm reading the other kind's table
    // finds rows rather than nothing.
    [Fact]
    public async Task NeitherKindCountsTheOthersFiles()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var performerId = await host.SeedPerformerAsync(null, null);
        await host.SeedStudioFileAsync(studioId, FirstRoot + "/Vixen/2026");
        await host.SeedPerformerFileAsync(performerId, FirstRoot + "/Vixen/2025");
        await host.SeedPerformerFileAsync(performerId, FirstRoot + "/Vixen/2026");

        Assert.Equal(1, await CountUnder(host, WhisparrEntityKind.Studio, studioId, FirstRoot));
        Assert.Equal(
            2, await CountUnder(host, WhisparrEntityKind.Performer, performerId, FirstRoot));
    }

    [Fact]
    public async Task AnIdBelowOneCountsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedStudioFileAsync(
            await host.SeedStudioAsync(null, null), FirstRoot + "/Vixen/2026");

        Assert.Equal(0, await CountUnder(host, WhisparrEntityKind.Studio, 0, FirstRoot));
        Assert.Equal(0, await CountUnder(host, WhisparrEntityKind.Performer, -1, FirstRoot));
    }

    [Fact]
    public async Task AKindThisProductDoesNotExpressFaultsTheCount()
    {
        await using var host = await MonitorHost.CreateAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => CountUnder(host, (WhisparrEntityKind)(-1), 1, FirstRoot));
    }

    // A blank root, if counted, would match every file in the library.
    [Fact]
    public async Task ABlankRootIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);

        await Assert.ThrowsAsync<ArgumentException>(
            () => CountUnder(host, WhisparrEntityKind.Studio, studioId, "   "));
    }

    // Two files per folder, so a count of the studio's folders answers half the number and a count
    // capped at fewer rows answers less than that. Either would send a scene to the wrong root.
    [Fact]
    public async Task EveryFileUnderTheRootIsCountedRatherThanEveryFolder()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFilesAsync(studioId, YearFolders(FirstRoot), perFolder: 2);

        Assert.Equal(
            FolderCount * 2, await CountUnder(host, WhisparrEntityKind.Studio, studioId, FirstRoot));
    }

    [Fact]
    public async Task AVideoSplitAcrossTwoRootsAnswersEachRootsOwnCount()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedVideoWithFilesAsync(
            studioId, FirstRoot + "/Vixen/2025", FirstRoot + "/Vixen/2026", SecondRoot + "/Vixen");

        Assert.Equal(2, await CountVideoUnder(host, videoId, FirstRoot));
        Assert.Equal(1, await CountVideoUnder(host, videoId, SecondRoot));
    }

    // The two videos share a studio on purpose: a count narrowed by the studio rather than by the
    // video answers both videos' files and would send a scene to the wrong root.
    [Fact]
    public async Task OneVideosCountHoldsNoneOfAnothersFiles()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedVideoWithFilesAsync(studioId, SecondRoot + "/Vixen");
        await host.SeedVideoWithFilesAsync(
            studioId, FirstRoot + "/Vixen/2025", FirstRoot + "/Vixen/2026");

        Assert.Equal(0, await CountVideoUnder(host, videoId, FirstRoot));
        Assert.Equal(1, await CountVideoUnder(host, videoId, SecondRoot));
    }

    // A video id below one counts nothing rather than every file in the library.
    [Fact]
    public async Task AVideoIdBelowOneCountsNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedVideoWithFilesAsync(
            await host.SeedStudioAsync(null, null), FirstRoot + "/Vixen/2026");

        Assert.Equal(0, await CountVideoUnder(host, 0, FirstRoot));
        Assert.Equal(0, await CountVideoUnder(host, -1, FirstRoot));
    }

    [Fact]
    public async Task ABlankRootIsRefusedForAVideo()
    {
        await using var host = await MonitorHost.CreateAsync();
        var videoId = await host.SeedVideoWithFilesAsync(
            await host.SeedStudioAsync(null, null), FirstRoot + "/Vixen/2026");

        await Assert.ThrowsAsync<ArgumentException>(() => CountVideoUnder(host, videoId, "   "));
    }

    // A fixed-width name, so the order the read answers in is the order seeded.
    private static IEnumerable<string> YearFolders(string root)
    {
        for (var year = 1900; year < 1900 + FolderCount; year++)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{root}/{year}");
        }
    }

    private static Task<int> CountUnder(
        MonitorHost host, WhisparrEntityKind kind, int coveId, string coveRoot, bool ignoreCase = false)
        => host.Folders.FilesUnderAsync(kind, coveId, coveRoot, ignoreCase, TestCt);

    private static Task<int> CountVideoUnder(
        MonitorHost host, int videoId, string coveRoot, bool ignoreCase = false)
        => host.Folders.VideoFilesUnderAsync(videoId, coveRoot, ignoreCase, TestCt);
}
