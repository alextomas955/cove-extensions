using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

public sealed class FolderMappingRouteTests
{
    // A Windows library root and a Linux instance path: the instance does not share Cove's machine.
    private const string CoveRoot = "G:/Downloads/P";

    private const string Mapping = "/mnt/media";

    private const long SampleSize = 41;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A library path Cove has scanned nothing under.
    private const string EmptyRoot = "H:/New";

    [Fact]
    public async Task EveryLibraryPathHasALineInCovesOrderWithThePathWhisparrReachesItAt()
    {
        await using var library = await Library.CreateAsync(roots: [EmptyRoot, CoveRoot]);
        library.RootFolders = $$"""[{"id":1,"path":"{{Mapping}}"}]""";

        var lines = (await library.Host.ReadFolderMappingsAsync()).Roots;

        Assert.Equal([EmptyRoot, CoveRoot], lines.Select(line => line.Root));
        Assert.Equal(LibraryPathState.NoScannedVideo, lines[0].State);
        Assert.Equal(FolderAgreementRefusal.NoFileToProbeWith, lines[0].Refusal);
        Assert.Null(lines[0].InstancePath);
        Assert.Equal(LibraryPathState.Found, lines[1].State);
        Assert.Equal(Mapping, lines[1].InstancePath);
        Assert.Null(lines[1].Mapping);
        Assert.Null(lines[1].Refusal);
        Assert.Empty(lines[1].PathsTried);
    }

    // The file is found through the library's own files, and a caller who may not see them is
    // answered none with no error.
    [Fact]
    public async Task TheReadComparesTheLibraryAsSystem()
    {
        await using var library = await Library.CreateAsync();

        await library.Host.ReadFolderMappingsAsync();

        Assert.Equal([PrincipalKind.System], library.Askers.Distinct());
    }

    // A library path Whisparr has nothing to do with is not a mistake. It asks for a path only once
    // a check or a run needed it.
    [Theory]
    [InlineData(false, false, LibraryPathState.NotFoundInWhisparr)]
    [InlineData(true, false, LibraryPathState.NeedsPath)]
    [InlineData(false, true, LibraryPathState.NeedsPath)]
    public async Task ALibraryPathWhisparrDoesNotHaveAsksForAPathOnlyWhereOneIsNeeded(
        bool refusedBefore, bool stated, LibraryPathState expected)
    {
        await using var library = await Library.CreateAsync(Holding.Nothing);
        await library.StoreAsync(CoveRoot, refusedBefore, stated ? Mapping : null);

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(expected, line.State);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, line.Refusal);
        Assert.Null(line.InstancePath);
        Assert.Equal(stated ? Mapping : null, line.Mapping);
        Assert.NotEmpty(line.PathsTried);
    }

    [Theory]
    [InlineData(false, false, LibraryPathState.NoScannedVideo)]
    [InlineData(true, false, LibraryPathState.NeedsScannedVideo)]
    [InlineData(false, true, LibraryPathState.NeedsScannedVideo)]
    public async Task ALibraryPathWithNoScannedVideoNeedsOneOnlyWhereItsPathIsNeeded(
        bool refusedBefore, bool stated, LibraryPathState expected)
    {
        await using var library = await Library.CreateAsync(roots: [EmptyRoot]);
        await library.StoreAsync(EmptyRoot, refusedBefore, stated ? Mapping : null);

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(expected, line.State);
        Assert.Equal(FolderAgreementRefusal.NoFileToProbeWith, line.Refusal);
    }

    // Both root folders hold a file of that name and size, so only a person can say which is meant.
    [Fact]
    public async Task ALibraryPathThatFitsTwoPathsAsksForOne()
    {
        await using var library = await Library.CreateAsync();
        library.RootFolders = $$"""[{"id":1,"path":"{{Mapping}}"},{"id":2,"path":"/data"}]""";
        library.Hold("/data");

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(LibraryPathState.NeedsPath, line.State);
        Assert.Equal(FolderAgreementRefusal.MoreThanOneResolved, line.Refusal);
    }

    [Theory]
    [InlineData("[]", LibraryPathState.NotFoundInWhisparr, FolderAgreementRefusal.InstanceDeclaresNoRoot)]
    [InlineData("{}", LibraryPathState.NotRead, FolderAgreementRefusal.ProbeCouldNotBeRead)]
    public async Task ARootFolderListThatCouldNotBeReadIsToldApartFromAnEmptyOne(
        string rootFolders, LibraryPathState state, FolderAgreementRefusal refusal)
    {
        await using var library = await Library.CreateAsync();
        library.RootFolders = rootFolders;

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(state, line.State);
        Assert.Equal(refusal, line.Refusal);
    }

    // Each request to an instance that is down waits out the same timeout, so one folder is enough. The
    // stated paths make each folder ask on its own account rather than through the root folder list.
    [Fact]
    public async Task AWhisparrThatDoesNotAnswerIsAskedAboutOneFolderAndEveryLineKeepsItsStatedPath()
    {
        const string secondRoot = "I:/Downloads/P";
        await using var library = await Library.CreateAsync(roots: [CoveRoot, secondRoot]);
        await library.SeedAsync(secondRoot);
        await library.StoreAsync(CoveRoot, refusedBefore: false, Mapping);
        await library.StoreAsync(secondRoot, refusedBefore: false, "/mnt/second");
        library.Answers = false;

        var lines = (await library.Host.ReadFolderMappingsAsync()).Roots;

        Assert.Equal([CoveRoot, secondRoot], lines.Select(line => line.Root));
        Assert.All(lines, line =>
        {
            Assert.Equal(LibraryPathState.NotRead, line.State);
            Assert.Null(line.InstancePath);
        });
        Assert.Equal([Mapping, "/mnt/second"], lines.Select(line => line.Mapping));
        Assert.Single(library.Host.Bytes!.Targets
            .Where(target => target.Contains("/filesystem", StringComparison.Ordinal))
            .Distinct());
    }

    [Fact]
    public async Task ACoveWithNoConnectionListsItsLibraryPathsWithNoPath()
    {
        await using var host = await MonitorHost.CreateAsync(
            apiKey: null, libraryConfig: Serving(CoveRoot));

        var line = Assert.Single((await host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(CoveRoot, line.Root);
        Assert.Equal(LibraryPathState.NotRead, line.State);
        Assert.Empty(host.Client.Verbs);
    }

    // Cove keeps a library path as it was typed. The stated path is stored without the separator.
    [Fact]
    public async Task ALibraryPathWrittenWithAndWithoutATrailingSeparatorIsOneLineWithItsStatedPath()
    {
        await using var library = await Library.CreateAsync(roots: [CoveRoot + "/", CoveRoot]);
        await library.StoreAsync(CoveRoot, refusedBefore: false, Mapping);

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(CoveRoot + "/", line.Root);
        Assert.Equal(Mapping, line.Mapping);
        Assert.Equal(LibraryPathState.Found, line.State);
    }

    [Fact]
    public async Task AStatedPathThatWorksIsThePathInForce()
    {
        await using var library = await Library.CreateAsync();
        await library.Host.SaveFolderMappingAsync(CoveRoot, Mapping);

        var line = Assert.Single((await library.Host.ReadFolderMappingsAsync()).Roots);

        Assert.Equal(LibraryPathState.Found, line.State);
        Assert.Equal(Mapping, line.InstancePath);
        Assert.Equal(Mapping, line.Mapping);
        Assert.Null(line.Refusal);
        Assert.Empty(line.PathsTried);
    }

    // A refusal for a path that was taken out of Cove leaves the reader nothing to correct. A stated
    // path is still stored, and its line is where the reader removes it.
    [Fact]
    public async Task AFolderNoLongerInTheLibraryHasALineOnlyWhereAPathIsStoredForIt()
    {
        await using var library = await Library.CreateAsync();
        await library.StoreAsync("H:/Refused", refusedBefore: true, stated: null);
        await library.StoreAsync("H:/Stated", refusedBefore: false, Mapping);

        var lines = (await library.Host.ReadFolderMappingsAsync()).Roots;

        Assert.Equal([CoveRoot, "H:/Stated"], lines.Select(line => line.Root));
        Assert.Equal(
            new FolderAgreementRootLine(
                "H:/Stated", LibraryPathState.NoLongerALibraryPath, null, Mapping, null, []),
            lines[1] with { PathsTried = [] });

        var removed = await library.Host.SaveFolderMappingAsync("H:/Stated", "");

        Assert.Equal(FolderMappingSaveOutcome.Removed, removed.Outcome);
        Assert.Equal(
            [CoveRoot], (await library.Host.ReadFolderMappingsAsync()).Roots.Select(line => line.Root));
    }

    [Fact]
    public async Task AMappingTheProbeResolvesIsStored()
    {
        await using var library = await Library.CreateAsync();
        var host = library.Host;

        var saved = await host.SaveFolderMappingAsync(CoveRoot, Mapping);

        Assert.Equal(FolderMappingSaveOutcome.Stored, saved.Outcome);
        Assert.Null(saved.Refusal);
        Assert.Equal(
            Mapping,
            Assert.Single((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings).InstanceRoot);
    }

    // A save that took the operator's word for it cannot tell this from a working mapping: the
    // directory is there and lists nothing.
    [Fact]
    public async Task ADirectoryHoldingNothingStoresNothingAndNamesThePathTried()
    {
        await using var library = await Library.CreateAsync(Holding.Nothing);
        var host = library.Host;

        var saved = await host.SaveFolderMappingAsync(CoveRoot, Mapping);

        Assert.Equal(FolderMappingSaveOutcome.Refused, saved.Outcome);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, saved.Refusal);
        Assert.Equal([library.Candidate], saved.Tried);
        Assert.Empty((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings);
    }

    // The other case a probe is needed for: the name is right and the content is a different file,
    // which is what a second library mounted at the same shape of path looks like.
    [Fact]
    public async Task APathHoldingAFileOfAnotherLengthStoresNothing()
    {
        await using var library = await Library.CreateAsync(Holding.AnotherLength);
        var host = library.Host;

        var saved = await host.SaveFolderMappingAsync(CoveRoot, Mapping);

        Assert.Equal(FolderMappingSaveOutcome.Refused, saved.Outcome);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, saved.Refusal);
        Assert.Empty((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings);
    }

    [Fact]
    public async Task ASaveForAPathThatIsNotALibraryRootIsRefused()
    {
        await using var library = await Library.CreateAsync();
        var host = library.Host;

        var saved = await host.SaveFolderMappingAsync("H:/Elsewhere", Mapping);

        Assert.Equal(FolderMappingSaveOutcome.NotALibraryRoot, saved.Outcome);
        Assert.Empty((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings);
    }

    [Fact]
    public async Task ABlankPathRemovesTheStoredMappingAndLeavesTheWorkingOutToCove()
    {
        await using var library = await Library.CreateAsync();
        var host = library.Host;
        await host.SaveFolderMappingAsync(CoveRoot, Mapping);

        var removed = await host.SaveFolderMappingAsync(CoveRoot, "  ");

        Assert.Equal(FolderMappingSaveOutcome.Removed, removed.Outcome);
        Assert.Empty((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings);
        Assert.Null(Assert.Single((await host.ReadFolderMappingsAsync()).Roots).Mapping);
    }

    // The next check would clear it too, but the page is read again at once, and a refusal left in
    // place would ask for the path that was just stored.
    [Fact]
    public async Task ASaveThatResolvedClearsWhatTheLastRunRefused()
    {
        await using var library = await Library.CreateAsync();
        await library.StoreAsync(CoveRoot, refusedBefore: true, stated: null);

        await library.Host.SaveFolderMappingAsync(CoveRoot, Mapping);

        Assert.Empty((await library.Host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundRefusals);
    }

    // Both routes sit at the configure tier. The cases above drive the same routes with a caller
    // who holds it, so a 403 here is the gate and not a handler broken for everyone.
    [Fact]
    public async Task BothRoutesRefuseACallerWithoutTheConfigureTier()
    {
        await using var library = await Library.CreateAsync(
            principal: FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));
        var host = library.Host;

        var read = await host.GetFolderMappingsAsync();
        var saved = await host.PutFolderMappingAsync(
            $$"""{"coveRoot":"{{CoveRoot}}","instancePath":"{{Mapping}}"}""");

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, saved.StatusCode);
        Assert.Empty((await host.Options.LoadAsync(TestCt)).InstanceSettings.OutboundMappings);
    }

    private enum Holding
    {
        TheSample,
        Nothing,
        AnotherLength,
    }

    private static CoveConfiguration Serving(params string[] roots)
        => new() { CovePaths = [.. roots.Select(root => new CovePath { Path = root })] };

    private sealed class Library : IAsyncDisposable
    {
        private readonly FakePrincipalAccessor _principal;
        private readonly List<string> _held = [];
        private long _size;
        private int _studioId;

        private Library(FakePrincipalAccessor principal) => _principal = principal;

        public MonitorHost Host { get; private set; } = null!;

        // The seeded file as Whisparr spells it under the stated path.
        public string Candidate { get; private set; } = "";

        public string RootFolders { get; set; } = """[{"id":1,"path":"/data"}]""";

        public bool Answers { get; set; } = true;

        // Who was asking at each folder listing.
        public List<PrincipalKind?> Askers { get; } = [];

        public static async Task<Library> CreateAsync(
            Holding holding = Holding.TheSample,
            FakePrincipalAccessor? principal = null,
            string[]? roots = null)
        {
            var library = new Library(principal ?? FakePrincipalAccessor.WithPermissions(
                Permissions.VideosRead, Permissions.ExtensionsConfigure));

            // The listing is composed from the file the library seeded, so the probe is answered
            // about the path the product asked about rather than one a case guessed.
            var bytes = BodyRecordingHandler.AnsweringByPath(path => path switch
            {
                var route when route.EndsWith("/filesystem", StringComparison.Ordinal) => library.List(),
                var route when route.EndsWith("/rootfolder", StringComparison.Ordinal) => library.RootFolders,
                _ => "{}",
            });

            library.Host = await MonitorHost.CreateAsync(
                principal: library._principal,
                bytes: bytes,
                libraryConfig: Serving(roots ?? [CoveRoot]));
            library._studioId = await library.Host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
            library._size = holding == Holding.AnotherLength ? SampleSize + 1 : SampleSize;

            library.Candidate = (await library.SeedAsync(CoveRoot))
                .Replace(CoveRoot, Mapping, StringComparison.Ordinal);
            if (holding != Holding.Nothing)
            {
                library.Hold(Mapping);
            }

            return library;
        }

        public Task<string> SeedAsync(string root)
            => Host.SeedStudioFileAsync(_studioId, root + "/Blue Harbor", SampleSize);

        // Whisparr has the seeded file under root as well.
        public void Hold(string root)
            => _held.Add(Candidate.Replace(Mapping, root, StringComparison.Ordinal));

        // What a run's refusal and a reader's own path leave in the store. Loaded and saved rather
        // than written fresh, so the connection the host configured survives.
        public async Task StoreAsync(string root, bool refusedBefore, string? stated)
        {
            var stored = await Host.Options.LoadAsync(TestCt);
            var instance = stored.InstanceSettings;
            await Host.Options.SaveAsync(
                stored with
                {
                    InstanceSettings = instance with
                    {
                        OutboundRefusals = refusedBefore
                            ?
                            [
                                .. instance.OutboundRefusals,
                                new OutboundRootRefusal
                                {
                                    Root = root,
                                    Refusal = FolderAgreementRefusal.NothingResolved,
                                },
                            ]
                            : instance.OutboundRefusals,
                        OutboundMappings = stated is not null
                            ?
                            [
                                .. instance.OutboundMappings,
                                new OutboundRootMapping { CoveRoot = root, InstanceRoot = stated },
                            ]
                            : instance.OutboundMappings,
                    },
                },
                TestCt);
        }

        private string List()
        {
            Askers.Add(_principal.Current?.Kind);
            return Answers
                ? new JsonObject
                {
                    ["files"] = new JsonArray(
                        [.. _held.Select(path => new JsonObject { ["path"] = path, ["size"] = _size })]),
                }.ToJsonString()
                : throw new HttpRequestException("the instance is down");
        }

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }
}
