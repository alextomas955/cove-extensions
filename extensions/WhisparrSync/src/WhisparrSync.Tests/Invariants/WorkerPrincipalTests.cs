using System.Collections.Concurrent;
using Cove.Core.Auth;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Invariants;

// Cove leaves out the rows that the account behind a request may not see, and says nothing about
// it. The background worker has no account behind it, so it reads as System.
public sealed class WorkerPrincipalTests
{
    // The worker shows Whisparr's hidden performers of a scene it has just imported, by itself.
    [Fact]
    public async Task TheWorkerListsPerformersAsSystem()
    {
        await using var host = await ExampleLibrary.StartAsync(
            held: true, monitored: false, new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
        var seen = new ConcurrentQueue<(string Request, PrincipalKind? As)>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Route.StartsWith("performer/", StringComparison.Ordinal))
            {
                seen.Enqueue((sent.ToString(), principals.Current?.Kind));
            }

            return Task.CompletedTask;
        };
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OwnedScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));

        await worker.WakeAsync();

        Assert.Equal(
            [("POST performer/list", PrincipalKind.System), ("PUT performer/editor", PrincipalKind.System)], seen);
    }
}
