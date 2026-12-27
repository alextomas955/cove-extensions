using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

/// <summary>
/// The whole-library rename, which walks every kind. It returns no rows, because nothing here may grow
/// with the library.
/// </summary>
internal sealed partial class LibraryRenameJob(
    IExtensionServiceScopeFactory scopes, RenameRunner runner, OptionsStore options, RunSummaryStore summaries,
    ILogger<LibraryRenameJob> log)
{
    // Renames every entity of each writable kind a chunk at a time, through the chunk a selection
    // drives. Every batch the run opens carries one operation id, which is what /undo acts on, so the
    // whole run is one undoable action. A kind with no entities opens no batch.
    internal async Task RunAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> writableKinds,
        IJobProgress progress, CancellationToken ct, Func<string, long>? freeSpaceProbe = null,
        string? runId = null, string? ownerKey = null)
    {
        var saved = await options.LoadAsync(ct);

        // Held for the whole run, and deliberately not elevated: the decision reads the caller from
        // its argument, not from the ambient principal. The calls are sequential from the page loop,
        // never from a rename worker, so one instance serves the run.
        await using var authzScope = scopes.CreateAsyncScope();
        var authz = authzScope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        AllowedIds allowedIds = (kind, ids, token) => EntityAccessGuard.AllowedOnlyAsync(
            authz, caller, kind, EntityAccessGuard.PermissionsFor(kind).Write, ids, token);

        var countByKind = new List<(RenamerFileKind Kind, int Count)>(writableKinds.Count);
        foreach (var kind in writableKinds.Where(saved.IsKindEnabled))
        {
            ct.ThrowIfCancellationRequested();

            int count = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<IRenamerDataPort>().CountEntitiesAsync(kind, ct));

            if (count > 0)
            {
                countByKind.Add((kind, count));
            }
        }

        int total = countByKind.Sum(k => k.Count);
        int planned = 0;

        // One click, one operation, however many kinds it spans. Each kind opens its own batches,
        // since a journal row carries no kind, but the operation is what /undo acts on. It is also the
        // run id the stored counts carry.
        var operationId = runId ?? Guid.NewGuid().ToString("N");

        var refused = new List<RenamerFileKind>();
        var tallies = new List<LibraryRenameKindTally>(countByKind.Count);
        foreach (var (kind, count) in countByKind)
        {
            ct.ThrowIfCancellationRequested();

            LogLibraryKind(kind, count);

            // A kind that ran out of room stops, and the walk moves to the next kind, which may sit on
            // another volume. The refusal is collected because the run's own final report is the only
            // one the host keeps: SliceProgress holds back a kind's closing 1.0, so a kind that refused
            // would otherwise reach the user as nothing at all.
            var tally = await runner.RunKindAsync(
                new RenameRun(kind, count, operationId, saved, freeSpaceProbe), allowedIds,
                new RenameRunner.SliceProgress(progress, planned, count, total, holdFinal: true), ct);
            if (tally.Shortfall is not null)
            {
                refused.Add(kind);
            }

            tallies.Add(new LibraryRenameKindTally(
                kind, tally.Renamed, tally.Skipped, tally.Failed, tally.Shortfall is not null));

            planned += count;
        }

        await TryStoreSummaryAsync(
            new LibraryRenameSummary(
                LibraryRenameSummary.CurrentSchemaVersion, operationId, ownerKey, DateTime.UtcNow.Ticks,
                tallies));

        progress.Report(
            1d,
            refused.Count == 0
                ? "Library rename complete."
                : $"Stopped: insufficient free space for {string.Join(", ", refused)}. "
                    + "Files renamed before each stop stay renamed.");
    }

    // Written inside the job, so the counts are stored by the time the job reads as completed. The
    // renames are done by now, so the write takes no cancellation and a failure is only logged: a job
    // failing here would be reported as a failed rename after files had moved. The panel reads a
    // missing summary as a finished run whose counts it could not read.
    private async Task TryStoreSummaryAsync(LibraryRenameSummary summary)
    {
        try
        {
            await summaries.SaveAsync(summary, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogLibraryRenameSummaryNotStored(ex, summary.RunId);
        }
    }

    [LoggerMessage(
        EventId = 1040, Level = LogLevel.Information,
        Message = "[Renamer] library rename: {Kind}: {Count} item(s) to plan")]
    private partial void LogLibraryKind(RenamerFileKind kind, int count);

    [LoggerMessage(
        EventId = 1075, Level = LogLevel.Warning,
        Message = "[Renamer] library rename {RunId}: completed, but its counts could not be stored")]
    private partial void LogLibraryRenameSummaryNotStored(Exception ex, string runId);
}
