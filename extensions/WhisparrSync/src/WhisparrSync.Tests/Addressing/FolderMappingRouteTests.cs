using System.Net;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Addressing;

// What the settings page says about each library path, and what it stores of the path a reader states.
public sealed class FolderMappingRouteTests
{
    // Where Whisparr reaches a library path that is under none of its root folders.
    private const string Elsewhere = "/mnt/media";

    [Fact]
    public async Task EveryLibraryPathHasALineInCovesOrderWithThePathWhisparrReachesItAt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var empty = host.AddLibraryFolder(Elsewhere);
        var library = await AddLibraryAsync(host, WhisparrDouble.RootFolder);

        var lines = await ReadAsync(host);

        Assert.Equal([empty, library], lines.Select(line => line.Root));
        Assert.Equal(
            (LibraryPathState.NoScannedVideo, null, FolderAgreementRefusal.NoFileToProbeWith),
            (lines[0].State, lines[0].InstancePath, lines[0].Refusal));
        Assert.Equal(
            (LibraryPathState.Found, WhisparrDouble.RootFolder, null, null),
            (lines[1].State, lines[1].InstancePath, lines[1].Mapping, lines[1].Refusal));
        Assert.Empty(lines[1].PathsTried);
    }

    // A library path Whisparr has nothing to do with is not a mistake. It asks for a path, or for a
    // scan, only once a run needed it or a reader stated one.
    [Theory]
    [InlineData(true, false, false, LibraryPathState.NotFoundInWhisparr)]
    [InlineData(true, true, false, LibraryPathState.NeedsPath)]
    [InlineData(true, false, true, LibraryPathState.NeedsPath)]
    [InlineData(false, false, false, LibraryPathState.NoScannedVideo)]
    [InlineData(false, true, false, LibraryPathState.NeedsScannedVideo)]
    [InlineData(false, false, true, LibraryPathState.NeedsScannedVideo)]
    public async Task ALibraryPathWhisparrDoesNotHaveAsksForSomethingOnlyWhereItIsNeeded(
        bool scanned, bool refusedBefore, bool stated, LibraryPathState expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = scanned ? await AddLibraryAsync(host, Elsewhere) : host.AddLibraryFolder(Elsewhere);
        await StoreAsync(host, library, refusedBefore, stated ? "/nowhere" : null);

        var line = Assert.Single(await ReadAsync(host));

        Assert.Equal((expected, null), (line.State, line.InstancePath));
        Assert.Equal(stated ? "/nowhere" : null, line.Mapping);
        Assert.Equal(
            scanned ? FolderAgreementRefusal.NothingResolved : FolderAgreementRefusal.NoFileToProbeWith,
            line.Refusal);
        Assert.Equal(scanned, line.PathsTried.Count > 0);
    }

    // Both root folders have the file, so only a person can say which is meant.
    [Fact]
    public async Task ALibraryPathThatFitsTwoPathsAsksForOne()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, WhisparrDouble.RootFolder);
        host.Whisparr.HoldsRootFolder("/archive");
        host.Whisparr.Mount("/archive", library);

        var line = Assert.Single(await ReadAsync(host));

        Assert.Equal(
            (LibraryPathState.NeedsPath, FolderAgreementRefusal.MoreThanOneResolved), (line.State, line.Refusal));
    }

    [Theory]
    [InlineData("[]", LibraryPathState.NotFoundInWhisparr)]
    [InlineData("{}", LibraryPathState.NotRead)]
    public async Task ARootFolderListThatCouldNotBeReadIsToldApartFromAnEmptyOne(
        string answer, LibraryPathState expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddLibraryAsync(host, Elsewhere);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "rootfolder")
            ? WhisparrDouble.Json(HttpStatusCode.OK, answer)
            : null;

        Assert.Equal(expected, Assert.Single(await ReadAsync(host)).State);
    }

    // One odd row takes nothing from the rows beside it.
    [Theory]
    [InlineData("rootfolder", """[{"path":7},{"path":"/config/library","accessible":true}]""")]
    [InlineData("filesystem", """{"files":[{"path":7,"size":1},{"path":"/config/library/held/scene.mp4","size":SIZE}]}""")]
    public async Task ARowWithANumberAsItsPathLeavesTheOtherRowsRead(string route, string answer)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, WhisparrDouble.RootFolder);
        var size = new FileInfo(library + "/held/scene.mp4").Length;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route)
            ? WhisparrDouble.Json(
                HttpStatusCode.OK,
                answer.Replace("SIZE", $"{size}", StringComparison.Ordinal))
            : null;

        var line = Assert.Single(await ReadAsync(host));

        Assert.Equal((LibraryPathState.Found, WhisparrDouble.RootFolder), (line.State, line.InstancePath));
    }

    // Each request to a Whisparr that is off waits out the same timeout, so one folder is enough. The
    // stated paths make each folder ask for itself and not for the root folder list they share.
    [Fact]
    public async Task AWhisparrThatIsOffIsAskedAboutOneFolderAndEveryLineKeepsItsStatedPath()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await StoreAsync(host, await AddLibraryAsync(host, Elsewhere), stated: Elsewhere);
        await StoreAsync(host, await AddLibraryAsync(host, "/mnt/second"), stated: "/mnt/second");
        host.Whisparr.Unreachable = true;

        var lines = await ReadAsync(host);

        Assert.Equal([Elsewhere, "/mnt/second"], lines.Select(line => line.Mapping));
        Assert.All(lines, line => Assert.Equal((LibraryPathState.NotRead, null), (line.State, line.InstancePath)));
        Assert.Single(host.Whisparr.Requests
            .Where(sent => sent.Is(HttpMethod.Get, "filesystem"))
            .Select(sent => sent.Query("path"))
            .Distinct());
    }

    [Fact]
    public async Task ACoveWithNoConnectionListsItsLibraryPathsAndChecksNoPath()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var library = await AddLibraryAsync(host, Elsewhere);

        var line = Assert.Single(await ReadAsync(host));
        var saved = await SaveAsync(host, library, Elsewhere);

        Assert.Equal((library, LibraryPathState.NotRead), (line.Root, line.State));
        Assert.Equal(FolderMappingSaveOutcome.NotConfigured, saved.Outcome);
        Assert.Empty(host.Whisparr.Requests);
    }

    // Cove keeps a library path as it was typed. The stated path is stored without the separator.
    [Fact]
    public async Task ALibraryPathWrittenWithAndWithoutATrailingSeparatorIsOneLineWithItsStatedPath()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, Elsewhere);
        host.Configuration.CovePaths.Insert(0, new CovePath { Path = library + "/" });
        await SaveAsync(host, library, Elsewhere);

        var line = Assert.Single(await ReadAsync(host));

        Assert.Equal(
            (library + "/", LibraryPathState.Found, Elsewhere), (line.Root, line.State, line.Mapping));
    }

    // A refusal for a path that was taken out of Cove leaves the reader nothing to correct. A stated
    // path is still stored, and its line is where the reader removes it.
    [Fact]
    public async Task AFolderNoLongerInTheLibraryHasALineOnlyWhereAPathIsStoredForIt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, WhisparrDouble.RootFolder);
        await StoreAsync(host, "H:/Refused", refusedBefore: true);
        await StoreAsync(host, "H:/Stated", stated: Elsewhere);

        var lines = await ReadAsync(host);

        Assert.Equal([library, "H:/Stated"], lines.Select(line => line.Root));
        Assert.Equal(
            (LibraryPathState.NoLongerALibraryPath, null, Elsewhere, null),
            (lines[1].State, lines[1].InstancePath, lines[1].Mapping, lines[1].Refusal));
        Assert.Empty(lines[1].PathsTried);

        Assert.Equal(FolderMappingSaveOutcome.Removed, (await SaveAsync(host, "H:/Stated", "  ")).Outcome);
        Assert.Equal([library], (await ReadAsync(host)).Select(line => line.Root));
    }

    // The next check would clear the refusal too. The page is read again at once, and a refusal left in
    // place would ask for the path that was just stored.
    [Fact]
    public async Task ASaveThatWorkedStoresThePathAndClearsWhatTheLastRunRefused()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, Elsewhere);
        await StoreAsync(host, library, refusedBefore: true);

        var saved = await SaveAsync(host, library, Elsewhere);

        Assert.Equal((FolderMappingSaveOutcome.Stored, null), (saved.Outcome, saved.Refusal));
        var stored = (await host.StoredOptionsAsync()).InstanceSettings;
        Assert.Equal(Elsewhere, Assert.Single(stored.OutboundMappings).InstanceRoot);
        Assert.Empty(stored.OutboundRefusals);
    }

    // A save that took the reader's word could not tell these from a path that works. The folder is
    // there in each case, and a file of the same name and another length is a second library.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APathWithoutTheFileIsNotStoredAndTheAnswerNamesWhatWasTried(bool anotherFileIsThere)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, WhisparrDouble.RootFolder);
        Directory.CreateDirectory(library + "/other/held");
        if (anotherFileIsThere)
        {
            await File.WriteAllTextAsync(library + "/other/held/scene.mp4", "another", Ct);
        }

        var saved = await SaveAsync(host, library, WhisparrDouble.RootFolder + "/other");

        Assert.Equal(
            (FolderMappingSaveOutcome.Refused, FolderAgreementRefusal.NothingResolved),
            (saved.Outcome, saved.Refusal));
        Assert.Equal([WhisparrDouble.RootFolder + "/other/held/scene.mp4"], saved.Tried);
        Assert.Empty((await host.StoredOptionsAsync()).InstanceSettings.OutboundMappings);
    }

    [Fact]
    public async Task APathForAFolderThatIsNoLibraryPathIsNotStored()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await AddLibraryAsync(host, Elsewhere);

        var saved = await SaveAsync(host, library + "/held", Elsewhere + "/held");

        Assert.Equal(FolderMappingSaveOutcome.NotALibraryRoot, saved.Outcome);
        Assert.Empty((await host.StoredOptionsAsync()).InstanceSettings.OutboundMappings);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> AddLibraryAsync(WhisparrSyncHost host, string instancePath)
    {
        var library = host.AddLibraryFolder(instancePath);
        await host.AddFileAsync(library + "/held/scene.mp4");
        return library;
    }

    private static async Task<IReadOnlyList<FolderAgreementRootLine>> ReadAsync(WhisparrSyncHost host)
        => (await host.GetAsync<FolderAgreementView>("addressing/folder-mappings")).Roots;

    private static Task<FolderMappingSaveResult> SaveAsync(
        WhisparrSyncHost host, string coveRoot, string instancePath)
        => host.PutAsync<FolderMappingSaveResult>(
            "addressing/folder-mappings", new FolderMappingSaveRequest(coveRoot, instancePath));

    // What a run's refusal and a path stated earlier leave in the settings.
    private static async Task StoreAsync(
        WhisparrSyncHost host, string root, bool refusedBefore = false, string? stated = null)
    {
        var stored = await host.StoredOptionsAsync();
        var settings = stored.InstanceSettings;
        await host.StoreOptionsAsync(stored with
        {
            InstanceSettings = settings with
            {
                OutboundRefusals = refusedBefore
                    ? [.. settings.OutboundRefusals, new() { Root = root, Refusal = FolderAgreementRefusal.NothingResolved }]
                    : settings.OutboundRefusals,
                OutboundMappings = stated is null
                    ? settings.OutboundMappings
                    : [.. settings.OutboundMappings, new() { CoveRoot = root, InstanceRoot = stated }],
            },
        });
    }
}
