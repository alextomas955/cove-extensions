using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Addressing;

// The path a reader states for a library path, where Cove does not find it by itself. Whisparr's own
// root folder and two more folders show the same files, so an answer says which of them was asked about.
public sealed class StatedLibraryPathTests
{
    private const string Stated = "/mnt/media";

    private const string AnotherStated = "/srv/media";

    // A reader who states it has settled it, so Whisparr's own root folders have no part in it. The path
    // is kept as Whisparr writes it, and what the save found out is not asked for again.
    [Fact]
    public async Task AStatedPathIsAskedAboutAloneAndThenUsed()
    {
        await using var host = await StartAsync();
        host.Whisparr.Forget();

        var saved = await SaveAsync(host, Stated + "/");
        var line = await ReadAsync(host);

        Assert.Equal(FolderMappingSaveOutcome.Stored, saved.Outcome);
        Assert.Equal((Stated, Stated), (line.Mapping, line.InstancePath));
        Assert.Equal([Stated + "/held/"], host.Whisparr.FoldersListed);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "rootfolder"));
    }

    [Fact]
    public async Task AChangedPathIsUsedAtOnceAndARemovedOneLeavesItToCoveAgain()
    {
        await using var host = await StartAsync();
        await SaveAsync(host, Stated);

        await SaveAsync(host, AnotherStated);
        Assert.Equal(AnotherStated, (await ReadAsync(host)).InstancePath);

        var removed = await SaveAsync(host, "");
        var line = await ReadAsync(host);

        Assert.Equal(FolderMappingSaveOutcome.Removed, removed.Outcome);
        Assert.Null(line.Mapping);
        Assert.Equal(WhisparrDouble.RootFolder, line.InstancePath);
    }

    // The files can move in Whisparr after the path was saved. Whisparr's own root folder still has them,
    // and is not taken in its place: the reader said where they are.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStatedPathWithoutTheFileIsNotReplacedByAnother(bool anotherFileIsThere)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await StartAsync(clock);
        await SaveAsync(host, Stated);
        var elsewhere = host.LibraryFolder + "/elsewhere";
        Directory.CreateDirectory(elsewhere + "/held");
        if (anotherFileIsThere)
        {
            await File.WriteAllTextAsync(elsewhere + "/held/scene.mp4", "another scene", Ct);
        }

        host.Whisparr.Mount(Stated, elsewhere);
        clock.Advance(TimeSpan.FromMinutes(31));

        var line = await ReadAsync(host);

        Assert.Equal((Stated, null), (line.Mapping, line.InstancePath));
        Assert.Equal(FolderAgreementRefusal.NothingResolved, line.Refusal);
        Assert.Equal([Stated + "/held/scene.mp4"], line.PathsTried);
    }

    // Two Whisparrs behind one reverse proxy differ by the path of their address alone. A slash at its end
    // makes no other Whisparr of it, so that one is not asked again.
    [Theory]
    [InlineData(WhisparrDouble.Address + "/another", null)]
    [InlineData("http://whisparr:7979/one", null)]
    [InlineData(WhisparrDouble.Address + "/one/", Stated)]
    public async Task WhereOneWhisparrHasTheFilesIsNotUsedForAnother(string address, string? found)
    {
        await using var host = await StartAsync();
        host.Whisparr.AnswersBelowAnyPath();
        await host.MoveConnectionAsync(WhisparrDouble.Address + "/one");
        await SaveAsync(host, Stated);
        host.Whisparr.Mount(Stated, host.LibraryFolder + "/elsewhere");

        await host.MoveConnectionAsync(address);

        Assert.Equal(found, (await ReadAsync(host)).InstancePath);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(MovableClock? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/held/scene.mp4");
        host.Whisparr.Mount(Stated, library);
        host.Whisparr.Mount(AnotherStated, library);
        return host;
    }

    private static Task<FolderMappingSaveResult> SaveAsync(WhisparrSyncHost host, string instancePath)
        => host.PutAsync<FolderMappingSaveResult>(
            "addressing/folder-mappings", new FolderMappingSaveRequest(host.LibraryFolder, instancePath));

    private static async Task<FolderAgreementRootLine> ReadAsync(WhisparrSyncHost host)
        => Assert.Single((await host.GetAsync<FolderAgreementView>("addressing/folder-mappings")).Roots);
}
