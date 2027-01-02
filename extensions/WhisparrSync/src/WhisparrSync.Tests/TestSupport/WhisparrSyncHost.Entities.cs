using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.TestSupport;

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

    public Task<HttpResponseMessage> PostRawAsync(string below, object? body = null)
        => Http.PostAsJsonAsync(Route(below), body ?? new { }, Ct);

    public Task<int> AddStudioAsync(string foreignId, bool? monitored = null)
    {
        if (monitored is { } flag)
        {
            Whisparr.HoldsStudio(foreignId, flag);
        }

        return Library.StudioAsync(foreignId);
    }

    public async Task LinkStudioAsync(int studioId, string remoteId, string endpoint)
    {
        await using var db = NewContext();
        db.Add(new StudioRemoteId { StudioId = studioId, Endpoint = endpoint, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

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

    public static ReportedUnit Unit(
        int coveId, JobUnitOutcome outcome, Enum? refusal = null)
        => new(
            coveId.ToString(CultureInfo.InvariantCulture),
            outcome,
            refusal?.ToString(),
            Disposed: true);

    public async Task<RecordingJobProgress> RunSelectionAsync(
        string verb, int[] studios, string? scope = null, CancellationTokenSource? stopping = null)
    {
        await PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb, scope, entityIds = studios });
        return await RunJobsAsync(stopping);
    }

    public async Task<RecordingJobProgress> SyncLibraryAsync(
        bool alsoMonitor = false, CancellationTokenSource? stopping = null)
    {
        Assert.NotNull((await PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor })).JobId);
        return await RunJobsAsync(stopping);
    }

    public async Task<RecordingJobProgress> LinkEntityAsync(
        string kind = "studio", int coveId = 1, CancellationTokenSource? stopping = null)
    {
        await QueueLinkAsync(kind, coveId);
        return await RunJobsAsync(stopping);
    }

    /// <summary>Queues the job that links the files of one entity, as a monitor does.</summary>
    public async Task QueueLinkAsync(string kind = "studio", int coveId = 1)
    {
        using var scope = CreateScope();
        scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>().Set(Caller);
        await LinkEntityFilesJob.EnqueueAsync(
            scope.ServiceProvider.GetRequiredService<EntityJobs>(),
            Enum.Parse<WhisparrEntityKind>(kind, ignoreCase: true),
            coveId,
            markListed: false,
            Ct);
    }

    public Task<MissingPageView> MissingPageAsync(string kind = "studio", string query = "")
        => GetAsync<MissingPageView>($"entity/{kind}/1/missing{query}");
}
