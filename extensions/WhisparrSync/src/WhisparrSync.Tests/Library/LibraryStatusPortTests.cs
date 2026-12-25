using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Library;

// A page of cards is one read of the instance, and the request counts are asserted beside the
// answers because every answer here is also derivable from a shape that reads the whole catalogue.
public sealed class LibraryStatusPortTests
{
    private const int ContainedRequestEventId = 2117;

    private const string ForeignId = "5ee16943-0da6-4ee4-94c1-54172e3d0b7e";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The exclusion read comes first, because exclusion is tested before a state is derived. A read
    // per card would put a request against a third party on every card of the page.
    [Fact]
    public async Task APageOfScenesCostsOneExclusionReadAndOneBatchReadAndKeepsTheFileFlag()
    {
        var instance = new RecordingWhisparrClient();
        instance.HeldSceneCards[SceneIdentifier(1)] = new WhisparrHeldCard(true, true);

        var readings = await ReadScenesAsync(instance, SceneIdentities(1, 2, 3));

        Assert.Equal(
            [nameof(IWhisparrClient.ReduceExclusionsAsync), nameof(IWhisparrClient.ReadHeldSceneCardsAsync)],
            instance.Verbs);
        Assert.Equal([1, 2, 3], readings.Keys.Order());
        Assert.Equal(new LibraryCardReading(WhisparrEntityState.Monitored, true), readings[1]);
        Assert.Equal(new LibraryCardReading(WhisparrEntityState.NotAdded, false), readings[2]);
    }

    [Fact]
    public async Task APageOfEntityCardsCostsOneRead()
    {
        var instance = Holding(ForeignId);

        var read = await ReadEntitiesAsync(instance, [1, 2, 3]);

        Assert.Equal([nameof(IWhisparrClient.ReadHeldEntitiesAsync)], instance.Verbs);
        Assert.Equal(3, read.Rows.Count);
    }

    [Fact]
    public async Task AnEntityTheBatchNamesIsPresentAndCarriesItsMonitoredFlag()
    {
        var read = await ReadEntitiesAsync(Holding(ForeignId, monitored: true), [1]);

        Assert.Equal(new LibraryCardReading(WhisparrEntityState.Monitored), read.Rows[0].Reading);
    }

    // An identifier the answer carries no row for is the instance stating it holds none.
    [Fact]
    public async Task AnEntityTheBatchDoesNotNameIsAbsent()
    {
        var read = await ReadEntitiesAsync(new RecordingWhisparrClient(), [1]);

        Assert.Equal(new LibraryCardReading(WhisparrEntityState.NotAdded), read.Rows[0].Reading);
    }

    [Fact]
    public async Task ACardNamingNoIdentifierCostsNothingAndIsNotAsked()
    {
        var instance = new RecordingWhisparrClient();

        var read = await new LibraryStatusPort(Nothing, NullLogger<LibraryStatusPort>.Instance)
            .ReadEntityCardsAsync(
                instance,
                WhisparrEntityKind.Studio,
                Bound(),
                MetadataSource.StashDb,
                [1],
                TestCt);

        Assert.Empty(instance.Verbs);
        Assert.Null(read.Rows[0].Reading);
    }

    // An exclusion list that did not arrive whole drops the read. Every card would otherwise carry
    // a stated "not excluded" that no answer supported. The batch still answered, so the file flag
    // stands.
    [Fact]
    public async Task AnExclusionListThatDidNotArriveDropsTheRead()
    {
        var instance = new RecordingWhisparrClient { ExclusionListDoesNotArrive = true };

        var answered = await new LibraryStatusPort(Nothing, NullLogger<LibraryStatusPort>.Instance)
            .ReadSceneCardsAsync(instance, Bound(), SceneIdentities(1), TestCt);

        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, answered.Dropped);
        Assert.Equal(
            new LibraryCardReading(WhisparrEntityState.StatusUnknown, false), answered.Readings[1]);
    }

    // Exclusion and presence arrive from different reads and the badge tests exclusion first.
    // Folding them would report the scene as one the instance was never offered.
    [Fact]
    public async Task AnExcludedSceneCarriesTheExclusionBesideAnAbsence()
    {
        var instance = new RecordingWhisparrClient();
        instance.Excluded[SceneIdentifier(1)] = 1;

        var readings = await ReadScenesAsync(instance, SceneIdentities(1));

        Assert.Equal(new LibraryCardReading(WhisparrEntityState.Excluded, false), readings[1]);
    }

    // The exclusion read still answers for each card when the batch drops, so only the members the
    // batch would have established are left unestablished.
    [Fact]
    public async Task ADroppedSceneBatchLeavesEveryCardUnestablished()
    {
        var instance = new RecordingWhisparrClient();
        instance.Excluded[SceneIdentifier(2)] = 1;
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadHeldSceneCardsAsync));

        var answered = await new LibraryStatusPort(Nothing, NullLogger<LibraryStatusPort>.Instance)
            .ReadSceneCardsAsync(instance, Bound(), SceneIdentities(1, 2), TestCt);

        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, answered.Dropped);
        Assert.Equal(new LibraryCardReading(WhisparrEntityState.StatusUnknown), answered.Readings[1]);
        Assert.Equal(new LibraryCardReading(WhisparrEntityState.Excluded), answered.Readings[2]);
    }

    // An instance that accepts the connection and then hangs reaches the port as a cancellation
    // nobody asked for. Letting it escape would fail the whole page.
    [Fact]
    public async Task ABatchThatOutlivedTheClientsTimeoutIsUnestablishedCards()
    {
        var answered = await new LibraryStatusPort(Resolving, NullLogger<LibraryStatusPort>.Instance)
            .ReadEntityCardsAsync(
                new TimingOut(), WhisparrEntityKind.Studio, Bound(), MetadataSource.StashDb, [1, 2], TestCt);

        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, answered.Dropped);
        Assert.All(
            answered.Rows, row => Assert.Equal(new LibraryCardReading(WhisparrEntityState.StatusUnknown), row.Reading));
    }

    // A shutdown is not a verdict about the instance, so it leaves the port rather than reading as
    // a card nothing could be established about.
    [Fact]
    public async Task AShutdownLeavesThePortRatherThanReadingAsAnUnestablishedCard()
    {
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await new LibraryStatusPort(Resolving, NullLogger<LibraryStatusPort>.Instance)
                .ReadEntityCardsAsync(
                    new TimingOut(),
                    WhisparrEntityKind.Studio,
                    Bound(),
                    MetadataSource.StashDb,
                    [1],
                    stopping.Token));
    }

    [Fact]
    public async Task AShutdownLeavesTheScenePathRatherThanReadingAsAnUnestablishedScene()
    {
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await new LibraryStatusPort(Nothing, NullLogger<LibraryStatusPort>.Instance)
                .ReadSceneCardsAsync(
                    new TimingOut(), Bound(), SceneIdentities(1), stopping.Token));
    }

    // A batch that did not answer reports the page as unestablished rather than sending a read per
    // card behind it: the page would then cost what the batch was there to avoid. It leaves one
    // line per contained read, naming the failure and the host.
    [Fact]
    public async Task AContainedBatchIsUnestablishedSendsNoPerCardReadAndLeavesOneLineNamingTheFailureAndTheHost()
    {
        var recorded = new CapturingLogger<LibraryStatusPort>();
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadHeldEntitiesAsync));

        var read = await ReadEntitiesAsync(instance, [1, 2], recorded);

        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, read.Dropped);
        Assert.Equal([nameof(IWhisparrClient.ReadHeldEntitiesAsync)], instance.Verbs);
        Assert.All(
            read.Rows, row => Assert.Equal(new LibraryCardReading(WhisparrEntityState.StatusUnknown), row.Reading));
        var line = Assert.Single(recorded.Entries, entry => entry.EventId == ContainedRequestEventId).Message;
        Assert.Contains("HttpRequestException", line, StringComparison.Ordinal);
        Assert.Contains(Address.Host, line, StringComparison.Ordinal);
    }

    // Resolved from the container the extension composes and read after the host initializes the
    // extension, so the line reaches the host's logger rather than one taken before initialization.
    [Fact]
    public async Task TheComposedPortWritesItsLineToTheHostLogger()
    {
        var recorded = new CapturingLogger<LibraryStatusPort>();
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(new RecordingProvider(recorded)));
        var extension = WhisparrSyncFixture.Create();
        extension.ConfigureServices(
            services,
            new ExtensionContext
            {
                Configuration = new ConfigurationBuilder().Build(),
                DataDirectory = string.Empty,
                CoveVersion = string.Empty,
            });
        services.AddScoped(_ => Resolving);
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });
        await extension.InitializeAsync(provider, TestCt);
        using var scope = provider.CreateScope();
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadHeldEntitiesAsync));

        await scope.ServiceProvider.GetRequiredService<LibraryStatusPort>().ReadEntityCardsAsync(
            instance, WhisparrEntityKind.Studio, Bound(), MetadataSource.StashDb, [1], TestCt);

        Assert.Single(recorded.Entries, entry => entry.EventId == ContainedRequestEventId);
    }

    [Fact]
    public async Task ABatchThatAnsweredLeavesNoLine()
    {
        var recorded = new CapturingLogger<LibraryStatusPort>();

        await ReadEntitiesAsync(new RecordingWhisparrClient(), [1, 2], recorded);

        Assert.DoesNotContain(recorded.Entries, entry => entry.EventId == ContainedRequestEventId);
    }

    private static string SceneIdentifier(int coveId) => $"scene-{coveId}";

    private static IReadOnlyList<LibraryCardIdentity> SceneIdentities(params int[] coveIds)
        => [.. coveIds.Select(coveId => new LibraryCardIdentity(coveId, SceneIdentifier(coveId)))];

    // Every entity is named by one identifier.
    private static IEntityIdentityPort Resolving => new StubEntityIdentities(IdentityResolution.At(ForeignId));

    // No entity is named at all, a library holding no usable link.
    private static IEntityIdentityPort Nothing => new StubEntityIdentities(IdentityResolution.Unmatched);

    // The instance every case reads from. Its host is what a contained line names.
    private static WhisparrBinding Bound()
        => new(Address, "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e");

    private static Uri Address => new("http://whisparr.invalid");

    private static RecordingWhisparrClient Holding(string foreignId, bool monitored = false)
    {
        var instance = new RecordingWhisparrClient();
        instance.HeldEntityCards[foreignId] = new WhisparrHeldCard(monitored, null);
        return instance;
    }

    private static Task<(IReadOnlyList<LibraryStatusRow> Rows, LibraryStatusRefusalKind Dropped)> ReadEntitiesAsync(
        RecordingWhisparrClient instance, IReadOnlyList<int> coveIds, ILogger<LibraryStatusPort>? log = null)
        => new LibraryStatusPort(Resolving, log ?? NullLogger<LibraryStatusPort>.Instance)
            .ReadEntityCardsAsync(
                instance,
                WhisparrEntityKind.Studio,
                Bound(),
                MetadataSource.StashDb,
                coveIds,
                TestCt);

    private static async Task<IReadOnlyDictionary<int, LibraryCardReading>> ReadScenesAsync(
        RecordingWhisparrClient instance, IReadOnlyList<LibraryCardIdentity> identities)
        => (await new LibraryStatusPort(Nothing, NullLogger<LibraryStatusPort>.Instance)
            .ReadSceneCardsAsync(instance, Bound(), identities, TestCt)).Readings;

    // An instance whose batch reads outlive the client's own timeout. That failure reaches the port
    // as a cancellation, which only the token tells apart from a shutdown.
    private sealed class TimingOut() : DelegatingWhisparrClient(new RecordingWhisparrClient())
    {
        public override Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldEntitiesAsync(
            WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct)
            => throw new TaskCanceledException();

        public override Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldSceneCardsAsync(
            IReadOnlyList<string> foreignIds, CancellationToken ct)
            => throw new TaskCanceledException();
    }

    private sealed class RecordingProvider(ILogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void Dispose()
        {
        }
    }
}
