using System.Diagnostics;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

// Where the last pass stopped: the newest record's date, and the highest id a pass has taken.
internal readonly record struct BackstopMark(DateTimeOffset At, long? NewestRecordId);

// Reads the history back to the mark, a page at a time, and takes each import it lists.
internal sealed class BackstopWalk(ImportCore core, ArrivedScenes arrived, ILogger<BackstopWalk> log)
{
    // Caps one response, not the walk. The walk's bound is the stored mark: capping the page count
    // would drop history the mark says is unread and then move the mark past it.
    internal const int PageSize = 50;

    // Nothing held across an iteration grows with the walk: counters, instants, and one page.
    internal async Task<BackstopPassResult> WalkAsync(
        WhisparrInstance instance,
        MetadataSource source,
        BackstopMark mark,
        CancellationToken ct)
    {
        var contained = 0;
        var refused = false;
        var performersListed = true;
        var number = 1;
        long? newestRecordId = null;
        DateTimeOffset? newest = null;

        // Replaced by each page, never appended to, so it holds one page however far the walk reads.
        IReadOnlyList<HistoryRecord>? previous = null;

        while (true)
        {
            // A pass that ends on a read is logged once, as the pass.
            var read = await instance.ReadHistoryAsync(number, PageSize, LogLevel.Debug, ct).ConfigureAwait(false);
            if (read.Value is not { } records)
            {
                return Ended(HistoryRefusal(read));
            }

            var reading = WatermarkGuard.Read(records, mark.At, newest, previous);
            newest = reading.Newest;
            if (reading.Refused)
            {
                return Ended(BackstopPassOutcome.RefusedPageOrder);
            }

            var ingested = await IngestPageAsync(
                    source, records, mark, reading, refused, ct)
                .ConfigureAwait(false);
            contained += ingested.Contained;
            refused |= ingested.Refused;
            newestRecordId = Higher(newestRecordId, ingested.NewestRecordId);
            performersListed &= await arrived.ListPerformersAsync(ct).ConfigureAwait(false);
            if (ingested.Stopped is { } stopped)
            {
                return Ended(stopped);
            }

            if (!reading.Continue || records.Count < PageSize)
            {
                // The files of every page are imported first. The mark then stays, so the next pass
                // lists the performers of the same scenes again.
                return Ended(performersListed ? BackstopPassOutcome.Walked : BackstopPassOutcome.RefusedUnreachable);
            }

            previous = records;
            number++;
        }

        BackstopPassResult Ended(BackstopPassOutcome outcome)
            => new(outcome, outcome is BackstopPassOutcome.Walked ? newest : null, contained, newestRecordId);
    }

    internal static long? Higher(long? left, long? right) => left > right || right is null ? left : right;

    // What one page's records came to. Stopped is what ended the walk on the page, if anything did.
    private readonly record struct IngestedPage(
        int Contained, bool Refused, long? NewestRecordId, BackstopPassOutcome? Stopped);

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
        IReadOnlyList<HistoryRecord> records,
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
            var record = records[index];
            newestRecordId = Higher(newestRecordId, record.Id);
            if (record.Import is { Path: null })
            {
                WhisparrSyncLog.ImportUnreadable(log);
            }
            else if (record.Import is { Path: { } path } import)
            {
                var again = record.At == mark.At && record.Id <= mark.NewestRecordId;
                var outcome = await IngestRecordAsync(
                        new ImportCandidate(source, path, null, import.RemoteId)
                        {
                            RecordedSize = import.Size,
                            RecordedAt = record.At,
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
                    case ImportOutcome.RootFoldersNotRead:
                        return new IngestedPage(
                            contained, refused, newestRecordId, BackstopPassOutcome.RefusedUnreachable);
                    case ImportOutcome.Failed:
                        contained += again ? 0 : 1;
                        break;
                    case ImportOutcome.InLibrary:
                        break;
                    case ImportOutcome.Refused:
                        refused = true;
                        break;
                    default:
                        throw new UnreachableException();
                }
            }
        }

        return new IngestedPage(contained, refused, newestRecordId, null);
    }

    // Guarded per record: one record the ingest cannot take must not stop the mark being written. A
    // walk that ends in a throw leaves the mark where it was, so every later pass reads the same
    // page and throws again.
    private async Task<ImportOutcome> IngestRecordAsync(ImportCandidate candidate, CancellationToken ct)
    {
        try
        {
            return await core.IngestAsync(candidate, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (Containment.IsNotShutdown(failure, ct))
        {
            WhisparrSyncLog.BackstopRecordContained(log, WhisparrSyncLog.Classify(failure));
            return ImportOutcome.Failed;
        }
    }

    private static BackstopPassOutcome HistoryRefusal(WhisparrAnswer reading)
        => reading.Outcome switch
        {
            WhisparrOutcome.NoAnswer => BackstopPassOutcome.RefusedUnreachable,
            WhisparrOutcome.KeyRejected => BackstopPassOutcome.RefusedKeyRejected,
            WhisparrOutcome.Accepted
                or WhisparrOutcome.Refused
                or WhisparrOutcome.Failed
                or WhisparrOutcome.TooLarge
                or WhisparrOutcome.Unreadable => BackstopPassOutcome.RefusedUnreadableAnswer,
            _ => throw new UnreachableException(),
        };
}
