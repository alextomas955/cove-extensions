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

    // Cove has no metadata server for Whisparr's source. Nothing was imported and the mark did not
    // move.
    HeldForMetadataServer,

    RefusedUnreadableAnswer,

    // A page's records were not in an order this extension understands, so none were imported.
    RefusedPageOrder,

    RefusedUnreachable,

    RefusedKeyRejected,
}

// Contained counts records the ingest could not take. NewestRecordId is the highest id the pass
// took, null where it took none.
internal sealed record BackstopPassResult(
    BackstopPassOutcome Outcome,
    DateTimeOffset? Watermark,
    int Contained,
    long? NewestRecordId = null);

// One pass over Whisparr's import history. Nothing it reaches can make Whisparr search, download,
// move or delete anything.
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

        // Every record is identified in the source Whisparr reads, so without it the pass reads
        // nothing and leaves the mark.
        var sourceReading = await targets.ReadSourceAsync(instance, ct).ConfigureAwait(false);

        // Captured before the walk. A save during the walk moves the stored address, and the fold
        // has to know whether its record is still of this Whisparr.
        var walkedAddress = instance.Binding.BaseAddress.ToString();
        var host = instance.Binding.BaseAddress.Host;

        var walked = sourceReading.Value is { } read
            ? await walk.WalkAsync(instance, read, mark, ct).ConfigureAwait(false)
            : new BackstopPassResult(SourceRefusal(sourceReading), null, 0);

        // A refused pass leaves the mark. Moving it over pages the walk did not read would skip
        // those records for good.
        if (walked.Outcome == BackstopPassOutcome.Walked)
        {
            // Recorded even with no new mark, so that the records the walk could not take are
            // counted.
            await RecordWalkedAsync(walkedAddress, walked, ct).ConfigureAwait(false);
            await core.ForgetDeletedAsync(instance, ct).ConfigureAwait(false);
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

        // One scan covers whatever this walk imported.
        await core.ScanImportedAsync(ct).ConfigureAwait(false);
        return walked;
    }

    // Read under the gate a settings save writes both under. Read apart, a save between them pairs
    // the old mark with the new Whisparr, and the walk skips the history before it for good.
    //
    // A missing record is made before the walk, so a pass that Whisparr refuses still leaves a
    // mark.
    private async Task<(BackstopMark Mark, WhisparrInstance? Instance)> MarkAndInstanceAsync(
        CancellationToken ct)
    {
        // Reads the version here, because no request may be sent under the gate.
        await targets.ClientAsync(ct).ConfigureAwait(false);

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

    // One fold onto the stored options as they are then, because the ingest writes its refusals to
    // the same blob during the walk. The mark is not written where the record names another address
    // now, because it is a position in another history. The count is written either way.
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

    // The mark never moves back. A connecting save sets it, so it can be newer than the newest
    // record.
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
