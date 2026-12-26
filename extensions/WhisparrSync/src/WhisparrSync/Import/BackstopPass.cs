using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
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

// One walk back through a Whisparr instance's import history. No method it reaches can make the
// instance search for, download, move or delete anything.
internal sealed class BackstopPass(
    WhisparrAccess whisparr,
    OptionsWriteGate gate,
    ImportCore core,
    TimeProvider clock,
    ImportFollowUp followUp,
    ICoveLibraryPort library,
    BackstopRefusalTrail trail)
{
    // Caps one response, not the walk. The walk's bound is the stored mark: capping the page count
    // would drop history the mark says is unread and then move the mark past it.
    internal const int PageSize = 50;

    public async Task<BackstopPassResult> RunAsync(CancellationToken ct)
    {
        var (connection, binding) = await MarkAndBindingAsync(ct).ConfigureAwait(false);
        if (binding is null)
        {
            // A connection set again later is a new start, so its first refusal is not a repeat.
            trail.Ends();
            return new BackstopPassResult(BackstopPassOutcome.NotConfigured, null, 0);
        }

        // Every record is identified in the source the instance reads, so a pass that cannot learn
        // it reads nothing and leaves the mark where it was.
        var sourceReading = await whisparr.Sources.ReadAsync(whisparr.Instances, binding, ct)
            .ConfigureAwait(false);

        // The identity the walk is recorded under is the one it contacted, not the one the blob
        // describes, so the two cannot disagree. It is captured before the walk rather than read
        // back after it: a save committed while the walk runs moves the stored address, and the fold
        // has to know whether the record is still this instance.
        var walkedAddress = binding.BaseAddress.ToString();

        // The mark is a position in the history of the instance this record was written against, and
        // a save that moves the address replaces the record it wrote. So a mark that is here belongs
        // to the instance the row now names, and no comparison is made at this point.
        var walk = sourceReading.Source is { } read
            ? await WalkAsync(
                    binding,
                    read,
                    new BackstopMark(connection?.BackstopWatermarkUtc, connection?.BackstopNewestRecordId),
                    ct)
                .ConfigureAwait(false)
            : new BackstopPassResult(SourceRefusal(sourceReading), null, 0);

        // A refused pass leaves the mark where it was. Moving it over pages the walk declined to
        // read would skip those records for good.
        if (walk.Outcome == BackstopPassOutcome.FirstConnect)
        {
            // A mark is written even against an instance with no history, or every later pass is
            // another first connect.
            await RecordWalkedAsync(
                walkedAddress, walk with { Watermark = walk.Watermark ?? clock.GetUtcNow() }, ct)
                .ConfigureAwait(false);
        }
        else if (walk.Outcome == BackstopPassOutcome.Walked)
        {
            // Recorded even with no watermark to write, so the records the walk contained are
            // counted; the mark stays where it was.
            await RecordWalkedAsync(walkedAddress, walk, ct).ConfigureAwait(false);
        }

        if (walk.Outcome == BackstopPassOutcome.HeldForMetadataServer)
        {
            WhisparrSyncLog.BackstopPassHeld(
                whisparr.Log,
                trail.Starts(walk.Outcome, binding.BaseAddress.Host)
                    ? LogLevel.Information
                    : LogLevel.Debug,
                binding.BaseAddress.Host);
        }
        else if (IsRefusal(walk.Outcome))
        {
            WhisparrSyncLog.BackstopPassRefused(
                whisparr.Log,
                trail.Starts(walk.Outcome, binding.BaseAddress.Host)
                    ? LogLevel.Warning
                    : LogLevel.Debug,
                walk.Outcome,
                binding.BaseAddress.Host);
        }
        else if (trail.Ends())
        {
            WhisparrSyncLog.BackstopPassReadAgain(whisparr.Log, binding.BaseAddress.Host);
        }

        // The pass boundary is a batch boundary: one scan covers whatever this walk imported. With
        // Renamer active the batch waits its quiet period instead, so the renames this walk caused run
        // before the scan reads where the files are.
        await (followUp.Renamer.IsActive
                ? followUp.Scan.FlushIfQuietAsync(library, ct)
                : followUp.Scan.FlushAsync(library, ct))
            .ConfigureAwait(false);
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

    private static BackstopPassOutcome SourceRefusal(MetadataSourceReading reading)
        => reading.KeyRejected
            ? BackstopPassOutcome.RefusedKeyRejected
            : BackstopPassOutcome.RefusedUnreachable;

    private static bool IsRefusal(BackstopPassOutcome outcome)
        => outcome is BackstopPassOutcome.RefusedPageOrder
            or BackstopPassOutcome.RefusedUnreadableAnswer
            or BackstopPassOutcome.RefusedUnreachable
            or BackstopPassOutcome.RefusedKeyRejected;

    private static bool ReachedTheMark(BackstopPassOutcome outcome)
        => outcome is BackstopPassOutcome.FirstConnect or BackstopPassOutcome.Walked;

    // Where the last pass stopped: the newest record's date, and the highest id a pass has taken.
    private readonly record struct BackstopMark(DateTimeOffset? At, long? NewestRecordId);

    // Nothing held across an iteration grows with the walk: counters, instants, and one page's ids.
    private async Task<BackstopPassResult> WalkAsync(
        WhisparrBinding binding,
        MetadataSource source,
        BackstopMark mark,
        CancellationToken ct)
    {
        var instance = whisparr.Instances(binding);
        var contained = 0;
        var refused = false;
        var page = 1;
        long? newestRecordId = null;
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
                instants, mark.At, newest, previousPageOldest, previousPageNewest, ids, previousPageIds);
            newest = reading.Newest;
            if (reading.Refused)
            {
                return Ended(BackstopPassOutcome.RefusedPageOrder);
            }

            var ingested = await IngestPageAsync(
                    source, records, instants, mark, reading, refused, ct)
                .ConfigureAwait(false);
            contained += ingested.Contained;
            refused |= ingested.Refused;
            newestRecordId = Higher(newestRecordId, ingested.NewestRecordId);
            await followUp.Arrived.ListPerformersAsync(ct).ConfigureAwait(false);
            if (ingested.Stopped is { } stopped)
            {
                return Ended(stopped);
            }

            if (!reading.Continue || records.Count < PageSize)
            {
                return Ended(
                    mark.At is null ? BackstopPassOutcome.FirstConnect : BackstopPassOutcome.Walked);
            }

            previousPageOldest = instants[^1];
            previousPageNewest = reading.PageNewest;
            previousPageIds = ids;
            page++;
        }

        BackstopPassResult Ended(BackstopPassOutcome outcome)
            => new(outcome, ReachedTheMark(outcome) ? newest : null, contained, newestRecordId);
    }

    private static long? Higher(long? left, long? right) => left > right || right is null ? left : right;

    // What one page's records came to. Stopped is what ended the walk on the page, if anything did.
    private readonly record struct IngestedPage(
        int Contained, bool Refused, long? NewestRecordId, BackstopPassOutcome? Stopped);

    // One page of history, or the refusal that stands in its place. Records and Instants are both
    // set exactly when Refusal is null.
    private readonly record struct HistoryPage(
        BackstopPassOutcome? Refusal, JsonArray? Records, IReadOnlyList<DateTimeOffset>? Instants);

    private static async Task<HistoryPage> ReadHistoryPageAsync(
        WhisparrInstance instance, int page, CancellationToken ct)
    {
        if (await ReadPageAsync(instance, page, ct).ConfigureAwait(false) is not { } answer)
        {
            return new HistoryPage(BackstopPassOutcome.RefusedUnreachable, null, null);
        }

        if (WhisparrResponse.KeyRejectedBy(answer.StatusCode))
        {
            return new HistoryPage(BackstopPassOutcome.RefusedKeyRejected, null, null);
        }

        return HistoryProjector.RecordsIn(answer.Body) is { } records
            && HistoryProjector.InstantsIn(records) is { } instants
                ? new HistoryPage(null, records, instants)
                : new HistoryPage(BackstopPassOutcome.RefusedUnreadableAnswer, null, null);
    }

    // Null where the instance could not be reached, which the walk reports as a refusal rather than
    // raising: a pass that cannot read is not a pass that failed.
    private static async Task<WhisparrResponse?> ReadPageAsync(
        WhisparrInstance instance, int page, CancellationToken ct)
    {
        try
        {
            return await instance.ReadHistoryAsync(page, PageSize, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            return null;
        }
    }

    // A record this product handles and could not read a path from is logged as a refusal, as the
    // webhook logs the same shape, and is not counted: it never reached the ingest. A record an
    // earlier pass could not take was counted by that pass.
    //
    // A record held for a metadata server, or met while the instance's root folders could not be
    // read, ends the page and the walk with it: the rest would meet the same answer, and moving the
    // mark past them would skip them for good.
    //
    // Oldest first, the order the webhook delivers in. A success clears the refusals listed for its
    // root, so an older one taken later would clear a newer file that is still missing. The pages
    // themselves come newest first, so after a page that refused a file a success clears only its
    // own path.
    private async Task<IngestedPage> IngestPageAsync(
        MetadataSource source,
        JsonArray records,
        IReadOnlyList<DateTimeOffset> instants,
        BackstopMark mark,
        WatermarkReading reading,
        bool newerPageRefused,
        CancellationToken ct)
    {
        var contained = 0;
        var refused = false;
        long? newestRecordId = null;
        for (var index = reading.Skip + reading.Take - 1; index >= reading.Skip; index--)
        {
            var id = WhisparrPayloadReader.WholeNumber(records[index] as JsonObject, "id");
            newestRecordId = Higher(newestRecordId, id);
            var read = HistoryProjector.Read(source, records[index] as JsonObject);
            if (read.Outcome == HistoryProjectionOutcome.NoReadablePath)
            {
                WhisparrSyncLog.ImportRefused(
                    whisparr.Log,
                    ImportOutcome.RefusedUnreadablePayload,
                    ImportRefusalProjector.NoReportedRoot);
            }
            else if (read is { Outcome: HistoryProjectionOutcome.Projected, Candidate: { } candidate })
            {
                var again = instants[index] == mark.At && id <= mark.NewestRecordId;
                var outcome = await IngestRecordAsync(
                        candidate with
                        {
                            ReadByAnEarlierPass = again,
                            FollowsANewerRefusal = newerPageRefused,
                        },
                        ct)
                    .ConfigureAwait(false);
                switch (outcome)
                {
                    case ImportOutcome.HeldForMetadataServer:
                        return new IngestedPage(
                            contained, refused, newestRecordId, BackstopPassOutcome.HeldForMetadataServer);
                    case ImportOutcome.RefusedReportedRootsUnread:
                        return new IngestedPage(
                            contained, refused, newestRecordId, BackstopPassOutcome.RefusedUnreachable);
                    case null:
                        contained += again ? 0 : 1;
                        break;
                    case ImportOutcome.Imported
                        or ImportOutcome.AlreadyHeld
                        or ImportOutcome.AlreadyHeldUnderTheReadersOwnName:
                        break;
                    default:
                        refused = true;
                        break;
                }
            }
        }

        return new IngestedPage(contained, refused, newestRecordId, null);
    }

    // Guarded per record: one record the ingest cannot take must not stop the mark being written. A
    // walk that ends in a throw leaves the mark where it was, so every later pass reads the same
    // page and throws again. Null where the ingest could not take the record.
    private async Task<ImportOutcome?> IngestRecordAsync(ImportCandidate candidate, CancellationToken ct)
    {
        try
        {
            return await core.IngestAsync(candidate, ct).ConfigureAwait(false);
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
            return null;
        }
#pragma warning restore CA1031
    }

    // One fold, so the mark and the health cannot be written against two readings of the blob, and
    // folded onto whatever the gate loads: the ingest core writes the refusal aggregate to the same
    // blob while the walk runs. Contained records are added to the stored total, never replacing it.
    // The mark is refused when the stored record no longer names the walked address, because it
    // would then name a position in a different instance's history; the health half is written
    // either way.
    private async Task RecordWalkedAsync(
        string walkedAddress,
        BackstopPassResult walk,
        CancellationToken ct)
        => await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            whisparr.Options,
            whisparr.Credentials,
            walkedAddress,
            (stored, stillThere) => Marked(stored, stillThere, walk) with
            {
                ImportHealth = stored.ImportHealth with
                {
                    RecordsContained = stored.ImportHealth.RecordsContained + walk.Contained,
                },
            },
            ct).ConfigureAwait(false);

    // Folded onto a record made here where the blob holds none. A blob with no record is one
    // nothing has been learnt about yet, and refusing the mark over that would leave every pass a
    // first connect, each writing a mark that the next one could not find.
    //
    // The mark never moves back. A connecting save sets it at the save, so the newest record of a
    // history that predates the connection is older than it.
    private static WhisparrSyncOptions Marked(
        WhisparrSyncOptions stored,
        bool stillThere,
        BackstopPassResult walk)
    {
        if (walk.Watermark is not { } reached || !stillThere)
        {
            return stored;
        }

        var connection = stored.Connection ?? new WhisparrSyncConnection();
        return connection.BackstopWatermarkUtc > reached
            ? stored
            : stored with
            {
                Connection = connection with
                {
                    BackstopWatermarkUtc = reached,
                    BackstopNewestRecordId = Higher(connection.BackstopNewestRecordId, walk.NewestRecordId),
                },
            };
    }
}
