using System.Net.Http.Json;
using WhisparrSync.Contracts;

namespace WhisparrSync.Tests.TestSupport;

// What a case does with one studio or performer, and with a selection of them.
internal sealed partial class WhisparrSyncHost
{
    /// <summary>
    /// Starts <see cref="ExampleLibrary"/> with the setup already read, so what a case finds in
    /// <see cref="WhisparrDouble.Requests"/> is what its own press sent.
    /// </summary>
    public static async Task<WhisparrSyncHost> StartReadyAsync(bool held, bool monitored = true)
    {
        var host = await ExampleLibrary.StartAsync(held, monitored);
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
        Assert.True((await PostAsync<SetupCheckView>("setup/check")).Ready);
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

    /// <summary>Queues a selection of studios and runs it to the end.</summary>
    public async Task<RecordingJobProgress> RunSelectionAsync(
        string verb, int[] studios, string? scope = null, CancellationTokenSource? stopping = null)
    {
        await PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb, scope, entityIds = studios });
        return await RunJobsAsync(stopping);
    }
}
