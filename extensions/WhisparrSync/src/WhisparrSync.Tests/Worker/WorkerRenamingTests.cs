using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Worker;

// Whisparr's own renaming stays off beside an active Renamer.
public sealed class WorkerRenamingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // Cove tells its extensions nothing about the others, so the worker compares each wake with the one
    // before it. Whisparr is asked on the wake that finds a change and with each pass.
    [Fact]
    public async Task ARenamerTurnedOnTurnsWhisparrsRenamingOffAtTheNextWake()
    {
        await using var host = await StartAsync();
        await using var worker = RunningWorker.Start(host);
        SetRenaming(host, true);
        await worker.WakeAsync();
        await worker.WakeAsync();
        Assert.True(Renames(host));

        host.Renamer.Install();
        await worker.WakeAsync();
        Assert.False(Renames(host));

        host.Whisparr.Forget();
        SetRenaming(host, true);
        await worker.WakeAsync();
        Assert.True(Renames(host));
        Assert.Empty(host.Whisparr.Requests);

        await host.Renamer.DisableAsync();
        await worker.WakeAsync();
        await host.Renamer.EnableAsync();
        await worker.WakeAsync();
        Assert.False(Renames(host));
    }

    [Fact]
    public async Task EachPassTurnsOffRenamingThatWasTurnedOnAgainBesideRenamer()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        await using var worker = RunningWorker.Start(host);

        for (var pass = 0; pass < 2; pass++)
        {
            SetRenaming(host, true);
            await worker.PassAsync();
            Assert.False(Renames(host));
        }
    }

    private static Task<WhisparrSyncHost> StartAsync()
        => WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));

    private static void SetRenaming(WhisparrSyncHost host, bool on)
        => (host.Whisparr.Naming["renameMovies"], host.Whisparr.Naming["renameScenes"]) = (on, on);

    private static bool Renames(WhisparrSyncHost host)
        => host.Whisparr.Naming["renameMovies"]!.GetValue<bool>() || host.Whisparr.Naming["renameScenes"]!.GetValue<bool>();
}
