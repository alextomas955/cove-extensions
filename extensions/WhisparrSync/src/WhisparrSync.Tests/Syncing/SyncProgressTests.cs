using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Syncing;

public sealed class SyncProgressTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);

    // The sync declares one unit more than it has scenes, for the linking.
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(40, 3, 40, 3)]
    [InlineData(100, 3, 100, 3)]
    [InlineData(101, 4, 100, 0)]
    public void TheLinkingIsNotCountedAsAScene(int completed, int failed, int scenesDone, int scenesFailed)
    {
        var progress = SyncProgress.OfSync(
            Running() with { UnitsTotal = 101, UnitsCompleted = completed, UnitsFailed = failed }, Start);

        Assert.Equal(new SyncProgress(scenesDone, 100, scenesFailed, 1, null), progress);
    }

    [Fact]
    public void ASyncThatHasNotDeclaredItsScenesHasNoProgress()
        => Assert.Null(SyncProgress.OfSync(Running(), Start));

    // An estimate from the first scenes can be hours off.
    [Theory]
    [InlineData(1, 9, 5400d, null)]
    [InlineData(2, 9, 5400.7, 5400)]
    [InlineData(1, 10, 5400d, 5400)]
    [InlineData(2, 10, null, null)]
    public void TheTimeLeftIsGivenAfterTwoMinutesOrATenthOfTheScenes(
        int minutes, int completed, double? estimated, int? secondsLeft)
    {
        var progress = SyncProgress.OfSync(
            Running() with { UnitsTotal = 101, UnitsCompleted = completed, EtaSeconds = estimated },
            Start.AddMinutes(minutes));

        Assert.Equal(secondsLeft, progress?.SecondsLeft);
    }

    [Fact]
    public async Task ThePageCanReadHowFarARunningSyncIs()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var job = (await host.PostAsync<SyncEnqueued>("sync/run", new SyncRunRequest(false))).JobId!;
        Assert.Null((await ReadAsync(host)).Progress);

        host.Jobs.Holds(host.Jobs.GetJob(job)! with
        {
            Status = JobStatus.Running,
            UnitsTotal = 6,
            UnitsCompleted = 2,
            UnitsFailed = 1,
        });

        Assert.Equal((2, 5, 1), await ReadAsync(host) is { SyncRunning: true, Progress: { } progress }
            ? (progress.ScenesDone, progress.ScenesTotal, progress.ScenesFailed)
            : default);
    }

    private static JobInfo Running()
        => new("job-1", "sync", "a job", JobStatus.Running, 0, null, Start.UtcDateTime, null, null);

    private static Task<SyncPreviewRead> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<SyncPreviewRead>("sync/preview");
}
