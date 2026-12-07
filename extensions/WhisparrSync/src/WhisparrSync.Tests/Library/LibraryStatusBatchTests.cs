using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Library;

// The request counts are the point of this path: a page of cards is one read of the instance, and a
// card the batch could not speak for is the only one asked about on its own.
public sealed class LibraryStatusBatchTests
{
    private const string Held = "5ee16943-0da6-4ee4-94c1-54172e3d0b7e";
    private const string Absent = "0f0c0a8e-6e2f-4a2e-9f6e-2a1f0a3b4c5d";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APageOfEntityCardsCostsOneRead()
    {
        var instance = Holding(Held);
        var perCard = new CountingRead();

        var rows = await ReadEntitiesAsync(instance, perCard, [1, 2, 3]);

        Assert.Equal([nameof(IWhisparrClient.ReadHeldEntitiesAsync)], instance.Verbs);
        Assert.Equal(0, perCard.Calls);
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public async Task AnEntityTheBatchNamesIsPresentAndCarriesItsMonitoredFlag()
    {
        var rows = await ReadEntitiesAsync(Holding(Held, monitored: true), new CountingRead(), [1]);

        Assert.Equal(new LibraryCardReading(false, true, true), rows[0].Reading);
    }

    // An identifier the answer carries no row for is the instance stating it holds none, which is a
    // different fact from one it could not speak for.
    [Fact]
    public async Task AnEntityTheBatchDoesNotNameIsAbsent()
    {
        var rows = await ReadEntitiesAsync(new RecordingWhisparrClient(), new CountingRead(), [1]);

        Assert.Equal(new LibraryCardReading(false, false, null), rows[0].Reading);
    }

    // A read that could not speak for one identifier is not the same as an absence, so that card is
    // asked about on its own rather than drawn as one the instance holds none of.
    [Fact]
    public async Task AnIdentifierTheBatchCannotSpeakForIsAskedAboutOnItsOwn()
    {
        var instance = new RecordingWhisparrClient();
        instance.BatchCannotSpeakFor.Add(Held);
        var perCard = new CountingRead(status: 200, body: """{"monitored":true}""");

        var rows = await ReadEntitiesAsync(instance, perCard, [1]);

        Assert.Equal([nameof(IWhisparrClient.ReadHeldEntitiesAsync)], instance.Verbs);
        Assert.Equal(1, perCard.Calls);
        Assert.Equal(new LibraryCardReading(false, true, true), rows[0].Reading);
    }

    // A batch that did not answer reports the page as unestablished rather than sending a read per
    // card behind it: the page would then cost what the batch was there to avoid.
    [Fact]
    public async Task AContainedBatchLeavesNoPerCardReadsBehindIt()
    {
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadHeldEntitiesAsync));
        var perCard = new CountingRead();

        var read = await new LibraryStatusPort(Resolving, NullLogger.Instance)
            .ReadEntityCardsAsync(
                perCard.AnswerAsync,
                instance,
                WhisparrEntityKind.Studio,
                Bound(),
                MetadataSource.StashDb,
                [1, 2],
                TestCt);

        Assert.True(read.AnyReadDropped);
        Assert.Equal(0, perCard.Calls);
        Assert.All(read.Rows, row => Assert.Equal(new LibraryCardReading(false, null, null), row.Reading));
    }

    [Fact]
    public async Task ACardNamingNoIdentifierCostsNothingAndIsNotAsked()
    {
        var instance = new RecordingWhisparrClient();

        var read = await new LibraryStatusPort(Unmatched, NullLogger.Instance)
            .ReadEntityCardsAsync(
                new CountingRead().AnswerAsync,
                instance,
                WhisparrEntityKind.Studio,
                Bound(),
                MetadataSource.StashDb,
                [1],
                TestCt);

        Assert.Empty(instance.Verbs);
        Assert.Null(read.Rows[0].Reading);
    }

    // The recorder refuses a per-scene read it was given no answer for, so the batch answering for
    // the whole page is what keeps every card off that route.
    [Fact]
    public async Task APageOfSceneCardsCostsOneReadAndKeepsTheFileFlag()
    {
        var instance = new RecordingWhisparrClient();
        instance.HeldSceneCards[Held] = new WhisparrHeldCard(true, true);

        var readings = (await new LibraryStatusPort(Unmatched, NullLogger.Instance)
            .ReadSceneCardsAsync(
                instance,
                Bound(),
                [new LibraryCardIdentity(1, Held), new LibraryCardIdentity(2, Absent)],
                TestCt)).Readings;

        Assert.Single(instance.SceneBatchReads);
        Assert.DoesNotContain(nameof(IWhisparrClient.ReadSceneByRemoteIdAsync), instance.Verbs);
        Assert.Equal(new LibraryCardReading(false, true, true, true), readings[1]);
        Assert.Equal(new LibraryCardReading(false, false, null, false), readings[2]);
    }

    private static RecordingWhisparrClient Holding(string foreignId, bool monitored = false)
    {
        var instance = new RecordingWhisparrClient();
        instance.HeldEntityCards[foreignId] = new WhisparrHeldCard(monitored, null);
        return instance;
    }

    private static async Task<IReadOnlyList<LibraryStatusRow>> ReadEntitiesAsync(
        RecordingWhisparrClient instance, CountingRead perCard, IReadOnlyList<int> coveIds)
        => (await new LibraryStatusPort(Resolving, NullLogger.Instance)
            .ReadEntityCardsAsync(
                perCard.AnswerAsync,
                instance,
                WhisparrEntityKind.Studio,
                Bound(),
                MetadataSource.StashDb,
                coveIds,
                TestCt)).Rows;

    private static WhisparrBinding Bound()
        => new(new Uri("http://whisparr.invalid"), "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e");

    private static IEntityIdentityPort Resolving => new FixedIdentities(IdentityResolution.At(Held));

    private static IEntityIdentityPort Unmatched => new FixedIdentities(IdentityResolution.Unmatched);

    private sealed class FixedIdentities(IdentityResolution answer) : IEntityIdentityPort
    {
        public Task<IdentityResolution> ResolveAsync(
            WhisparrEntityKind kind, int coveId, MetadataSource source, CancellationToken ct)
            => Task.FromResult(answer);
    }

    private sealed class CountingRead(int status = 200, string body = "[]")
    {
        public int Calls { get; private set; }

#pragma warning disable IDE0060, S1172 // The delegate this stands in for takes both.
        public Task<WhisparrResponse> AnswerAsync(string foreignId, CancellationToken ct)
#pragma warning restore IDE0060, S1172
        {
            Calls++;
            return Task.FromResult(new WhisparrResponse(status, "application/json", body));
        }
    }
}
