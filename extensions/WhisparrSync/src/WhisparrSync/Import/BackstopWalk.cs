using System.Diagnostics;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Diagnostics;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

// Where the last pass stopped: the newest record's date, and the highest id a pass has taken.
internal readonly record struct BackstopMark(DateTimeOffset At, long? NewestRecordId);

internal sealed class BackstopWalk(
    ImportCore core,
    ArrivedScenes arrived,
    DeliveredIdentities identities,
    DownloadedScenePort downloads,
    ILogger<BackstopWalk> log)
{
    // Caps one response, not the walk. A cap on the pages would drop unread history and then move
    // the mark past it.
    internal const int PageSize = 50;

    internal async Task<BackstopPassResult> WalkAsync(
        WhisparrInstance instance,
        MetadataSource source,
        BackstopMark mark,
        CancellationToken ct)
    {
        // No record older than the mark is read again.
        await downloads.ForgetDeletedBeforeAsync(mark.At, ct).ConfigureAwait(false);

        var contained = 0;
        var performersListed = true;
        var number = 1;
        long? newestRecordId = null;
        DateTimeOffset? newest = null;

        // Replaced by each page, so the walk never holds more than two.
        IReadOnlyList<HistoryRecord>? previous = null;

        while (true)
        {
            // Debug, because the pass logs how it ended.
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
                    instance, source, records, mark, reading, isOlderPage: number > 1, ct)
                .ConfigureAwait(false);
            contained += ingested.Contained;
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

    // Stopped is what ended the walk on the page, if anything did.
    private readonly record struct IngestedPage(
        int Contained, long? NewestRecordId, BackstopPassOutcome? Stopped);

    // A record with no readable path is logged as a refusal, as the webhook does, and not counted,
    // because it never reached the ingest. A record an earlier pass could not take was counted
    // then.
    //
    // A record held for a metadata server, or met while Whisparr's root folders could not be read,
    // ends the walk: the rest would meet the same answer, and moving the mark past them would skip
    // them for good.
    //
    // Oldest first, as the webhook delivers.
    private async Task<IngestedPage> IngestPageAsync(
        WhisparrInstance instance,
        MetadataSource source,
        IReadOnlyList<HistoryRecord> records,
        BackstopMark mark,
        WatermarkReading reading,
        bool isOlderPage,
        CancellationToken ct)
    {
        var contained = 0;
        long? newestRecordId = null;
        for (var index = reading.Skip + reading.Take - 1; index >= reading.Skip; index--)
        {
            var record = records[index];
            newestRecordId = Higher(newestRecordId, record.Id);
            if (record.Deleted is { } deleted)
            {
                await core.ForgetDeletedAsync([deleted], record.At, ct).ConfigureAwait(false);
            }

            if (record.Import is not { } import)
            {
                continue;
            }

            if (import.Path is not { } path)
            {
                WhisparrSyncLog.ImportUnreadable(log);
                continue;
            }

            var again = record.At == mark.At && record.Id <= mark.NewestRecordId;
            var candidate = new ImportCandidate(source, path, null, import.RemoteId)
            {
                Movie = import.Movie,
                Instance = instance.Binding.Instance,
                RecordedSize = import.Size,
                RecordedAt = record.At,
                ReadByAnEarlierPass = again,
            };

            // Before the file is looked for. A deleted one would be listed as not found, and one
            // that is still on disk would bring the video back.
            if (await identities.WasDeletedSinceAsync(candidate, record.At, ct).ConfigureAwait(false))
            {
                continue;
            }

            var outcome = await IngestRecordAsync(candidate, ct).ConfigureAwait(false);
            switch (outcome)
            {
                case ImportOutcome.HeldForMetadataServer:
                    return new IngestedPage(
                        contained, newestRecordId, BackstopPassOutcome.HeldForMetadataServer);
                case ImportOutcome.RootFoldersNotRead:
                    return new IngestedPage(
                        contained, newestRecordId, BackstopPassOutcome.RefusedUnreachable);
                case ImportOutcome.Failed:
                    contained += again ? 0 : 1;
                    break;
                case ImportOutcome.Refused when isOlderPage:
                    await ForgetWhereDeletedAsync(instance, import, record, ct).ConfigureAwait(false);
                    break;
                case ImportOutcome.InLibrary:
                case ImportOutcome.Refused:
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return new IngestedPage(contained, newestRecordId, null);
    }

    // The pages come newest first, so the record that says that the file was deleted was read before this one.
    private async Task ForgetWhereDeletedAsync(
        WhisparrInstance instance, HistoryImport import, HistoryRecord record, CancellationToken ct)
    {
        if (import is { HeldId: { } heldId, Path: { } path }
            && await instance.HasDeletedAsync(heldId, path, ct).ConfigureAwait(false))
        {
            await core.ForgetDeletedAsync([path], record.At, ct).ConfigureAwait(false);
        }
    }

    // Guarded per record. A walk that throws leaves the mark, so every later pass would read the
    // same page and throw again.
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
