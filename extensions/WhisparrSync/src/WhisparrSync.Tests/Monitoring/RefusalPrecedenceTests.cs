using Cove.Core.Entities;
using WhisparrSync.Adding;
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

    // Each row drives one reachable case through the real deciders and names the kind it produces,
    // so a decider that stopped answering its kind fails here.
    [Theory]
    [InlineData(nameof(TheKindNoConnectionProducesAsync), MonitorRefusalKind.NotConfigured)]
    [InlineData(nameof(TheKindNoMetadataLinkProducesAsync), MonitorRefusalKind.NoIdentityInThisNamespace)]
    [InlineData(
        nameof(TheKindTwoDisagreeingIdentitiesProduceAsync), MonitorRefusalKind.SeveralIdentitiesInThisNamespace)]
    [InlineData(nameof(TheKindAMonitorableEntityProducesAsync), MonitorRefusalKind.None)]
    [InlineData(nameof(TheKindAnAnswerPastTheReadBoundProducesAsync), MonitorRefusalKind.AnswerTooLargeToRead)]
    [InlineData(
        nameof(TheKindAnEntityTheInstanceDoesNotHoldProducesAsync), MonitorRefusalKind.InstanceHoldsNoSuchEntity)]
    [InlineData(
        nameof(TheKindAReadBackThatFindsNothingProducesAsync), MonitorRefusalKind.InstanceDidNotReportTheChange)]
    [InlineData(
        nameof(TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync), MonitorRefusalKind.NoAgreedRootForThisEntity)]
    [InlineData(
        nameof(TheKindALibraryPathWithNoRootFolderProducesAsync), MonitorRefusalKind.NoRootFolderInThisLibraryPath)]
    [InlineData(
        nameof(TheKindAnEntityTheCallerCannotReadProducesAsync), MonitorRefusalKind.CallerMayNotReachThisEntity)]
    [InlineData(nameof(TheKindAnEmptyProfileListProducesAsync), MonitorRefusalKind.NoQualityProfile)]
    [InlineData(nameof(TheKindAnEmptyRootFolderListProducesAsync), MonitorRefusalKind.NoRootFolder)]
    [InlineData(nameof(TheKindAnAnswerTheInstanceDeclinedProducesAsync), MonitorRefusalKind.InstanceRefused)]
    public async Task EachReachableCaseProducesItsOwnRefusalKind(string reachableCase, MonitorRefusalKind expected)
    {
        var produced = await (reachableCase switch
        {
            nameof(TheKindNoConnectionProducesAsync) => TheKindNoConnectionProducesAsync(),
            nameof(TheKindNoMetadataLinkProducesAsync) => TheKindNoMetadataLinkProducesAsync(),
            nameof(TheKindTwoDisagreeingIdentitiesProduceAsync) => TheKindTwoDisagreeingIdentitiesProduceAsync(),
            nameof(TheKindAMonitorableEntityProducesAsync) => TheKindAMonitorableEntityProducesAsync(),
            nameof(TheKindAnAnswerPastTheReadBoundProducesAsync) => TheKindAnAnswerPastTheReadBoundProducesAsync(),
            nameof(TheKindAnEntityTheInstanceDoesNotHoldProducesAsync)
                => TheKindAnEntityTheInstanceDoesNotHoldProducesAsync(),
            nameof(TheKindAReadBackThatFindsNothingProducesAsync) => TheKindAReadBackThatFindsNothingProducesAsync(),
            nameof(TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync)
                => TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync(),
            nameof(TheKindALibraryPathWithNoRootFolderProducesAsync)
                => TheKindALibraryPathWithNoRootFolderProducesAsync(),
            nameof(TheKindAnEntityTheCallerCannotReadProducesAsync)
                => TheKindAnEntityTheCallerCannotReadProducesAsync(),
            nameof(TheKindAnEmptyProfileListProducesAsync) => TheKindAnEmptyProfileListProducesAsync(),
            nameof(TheKindAnEmptyRootFolderListProducesAsync) => TheKindAnEmptyRootFolderListProducesAsync(),
            nameof(TheKindAnAnswerTheInstanceDeclinedProducesAsync)
                => TheKindAnAnswerTheInstanceDeclinedProducesAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(reachableCase), reachableCase, null),
        });

        Assert.Equal(expected, produced);
    }

    // Driven through the mapped route, so what is produced is the handler's own short-circuit order.
    // A performer with nothing configured and no identity row holds both reasons at once.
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
            nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(404, string.Empty));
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

        await host.PostBulkAsync("studios", "monitor", studioId);
        await host.RunEnqueuedBatchAsync(progress);

        return Enum.Parse<MonitorRefusalKind>(Assert.Single(progress.Units).Message!);
    }

    // Answered by the one seam an add body's root is composed through, for an entity whose own
    // library root the instance agreed no spelling for.
    private static async Task<MonitorRefusalKind> TheKindAnEntityWhoseRootAgreedOnNothingProducesAsync()
        => (await EntityRootStep.ComposeAsync(
            new RunWideAdd(4, "/config/library"),
            ["/config/library"],
            ["G:/Downloads/P"],
            (_, _, _) => Task.FromResult(1),
            (coveRoot, _) => Task.FromResult(
                new AddressedFolder(null, FolderAgreementRefusal.NothingResolved, coveRoot, [])),
            TestContext.Current.CancellationToken)).Refusal.Kind;

    private static async Task<MonitorRefusalKind> TheKindALibraryPathWithNoRootFolderProducesAsync()
        => (await EntityRootStep.ComposeAsync(
            new RunWideAdd(4, "/config/library"),
            ["/config/library"],
            ["G:/Downloads/P"],
            (_, _, _) => Task.FromResult(1),
            (coveRoot, _) => Task.FromResult(new AddressedFolder("/downloads", null, coveRoot, [])),
            TestContext.Current.CancellationToken)).Refusal.Kind;

    private static Task<MonitorRefusalKind> TheKindAnEmptyProfileListProducesAsync()
        => Task.FromResult(
            AddDefaultsProjector.From("[]", MonitorHost.OneRootFolder, new AddChoices(null, null)).Refusal.Kind);

    private static Task<MonitorRefusalKind> TheKindAnEmptyRootFolderListProducesAsync()
        => Task.FromResult(
            AddDefaultsProjector.From(MonitorHost.UnsortedProfiles, "[]", new AddChoices(null, null)).Refusal.Kind);

    private static Task<MonitorRefusalKind> TheKindAnAnswerTheInstanceDeclinedProducesAsync()
        => Task.FromResult(WhisparrResponse.OutcomeOf(409));
}
