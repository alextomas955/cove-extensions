using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The pinned build answers an already-held scene and an unknown identifier with the same status and
// the same content type, so the classification reads the error code.
public sealed class AddAllMissingPlannerTests
{
    private const string AlreadyHeldFixture = "whisparr-v5-5.0.0.320-scene-add-already-held.json";

    private const string UnknownIdentifierFixture =
        "whisparr-v5-5.0.0.320-scene-add-unknown-identifier.json";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";
    private const string ThirdScene = "027393c9-e589-4548-8a7f-c04292a9de14";

    private static readonly AddDefaults Defaults = new(1, "/config/library");

    // Written here rather than taken from the shared monitor host: that host owns a real Cove
    // context, and this file compiles where those types are absent.
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The refresh comes last: a registration reaches the instance's catalogue only once one runs.
    [Fact]
    public async Task ThreeIdentifiersAreThreeRegistrationsThenOneCatalogueRefresh()
    {
        var client = Accepting();

        var run = await RunOver(client, [FirstScene, SecondScene, ThirdScene]);

        Assert.Equal(
            [
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
            ],
            client.Verbs);
        Assert.Equal(
            [FirstScene, SecondScene, ThirdScene],
            client.Acting
                .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
                .Select(call => call.ForeignId));
        Assert.Equal(AddAllMissingRunOutcome.Completed, run.Outcome);
        Assert.Equal(3, run.Registered);
    }

    [Fact]
    public async Task ASceneTheInstanceAlreadyHoldsIsCountedAsHeldRatherThanRefused()
    {
        var client = AddingAnswers(RecordingWhisparrClient.Json(400, ProbeFixtures.Read(AlreadyHeldFixture)));

        var run = await RunOver(client, [FirstScene, SecondScene]);

        Assert.Equal(0, run.Registered);
        Assert.Equal(2, run.AlreadyHeld);
        Assert.Equal(0, run.Refused);
    }

    // The refresh makes the instance re-read its metadata source for the whole entity, so it is
    // still worth sending when the run registered nothing.
    [Fact]
    public async Task ARunThatRegisteredNothingStillRefreshesTheCatalogue()
    {
        var client = AddingAnswers(RecordingWhisparrClient.Json(400, ProbeFixtures.Read(AlreadyHeldFixture)));

        await RunOver(client, [FirstScene]);

        Assert.Contains(nameof(IWhisparrClient.RefreshCatalogueAsync), client.Verbs);
    }

    [Fact]
    public async Task AnIdentifierTheInstanceDoesNotRecogniseIsRefusedRatherThanHeld()
    {
        var client = AddingAnswers(RecordingWhisparrClient.Json(400, ProbeFixtures.Read(UnknownIdentifierFixture)));

        var run = await RunOver(client, [FirstScene]);

        Assert.Equal(0, run.AlreadyHeld);
        Assert.Equal(1, run.Refused);
    }

    [Fact]
    public void AnUnreadableAnswerIsRefusedRatherThanHeld()
    {
        Assert.Equal(
            SceneRegistration.Refused,
            AddAllMissingPlanner.Classify(RecordingWhisparrClient.Json(500, "not json")));
        Assert.Equal(
            SceneRegistration.Refused,
            AddAllMissingPlanner.Classify(RecordingWhisparrClient.Json(400, string.Empty)));
        Assert.Equal(
            SceneRegistration.Refused,
            AddAllMissingPlanner.Classify(RecordingWhisparrClient.Json(409, "[]")));
    }

    [Fact]
    public async Task ARegistrationThatGotNoAnswerIsCountedApartAndTheRunCarriesOn()
    {
        var client = Accepting();

        var run = await AddAllMissingPlanner.RunAsync(
            Identities([FirstScene, SecondScene]),
            (identity, ct) => identity == FirstScene
                ? Task.FromResult(AddAllMissingPlanner.Classify(null))
                : Register(client, identity, ct),
            ct => Refresh(client, ct),
            TestCt);

        Assert.Equal(1, run.Unanswered);
        Assert.Equal(0, run.Refused);
        Assert.Equal(1, run.Registered);
        Assert.Equal(AddAllMissingRunOutcome.Completed, run.Outcome);
    }

    // The bounded read answers a success status with an empty body and states the refusal on the
    // answer itself, so a classification reading only status and body would count it as registered.
    [Fact]
    public async Task AnAnswerLargerThanTheReadBoundIsNotCountedAsRegistered()
    {
        var client = Accepting();

        var run = await AddAllMissingPlanner.RunAsync(
            Identities([FirstScene, SecondScene]),
            (identity, ct) => identity == FirstScene
                ? Task.FromResult(AddAllMissingPlanner.Classify(
                    new WhisparrResponse(200, "application/json", string.Empty)
                    {
                        Refusal = MonitorRefusalKind.AnswerTooLargeToRead,
                    }))
                : Register(client, identity, ct),
            ct => Refresh(client, ct),
            TestCt);

        Assert.Equal(1, run.Unanswered);
        Assert.Equal(1, run.Registered);
        Assert.Equal(0, run.AlreadyHeld);
    }

    // A distinct outcome rather than a completed run: a job that did nothing still appears in the
    // host's Job Drawer, where a completed outcome reads as work that happened.
    [Fact]
    public async Task ARunOverNoIdentifierSendsNothingAndSaysSo()
    {
        var client = Accepting();

        var run = await RunOver(client, []);

        Assert.Empty(client.Verbs);
        Assert.Equal(AddAllMissingRunOutcome.NothingToRegister, run.Outcome);
        Assert.Equal(0, run.Registered);
    }

    [Fact]
    public async Task ARunStoppedPartWayIsCancelledAndKeepsWhatItRegistered()
    {
        var client = Accepting();
        using var stopping = new CancellationTokenSource();

        var run = await AddAllMissingPlanner.RunAsync(
            Identities([FirstScene, SecondScene, ThirdScene]),
            async (identity, ct) =>
            {
                var answered = await Register(client, identity, ct);
                await stopping.CancelAsync();
                return answered;
            },
            ct => Refresh(client, ct),
            stopping.Token);

        Assert.Equal(AddAllMissingRunOutcome.Cancelled, run.Outcome);
        Assert.Equal(1, run.Registered);
    }

    [Fact]
    public async Task ARunStoppedDuringTheCatalogueRefreshKeepsWhatItRegistered()
    {
        var client = Accepting();
        using var stopping = new CancellationTokenSource();

        var run = await AddAllMissingPlanner.RunAsync(
            Identities([FirstScene, SecondScene]),
            (identity, ct) => Register(client, identity, ct),
            ct =>
            {
                stopping.Cancel();
                return Task.FromCanceled(ct);
            },
            stopping.Token);

        Assert.Equal(AddAllMissingRunOutcome.Cancelled, run.Outcome);
        Assert.Equal(2, run.Registered);
    }

    [Fact]
    public async Task ACancelledRunIssuesNoCatalogueRefresh()
    {
        var client = Accepting();
        using var stopping = new CancellationTokenSource();

        await AddAllMissingPlanner.RunAsync(
            Identities([FirstScene, SecondScene]),
            async (identity, ct) =>
            {
                var answered = await Register(client, identity, ct);
                await stopping.CancelAsync();
                return answered;
            },
            ct => Refresh(client, ct),
            stopping.Token);

        Assert.DoesNotContain(
            nameof(IWhisparrClient.RefreshCatalogueAsync), client.Verbs);
    }

    // Every call the run makes leaves through the recorded seam, and the seam declares no member
    // that retracts: no method takes a verb or a path, and only SearchMonitoredAsync and
    // SearchScenesAsync send a search command. So a verb list holding neither is the whole
    // guarantee, and nothing the run never happened to reach is left unaccounted for.
    [Fact]
    public async Task NothingTheRunIssuesGrabsAndNothingInItRetracts()
    {
        var client = Accepting();

        await RunOver(client, [FirstScene, SecondScene]);

        Assert.NotEmpty(client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.SearchMonitoredAsync), client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.SearchScenesAsync), client.Verbs);
    }

    private static RecordingWhisparrClient Accepting()
        => AddingAnswers(RecordingWhisparrClient.Json(201, "{\"id\":31}"));

    private static RecordingWhisparrClient AddingAnswers(WhisparrResponse add)
        => new RecordingWhisparrClient()
            .Answering(nameof(IWhisparrClient.AddSceneAsync), add)
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));

    private static Task<AddAllMissingRun> RunOver(
        RecordingWhisparrClient client, IReadOnlyList<string> identities)
        => AddAllMissingPlanner.RunAsync(
            Identities(identities),
            (identity, ct) => Register(client, identity, ct),
            ct => Refresh(client, ct),
            TestCt);

    private static async Task<SceneRegistration> Register(
        RecordingWhisparrClient client, string identity, CancellationToken ct)
        => AddAllMissingPlanner.Classify(
            await client.AddSceneAsync(identity, monitored: false, Defaults, ct));

    private static async Task Refresh(RecordingWhisparrClient client, CancellationToken ct)
        => await client.RefreshCatalogueAsync(WhisparrEntityKind.Studio, 31, ct);

    // Asynchronous between items rather than a list dressed as one, so the run is driven through
    // the same suspension points a database read would suspend at.
    private static async IAsyncEnumerable<string> Identities(IReadOnlyList<string> identities)
    {
        foreach (var identity in identities)
        {
            await Task.Yield();
            yield return identity;
        }
    }
}
