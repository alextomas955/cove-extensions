using System.Text.Json;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// Each refusal is recorded by the real ingest, so what Try again runs is what a delivery stored.
public sealed class ImportRetryEndpointTests
{
    private const string WhisparrRoot = "/whisparr-media";
    private const string ReportedPath = "/whisparr-media/scene.mp4";
    private const string LibraryPath = "/data/scene.mp4";
    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000002";

    // The settings the host serializes an extension's responses with.
    private static readonly JsonSerializerOptions HostJsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task TryAgainRefusesACallerWithoutTheConfigureTierAndRunsNothing()
    {
        var retry = new Retry();
        await retry.DeliverAsync();
        retry.Paths.Present[LibraryPath] = 10;
        var probes = retry.Paths.Probes;

        var refused = await retry.RunAsync(FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        Assert.Equal(403, StatusOf(refused));
        Assert.Equal(probes, retry.Paths.Probes);
        Assert.Empty(retry.Library.Imported);

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.InLibrary, answered.Outcome);
    }

    // The identifier reaches the library only from the stored delivery: the request names a path.
    [Fact]
    public async Task TryAgainRunsTheStoredDeliveryAsSystemAndTheFileLeavesTheBanner()
    {
        var retry = new Retry();
        await retry.DeliverAsync();
        retry.Paths.Present[LibraryPath] = 10;

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.InLibrary, answered.Outcome);
        Assert.Equal((LibraryPath, (int?)null), Assert.Single(retry.Library.Imported));
        Assert.Equal(RemoteId, Assert.Single(retry.Library.Stamped).RemoteId);
        Assert.Equal(PrincipalKind.System, retry.PrincipalAtIngest?.Kind);
        Assert.Empty(answered.Banner.Roots);
        Assert.Empty((await retry.StoredAsync()).InstanceSettings.ImportRefusals);
        Assert.Contains(
            "\"outcome\":\"inLibrary\"",
            JsonSerializer.Serialize(answered, HostJsonOptions),
            StringComparison.Ordinal);
    }

    // The other files of the root are still not in the library, whichever side of this one they
    // arrived on and whether or not the line still lists them.
    [Fact]
    public async Task TryAgainThatTakesAFileInLeavesTheOtherFilesOfItsRootListedAndCounted()
    {
        var retry = new Retry();
        await retry.DeliverAsync("/whisparr-media/unlisted.mp4");
        await retry.DeliverAsync("/whisparr-media/older.mp4");
        await retry.DeliverAsync();
        await retry.DeliverAsync("/whisparr-media/newer.mp4");
        retry.Paths.Present[LibraryPath] = 10;

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.InLibrary, answered.Outcome);
        var line = Assert.Single(answered.Banner.Roots);
        Assert.Equal(WhisparrRoot, line.Root);
        Assert.Equal(3, line.CountSinceLastSuccess);
        Assert.Equal(
            ["/whisparr-media/newer.mp4", "/whisparr-media/older.mp4"],
            line.NewestPaths.Select(listed => listed.Path));
    }

    [Fact]
    public async Task TryAgainOnAFileStillMissingAnswersRefusedAndKeepsTheLine()
    {
        var retry = new Retry();
        await retry.DeliverAsync();

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.Refused, answered.Outcome);
        var line = Assert.Single(answered.Banner.Roots);
        Assert.Equal(1, line.CountSinceLastSuccess);
        Assert.Equal(
            new ImportBannerPathLine(
                ReportedPath, ImportRefusalCause.NotFoundUnderAnyRoot, CanRetry: true, HasSceneId: true),
            Assert.Single(line.NewestPaths));
        Assert.Empty(retry.Library.Imported);
    }

    // Try again reads the scene from the stored delivery alone, so the page has to know when that
    // delivery names none.
    [Fact]
    public async Task AFileWhoseDeliveryNamedNoSceneIsListedWithNoSceneId()
    {
        var retry = new Retry();
        await retry.DeliverAsync(remoteId: null);

        var stored = await retry.StoredAsync();
        var banner = ImportBannerView.From(stored.InstanceSettings.ImportRefusals, stored.ImportHealth);

        Assert.False(Assert.Single(Assert.Single(banner.Roots).NewestPaths).HasSceneId);
    }

    [Fact]
    public async Task TryAgainWhileCoveHasNoMetadataServerAnswersHeldAndKeepsTheLine()
    {
        var retry = new Retry();
        await retry.DeliverAsync();
        retry.Paths.Present[LibraryPath] = 10;
        retry.Providers = new ProviderEndpointPort(null);

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.Held, answered.Outcome);
        Assert.Equal(ReportedPath, Assert.Single(Assert.Single(answered.Banner.Roots).NewestPaths).Path);
        Assert.Empty(retry.Library.Imported);
        Assert.Contains(
            "\"outcome\":\"held\"",
            JsonSerializer.Serialize(answered, HostJsonOptions),
            StringComparison.Ordinal);
    }

    // A setup refusal is listed on the line no root is at fault for. Refused again for a cause a
    // root is at fault for, the file moves to that root's line rather than being listed twice.
    [Fact]
    public async Task TryAgainRefusedForACauseOnAnotherLineListsTheFileOnceUnderTheNewCause()
    {
        var retry = new Retry { WhisparrRootFolder = null };
        await retry.DeliverAsync();
        retry.WhisparrRootFolder = WhisparrRoot;

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure(), root: ""));

        Assert.Equal(ImportRetryOutcome.Refused, answered.Outcome);
        var line = Assert.Single(answered.Banner.Roots);
        Assert.Equal(WhisparrRoot, line.Root);
        Assert.Equal(1, line.CountSinceLastSuccess);
        Assert.Equal(
            new ImportBannerPathLine(
                ReportedPath, ImportRefusalCause.NotFoundUnderAnyRoot, CanRetry: true, HasSceneId: true),
            Assert.Single(line.NewestPaths));
    }

    // An entry written before deliveries were kept binds with no delivery, the way an older blob
    // loads.
    [Fact]
    public async Task AnEntryStoredWithoutItsDeliveryOffersNoTryAgainAndRunsNothing()
    {
        var retry = new Retry();
        await new OptionsStore(retry.Store, NullLogger.Instance).SaveAsync(
            new WhisparrSyncOptions
            {
                InstanceSettings = new()
                {
                    ImportRefusals =
                    [
                        new ImportRootRefusals
                        {
                            Root = WhisparrRoot,
                            CountSinceLastSuccess = 1,
                            NewestPaths =
                            [
                                new ImportRefusalEntry
                                {
                                    Path = ReportedPath,
                                    Cause = ImportRefusalCause.NotFoundUnderAnyRoot,
                                },
                            ],
                        },
                    ],
                },
            },
            TestCt);
        retry.Paths.Present[LibraryPath] = 10;

        var answered = ValueOf<ImportRetryResult>(await retry.RunAsync(Configure()));

        Assert.Equal(ImportRetryOutcome.NotRetryable, answered.Outcome);
        Assert.False(Assert.Single(Assert.Single(answered.Banner.Roots).NewestPaths).CanRetry);
        Assert.Equal(0, retry.Paths.Probes);
        Assert.Empty(retry.Library.Imported);
    }

    [Fact]
    public async Task APathTheBannerDoesNotListUnderThatRootRunsNothing()
    {
        var retry = new Retry();
        await retry.DeliverAsync();
        retry.Paths.Present[LibraryPath] = 10;
        var probes = retry.Paths.Probes;

        var answered = ValueOf<ImportRetryResult>(
            await retry.RunAsync(Configure(), root: "/whisparr-other"));

        Assert.Equal(ImportRetryOutcome.NotRetryable, answered.Outcome);
        Assert.Equal(probes, retry.Paths.Probes);
        Assert.Empty(retry.Library.Imported);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static FakePrincipalAccessor Configure()
        => FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure);

    private sealed class Retry
    {
        public FakeStore Store { get; } = new();

        public RecordingLibrary Library { get; } = new(reached: true, ["/data"]);

        public StubPaths Paths { get; } = new();

        public CovePrincipal? PrincipalAtIngest { get; private set; }

        public string? WhisparrRootFolder { get; set; } = WhisparrRoot;

        public ProviderEndpointPort Providers { get; set; } = TestProviderCatalogues.EverySource();

        public Task<ImportOutcome> DeliverAsync(string path = ReportedPath, string? remoteId = RemoteId)
            => Core().IngestAsync(
                new ImportCandidate(MetadataSource.StashDb, path, 10, remoteId), TestCt);

        public async Task<Results<Ok<ImportRetryResult>, ForbiddenProblem>> RunAsync(
            FakePrincipalAccessor caller, string root = WhisparrRoot)
        {
            await using var services = new ServiceCollection()
                .AddSingleton<ICurrentPrincipalAccessor>(caller)
                .AddScoped(_ => new OptionsStore(Store, NullLogger.Instance))
                .AddScoped(services =>
                {
                    PrincipalAtIngest = services.GetRequiredService<ICurrentPrincipalAccessor>().Current;
                    return Core();
                })
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

            return await global::WhisparrSync.WhisparrSync.RetryImportAsync(
                new ImportRetryRequest(root, ReportedPath),
                caller,
                services.GetRequiredService<IServiceScopeFactory>(),
                TestCt);
        }

        public Task<WhisparrSyncOptions> StoredAsync()
            => new OptionsStore(Store, NullLogger.Instance).LoadAsync(TestCt);

        private ImportCore Core()
            => ImportCores.Over(WhisparrRootFolder, Library, Paths, Store, providers: Providers);
    }
}
