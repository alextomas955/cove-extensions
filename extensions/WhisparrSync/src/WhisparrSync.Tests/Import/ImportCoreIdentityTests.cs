using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

public sealed class ImportCoreIdentityTests
{
    private const int ContainedEnrichmentEventId = 2106;

    private const int UncommittedEnrichmentEventId = 2115;

    private const string WhisparrRoot = "/whisparr-media";
    private const string ReportedPath = "/whisparr-media/scene.mp4";
    private const string VerifiedPath = "/data/scene.mp4";
    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000003";
    private const long ReportedSize = 10;

    // Transcribed by hand from the sources this product identifies against, one per source the
    // instance can read. The stamp falls back to these when the host is configured with no source,
    // which is its default.
    [Theory]
    [InlineData(MetadataSource.StashDb, "https://stashdb.org/graphql")]
    [InlineData(MetadataSource.ThePornDb, "https://theporndb.net/graphql")]
    public async Task WithNoConfiguredSourceTheStampFallsBackToTheProvidersStandardAddress(
        MetadataSource source, string expected)
    {
        var ingest = new Ingest();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(source: source));

        Assert.Equal((1, expected, RemoteId), Assert.Single(ingest.Library.Stamped));
    }

    // A host configured at another spelling of the same source gets that spelling, so the host's own
    // merge, which dedupes those rows by exact string, finds the row rather than adding a second.
    [Fact]
    public async Task TheStampTakesTheHostsOwnSpellingOfTheSourceWhenItIsConfiguredWithOne()
    {
        var ingest = new Ingest();
        ingest.Library.ConfiguredEndpoints.Add("https://api.stashdb.org/graphql/");

        await ingest.DeliverAsync();

        Assert.Equal(
            (1, "https://api.stashdb.org/graphql/", RemoteId), Assert.Single(ingest.Library.Stamped));
    }

    [Fact]
    public async Task AFirstDeliveryStampsTheRowAndAsksTheSourceForARecordExactlyOnce()
    {
        var ingest = new Ingest();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Single(ingest.Library.Stamped);
        Assert.Equal((1, "https://stashdb.org/graphql", RemoteId), Assert.Single(ingest.Library.Enriched));
    }

    // The library identified this scene before this product saw it. Nothing is stamped and the source
    // is not asked, which is what keeps a user's own edits.
    [Fact]
    public async Task ASceneTheLibraryAlreadyIdentifiedIsNeitherStampedNorEnriched()
    {
        var ingest = new Ingest();
        ingest.Library.ExistingIdentities.Add((7, "https://api.stashdb.org/graphql", RemoteId));

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Stamped);
        Assert.Empty(ingest.Library.Enriched);
        Assert.Equal((VerifiedPath, (int?)7), Assert.Single(ingest.Library.Imported));
    }

    [Fact]
    public async Task ADeliveryCarryingNoIdentifierStampsNothingEnrichesNothingAndStillCreatesTheItem()
    {
        var ingest = new Ingest();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync(remoteId: null));

        Assert.Empty(ingest.Library.Stamped);
        Assert.Empty(ingest.Library.Enriched);
        Assert.Equal((VerifiedPath, (int?)null), Assert.Single(ingest.Library.Imported));
    }

    [Fact]
    public async Task AnIdentifierTwoItemsCarryIsRefusedAndReachesNoHostImport()
    {
        var ingest = new Ingest();
        ingest.Library.IdentityIsAmbiguous = true;

        Assert.Equal(ImportOutcome.RefusedAmbiguousIdentity, await ingest.DeliverAsync());

        Assert.Empty(ingest.Library.Imported);
        Assert.Empty(ingest.Library.Stamped);
        Assert.Empty(ingest.Library.Enriched);
    }

    // This is the case the source-applied-nothing line correctly describes, so it is asserted to be the
    // one emitted rather than merely that something was.
    [Fact]
    public async Task AnUnconfiguredSourceIsCaughtLoggedOnceAndTheImportStillSucceeds()
    {
        var log = new CapturingLogger<ImportCoreIdentityTests>();
        var ingest = new Ingest(log);
        ingest.Library.EnrichmentFailure =
            new InvalidOperationException("Configured metadata-server endpoint not found");

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Single(ingest.Library.Stamped);
        Assert.Single(log.Entries, entry => entry.EventId == ContainedEnrichmentEventId);
        Assert.DoesNotContain(log.Entries, entry => entry.EventId == UncommittedEnrichmentEventId);
    }

    // One call does the merge and then the save, so both failures arrive at one containment. A line
    // naming the source for the second sends a user to look at a source that answered correctly, and
    // the scene is bare either way, which is what makes the wrong line hard to notice.
    [Fact]
    public async Task ASaveThatFailedAfterTheSourceAppliedItsRecordDoesNotBlameTheSource()
    {
        var log = new CapturingLogger<ImportCoreIdentityTests>();
        var ingest = new Ingest(log);
        ingest.Library.EnrichmentFailure = new EnrichmentNotCommittedException(
            new InvalidOperationException("the library could not be saved"));

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Equal((1, "https://stashdb.org/graphql", RemoteId), Assert.Single(ingest.Library.Stamped));
        Assert.Single(log.Entries, entry => entry.EventId == UncommittedEnrichmentEventId);
        Assert.DoesNotContain(log.Entries, entry => entry.EventId == ContainedEnrichmentEventId);
    }

    // The same seam raising cancellation must not be contained, which holds only while the cancellation
    // catch sits above the broad one.
    [Fact]
    public async Task ACancellationFromTheSameSeamPropagatesRatherThanBeingContained()
    {
        var log = new CapturingLogger<ImportCoreIdentityTests>();
        var ingest = new Ingest(log);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        ingest.Library.Enriching = stopping.Cancel;
        ingest.Library.EnrichmentFailure = new OperationCanceledException(stopping.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() => ingest.DeliverAsync(ct: stopping.Token));

        Assert.DoesNotContain(log.Entries, entry => entry.EventId == ContainedEnrichmentEventId);
    }

    // A request past its time limit raises the same type a shutdown does, and nothing was cancelled.
    [Fact]
    public async Task ASourceThatDoesNotAnswerInTimeStillLeavesTheFileImported()
    {
        var log = new CapturingLogger<ImportCoreIdentityTests>();
        var ingest = new Ingest(log);
        ingest.Library.EnrichmentFailure = new TaskCanceledException();

        Assert.Equal(ImportOutcome.Imported, await ingest.DeliverAsync());

        Assert.Single(log.Entries, entry => entry.EventId == ContainedEnrichmentEventId);
    }

    // The scene kept its identifier and got nothing else, so the next delivery of the file asks the
    // source again. Once it has details it is not asked a third time.
    [Fact]
    public async Task ASceneTheSourceCouldNotAnswerForGetsItsDetailsOnTheNextDelivery()
    {
        var ingest = new Ingest();
        ingest.Library.EnrichmentFailure = new HttpRequestException();
        await ingest.DeliverAsync();
        ingest.Library.Held[VerifiedPath] = new HeldFile(1);
        ingest.Library.WithNoDetails.Add(1);
        ingest.Library.EnrichmentFailure = null;

        Assert.Equal(ImportOutcome.AlreadyHeld, await ingest.DeliverAsync());
        Assert.Equal(2, ingest.Library.Enriched.Count);

        ingest.Library.WithNoDetails.Clear();
        await ingest.DeliverAsync();
        Assert.Equal(2, ingest.Library.Enriched.Count);
        Assert.Single(ingest.Library.Stamped);
    }

    private sealed class Ingest(ILogger? log = null)
    {
        public FakeStore Store { get; } = new();

        public RecordingLibrary Library { get; } = new(reached: true, ["/data"]);

        public StubPaths Paths { get; } = new() { Present = { [VerifiedPath] = ReportedSize } };

        public Task<ImportOutcome> DeliverAsync(
            MetadataSource source = MetadataSource.StashDb,
            string? remoteId = RemoteId,
            CancellationToken? ct = null)
            => ImportCores.Over(WhisparrRoot, Library, Paths, Store, log: log)
                .IngestAsync(
                    new ImportCandidate(
                        source, ReportedPath, ReportedSize, remoteId),
                    ct ?? TestContext.Current.CancellationToken);
    }
}
