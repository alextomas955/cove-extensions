using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Jobs;

public sealed class SyncPreviewJobTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Parsed rather than compared as text. An object naming the identifiers as a member is answered
    // 400 by a real instance and would satisfy any assertion made on the body's characters.
    [Fact]
    public async Task TheComposedBodyIsABareArrayOfIdentifiers()
    {
        var bytes = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        var reading = TestWhisparrClient.Over(bytes);

        await reading.ReadHeldSceneCardsAsync([FirstScene, SecondScene], TestCt);

        var sent = Assert.Single(bytes.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal(JsonValueKind.Array, body.RootElement.ValueKind);
        Assert.Equal(
            [FirstScene, SecondScene],
            body.RootElement.EnumerateArray().Select(id => id.GetString()));
    }

    // Seeded past the batch size, so the flush of the final partial batch is exercised. A run that
    // only asked about full batches would silently drop the remainder.
    [Fact]
    public async Task EachIdentifierIsClassifiedAndThePartialFinalBatchIsAskedAboutToo()
    {
        var identifiers = Identifiers(SyncPreviewJob.ChunkSize + 3);
        var instance = new HeldScenes(identifiers.Take(10));

        var counted = await RunAsync(identifiers, instance);

        Assert.NotNull(counted);
        Assert.Equal(10, counted.AlreadyThere);
        Assert.Equal(identifiers.Count - 10, counted.NotYetThere);
        Assert.Equal(2, instance.Asked.Count);
        Assert.Equal(SyncPreviewJob.ChunkSize, instance.Asked[0].Count);
        Assert.Equal(3, instance.Asked[1].Count);
    }

    // The transport refuses an answer past its read bound outright rather than truncating it, so a
    // batch whose every identifier is held could answer nothing at all, and the count would fail on
    // a library that is simply already synced. Each answered row is the one a real instance sent.
    [Fact]
    public async Task AFullBatchOfHeldScenesIsReadWithinTheTransportBound()
    {
        var identifiers = Identifiers(SyncPreviewJob.ChunkSize);
        var recorded = JsonNode.Parse(ProbeFixtures.Read(RecordedMovie))!["response"]![0]!;
        var rows = new JsonArray([.. identifiers.Select(id =>
        {
            var row = recorded.DeepClone().AsObject();
            row["foreignId"] = id;
            row["stashId"] = id;
            return (JsonNode)row;
        })]);
        var reading = TestWhisparrClient.Over(
            BodyRecordingHandler.Answering(HttpStatusCode.OK, rows.ToJsonString()));
        await using var provider = Scopes(
            StubLibraryIdentities.OfScenes(identifiers, UnidentifiedScenes),
            new SyncPreviewCache(TimeProvider.System));

        var counted = await SyncPreviewJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncPreviewAiming?>(
                new SyncPreviewAiming(InstanceKey, MetadataSource.StashDb, reading.ReadHeldSceneCardsAsync)),
            NullLogger.Instance,
            TestCt);

        Assert.NotNull(counted);
        Assert.Equal(identifiers.Count, counted.AlreadyThere);
    }

    // A partial count written to the slot would be answered to the page as a complete one, and the
    // reader would act on a figure that is a fraction of the truth.
    [Fact]
    public async Task ABatchTheInstanceDidNotAnswerEndsTheRunAndHoldsNoCount()
    {
        var identifiers = Identifiers(SyncPreviewJob.ChunkSize + 3);
        var cache = new SyncPreviewCache(TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsync(identifiers, new HeldScenes([], failOnCall: 2), cache));

        Assert.Null(cache.Held(InstanceKey));
    }

    // The instance can hold an entry with no file recorded against it, so "already there" alone
    // would report a library whose files never arrived as synced.
    [Fact]
    public async Task AFullyRegisteredLibraryStillCountsTheScenesRecordingNoFile()
    {
        var identifiers = Identifiers(5);
        var instance = new HeldScenes(identifiers, recordingNoFile: identifiers.Take(2));

        var counted = await RunAsync(identifiers, instance);

        Assert.NotNull(counted);
        Assert.Equal(0, counted.NotYetThere);
        Assert.Equal(5, counted.AlreadyThere);
        Assert.Equal(2, counted.WithNoFileRecorded);
    }

    [Fact]
    public async Task ASceneTheInstanceDoesNotHoldIsNotCountedAsRecordingNoFile()
    {
        var identifiers = Identifiers(5);
        var instance = new HeldScenes(identifiers.Take(1), recordingNoFile: identifiers);

        var counted = await RunAsync(identifiers, instance);

        Assert.NotNull(counted);
        Assert.Equal(1, counted.AlreadyThere);
        Assert.Equal(1, counted.WithNoFileRecorded);
    }

    // A count derived from Cove's own rows would report the same figure after a run as before it,
    // and the reader could not tell a sync that worked from one that did nothing.
    [Fact]
    public async Task ASecondCountAfterTheInstanceTookScenesReportsFewerLeftToSend()
    {
        var identifiers = Identifiers(5);
        var instance = new HeldScenes([]);

        var first = await RunAsync(identifiers, instance);
        instance.NowHolds(identifiers.Take(3));
        var second = await RunAsync(identifiers, instance);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(5, first.NotYetThere);
        Assert.Equal(2, second.NotYetThere);
        Assert.Equal(3, second.AlreadyThere);
    }

    [Fact]
    public async Task TheCountsThreeNumbersAreWhatTheSlotThenHolds()
    {
        var cache = new SyncPreviewCache(TimeProvider.System);
        var identifiers = Identifiers(4);

        var counted = await RunAsync(identifiers, new HeldScenes(identifiers.Take(1)), cache);

        Assert.Equal(counted, cache.Held(InstanceKey));
    }

    [Fact]
    public async Task ACountThatCouldNotBeAimedHoldsNothing()
    {
        var cache = new SyncPreviewCache(TimeProvider.System);
        await using var provider = Scopes(StubLibraryIdentities.OfScenes([], unidentified: 0), cache);

        var counted = await SyncPreviewJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncPreviewAiming?>(null),
            NullLogger.Instance,
            TestCt);

        Assert.Null(counted);
        Assert.Null(cache.Held(InstanceKey));
    }

    [Fact]
    public async Task TheSceneComparisonsThirdCountIsUnchanged()
    {
        var identifiers = Identifiers(4);

        var counted = await RunAsync(identifiers, new HeldScenes(identifiers.Take(1)));

        Assert.NotNull(counted);
        Assert.Equal(UnidentifiedScenes, counted.Skipped);
    }

    [Fact]
    public async Task TheCountNamesTheSourceTheLibraryWasReadIn()
    {
        var identifiers = Identifiers(2);

        var counted = await RunAsync(
            identifiers, new HeldScenes(identifiers.Take(1)), source: MetadataSource.ThePornDb);

        Assert.NotNull(counted);
        Assert.Equal(MetadataSource.ThePornDb, counted.Source);
    }

    // A timeout arrives in the shape a host stop does, so it reaches neither containment unless it
    // is named. Walked past, it would leave a count short by a whole batch and reading exactly
    // like a complete one.
    [Fact]
    public async Task AReadThatTimedOutLeavesNoCountAndSaysTheCountDidNotFinish()
    {
        var cache = new SyncPreviewCache(TimeProvider.System);
        var recorded = new RecordingLogger(CountDidNotFinishEventId);
        var timedOut = new TaskCanceledException("the read timed out");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunInterruptedAsync(timedOut, cache, recorded));

        Assert.Single(recorded.Lines);
        Assert.Null(cache.Held(InstanceKey));
    }

    [Fact]
    public async Task AHostStopInsideTheComparisonPropagatesAsAStop()
    {
        using var stopping = new CancellationTokenSource();
        var cache = new SyncPreviewCache(TimeProvider.System);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RunInterruptedAsync(null, cache, NullLogger.Instance, stopping));
    }

    private const string InstanceKey = "http://whisparr:6969";

    private const string RecordedMovie = "whisparr-v5-5.0.0.320-movie-by-stashid.json";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const int UnidentifiedScenes = 7;

    // Transcribed by hand. A line composed from the job's own clauses would agree with itself and
    // report nothing. The count is what a reader reads in the job list, so it states the figure
    // that says a run still has files to hand over.
    [Fact]
    public void TheJobLineStatesEachFigureAndTheOneDrawnFromAnother()
    {
        Assert.Equal(
            "1,200 not yet in Whisparr, 3,400 already there with no file recorded for 56 of them, "
                + "7 carrying no metadata id.",
            SyncPreviewJob.SummaryOf(
                new SyncPreviewView(1200, 3400, 7, 56, DateTimeOffset.UtcNow, MetadataSource.StashDb)));
    }

    private const int CountDidNotFinishEventId = 2126;

    private static List<string> Identifiers(int count)
        => [.. Enumerable.Range(1, count).Select(Identity)];

    private static string Identity(int n) => $"{n:x8}-0000-4000-8000-000000000000";

    // Seeded past the batch size so a stop signalled on the first batch is met by the walk rather
    // than by the end of the library.
    private static Task<SyncPreviewView?> RunInterruptedAsync(
        Exception? failure,
        SyncPreviewCache cache,
        ILogger log,
        CancellationTokenSource? stopping = null)
    {
        var provider = Scopes(
            StubLibraryIdentities.OfScenes(Identifiers(SyncPreviewJob.ChunkSize + 2), UnidentifiedScenes),
            cache);

        Task<IReadOnlyDictionary<string, WhisparrHeldCard>> HeldAsync(
            IReadOnlyList<string> asked, CancellationToken batchCt)
        {
            stopping?.Cancel();
            return failure is null
                ? Task.FromResult<IReadOnlyDictionary<string, WhisparrHeldCard>>(
                    new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal))
                : Task.FromException<IReadOnlyDictionary<string, WhisparrHeldCard>>(failure);
        }

        return SyncPreviewJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncPreviewAiming?>(
                new SyncPreviewAiming(InstanceKey, MetadataSource.StashDb, HeldAsync)),
            log,
            stopping?.Token ?? TestCt);
    }

    private static Task<SyncPreviewView?> RunAsync(
        IReadOnlyList<string> identifiers,
        HeldScenes instance,
        SyncPreviewCache? cache = null,
        MetadataSource source = MetadataSource.StashDb)
    {
        var provider = Scopes(
            StubLibraryIdentities.OfScenes(identifiers, UnidentifiedScenes),
            cache ?? new SyncPreviewCache(TimeProvider.System));

        return SyncPreviewJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncPreviewAiming?>(
                new SyncPreviewAiming(InstanceKey, source, instance.AskAsync)),
            NullLogger.Instance,
            TestCt);
    }

    private static ServiceProvider Scopes(
        ILibrarySceneIdentityPort identities, SyncPreviewCache cache)
        => new ServiceCollection()
            .AddSingleton(identities)
            .AddSingleton(cache)
            .BuildServiceProvider();

    private sealed class RecordingLogger(int kept) : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            if (eventId.Id == kept)
            {
                Lines.Add(formatter(state, exception));
            }
        }
    }

    private sealed class HeldScenes(
        IEnumerable<string> held,
        int? failOnCall = null,
        IEnumerable<string>? recordingNoFile = null)
    {
        private readonly HashSet<string> _held = new(held, StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _recordingNoFile =
            new(recordingNoFile ?? [], StringComparer.OrdinalIgnoreCase);

        public List<IReadOnlyCollection<string>> Asked { get; } = [];

        public void NowHolds(IEnumerable<string> more) => _held.UnionWith(more);

        public Task<IReadOnlyDictionary<string, WhisparrHeldCard>> AskAsync(
            IReadOnlyList<string> foreignIds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Asked.Add([.. foreignIds]);
            return Asked.Count == failOnCall
                ? throw new HttpRequestException("nothing answered")
                : Task.FromResult<IReadOnlyDictionary<string, WhisparrHeldCard>>(
                    foreignIds.Where(_held.Contains).Distinct(StringComparer.Ordinal).ToDictionary(
                        id => id,
                        id => new WhisparrHeldCard(null, !_recordingNoFile.Contains(id)),
                        StringComparer.Ordinal));
        }
    }
}
