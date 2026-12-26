using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The split ratios come from a measured library: 197 of 199 studios with files sit under exactly
// one root, and the two that do not split 883 to 2 and 62 to 2. The rule applies whatever the
// ratio, so the near-even case takes the same path and no threshold exists. The cases also count
// how often the agreement is asked: asking about every root would establish one per entity rather
// than one per root, which answers correctly and does not scale.
public sealed class EntityRootStepTests
{
    private const string FirstRoot = "G:/Downloads/P";

    private const string SecondRoot = "I:/Downloads/P";

    private static readonly string[] BothRoots = [FirstRoot, SecondRoot];

    private static readonly RunWideAdd RunWide = new(4, "/config/library");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A 45 to 40 split is near enough to even that a majority threshold would refuse it. Refusing
    // would leave the 45 unlinked to avoid guessing about the 40.
    [Theory]
    [InlineData(2, 883)]
    [InlineData(40, 45)]
    [InlineData(0, 12)]
    [InlineData(1, 9)]
    public async Task TheRootHoldingMostOfTheFilesIsTaken(int atFirstRoot, int atSecondRoot)
    {
        var asked = new List<string>();

        var resolved = await ResolveAsync(
            new() { [FirstRoot] = atFirstRoot, [SecondRoot] = atSecondRoot }, asked);

        Assert.Equal(Agreed(SecondRoot), resolved.Defaults?.RootFolderPath);
        Assert.Equal([SecondRoot], asked);
    }

    // The supplied order is the host's configured order. The resolution runs twice because a tie
    // broken by anything the counts do not determine could answer differently the second time.
    [Fact]
    public async Task AnExactTieTakesTheFirstRootSuppliedAndDoesSoOnEveryRun()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [FirstRoot] = 40,
            [SecondRoot] = 40,
        };

        var asked = new List<string>();

        var first = await ResolveAsync(counts, asked);
        var second = await ResolveAsync(counts, asked);

        Assert.Equal(Agreed(FirstRoot), first.Defaults?.RootFolderPath);
        Assert.Equal(Agreed(FirstRoot), second.Defaults?.RootFolderPath);
        Assert.Equal([FirstRoot, FirstRoot], asked);
    }

    // Nothing to derive a root from is a different fact from a root the instance would not agree
    // to, so this is not a refusal and the caller keeps its run-wide value.
    [Fact]
    public async Task AnEntityOwningNoFileKeepsTheRunWideRootAndIsNotRefused()
    {
        var asked = new List<string>();

        var resolved = await ResolveAsync(
            new() { [FirstRoot] = 0, [SecondRoot] = 0 }, asked);

        Assert.Equal(new AddDefaults(4, "/config/library"), resolved.Defaults);
        Assert.Equal(MonitorRefusalKind.None, resolved.Refusal.Kind);
        Assert.Empty(asked);
    }

    [Fact]
    public async Task AChosenRootThatAgreedOnNothingIsRefused()
    {
        var resolved = await EntityRootStep.ComposeAsync(
            RunWide,
            [RunWide.RootFolder],
            BothRoots,
            (coveRoot, _, _) => Task.FromResult(coveRoot == SecondRoot ? 883 : 2),
            (coveRoot, _) => Task.FromResult(
                new AddressedFolder(null, FolderAgreementRefusal.NothingResolved, coveRoot, [])),
            TestCt);

        Assert.Null(resolved.Defaults);
        Assert.Equal(MonitorRefusalKind.NoAgreedRootForThisEntity, resolved.Refusal.Kind);
    }

    // The library root /library is /mnt/data on the instance. The instance lists /elsewhere first, so
    // an answer that ignores the files shows up.
    [Theory]
    [InlineData("/mnt/data/scenes", "/mnt/data/scenes")]
    [InlineData("/mnt/data/scenes|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data/clips|/mnt/data/clips/new", "/mnt/data/clips/new")]
    [InlineData("/mnt/data", "/mnt/data")]
    [InlineData("/mnt", "/mnt")]
    [InlineData("/mnt/Data|/mnt/data", "/mnt/data")]
    [InlineData("/mnt/data/films|/mnt/data/series", "/mnt/data/films")]
    [InlineData("/mnt/data/films|/mnt/data/CLIPS", "/mnt/data/CLIPS")]
    [InlineData("/mnt/data/Clips|/mnt/data/scenes|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data-old", null)]
    public async Task TheAddNamesTheRootFolderThatHoldsMostOfTheFiles(
        string rootFolders, string? expected)
    {
        string[] files =
        [
            "/library/scenes/1", "/library/scenes/2", "/library/scenes/3", "/library/clips/4",
            "/library/clips/new/5", "/library/clips/new/6", "/library/clips/new/7", "/library/clips/new/8",
            "/library/Clips/9", "/library/Clips/10",
        ];

        var resolved = await EntityRootStep.ComposeAsync(
            RunWide,
            ["/elsewhere", .. rootFolders.Split('|')],
            ["/library"],
            (folder, ignoreCase, _) => Task.FromResult(
                files.Count(file => file.StartsWith(
                    folder + "/",
                    ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))),
            (coveRoot, _) => Task.FromResult(new AddressedFolder("/mnt/data", null, coveRoot, [])),
            TestCt);

        Assert.Equal(expected, resolved.Defaults?.RootFolderPath);
        Assert.Equal(
            expected is null
                ? new Refusal(
                    MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: "/mnt/data")
                : MonitorRefusalKind.None,
            resolved.Refusal);
    }

    // Nothing decides between the root folders inside the library root where none of them holds a file,
    // so the run-wide one is taken if it is one of them.
    [Theory]
    [InlineData("/mnt/data/series", "/mnt/data/series")]
    [InlineData("/elsewhere", "/mnt/data/films")]
    public async Task WhereNoRootFolderHoldsAFileTheRunWideOneIsTakenIfItIsInsideTheLibraryRoot(
        string runWide, string expected)
    {
        var resolved = await FilesAtTheTopOfTheLibraryAsync(new RunWideAdd(4, runWide));

        Assert.Equal(expected, resolved.Defaults?.RootFolderPath);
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

    // That library root as the instance spells it.
    private static string Agreed(string coveRoot)
        => "/on-the-instance" + coveRoot[2..].Replace('/', '-');

    // Records which roots the agreement was asked about.
    private static Task<AddDefaultsResolution> ResolveAsync(
        Dictionary<string, int> counts, List<string> asked)
        => EntityRootStep.ComposeAsync(
            RunWide,
            [RunWide.RootFolder, Agreed(FirstRoot), Agreed(SecondRoot)],
            BothRoots,
            (coveRoot, _, _) => Task.FromResult(counts[coveRoot]),
            (coveRoot, _) =>
            {
                asked.Add(coveRoot);
                return Task.FromResult(new AddressedFolder(Agreed(coveRoot), null, coveRoot, []));
            },
            TestCt);
}
