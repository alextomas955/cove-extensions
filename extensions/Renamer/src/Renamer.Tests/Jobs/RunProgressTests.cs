using Renamer.Jobs;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Jobs;

public sealed class RunProgressTests
{
    private const long Gib = 1L << 30;

    [Fact]
    public void ALargeFile_CountsByItsSize_AndRaisesTheProgressWhileItIsCopied()
    {
        var sink = new FakeJobProgress();
        var run = new RunProgress(sink);
        for (int i = 0; i < 1000; i++)
        {
            run.Count([]);
        }

        run.Count([Gib]);
        run.Count([9 * Gib]);
        Assert.All(sink.Reports, r => Assert.Equal(0d, r.Percent));
        Assert.Equal("Items planned: 1002", sink.Reports[^1].Message);

        run.CountingDone();
        for (int i = 0; i < 1002; i++)
        {
            run.Planned();
        }

        Assert.InRange(sink.LastPercent!.Value, 0.001, 0.02);

        var small = run.StartFile(Gib);
        small.Copied(Gib);
        small.Done();
        Assert.InRange(sink.LastPercent!.Value, 0.1, 0.12);

        var large = run.StartFile(9 * Gib);
        large.Copied(9 * Gib);
        Assert.InRange(sink.LastPercent!.Value, 0.8, 0.83);
        large.Checked(4 * Gib);
        Assert.InRange(sink.LastPercent!.Value, 0.88, 0.92);
        large.Checked(5 * Gib);
        Assert.InRange(sink.LastPercent!.Value, 0.99, 0.99999);
    }

    [Fact]
    public void AKindThatStops_LeavesNothingOpenForTheNextOne()
    {
        var sink = new FakeJobProgress();
        var run = new RunProgress(sink);
        run.Count([90 * Gib]);
        long videos = run.Counted;
        run.Count([10 * Gib]);
        run.CountingDone();

        run.Planned();
        run.Passed(videos);
        Assert.InRange(sink.LastPercent!.Value, 0.89, 0.91);

        run.Planned();
        run.StartFile(10 * Gib).Copied(4 * Gib);
        Assert.InRange(sink.LastPercent!.Value, 0.92, 0.94);
    }

    [Fact]
    public void AFileCountsOnce_WhateverIsCopied()
    {
        var sink = new FakeJobProgress();
        var run = new RunProgress(sink);
        run.Count([Gib]);
        run.Count([Gib]);
        run.CountingDone();

        // Copied and put back, as after a save that failed.
        var twice = run.StartFile(Gib);
        twice.Copied(Gib);
        twice.Copied(Gib);
        twice.Done();
        double afterTwice = sink.LastPercent!.Value;
        Assert.InRange(afterTwice, 0.49, 0.51);

        var skipped = run.StartFile(Gib);
        skipped.Done();
        Assert.InRange(sink.LastPercent!.Value, 0.99, 0.99999);
    }

    [Fact]
    public void AMoreThanCountedRun_NeverReportsTheEnd()
    {
        var sink = new FakeJobProgress();
        var run = new RunProgress(sink);
        run.Count([]);
        run.CountingDone();
        run.Planned();
        run.StartFile(Gib).Done();

        Assert.All(sink.Reports, r => Assert.InRange(r.Percent, 0d, 0.99999));
    }
}
