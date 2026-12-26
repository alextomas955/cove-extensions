using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

/// <summary>The three routes of the Missing tab that queue a job, and what a case does with them.</summary>
internal static class MissingJobs
{
    /// <summary>The ticked scenes of one page.</summary>
    public const string Ticked = "bulk-monitor";

    /// <summary>Every scene the tab lists.</summary>
    public const string MonitorAll = "monitor-all";

    public const string UnmonitorAll = "unmonitor-all";

    /// <summary>
    /// The finished setup of <see cref="ExampleLibrary"/>, and a studio in Whisparr with these scenes,
    /// none of them monitored. Cove holds none of them.
    /// </summary>
    public static async Task<WhisparrSyncHost> StartAsync(params string[] held)
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        foreach (var scene in held)
        {
            Holds(host, scene);
        }

        return host;
    }

    public static JsonObject Holds(WhisparrSyncHost host, string scene, bool monitored = false)
        => host.Whisparr.Holds(host.Whisparr.Knows(scene, ExampleLibrary.Studio), monitored);

    public static void Excludes(WhisparrSyncHost host, string scene)
        => host.Whisparr.Exclusions.Add(new()
        {
            ["id"] = 900 + host.Whisparr.Exclusions.Count,
            ["foreignId"] = scene,
            ["reason"] = "manual",
        });

    public static Task<HttpResponseMessage> PostAsync(WhisparrSyncHost host, string below, object? body = null)
        => host.Http.PostAsJsonAsync(host.Route(below), body ?? new { }, TestContext.Current.CancellationToken);

    /// <summary>Queues the job. A route for every listed scene takes no scenes and has its own verb.</summary>
    public static async Task QueueAsync(WhisparrSyncHost host, string route, string verb, params string[] ticked)
    {
        var queued = await host.PostAsync<MissingBulkEnqueued>(
            $"entity/studio/1/missing/{RouteFor(route, verb)}",
            route == Ticked ? new { providerSceneIds = ticked, verb } : null);
        Assert.Equal((host.Jobs.GetAllJobs()[^1].Id, MissingRefusalKind.None), (queued.JobId, queued.Refusal));
        host.Whisparr.Forget();
    }

    public static async Task<RecordingJobProgress> RunAsync(
        WhisparrSyncHost host, string route, string verb, params string[] ticked)
    {
        await QueueAsync(host, route, verb, ticked);
        return await host.RunJobsAsync();
    }

    /// <summary>What Whisparr answers from the moment the job has checked the setup again.</summary>
    public static void AnswersAfterTheChecks(WhisparrSyncHost host, Func<SentRequest, HttpResponseMessage?> answer)
    {
        var read = false;
        host.Whisparr.Answering = sent =>
        {
            read |= sent.Is(HttpMethod.Get, "config/host");
            return read ? answer(sent) : null;
        };
    }

    public static HttpResponseMessage Error() => WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}");

    public static HttpResponseMessage Lost() => throw new HttpRequestException("The connection was lost.");

    public static bool IsWorks(SentRequest sent) => sent.Route == $"studio/{ExampleLibrary.Studio}/works";

    /// <summary>The number Whisparr has given the scene.</summary>
    public static int NumberOf(WhisparrSyncHost host, string scene) => RowOf(host, scene)["id"]!.GetValue<int>();

    public static bool IsMonitored(WhisparrSyncHost host, string scene)
        => RowOf(host, scene)["monitored"]!.GetValue<bool>();

    private static JsonObject RowOf(WhisparrSyncHost host, string scene)
        => host.Whisparr.Scenes.Single(row => row["foreignId"]!.GetValue<string>() == scene);

    private static string RouteFor(string route, string verb)
        => route == Ticked || verb == "monitor" ? route : UnmonitorAll;
}
