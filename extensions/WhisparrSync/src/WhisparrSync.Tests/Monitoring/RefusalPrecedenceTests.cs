using System.Globalization;
using Cove.Core.Entities;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Every expected kind is written out by hand. A table computed from the code it checks agrees with
// it whatever the order is.
public sealed class RefusalPrecedenceTests
{
    // Two spellings of one source under the host rule, so both identity rows match.
    private const string SameSourceOtherSpelling = "https://www.stashdb.org/graphql";

    private const string SecondIdentifier = "11111111-2222-3333-4444-555555555555";

    // Iterates the enum rather than a literal list, so a kind added later fails here until something
    // produces it. The producing set is built by calling the real deciders: a list of names would
    // agree with itself after a decider stopped answering one of them.
    [Fact]
    public async Task EveryDeclaredRefusalKindIsProducedBySomeReachableCase()
    {
        var produced = new HashSet<MonitorRefusalKind>(Reachable())
        {
            await TheKindNoConnectionProducesAsync(),
            await TheKindNoMetadataLinkProducesAsync(),
            await TheKindTwoDisagreeingIdentitiesProduceAsync(),
            await TheKindAMonitorableEntityProducesAsync(),
            await TheKindAnAnswerPastTheReadBoundProducesAsync(),
            await TheKindAnEntityTheInstanceDoesNotHoldProducesAsync(),
            await TheKindAReadBackThatFindsNothingProducesAsync(),
            await TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync(),
            await TheKindAnEntityTheCallerCannotReadProducesAsync(),
        };

        foreach (var kind in Enum.GetValues<MonitorRefusalKind>())
        {
            Assert.Contains(kind, produced);
        }
    }

    // Driven through the mapped route, so what is asserted is the handler's own short-circuit order.
    // A performer with nothing configured and no identity row holds both reasons at once.
    [Fact]
    public async Task NoConnectionAndNoMetadataLinkTogetherAnswerNotConfiguredAtTheRoute()
    {
        Assert.Equal(MonitorRefusalKind.NotConfigured, await TheKindNoConnectionProducesAsync());
    }

    // The narrower reason, reachable once a connection is configured. Without this case the one
    // above would pass with the second reason never answered at all.
    [Fact]
    public async Task NoMetadataLinkAloneAnswersTheMetadataLinkAtTheRoute()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(endpoint: null, remoteId: null);

        var view = await host.MonitorAsync("performer", performerId);

        Assert.Equal(MonitorRefusalKind.NoIdentityInThisNamespace, view.Refusal);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], host.Client.Verbs);
    }

    [Fact]
    public async Task NoReasonHoldingLeavesTheEntityMonitorable()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var view = await host.MonitorAsync("performer", performerId);

        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
        Assert.True(view.Monitored);
    }

    private static async Task<MonitorRefusalKind> TheKindNoConnectionProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);
        var performerId = await host.SeedPerformerAsync(endpoint: null, remoteId: null);

        var view = await host.MonitorAsync("performer", performerId);

        Assert.Empty(host.Client.Verbs);
        return view.Refusal;
    }

    private static async Task<MonitorRefusalKind> TheKindNoMetadataLinkProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(endpoint: null, remoteId: null);

        return (await host.MonitorAsync("performer", performerId)).Refusal;
    }

    private static async Task<MonitorRefusalKind> TheKindTwoDisagreeingIdentitiesProduceAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await host.AddStudioIdentityAsync(studioId, SameSourceOtherSpelling, SecondIdentifier);

        return (await host.MonitorAsync(studioId)).Refusal;
    }

    private static async Task<MonitorRefusalKind> TheKindAMonitorableEntityProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        return (await host.MonitorAsync("performer", performerId)).Refusal;
    }

    // No pure decider answers this kind. It is read off the transport, so reaching it means driving
    // an answer past the read bound through the client.
    private static async Task<MonitorRefusalKind> TheKindAnAnswerPastTheReadBoundProducesAsync()
    {
        var handler = BodyRecordingHandler.AnsweringPastTheReadBound();

        var answered = await TestWhisparrClient.Over(handler)
            .ReadHistoryAsync(1, 10, TestContext.Current.CancellationToken);

        return MonitoringProjector.Classify(answered).Refusal;
    }

    // The function stating this one is private to the API, so it is produced by a route reading an
    // entity the instance does not hold.
    private static async Task<MonitorRefusalKind> TheKindAnEntityTheInstanceDoesNotHoldProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        return (await host.AddAllMissingViewAsync("studio", studioId)).Refusal;
    }

    // Stated by the API too, and reachable only after a write left: the instance takes the add and
    // the read straight afterwards still finds nothing.
    private static async Task<MonitorRefusalKind> TheKindAReadBackThatFindsNothingProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync), MonitorHost.Json(404, string.Empty));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        return (await host.MonitorAsync(studioId)).Refusal;
    }

    // Only a batch produces this one, because only a batch carries a copied caller to decide against.
    // The kind is read back off the unit the run settled rather than named here.
    private static async Task<MonitorRefusalKind> TheKindAnEntityTheCallerCannotReadProducesAsync()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        host.Authz.Denying(EntityKinds.Studio, studioId);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {"entityType":"studios","verb":"monitor","scope":"futureScenes","entityIds":[{{studioId}}]}
            """));
        await host.RunEnqueuedBatchAsync(progress);

        return Enum.Parse<MonitorRefusalKind>(Assert.Single(progress.Units).Message!);
    }

    // Answered by the one seam an add body's root is composed through, for an entity whose own
    // library root the instance agreed no spelling for.
    private static async Task<MonitorRefusalKind> TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync()
        => (await EntityAddDefaults.ComposeAsync(
            new AddDefaults(4, "/config/library"),
            ["G:/Downloads/P"],
            folderFor: null,
            (_, _) => Task.FromResult(1),
            (coveRoot, _) => Task.FromResult(
                new AddressedFolder(null, FolderAgreementRefusal.NothingResolved, coveRoot, [])),
            TestContext.Current.CancellationToken)).Refusal;

    // Each entry is the return of a real call rather than a named kind.
    private static IEnumerable<MonitorRefusalKind> Reachable()
    {
        yield return AddDefaultsProjector.From("[]", MonitorHost.OneRootFolder).Refusal;
        yield return AddDefaultsProjector.From(MonitorHost.UnsortedProfiles, "[]").Refusal;
        yield return MonitoringProjector.AcceptedStatus(409);
    }
}
