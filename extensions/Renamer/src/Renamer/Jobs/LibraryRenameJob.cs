using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

internal sealed partial class LibraryRenameJob(
    IExtensionServiceScopeFactory scopes, RenameRunner runner, OptionsStore options, RunSummaryStore summaries,
    ILogger<LibraryRenameJob> log)
{
    // All batches share one operation id, so one undo reverses the whole run.
    internal async Task RunAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> writableKinds,
        IJobProgress progress, CancellationToken ct, Func<string, long>? freeSpaceProbe = null,
        string? runId = null, string? ownerKey = null)
    {
        var saved = await options.LoadAsync(ct);

        // Not elevated: the access check uses the caller passed to it. One instance serves the run, because
        // the page loop calls it one page at a time.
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

        var operationId = runId ?? Guid.NewGuid().ToString("N");
        var runs = countByKind.ConvertAll(k => new RenameRun(k.Kind, operationId, saved, freeSpaceProbe));

        // Every kind is counted before the first file moves, so that the next kind does not set the progress back.
        var runProgress = new RunProgress(progress);
        var countedAfter = new List<long>(runs.Count);
        foreach (var run in runs)
        {
            await runner.CountKindAsync(run, allowedIds, runProgress, ct);
            countedAfter.Add(runProgress.Counted);
        }

        runProgress.CountingDone();

        var refused = new List<RenamerFileKind>();
        var tallies = new List<LibraryRenameKindTally>(countByKind.Count);
        foreach (var ((kind, count), run, counted) in countByKind.Zip(runs, countedAfter))
        {
            ct.ThrowIfCancellationRequested();

            LogLibraryKind(kind, count);

            // A kind that ran out of space stops and the next one goes on, because it may be on another drive.
            // Cove shows only the run's last message, so the kinds that stopped are named there.
            var tally = await runner.RunKindAsync(run, allowedIds, runProgress, ct);
            runProgress.Passed(counted);
            if (tally.Shortfall is not null)
            {
                refused.Add(kind);
            }

            tallies.Add(new LibraryRenameKindTally(
                kind, tally.Renamed, tally.Skipped, tally.Failed, tally.Shortfall is not null));
        }

        await TryStoreSummaryAsync(
            new LibraryRenameSummary(
                LibraryRenameSummary.CurrentSchemaVersion, operationId, ownerKey, DateTime.UtcNow.Ticks,
                tallies));

        var (renamed, skipped, failed) =
            (tallies.Sum(t => t.Renamed), tallies.Sum(t => t.Skipped), tallies.Sum(t => t.Failed));
        string counts = RenameRunner.CountsText(renamed, skipped, failed);
        if (refused.Count > 0)
        {
            string kinds = string.Join(", ", refused.Select(Label));
            progress.Report(1d, $"Library rename stopped early: not enough free space for {kinds}. {counts}");
            return;
        }

        progress.Report(
            1d,
            renamed + skipped + failed == 0
                ? "Library rename finished. Nothing needed renaming."
                : $"Library rename finished. {counts}");
    }

    private static string Label(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Video => "Videos",
        RenamerFileKind.Image => "Images",
        RenamerFileKind.Text => "Text documents",
        _ => kind.ToString(),
    };

    // Inside the job, so the counts are there when the job reads as completed. A failure is only logged: the
    // files have moved, so the job must not be reported as failed.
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
