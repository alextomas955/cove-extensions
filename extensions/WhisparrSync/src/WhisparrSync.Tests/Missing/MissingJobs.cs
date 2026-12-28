using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

internal static class MissingJobs
{
    public const string Ticked = "bulk-monitor";

    public const string MonitorAll = "monitor-all";

    public const string UnmonitorAll = "unmonitor-all";

    /// <summary>
    /// The finished setup of <see cref="ExampleLibrary"/>, and a studio in Whisparr with these
    /// scenes, none of them monitored. Cove holds none of them.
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

    /// <summary>A route for every listed scene takes no scenes and has its own verb.</summary>
    public static async Task QueueAsync(WhisparrSyncHost host, string route, string verb, params string[] ticked)
    {
        var queued = await host.PostAsync<JobEnqueued>(
            $"entity/studio/1/missing/{RouteFor(route, verb)}",
            route == Ticked ? new { providerSceneIds = ticked, verb } : null);
        Assert.Equal(host.LastJob.Id, queued.JobId);
        host.Whisparr.Forget();
    }

    public static async Task<RecordingJobProgress> RunAsync(
        WhisparrSyncHost host, string route, string verb, params string[] ticked)
    {
        await QueueAsync(host, route, verb, ticked);
        return await host.RunJobsAsync();
    }

    /// <summary>
    /// The units of the scenes. A run that monitors has one more, for its look at the library.
    /// </summary>
    public static IReadOnlyList<ReportedUnit> SceneUnits(RecordingJobProgress progress)
        => [.. progress.Units.Where(unit => unit.UnitId != "library-check")];

    public static bool IsWorks(SentRequest sent) => sent.Route == $"studio/{ExampleLibrary.Studio}/works";

    public static int NumberOf(WhisparrSyncHost host, string scene)
        => host.Whisparr.SceneRow(scene)["id"]!.GetValue<int>();

    public static bool IsMonitored(WhisparrSyncHost host, string scene)
        => host.Whisparr.SceneRow(scene)["monitored"]!.GetValue<bool>();

    private static string RouteFor(string route, string verb)
        => route == Ticked || verb == "monitor" ? route : UnmonitorAll;
}
