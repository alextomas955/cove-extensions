using System.Globalization;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>Which scenes one enqueued selection is about, and what to do with them.</summary>
public sealed record MissingBulkBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    IReadOnlyList<string> ProviderSceneIds,
    MissingBulkVerb Verb);

internal enum MissingBulkRunOutcome
{
    Completed,

    NothingToMark,

    // Every scene the run offered was refused, so nothing was marked and the run is not a
    // completion.
    EverythingRefused,

    // A stop part way. What was marked before it stays marked.
    Cancelled,

    // The whole-catalogue run could not derive its set whole, so it offered nothing.
    ScenesNotRead,
}

// Counts only: a member listing the identifiers would grow with the selection.
internal sealed record MissingBulkRun(
    MissingBulkRunOutcome Outcome, int Marked, int AlreadyHeld, int Refused);

// The counts one marking run keeps and the rule that reads its outcome off them, shared by the
// selection run and the whole-catalogue run because both report through one result type.
internal sealed class MissingBulkTally
{
    private int _marked;
    private int _alreadyHeld;
    private int _refused;
    private int _offered;

    internal async Task OfferAsync(
        string providerSceneId,
        Func<string, CancellationToken, Task<WhisparrResponse?>> mark,
        CancellationToken ct)
    {
        _offered++;

        switch (AddAllMissingPlanner.Classify(await mark(providerSceneId, ct).ConfigureAwait(false)))
        {
            case SceneRegistration.Registered:
                _marked++;
                break;
            case SceneRegistration.AlreadyHeld:
                _alreadyHeld++;
                break;
            default:
                _refused++;
                break;
        }
    }

    internal MissingBulkRun StoppedAs(MissingBulkRunOutcome outcome)
        => new(outcome, _marked, _alreadyHeld, _refused);

    internal MissingBulkRun Finished()
    {
        if (_offered == 0)
        {
            return MissingBulkJob.Untaken;
        }

        return StoppedAs(
            _marked == 0 && _alreadyHeld == 0
                ? MissingBulkRunOutcome.EverythingRefused
                : MissingBulkRunOutcome.Completed);
    }
}

/// <summary>The bulk marking job's id and the scene loop one selection's run goes through.</summary>
public static class MissingBulkJob
{
    public const string JobId = "missing-bulk";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error.
    // A stop classifies as cancelled, not failed: what was already marked is in the instance's
    // catalogue and there is nothing to undo.
    internal static Task<MissingBulkRun> RunAsync(
        MissingBulkBatch batch,
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken,
            Task<Func<string, CancellationToken, Task<WhisparrResponse?>>?>> aiming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } mark)
            {
                return Untaken;
            }

            return await MarkAsync(batch.ProviderSceneIds, mark, ct).ConfigureAwait(false);
        });
    }

    // Counts, never a list of scenes: the sentence must not grow with the selection.
    /// <summary>The one line the run reports, naming the verb it carried out.</summary>
    internal static string SummaryOf(MissingBulkRun run, MissingBulkVerb verb)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == MissingBulkRunOutcome.NothingToMark)
        {
            return "Nothing was marked, because the selection reached no scene this Whisparr can hold.";
        }

        var ending = run.Outcome == MissingBulkRunOutcome.Cancelled ? ", then stopped" : string.Empty;
        var did = verb == MissingBulkVerb.Monitor ? "monitored" : "unmonitored";

        if (run.Outcome == MissingBulkRunOutcome.ScenesNotRead)
        {
            return $"Nothing was {did}, because the list of missing scenes could not be read.";
        }

        if (run.Outcome == MissingBulkRunOutcome.EverythingRefused)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Nothing was {did}: Whisparr refused all {run.Refused}.");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{run.Marked} {did}, {run.AlreadyHeld} already {did}, {run.Refused} refused{ending}.");
    }

    // Repeats are dropped before any request: a page's selection can carry one identifier twice,
    // and offering it twice issues two adds.
    internal static async Task<MissingBulkRun> MarkAsync(
        IReadOnlyList<string> providerSceneIds,
        Func<string, CancellationToken, Task<WhisparrResponse?>> mark,
        CancellationToken ct)
    {
        var tally = new MissingBulkTally();

        try
        {
            ct.ThrowIfCancellationRequested();
            foreach (var providerSceneId in providerSceneIds.Distinct(StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                await tally.OfferAsync(providerSceneId, mark, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.Cancelled);
        }

        return tally.Finished();
    }

    internal static MissingBulkRun Untaken { get; } =
        new(MissingBulkRunOutcome.NothingToMark, 0, 0, 0);
}
