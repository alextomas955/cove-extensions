using System.Text.Json.Nodes;
using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal enum BackstopPassOutcome
{
    NotConfigured,

    // No mark was stored, so the pass recorded where history ends and imported nothing.
    FirstConnect,

    Walked,

    RefusedUnreadableAnswer,

    // A page's records were not in an order this product understands, so it imported from none.
    RefusedPageOrder,

    RefusedUnreachable,
}

// Contained counts records the ingest could not take at all.
internal sealed record BackstopPassResult(
    BackstopPassOutcome Outcome,
    DateTimeOffset? Watermark,
    int Contained);

// One walk back through a Whisparr instance's import history. It reads and only reads: no method it
// reaches can make the instance search for, download, move or delete anything.
internal sealed class BackstopPass(
    WhisparrAccess whisparr,
    OptionsWriteGate gate,
    ImportCore core,
    TimeProvider clock,
    FollowUpScanCoalescer followUp,
    ICoveLibraryPort library)
{
    // Caps one response, not the walk. The walk's bound is the stored mark: capping the page count
    // would drop history the mark says is unread and then move the mark past it.
    internal const int PageSize = 50;

    public async Task<BackstopPassResult> RunAsync(CancellationToken ct)
    {
        var (connection, binding) = await MarkAndBindingAsync(ct).ConfigureAwait(false);
        if (binding is null)
        {
            return new BackstopPassResult(BackstopPassOutcome.NotConfigured, null, 0);
        }

        // Every record is identified in the source the instance reads, so a pass that cannot learn
        // it reads nothing and leaves the mark where it was.
        var source = await whisparr.Sources.ReadAsync(whisparr.Instances, binding, ct)
            .ConfigureAwait(false);

        // The identity the walk is recorded under is the one it contacted, not the one the blob
        // describes, so the two cannot disagree. It is captured before the walk rather than read
        // back after it: a save committed while the walk runs moves the stored address, and the fold
        // has to know whether the record is still this instance.
        var walkedAddress = binding.BaseAddress.ToString();

        // The mark is a position in the history of the instance this record was written against, and
        // a save that moves the address clears the record it wrote. So a mark that is here belongs
        // to the instance the row now names, and no comparison is made at this point.
        var walk = source is { } read
            ? await WalkAsync(binding, read, connection?.BackstopWatermarkUtc, ct)
                .ConfigureAwait(false)
            : new BackstopPassResult(BackstopPassOutcome.RefusedUnreachable, null, 0);

        // A refused pass leaves the mark where it was. Moving it over pages the walk declined to
        // read would skip those records for good.
        if (walk.Outcome == BackstopPassOutcome.FirstConnect)
        {
            // A mark is written even against an instance with no history, or every later pass is
            // another first connect. Records before this mark are never replayed, so the
            // position-lost flag is raised in the same fold that clears the failures.
            await RecordWalkedAsync(
                walkedAddress,
                walk.Watermark ?? clock.GetUtcNow(),
                positionLost: true,
                walk.Contained,
                ct)
                .ConfigureAwait(false);
        }
        else if (walk.Outcome == BackstopPassOutcome.Walked)
        {
            // Recorded even with no watermark to write. The pass still reached, authenticated
            // against and read the instance, which is what the health half reports; the mark stays
            // where it was.
            await RecordWalkedAsync(
                walkedAddress, walk.Watermark, positionLost: false, walk.Contained, ct)
                .ConfigureAwait(false);
        }
        else if (IsRefusal(walk.Outcome))
        {
            WhisparrSyncLog.BackstopPassRefused(
                whisparr.Log, walk.Outcome, binding.BaseAddress.Host);
            await RecordFailureAsync(walk.Outcome, ct).ConfigureAwait(false);
        }

        // The pass boundary is a batch boundary: one scan covers whatever this walk imported.
        followUp.Flush(library);
        return walk;
    }

    // The mark and the binding are read under one hold of the gate a settings save writes both
    // under, and the fold changes nothing. Read apart, a save landing between them pairs the
    // previous instance's mark with the new instance, and the walk skips the new history before
    // that mark for good.
    private async Task<(WhisparrSyncConnection? Connection, WhisparrBinding? Binding)>
        MarkAndBindingAsync(CancellationToken ct)
    {
        (WhisparrSyncConnection?, WhisparrBinding?) read = (null, null);
        await gate.MutateAfterAsync(
            whisparr.Options,
            async (stored, readCt) => read = (
                stored.Connection,
                await OutboundPair.BindingAsync(whisparr.Credentials, readCt).ConfigureAwait(false)),
            stored => stored,
            ct).ConfigureAwait(false);
        return read;
    }

    private static bool IsRefusal(BackstopPassOutcome outcome)
        => outcome is BackstopPassOutcome.RefusedPageOrder
            or BackstopPassOutcome.RefusedUnreadableAnswer
            or BackstopPassOutcome.RefusedUnreachable;

    // Nothing held across an iteration grows with the walk: counters, instants, and one page's ids.
    private async Task<BackstopPassResult> WalkAsync(
        WhisparrBinding binding,
        MetadataSource source,
        DateTimeOffset? mark,
        CancellationToken ct)
    {
        var instance = whisparr.Instances.Bound(binding);
        var contained = 0;
        var page = 1;
        DateTimeOffset? newest = null;
        DateTimeOffset? previousPageOldest = null;
        DateTimeOffset? previousPageNewest = null;

        // Replaced by each page, never appended to, so it holds one page's ids however far the walk
        // reads.
        IReadOnlyList<string>? previousPageIds = null;

        while (true)
        {
            var read = await ReadHistoryPageAsync(instance, page, ct).ConfigureAwait(false);
            if (read is not { Records: { } records, Instants: { } instants })
            {
                return Ended(read.Refusal ?? BackstopPassOutcome.RefusedUnreadableAnswer);
            }

            var ids = HistoryProjector.IdsIn(records);
            var reading = WatermarkGuard.Read(
                instants, mark, newest, previousPageOldest, previousPageNewest, ids, previousPageIds);
            newest = reading.Newest;
            if (reading.Refused)
            {
                return Ended(BackstopPassOutcome.RefusedPageOrder);
            }

            contained += await IngestPageAsync(source, records, reading, ct).ConfigureAwait(false);

            if (!reading.Continue || records.Count < PageSize)
            {
                return Ended(
                    mark is null ? BackstopPassOutcome.FirstConnect : BackstopPassOutcome.Walked);
            }

            previousPageOldest = instants[^1];
            previousPageNewest = reading.PageNewest;
            previousPageIds = ids;
            page++;
        }

        BackstopPassResult Ended(BackstopPassOutcome outcome)
            => new(outcome, IsRefusal(outcome) ? null : newest, contained);
    }

    // One page of history, or the refusal that stands in its place. Records and Instants are both
    // set exactly when Refusal is null.
    private readonly record struct HistoryPage(
        BackstopPassOutcome? Refusal, JsonArray? Records, IReadOnlyList<DateTimeOffset>? Instants);

    private static async Task<HistoryPage> ReadHistoryPageAsync(
        IWhisparrClient instance, int page, CancellationToken ct)
    {
        if (await ReadPageAsync(instance, page, ct).ConfigureAwait(false) is not { } answer)
        {
            return new HistoryPage(BackstopPassOutcome.RefusedUnreachable, null, null);
        }

        return HistoryProjector.RecordsIn(answer.Body) is { } records
            && HistoryProjector.InstantsIn(records) is { } instants
                ? new HistoryPage(null, records, instants)
                : new HistoryPage(BackstopPassOutcome.RefusedUnreadableAnswer, null, null);
    }

    // Null where the instance could not be reached, which the walk reports as a refusal rather than
    // raising: a pass that cannot read is not a pass that failed.
    private static async Task<WhisparrResponse?> ReadPageAsync(
        IWhisparrClient instance, int page, CancellationToken ct)
    {
        try
        {
            return await instance.ReadHistoryAsync(page, PageSize, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Above the broad catch, so a shutdown classifies as cancelled rather than as a failed
            // pass.
            throw;
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    // Answers how many of the page's records the ingest could not take.
    private async Task<int> IngestPageAsync(
        MetadataSource source,
        JsonArray records,
        WatermarkReading reading,
        CancellationToken ct)
    {
        var contained = 0;
        for (var index = reading.Skip; index < reading.Skip + reading.Take; index++)
        {
            if (HistoryProjector.Read(source, records[index] as JsonObject)
                is { Outcome: HistoryProjectionOutcome.Projected, Candidate: { } candidate }
                && !await IngestRecordAsync(candidate, ct).ConfigureAwait(false))
            {
                contained++;
            }
        }

        return contained;
    }

    // Guarded per record: one record the ingest cannot take must not stop the mark being written. A
    // walk that ends in a throw leaves the mark where it was, so every later pass reads the same
    // page and throws again. False where the ingest could not take the record.
    private async Task<bool> IngestRecordAsync(ImportCandidate candidate, CancellationToken ct)
    {
        try
        {
            await core.IngestAsync(candidate, ct).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Above the broad catch, so a shutdown classifies as cancelled.
            throw;
        }
#pragma warning disable CA1031 // The point of the guard is that no failure ends the walk.
        catch (Exception failure)
        {
            WhisparrSyncLog.BackstopRecordContained(whisparr.Log, WhisparrSyncLog.Classify(failure));
            return false;
        }
#pragma warning restore CA1031
    }

    // One fold, so the mark and the health cannot be written against two readings of the blob, and
    // folded onto whatever the gate loads: the ingest core writes the refusal aggregate to the same
    // blob while the walk runs. The last-failed instant is left alone, as it is the only record of
    // when a failure happened. Contained records are added to the stored total, never replacing it.
    // The mark is refused when the stored record no longer names the walked address, because it
    // would then name a position in a different instance's history; the health half is written
    // either way.
    private async Task RecordWalkedAsync(
        string walkedAddress,
        DateTimeOffset? mark,
        bool positionLost,
        int contained,
        CancellationToken ct)
    {
        var containedAt = contained == 0 ? null : (DateTimeOffset?)clock.GetUtcNow();
        var stillThere = false;
        await gate.MutateAfterAsync(
            whisparr.Options,
            async (_, readCt) =>
            {
                var held = await whisparr.Credentials
                    .ReadConnectionAsync(readCt).ConfigureAwait(false);
                stillThere = ConnectionTester.IsSameAddress(held?.Address, walkedAddress);
            },
            stored => Marked(stored, stillThere, mark) with
            {
                ImportHealth = stored.ImportHealth with
                {
                    ConsecutiveFailures = 0,
                    LastError = "",
                    BackstopPositionLost = positionLost,
                    RecordsContained = stored.ImportHealth.RecordsContained + contained,
                    LastContainedAtUtc = containedAt ?? stored.ImportHealth.LastContainedAtUtc,
                },
            },
            ct).ConfigureAwait(false);
    }

    // Folded onto a record made here where the blob holds none. A blob with no record is one
    // nothing has been learnt about yet, and refusing the mark over that would leave every pass a
    // first connect, each writing a mark that the next one could not find.
    private static WhisparrSyncOptions Marked(
        WhisparrSyncOptions stored,
        bool stillThere,
        DateTimeOffset? mark)
        => mark is { } reached && stillThere
            ? stored with
            {
                Connection = (stored.Connection ?? new WhisparrSyncConnection())
                    with
                { BackstopWatermarkUtc = reached },
            }
            : stored;

    private async Task RecordFailureAsync(BackstopPassOutcome outcome, CancellationToken ct)
    {
        var failedAt = clock.GetUtcNow();
        await gate.MutateAsync(
            whisparr.Options,
            stored => stored with
            {
                ImportHealth = stored.ImportHealth with
                {
                    LastFailedAtUtc = failedAt,
                    LastError = outcome.ToString(),
                    ConsecutiveFailures = stored.ImportHealth.ConsecutiveFailures + 1,
                },
            },
            ct).ConfigureAwait(false);
    }
}
