using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal enum BackstopPassOutcome
{
    NotConfigured,

    Walked,

    // Cove has no metadata server for the instance's source, so the pass imported nothing and kept
    // its place.
    HeldForMetadataServer,

    RefusedUnreadableAnswer,

    // A page's records were not in an order this product understands, so it imported from none.
    RefusedPageOrder,

    RefusedUnreachable,

    // The instance answered that it does not accept the stored key.
    RefusedKeyRejected,
}

// Contained counts records the ingest could not take at all. NewestRecordId is the highest id among
// the records the pass took, and is null where it took none.
internal sealed record BackstopPassResult(
    BackstopPassOutcome Outcome,
    DateTimeOffset? Watermark,
    int Contained,
    long? NewestRecordId = null);

// One pass over a Whisparr instance's import history. No method it reaches can make the
// instance search for, download, move or delete anything.
internal sealed partial class BackstopPass(
    WhisparrTargets targets,
    OptionsWriter options,
    BackstopWalk walk,
    ImportCore core,
    TimeProvider clock,
    BackstopRefusalTrail trail,
    ILogger<BackstopPass> log)
{
    public async Task<BackstopPassResult> RunAsync(CancellationToken ct)
    {
        if (await MarkAndInstanceAsync(ct).ConfigureAwait(false) is not (var mark, { } instance))
        {
            // A connection set again later is a new start, so its first refusal is not a repeat.
            trail.Ends();
            return new BackstopPassResult(BackstopPassOutcome.NotConfigured, null, 0);
        }

        // Every record is identified in the source the instance reads, so a pass that cannot learn
        // it reads nothing and leaves the mark where it was.
        var sourceReading = await targets.ReadSourceAsync(instance, ct).ConfigureAwait(false);

        // The identity the walk is recorded under is the one it contacted, not the one the blob
        // describes, so the two cannot disagree. It is captured before the walk rather than read
        // back after it: a save committed while the walk runs moves the stored address, and the fold
        // has to know whether the record is still this instance.
        var walkedAddress = instance.Binding.BaseAddress.ToString();
        var host = instance.Binding.BaseAddress.Host;

        // The mark is a position in the history of the instance this record was written against, and
        // a save that moves the address replaces the record it wrote. So a mark that is here belongs
        // to the instance the row now names, and no comparison is made at this point.
        var walked = sourceReading.Value is { } read
            ? await walk.WalkAsync(instance, read, mark, ct).ConfigureAwait(false)
            : new BackstopPassResult(SourceRefusal(sourceReading), null, 0);

        // A refused pass leaves the mark where it was. Moving it over pages the walk declined to
        // read would skip those records for good.
        if (walked.Outcome == BackstopPassOutcome.Walked)
        {
            // Recorded even with no watermark to write, so the records the walk contained are
            // counted; the mark stays where it was.
            await RecordWalkedAsync(walkedAddress, walked, ct).ConfigureAwait(false);
        }

        if (walked.Outcome == BackstopPassOutcome.HeldForMetadataServer)
        {
            WhisparrSyncLog.BackstopPassHeld(
                log,
                trail.Starts(walked.Outcome, host)
                    ? LogLevel.Information
                    : LogLevel.Debug,
                host);
        }
        else if (IsRefusal(walked.Outcome))
        {
            LogRefused(
                log,
                trail.Starts(walked.Outcome, host)
                    ? LogLevel.Warning
                    : LogLevel.Debug,
                walked.Outcome,
                host);
        }
        else if (trail.Ends())
        {
            WhisparrSyncLog.BackstopPassReadAgain(log, host);
        }

        // The pass boundary is a batch boundary: one scan covers whatever this walk imported.
        await core.ScanImportedAsync(ct).ConfigureAwait(false);
        return walked;
    }

    // The mark and the address are read under one hold of the gate a settings save writes both
    // under. Read apart, a save landing between them pairs the previous instance's mark with the new
    // instance, and the walk skips the new history before that mark for good.
    //
    // A missing record is made here, before the walk, so a pass that Whisparr refuses still leaves the
    // mark the next one reads back to.
    private async Task<(BackstopMark Mark, WhisparrInstance? Instance)> MarkAndInstanceAsync(
        CancellationToken ct)
    {
        WhisparrInstance? instance = null;
        BackstopMark mark = default;
        await options.MutateAfterAsync(
            async (_, readCt) => instance = await targets.ClientAsync(readCt).ConfigureAwait(false),
            stored =>
            {
                if (instance is null)
                {
                    return stored;
                }

                var walked = stored.ConnectionOrNew(clock.GetUtcNow());
                mark = new BackstopMark(walked.BackstopWatermarkUtc, walked.BackstopNewestRecordId);
                return stored with { Connection = walked };
            },
            replaceUnreadable: false,
            ct).ConfigureAwait(false);
        return (mark, instance);
    }

    // Warning for the pass that starts a refusal, Debug for each pass that repeats it.
    [LoggerMessage(
        EventId = 2107,
        Message = "[WhisparrSync] a backstop pass over Whisparr at {Host} did not finish and kept its place ({Outcome})")]
    private static partial void LogRefused(
        ILogger logger, LogLevel level, BackstopPassOutcome outcome, string host);

    private static BackstopPassOutcome SourceRefusal(WhisparrAnswer reading)
        => reading.Outcome is WhisparrOutcome.KeyRejected
            ? BackstopPassOutcome.RefusedKeyRejected
            : BackstopPassOutcome.RefusedUnreachable;

    private static bool IsRefusal(BackstopPassOutcome outcome)
        => outcome is BackstopPassOutcome.RefusedPageOrder
            or BackstopPassOutcome.RefusedUnreadableAnswer
            or BackstopPassOutcome.RefusedUnreachable
            or BackstopPassOutcome.RefusedKeyRejected;

    // One fold, so the mark and the count cannot be written against two readings of the blob, and
    // folded onto the stored options as they are then: the ingest core writes the refusal aggregate
    // to the same blob while the walk runs. Contained records are added to the stored total, never
    // replacing it. The mark is refused when the stored record no longer names the walked address,
    // because it would then name a position in a different instance's history; the count is
    // written either way.
    private async Task RecordWalkedAsync(
        string walkedAddress,
        BackstopPassResult walk,
        CancellationToken ct)
        => await options.MutateCheckingAddressAsync(
            walkedAddress,
            (stored, stillThere) => Marked(stored, stillThere, walk) with
            {
                RecordsContained = stored.RecordsContained + walk.Contained,
            },
            ct).ConfigureAwait(false);

    // The mark never moves back. A connecting save sets it at the save, so the newest record of a
    // history that predates the connection is older than it.
    private static WhisparrSyncOptions Marked(
        WhisparrSyncOptions stored,
        bool stillThere,
        BackstopPassResult walk)
    {
        if (walk.Watermark is not { } reached
            || !stillThere
            || stored.Connection is not { } walked
            || walked.BackstopWatermarkUtc > reached)
        {
            return stored;
        }

        return stored with
        {
            Connection = walked with
            {
                BackstopWatermarkUtc = reached,
                BackstopNewestRecordId = BackstopWalk.Higher(walked.BackstopNewestRecordId, walk.NewestRecordId),
            },
        };
    }
}
