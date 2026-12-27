using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.TestSupport;

// What a case does with one studio or performer, and with a selection of them.
internal sealed partial class WhisparrSyncHost
{
    /// <summary>
    /// Starts <see cref="ExampleLibrary"/> with the setup already read, so what a case finds in
    /// <see cref="WhisparrDouble.Requests"/> is what its own press sent.
    /// </summary>
    public static async Task<WhisparrSyncHost> StartReadyAsync(
        bool held, bool monitored = true, TimeProvider? clock = null)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored, clock);
        await host.HoldSetupAsync();
        return host;
    }

    /// <summary>Checks the setup, which is then held, and forgets the requests sent so far.</summary>
    /// <remarks>
    /// Whisparr's metadata source is held too, because Whisparr has locked it. A case about that read
    /// unlocks it before it calls this.
    /// </remarks>
    public async Task HoldSetupAsync()
    {
        var setup = await PostAsync<SetupCheckView>("setup/check");
        Assert.DoesNotContain(setup.Items, item => item.State is SetupCheckState.Failed);
        Assert.True(setup.Ready);
        Whisparr.Forget();
    }

    public Task<EntityMonitoringView> ReadEntityAsync(string kind = "studio", int coveId = 1)
        => GetAsync<EntityMonitoringView>($"entity/{kind}/{coveId}/monitoring");

    public Task<EntityMonitoringView> PressEntityAsync(
        string verb, object? body = null, string kind = "studio", int coveId = 1)
        => PostAsync<EntityMonitoringView>($"entity/{kind}/{coveId}/{verb}", body);

    /// <summary>Posts to the route below the prefix and gives the answer back, a refusal included.</summary>
    public Task<HttpResponseMessage> PostRawAsync(string below, object? body = null)
        => Http.PostAsJsonAsync(Route(below), body ?? new { }, Ct);

    /// <summary>
    /// Adds a studio to Cove, and to Whisparr as well where <paramref name="monitored"/> says how it
    /// holds it.
    /// </summary>
    public Task<int> AddStudioAsync(string foreignId, bool? monitored = null)
    {
        if (monitored is { } flag)
        {
            Whisparr.HoldsStudio(foreignId, flag);
        }

        return Library.StudioAsync(foreignId);
    }

    /// <summary>Gives a studio of Cove one more link.</summary>
    public async Task LinkStudioAsync(int studioId, string remoteId, string endpoint)
    {
        await using var db = NewContext();
        db.Add(new StudioRemoteId { StudioId = studioId, Endpoint = endpoint, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Stores the profile every add names, as the settings page does.</summary>
    public async Task ChooseProfileAsync(
        int id, string chosenAt = WhisparrDouble.Address, string name = "HD Films")
    {
        var stored = await StoredOptionsAsync();
        await StoreOptionsAsync(stored with
        {
            Connection = stored.Connection! with
            {
                ChosenQualityProfile = new ChosenQualityProfile { Address = chosenAt, Id = id, Name = name },
            },
        });
    }

    /// <summary>The kind of the refusal in an answer, as it is spelled on the wire.</summary>
    /// <remarks>An answer whose refusal can name nothing carries the kind alone.</remarks>
    public static string RefusalKindIn(JsonObject answered)
        => (answered["refusal"] is JsonObject refusal ? refusal["kind"] : answered["refusal"])!.GetValue<string>();

    /// <summary>How a job ends the unit of one selected entity or scene.</summary>
    public static ReportedUnit Unit(
        int coveId, JobUnitOutcome outcome, Enum? refusal = null)
        => new(
            coveId.ToString(CultureInfo.InvariantCulture),
            outcome,
            refusal?.ToString(),
            Disposed: true);

    /// <summary>Queues a selection of studios and runs it to the end.</summary>
    public async Task<RecordingJobProgress> RunSelectionAsync(
        string verb, int[] studios, string? scope = null, CancellationTokenSource? stopping = null)
    {
        await PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb, scope, entityIds = studios });
        return await RunJobsAsync(stopping);
    }

    /// <summary>Presses "Add my scenes" for the whole library and runs the job to the end.</summary>
    public async Task<RecordingJobProgress> SyncLibraryAsync(
        bool alsoMonitor = false, CancellationTokenSource? stopping = null)
    {
        Assert.NotNull((await PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor })).JobId);
        return await RunJobsAsync(stopping);
    }

    /// <summary>Presses "Link my files" for one studio or performer and runs the job to the end.</summary>
    public async Task<RecordingJobProgress> LinkEntityAsync(
        string kind = "studio", int coveId = 1, CancellationTokenSource? stopping = null)
    {
        Assert.NotNull((await PostAsync<LinkFilesEnqueued>($"entity/{kind}/{coveId}/link-files")).JobId);
        return await RunJobsAsync(stopping);
    }

    /// <summary>Reads the missing scenes of a studio or performer, the first page where nothing is asked.</summary>
    public Task<MissingPageView> MissingPageAsync(string kind = "studio", string query = "")
        => GetAsync<MissingPageView>($"entity/{kind}/1/missing{query}");
}
