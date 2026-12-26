using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// What the chosen root folder decides for a studio or performer whose files are in no root folder.
public sealed class EntityRootStepTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AChosenRootFolderInsideTheLibraryRootIsTakenBeforeTheFirstOneThere()
    {
        var resolved = await FilesAtTheTopOfTheLibraryAsync(new RunWideAdd(4, "/mnt/data/series"));

        Assert.Equal("/mnt/data/series", resolved.Defaults?.RootFolderPath);
    }

    // An add could never have named a folder that is not in this library path.
    [Fact]
    public async Task AChosenRootFolderThatIsGoneFromAnotherLibraryPathDoesNotStopAnEntityWithFiles()
    {
        var resolved = await FilesAtTheTopOfTheLibraryAsync(
            new RunWideAdd(4, "/gone", RootFolderIsGone: true));

        Assert.Equal(new AddDefaults(4, "/mnt/data/films"), resolved.Defaults);
    }

    // With the chosen folder still in the instance, each of these adds names it.
    [Theory]
    [InlineData("/mnt/data/clips")]
    [InlineData("/mnt/data")]
    [InlineData("/mnt")]
    public async Task AChosenRootFolderThatIsGoneIsRefusedWhereNoOtherOneHoldsAFile(string gone)
    {
        var resolved = await FilesAtTheTopOfTheLibraryAsync(
            new RunWideAdd(4, gone, RootFolderIsGone: true));

        Assert.Equal(new Refusal(MonitorRefusalKind.ChosenRootFolderGone, gone), resolved.Refusal);
        Assert.Null(resolved.Defaults);
    }

    private static Task<AddDefaultsResolution> FilesAtTheTopOfTheLibraryAsync(RunWideAdd runWide)
        => EntityRootStep.ComposeAsync(
            runWide,
            ["/elsewhere", "/mnt/data/films", "/mnt/data/series"],
            ["/library"],
            (folder, _, _) => Task.FromResult(folder == "/library" ? 3 : 0),
            (coveRoot, _) => Task.FromResult(new AddressedFolder("/mnt/data", null, coveRoot, [])),
            TestCt);
}
