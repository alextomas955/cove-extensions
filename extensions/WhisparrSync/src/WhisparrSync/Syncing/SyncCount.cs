using System.Globalization;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

internal sealed class SyncCount(
    WhisparrTargets targets,
    LibrarySceneIdentityPort library,
    SyncPreviewCache counts,
    TimeProvider clock,
    ILogger<SyncCount> log)
{
    // Keeps the largest answer to one question inside WhisparrTransport.MaxResponseBytes, past
    // which the whole answer is refused.
    internal const int ScenesInOneQuestion = 1000;

    internal const string NothingCompared = "Nothing was compared. ";

    internal const string ConnectionChanged =
        "The count did not finish, because the Whisparr connection changed while it ran.";

    // Null where no Whisparr is connected any more. A question Whisparr did not answer ends the
    // count, because a count over the rest would be wrong by an unknown number. No progress is given
    // where the job has already said its result, because a report would replace it.
    internal async Task<SyncPreviewView?> CountAsync(IJobProgress? progress, CancellationToken ct)
    {
        if (await targets.ResolveConnectedAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return null;
        }

        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(NothingCompared + RunRefusal.SourceNotRead);
        }

        try
        {
            var counted = await CompareAsync(target, source, progress, ct).ConfigureAwait(false);

            // The page shows the counts of the Whisparr that is connected now.
            if ((await targets.ClientAsync(ct).ConfigureAwait(false))?.Binding.Instance != target.Binding.Instance)
            {
                throw new InvalidOperationException(ConnectionChanged);
            }

            counts.Hold(target.Binding.Instance, counted);
            return counted;
        }
        finally
        {
            if (progress is not null)
            {
                counts.Counting = null;
            }
        }
    }

    private async Task<SyncPreviewView> CompareAsync(
        WhisparrTarget target, MetadataSource source, IJobProgress? progress, CancellationToken ct)
    {
        var total = 0;
        if (progress is not null)
        {
            total = await library.SceneIdentities(source, within: null, ct).CountAsync(ct).ConfigureAwait(false);
            counts.Counting = ProgressAt(0, total);
        }

        var notYetThere = 0;
        var alreadyThere = 0;
        var withNoFileRecorded = 0;
        await foreach (var asked in library.SceneIdentities(source, within: null, ct)
            .Chunk(ScenesInOneQuestion)
            .WithCancellation(ct)
            .ConfigureAwait(false))
        {
            // Whisparr reads each scene and its file from its database first. On a busy hard disk that
            // takes longer than the ordinary time limit.
            var answered = await target.Instance
                .ReadHeldSceneCardsAsync(asked, ct, budget: WhisparrTransport.LibraryReadTimeout)
                .ConfigureAwait(false);
            var held = answered.Value
                ?? throw new InvalidOperationException("The count did not finish. " + WhyNotRead(answered));

            // Each scene asked about is looked up, and the answers are not counted: two spellings
            // of one source can name a scene twice.
            var there = asked.Count(held.ContainsKey);
            alreadyThere += there;
            notYetThere += asked.Length - there;

            // A scene that Whisparr says nothing about a file for counts as one with no file.
            withNoFileRecorded += asked.Count(id => held.TryGetValue(id, out var card) && card.HasFile != true);

            if (progress is not null)
            {
                // A scene can be added between the two reads of the library.
                var compared = notYetThere + alreadyThere;
                total = Math.Max(compared, total);
                counts.Counting = ProgressAt(compared, total);
                progress.Report(
                    (double)compared / total,
                    string.Create(CultureInfo.InvariantCulture, $"Comparing scene {compared:N0} of {total:N0}"));
            }
        }

        return new SyncPreviewView(
            notYetThere,
            alreadyThere,
            (await library.CountWithoutSourceIdAsync(source, within: null, ct).ConfigureAwait(false)).Count,
            withNoFileRecorded,
            clock.GetUtcNow(),
            source,
            IdentityEndpoint.StandardFor(source));
    }

    private static SyncProgress ProgressAt(int compared, int total)
        => new(compared, total, ScenesFailed: 0, ScenesInOneQuestion, SecondsLeft: null);

    private static string WhyNotRead(WhisparrAnswer answer)
        => Refusal.OfRead(answer) is not RefusalKind.None and var refusal
            ? RunRefusal.SentenceFor(refusal)
            : RunRefusal.ScenesNotRead;

    // Held for the Whisparr that is connected now, because the page asks for that one.
    internal async Task HoldFailureAsync()
    {
        if (await targets.ClientAsync(CancellationToken.None).ConfigureAwait(false) is { } connected)
        {
            counts.HoldCountFailure(connected.Binding.Instance);
        }
    }

    // The counts were forgotten when the sync was enqueued, so they are taken again. A count that
    // fails leaves the result of the sync standing, and the page says that the count failed.
    internal async Task CountAgainAsync(string instance, CancellationToken ct)
    {
        try
        {
            await CountAsync(progress: null, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (Containment.IsNotShutdown(failure, ct))
        {
            WhisparrSyncLog.CountAfterSyncDidNotFinish(log, WhisparrSyncLog.Classify(failure));
            counts.HoldRecountFailure(instance);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            counts.HoldRecountFailure(instance);
            throw;
        }
    }

    internal static string SummaryOf(SyncPreviewView counted)
    {
        var noFile = counted.WithNoFileRecorded == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture, $" ({counted.WithNoFileRecorded:N0} without a file)");

        return SummaryCounts.Figures(
                (counted.NotYetThere, "not yet in Whisparr"),
                (counted.AlreadyThere, "already in Whisparr" + noFile),
                (counted.Skipped, $"skipped (no {MetadataSourceName.Of(counted.Source)} ID)"))
            + ".";
    }
}
