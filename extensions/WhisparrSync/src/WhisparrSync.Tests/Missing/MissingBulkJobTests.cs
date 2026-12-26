using Cove.Core.Auth;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingBulkJobTests
{
    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A background run carries no principal of its own, and Cove's per-principal query filters
    // answer an anonymous reader with zero rows and no error. The principal is read inside the run's
    // own body, the only place the elevation can be observed.
    [Fact]
    public async Task TheRunElevatesItsOwnScopeToSystem()
    {
        var principals = new FakePrincipalAccessor();
        var services = new ServiceCollection()
            .AddSingleton<ICurrentPrincipalAccessor>(principals)
            .BuildServiceProvider();

        PrincipalKind? seen = null;
        var run = await MissingBulkJob.RunAsync(
            new MissingBulkBatch(WhisparrEntityKind.Studio, 4, [FirstScene], MissingBulkVerb.Monitor),
            services.GetRequiredService<IServiceScopeFactory>(),
            (IServiceProvider scoped, CancellationToken _) =>
            {
                seen = scoped.GetRequiredService<ICurrentPrincipalAccessor>().Current?.Kind;
                return Task.FromResult(SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured));
            },
            new RecordingJobProgress(),
            TestCt);

        Assert.NotNull(run);
        Assert.Equal(PrincipalKind.System, seen);

        // Restored after the run, so the elevation is the run's own span rather than the process's.
        Assert.Null(principals.Current);
    }

    // Reported as monitoring either way, a reader who unmonitored a page would read that the run
    // had done the opposite of what they asked for.
    [Theory]
    [InlineData(
        MissingBulkRunOutcome.EverySceneFailed, 0, 0, 3, MissingBulkVerb.Monitor,
        "Nothing was monitored. Whisparr refused all 3 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(
        MissingBulkRunOutcome.EverySceneFailed, 0, 0, 1200, MissingBulkVerb.Monitor,
        "Nothing was monitored. Whisparr refused all 1,200 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(
        MissingBulkRunOutcome.Completed, 0, 4, 0, MissingBulkVerb.Monitor,
        "Nothing was monitored. 4 scenes already monitored.")]
    [InlineData(
        MissingBulkRunOutcome.Cancelled, 1, 0, 0, MissingBulkVerb.Monitor,
        "1 scene monitored, then cancelled.")]
    [InlineData(
        MissingBulkRunOutcome.Cancelled, 0, 0, 0, MissingBulkVerb.Monitor,
        "Nothing was monitored. The job was cancelled.")]
    [InlineData(
        MissingBulkRunOutcome.EverySceneFailed, 0, 0, 3, MissingBulkVerb.Unmonitor,
        "Nothing was unmonitored. Whisparr refused all 3 scenes. The reason is in Whisparr's System → Log Files.")]
    [InlineData(
        MissingBulkRunOutcome.Completed, 2, 1, 0, MissingBulkVerb.Monitor,
        "2 scenes monitored, 1 already monitored.")]
    [InlineData(
        MissingBulkRunOutcome.Completed, 2, 1, 0, MissingBulkVerb.Unmonitor,
        "2 scenes unmonitored, 1 already unmonitored.")]
    internal void TheRunsOneLineCountsTheOutcomeAndNamesTheVerbItCarriedOut(
        MissingBulkRunOutcome outcome,
        int marked,
        int alreadyThere,
        int refused,
        MissingBulkVerb verb,
        string expected)
        => Assert.Equal(
            expected,
            MissingBulkJob.SummaryOf(
                new MissingBulkRun(outcome, marked, alreadyThere, refused), verb));
}
