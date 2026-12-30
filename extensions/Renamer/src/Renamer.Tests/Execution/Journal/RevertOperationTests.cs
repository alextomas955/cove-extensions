using Renamer.Execution;

namespace Renamer.Tests.Execution.Journal;

public sealed class RevertOperationTests
{
    private static readonly DateTime Opened = new(2026, 8, 3, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task TheSummary_SumsTheOperationsCounts_AndTakesItsEarliestTimestamp()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = new CoveRevertJournal(db);
        await SeedAsync(journal, "run-video", "op", RenamerFileKind.Video, rows: 2, Opened);
        await SeedAsync(journal, "run-image", "op", RenamerFileKind.Image, rows: 3, Opened.AddMinutes(5));

        await journal.DeleteRowAsync("run-video", seq: 1, unrestorable: false);
        await journal.DeleteRowAsync("run-image", seq: 1, unrestorable: true);

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal("op", summary!.Value.OperationId);
        Assert.Equal(5, summary.Value.OriginalCount);
        Assert.Equal(1, summary.Value.RestoredCount);
        Assert.Equal(1, summary.Value.UnrestorableCount);
        Assert.Equal(3, summary.Value.Remaining);

        Assert.Equal(Opened.Ticks, summary.Value.OpenedAtUtcTicks);
    }

    [Fact]
    public async Task TheOperationsBatches_ComeBackNewestFirst_AndTheCursorEndsTheWalk()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = new CoveRevertJournal(db);
        await SeedAsync(journal, "run-video", "op", RenamerFileKind.Video, rows: 1, Opened);
        await SeedAsync(journal, "run-image", "op", RenamerFileKind.Image, rows: 1, Opened.AddMinutes(5));
        await SeedAsync(journal, "run-other", "op-other", RenamerFileKind.Video, rows: 1, Opened.AddMinutes(9));

        var walked = new List<RenamerFileKind>();
        long ticks = CoveRevertJournal.FirstBatchTicks;
        string runId = CoveRevertJournal.FirstBatchRunId;

        while (await journal.ReadNextBatchAsync("op", ticks, runId) is { } batch)
        {
            walked.Add(batch.Kind);
            ticks = batch.WrittenAtUtcTicks;
            runId = batch.RunId;
            Assert.True(walked.Count <= 3, "the batch cursor failed to advance");
        }

        Assert.Equal([RenamerFileKind.Image, RenamerFileKind.Video], walked);
    }

    [Fact]
    public async Task TheKindsOfAnOperation_AreEveryKindItsBatchesName()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        var journal = new CoveRevertJournal(db);
        await SeedAsync(journal, "run-video", "op", RenamerFileKind.Video, rows: 1, Opened);
        await SeedAsync(journal, "run-image", "op", RenamerFileKind.Image, rows: 1, Opened.AddMinutes(5));
        await SeedAsync(journal, "run-other", "op-other", RenamerFileKind.Audio, rows: 1, Opened.AddMinutes(9));

        var kinds = await journal.ReadOperationKindsAsync("op");

        Assert.Equal(
            [RenamerFileKind.Image, RenamerFileKind.Video],
            kinds.OrderBy(k => k.ToString(), StringComparer.Ordinal));
    }

    [Fact]
    public async Task ABatchWithNoOperationId_ReadsAsAnOperationOfOne()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();

        // As a batch from before the operation column is stored.
        var journal = new CoveRevertJournal(db);
        await SeedAsync(journal, "legacy", operationId: "", RenamerFileKind.Video, rows: 2, Opened);

        var summary = await journal.ReadUndoTargetAsync();
        Assert.NotNull(summary);
        Assert.Equal("legacy", summary!.Value.OperationId);
        Assert.Equal(2, summary.Value.OriginalCount);

        var batch = await journal.ReadNextBatchAsync(
            "legacy", CoveRevertJournal.FirstBatchTicks, CoveRevertJournal.FirstBatchRunId);
        Assert.NotNull(batch);
        Assert.Equal("legacy", batch!.Value.RunId);
        Assert.Equal(2, (await journal.ReadBatchPageAsync("legacy", long.MaxValue, limit: 10)).Count);
    }

    // Cove numbers the files of all kinds together, so no two batches here share one.
    private static int _fileId = 200;

    private static async Task SeedAsync(
        CoveRevertJournal journal, string runId, string operationId, RenamerFileKind kind, int rows,
        DateTime openedAt)
    {
        await journal.BeginBatchAsync(runId, operationId, kind, openedAt);

        for (int i = 1; i <= rows; i++)
        {
            await journal.AppendAsync(
                new RevertRow(runId, Seq: 0, EntityId: 100 + i, FileId: ++_fileId, $"/media/old/{runId}-{i}.mkv", ""));
        }
    }
}
