using Renamer.Execution;

namespace Renamer.Tests.Execution;

public sealed class UndoRunAccumulatorTests
{
    private static UndoReplayer.UndoRunResult Page(
        int undone = 0,
        IReadOnlyList<UndoReplayer.UndoFailure>? failed = null,
        IReadOnlyList<UndoReplayer.UndoFailure>? skipped = null,
        IReadOnlyList<UndoReplayer.UndoWarning>? warnings = null) =>
        new(failed ?? [], skipped ?? [],
            [.. Enumerable.Range(1, undone).Select(i => new RevertRow("run-a", i, i, i, $"/old/{i}.mkv", ""))],
            warnings ?? []);

    // The file id is the sequence too.
    private static UndoReplayer.UndoFailure Stop(int fileId, string reason = "locked") =>
        new("run-a", fileId, fileId, $"/old/{fileId}.mkv", $"/new/{fileId}.mkv", reason,
            UndoStopReason.OriginalLocationOccupied);

    private static IReadOnlyList<UndoReplayer.UndoFailure> Stops(int from, int count) =>
        [.. Enumerable.Range(from, count).Select(i => Stop(i))];

    [Fact]
    public void FoldingNothing_IsZeroTotalsAndEmptySamples()
    {
        var result = new UndoRunAccumulator().ToResult();

        Assert.Equal(0, result.Undone);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(0, result.WarningCount);
        Assert.Empty(result.FailedSample);
        Assert.Empty(result.SkippedSample);
        Assert.Empty(result.WarningSample);
    }

    [Fact]
    public void FoldingSeveralPages_TotalsAreTheSumWhateverThePageBoundariesWere()
    {
        var twoPages = new UndoRunAccumulator();
        twoPages.Add(Page(undone: 2, failed: Stops(1, 2), skipped: Stops(11, 1)));
        twoPages.Add(Page(undone: 3, failed: Stops(3, 1), skipped: Stops(12, 2)));

        var threePages = new UndoRunAccumulator();
        threePages.Add(Page(undone: 1, failed: Stops(1, 1)));
        threePages.Add(Page(undone: 3, failed: Stops(2, 2), skipped: Stops(11, 2)));
        threePages.Add(Page(undone: 1, skipped: Stops(13, 1)));

        foreach (var result in new[] { twoPages.ToResult(), threePages.ToResult() })
        {
            Assert.Equal(5, result.Undone);
            Assert.Equal(3, result.FailedCount);
            Assert.Equal(3, result.SkippedCount);
        }
    }

    [Fact]
    public void ABucketUnderTheCap_IsSampledInFull()
    {
        var accumulator = new UndoRunAccumulator();
        accumulator.Add(Page(failed: Stops(1, 3), skipped: Stops(11, 1)));

        var result = accumulator.ToResult();

        Assert.Equal(3, result.FailedCount);
        Assert.Equal(3, result.FailedSample.Count);
        Assert.Equal(1, result.SkippedCount);
        Assert.Single(result.SkippedSample);
        Assert.Equal("/old/1.mkv", result.FailedSample[0].OldPath);
        Assert.Equal("/new/1.mkv", result.FailedSample[0].NewPath);
        Assert.Equal("locked", result.FailedSample[0].Reason);
    }

    [Fact]
    public void ABucketOverTheCap_ReportsTheRealTotal_AndSamplesExactlyTheCap()
    {
        // One large page and many small ones, because a limit for each page would let the second through.
        int overCap = UndoRunAccumulator.MaxSampleEntries + 7;

        var onePage = new UndoRunAccumulator();
        onePage.Add(Page(failed: Stops(1, overCap)));

        var manyPages = new UndoRunAccumulator();
        for (int i = 0; i < overCap; i++)
        {
            manyPages.Add(Page(skipped: Stops(i + 1, 1), warnings: [new UndoReplayer.UndoWarning(i + 1, "sidecar stayed")]));
        }

        var single = onePage.ToResult();
        Assert.Equal(overCap, single.FailedCount);
        Assert.Equal(UndoRunAccumulator.MaxSampleEntries, single.FailedSample.Count);

        var paged = manyPages.ToResult();
        Assert.Equal(overCap, paged.SkippedCount);
        Assert.Equal(UndoRunAccumulator.MaxSampleEntries, paged.SkippedSample.Count);
        Assert.Equal(overCap, paged.WarningCount);
        Assert.Equal(UndoRunAccumulator.MaxSampleEntries, paged.WarningSample.Count);
    }

    [Fact]
    public void TheSampleHoldsTheFirstEntriesEncountered_NotAnArbitrarySubset()
    {
        // The first ones, because the user fixes the causes in the order they came.
        int overCap = UndoRunAccumulator.MaxSampleEntries + 5;
        var accumulator = new UndoRunAccumulator();
        for (int i = 1; i <= overCap; i++)
        {
            accumulator.Add(Page(failed: [Stop(i, $"reason {i}")]));
        }

        var sample = accumulator.ToResult().FailedSample;

        Assert.Equal(
            [.. Enumerable.Range(1, UndoRunAccumulator.MaxSampleEntries)],
            sample.Select(e => e.FileId));
        Assert.Equal("reason 1", sample[0].Reason);
    }

    [Fact]
    public void TheRestoredTotal_IsTheSumAcrossPages_AndIsNeverCapped()
    {
        // Past the sample limit, which must not apply to the count.
        int pages = UndoRunAccumulator.MaxSampleEntries * 3;
        var accumulator = new UndoRunAccumulator();
        for (int i = 0; i < pages; i++)
        {
            accumulator.Add(Page(undone: 7));
        }

        Assert.Equal(pages * 7, accumulator.ToResult().Undone);
    }

    [Fact]
    public void TheWarningChannel_IsCountedAndSampledLikeTheProblemBuckets()
    {
        var accumulator = new UndoRunAccumulator();
        accumulator.Add(Page(undone: 2, warnings:
        [
            new UndoReplayer.UndoWarning(1, "companion 'a.srt' stayed behind: target occupied"),
            new UndoReplayer.UndoWarning(2, "companion 'b.srt' stayed behind: target occupied"),
        ]));

        var result = accumulator.ToResult();

        Assert.Equal(2, result.Undone);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(2, result.WarningCount);
        Assert.Equal(
            ["companion 'a.srt' stayed behind: target occupied", "companion 'b.srt' stayed behind: target occupied"],
            result.WarningSample.Select(w => w.Detail));
    }
}
