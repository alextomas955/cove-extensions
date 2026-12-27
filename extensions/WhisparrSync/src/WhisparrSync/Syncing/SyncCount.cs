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

namespace WhisparrSync.Syncing;

/// <summary>Counts what a library sync would add to Whisparr.</summary>
internal sealed class SyncCount(
    WhisparrTargets targets,
    LibrarySceneIdentityPort library,
    SyncPreviewCache counts,
    TimeProvider clock,
    ILogger<SyncCount> log)
{
    // Keeps the largest answer to one question inside WhisparrTransport.MaxResponseBytes, which the
    // transport refuses outright rather than cutting the answer short.
    internal const int ScenesInOneQuestion = 1000;

    internal const string NothingCompared = "Nothing was compared. ";

    // Null where no Whisparr is connected any more. A question Whisparr did not answer ends the count,
    // because a count over the scenes that were answered would be wrong by an unknown number.
    internal async Task<SyncPreviewView?> CountAsync(CancellationToken ct)
    {
        if (await targets.ResolveConnectedAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return null;
        }

        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(NothingCompared + RunRefusal.SourceNotRead);
        }

        var notYetThere = 0;
        var alreadyThere = 0;
        var withNoFileRecorded = 0;
        await foreach (var asked in library.SceneIdentities(source, within: null, ct)
            .Chunk(ScenesInOneQuestion)
            .WithCancellation(ct)
            .ConfigureAwait(false))
        {
            var answered = await target.Instance.ReadHeldSceneCardsAsync(asked, ct).ConfigureAwait(false);
            var held = answered.Value
                ?? throw new InvalidOperationException("The count did not finish. " + WhyNotRead(answered));

            // Each scene asked about is looked up, and the answers are not counted: two spellings of one
            // source can name a scene twice.
            var there = asked.Count(held.ContainsKey);
            alreadyThere += there;
            notYetThere += asked.Length - there;

            // A scene that Whisparr says nothing about a file for counts as one with no file.
            withNoFileRecorded += asked.Count(id => held.TryGetValue(id, out var card) && card.HasFile != true);
        }

        var counted = new SyncPreviewView(
            notYetThere,
            alreadyThere,
            (await library.CountWithoutSourceIdAsync(source, within: null, ct).ConfigureAwait(false)).Count,
            withNoFileRecorded,
            clock.GetUtcNow(),
            source,
            IdentityEndpoint.StandardFor(source));
        counts.Hold(target.Binding.Instance, counted);
        return counted;
    }

    private static string WhyNotRead(WhisparrAnswer answer)
        => Refusal.OfRead(answer) is not MonitorRefusalKind.None and var refusal
            ? RunRefusal.SentenceFor(refusal)
            : RunRefusal.ScenesNotRead;

    // The counts were forgotten when the sync was enqueued, so they are taken again for a reader who comes
    // back after it ended. A count that fails, in Whisparr or in Cove, leaves the result of the sync standing,
    // and the page says that the count failed.
    internal async Task CountAgainAsync(string instance, CancellationToken ct)
    {
        try
        {
            await CountAsync(ct).ConfigureAwait(false);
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

    // Counts, never a list of scenes: the line must not grow with the library.
    internal static string SummaryOf(SyncPreviewView counted)
    {
        var source = counted.Source == MetadataSource.StashDb
            ? StashDbCatalogue.ProviderName
            : ThePornDbCatalogue.ProviderName;
        var noFile = counted.WithNoFileRecorded == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture, $" ({counted.WithNoFileRecorded:N0} with no file recorded)");

        return SummaryCounts.Figures(
                (counted.NotYetThere, "not yet in Whisparr"),
                (counted.AlreadyThere, "already in Whisparr" + noFile),
                (counted.Skipped, $"skipped with no {source} ID"))
            + ".";
    }
}
