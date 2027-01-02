using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The bodies are written out, because a serialized one cannot leave a member out.
public sealed class BulkEndpointTests
{
    private const int Cap = 1000;

    // The missing action is named before the size of the selection. A user told to split one would
    // send two halves that name no action either.
    [Theory]
    [InlineData("""{"verb":"monitor","entityIds":[1]}""", "UNSUPPORTED_ENTITY_TYPE")]
    [InlineData("""{"entityType":"tags","verb":"monitor","entityIds":[1]}""", "UNSUPPORTED_ENTITY_TYPE")]
    [InlineData("""{"entityType":"studios","entityIds":[1]}""", "MISSING_VERB")]
    [InlineData("""{"entityType":"studios","verb":null,"entityIds":[1]}""", "MISSING_VERB")]
    [InlineData("""{"entityType":"studios","entityIds":[MANY]}""", "MISSING_VERB")]
    [InlineData("""{"entityType":"studios","verb":"grab","entityIds":[1]}""", null)]
    [InlineData("""{"entityType":"studios","verb":"monitor"}""", "MISSING_ENTITY_IDS")]
    [InlineData("""{"entityType":"studios","verb":"monitor","entityIds":[]}""", "NOTHING_SELECTED")]
    [InlineData("""{"entityType":"studios","verb":"monitor","entityIds":[MANY]}""", "TOO_MANY_IDS")]
    public async Task ARequestThatCannotBeRunIsRefusedAndQueuesNothing(string body, string? code)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        using var answered = await PostAsync(host, body.Replace("MANY", Ids(Cap + 1), StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        if (code is not null)
        {
            var refusal = (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(Ct))!;
            Assert.Equal(code, refusal.Code);
            Assert.Equal(code == "TOO_MANY_IDS", refusal.Max == Cap);
        }

        Assert.Empty(host.Jobs.Enqueued);
    }

    // The job list shows only the description. The last row is a body in Cove's own spelling.
    [Theory]
    [InlineData("""{"entityType":"studios","verb":"monitor","scope":"futureScenes","entityIds":[1,2]}""", "Monitor new releases, 2 studios")]
    [InlineData("""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[MANY]}""", "Monitor all scenes, 1000 studios")]
    [InlineData("""{"entityType":"performers","verb":"monitor","entityIds":[1,2]}""", "Monitor, 2 performers")]
    [InlineData("""{"entityType":"performers","verb":"unmonitor","entityIds":[1]}""", "Unmonitor, 1 performer")]
    [InlineData("""{"entityType":"studios","verb":"unmonitor","entityIds":[1]}""", "Unmonitor, 1 studio")]
    [InlineData("""{"EntityType":"studios","Verb":"searchAllMonitored","EntityIds":[1,2]}""", "Search all monitored, 2 studios")]
    [InlineData("""{"entityType":"performers","verb":"syncScenes","entityIds":[1,2]}""", "Sync my scenes, 2 performers")]
    public async Task ASelectionIsOneJobThatRunsAloneAndNamesTheRowThatWasPressed(string body, string description)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        using var answered = await PostAsync(host, body.Replace("MANY", Ids(Cap), StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(
            ("ext:" + host.Extension.Id + ":monitoring-bulk", "[Whisparr Sync] " + description, true),
            (job.Type, job.Description, job.Exclusive));
        Assert.NotNull(host.Jobs.GetJob((await answered.Content.ReadFromJsonAsync<JobEnqueued>(Ct))!.JobId));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Ids(int count) => string.Join(',', Enumerable.Range(1, count));

    private static async Task<HttpResponseMessage> PostAsync(WhisparrSyncHost host, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        return await host.Http.PostAsync(host.Route("entities/bulk-monitor"), content, Ct);
    }
}
