using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Api;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;
using IJobProgress = Cove.Plugins.IJobProgress;

namespace Renamer.Tests.TestSupport;

// The extension over a container of its shipped registrations. Each entry point runs with the
// services that container gives it, so a test names only the values it is about.
internal sealed class RenamerHost(Renamer extension, IServiceProvider services)
{
    // The journal rows an undo reads per page.
    public int UndoPageSize { get; set; } = CoveRevertJournal.DefaultPageSize;

    public Task OnEventAsync(ExtensionEvent evt, CancellationToken ct = default) => extension.OnEventAsync(evt, ct);

    public async Task<Results<Ok<UndoResult>, ForbiddenProblem>> UndoAsync(
        ICurrentPrincipalAccessor principal, IAuthorizationService authz, CancellationToken ct)
    {
        await using var request = services.CreateAsyncScope();
        var undo = ActivatorUtilities.CreateInstance<UndoRun>(request.ServiceProvider, authz);
        undo.PageSize = UndoPageSize;
        return await UndoEndpoints.UndoAsync(principal, undo, ct);
    }

    public async Task<Ok<LastBatchSummary>> LastBatchAsync(CancellationToken ct)
    {
        await using var request = services.CreateAsyncScope();
        return await UndoEndpoints.LastBatchAsync(
            request.ServiceProvider.GetRequiredService<CoveRevertJournal>(), ct);
    }

    public Task RunRenamerBatchAsync(
        RenamerFileKind kind, IReadOnlyList<int> ids, IJobProgress progress, CancellationToken ct,
        Func<string, long>? freeSpaceProbe = null)
        => services.GetRequiredService<RenameRunner>().RunSelectionAsync(
            kind, ids, progress, ct, freeSpaceProbe);

    public Task<RenameRunner.RunTally> RunRenamerKindAsync(
        RenameRun run, AllowedIds allowedIds, IJobProgress progress, CancellationToken ct)
        => services.GetRequiredService<RenameRunner>().RunKindAsync(run, allowedIds, progress, ct);

    public Task RunRenamerLibraryJobAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> writableKinds,
        IJobProgress progress, CancellationToken ct, Func<string, long>? freeSpaceProbe = null,
        string? runId = null, string? ownerKey = null)
        => services.GetRequiredService<LibraryRenameJob>().RunAsync(
            caller, writableKinds, progress, ct, freeSpaceProbe, runId, ownerKey);

    public Task RunScanLibraryJobAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions? overrideOptions,
        ScanRun run, IJobProgress progress, CancellationToken ct)
        => services.GetRequiredService<LibraryScanJob>().RunAsync(
            caller, readableKinds, overrideOptions, run, progress, ct);

    public Task RunScanCoreAsync(
        IRenamerDataPort port, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions options,
        AllowedIds allowedIds, ScanRun run, IJobProgress progress, CancellationToken ct)
        => services.GetRequiredService<LibraryScanJob>().RunCoreAsync(
            port, readableKinds, options, allowedIds, run, progress, ct);

    public Task<Results<Ok<PreviewResponse>, BadRequestProblem, ForbiddenProblem>> PreviewAsync(
        RenamerRequest req, DbContext db, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        var port = new CoveRenamerDataPort(db, services.GetService<CoveConfiguration>());
        return PreviewEndpoints.PreviewAsync(
            req, principal, port, new RenamerPlanner(port), services.GetRequiredService<OptionsStore>(),
            services.GetRequiredService<ILogger<RouteLookups>>(), ct);
    }

    public Task<Results<Ok<IReadOnlyList<PreviewSampleResult>>, BadRequestProblem>> PreviewSampleAsync(
        HttpRequest request, CancellationToken ct)
        => PreviewEndpoints.PreviewSampleAsync(
            request, services.GetRequiredService<OptionsStore>(), ct);

    public Task<Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem>> RenamerEnqueue(
        RenamerRequest req, ICurrentPrincipalAccessor principal, IJobService jobs,
        IAuthorizationService authz, CancellationToken ct)
        => RenameEndpoints.RenamerEnqueue(
            req, principal, QueueOver(jobs), services.GetRequiredService<RenameRunner>(), authz, ct);

    public Accepted<LibraryRenameEnqueued> RenamerLibraryEnqueue(
        ICurrentPrincipalAccessor principal, IJobService jobs)
        => RenameEndpoints.RenamerLibraryEnqueue(
            principal, QueueOver(jobs), services.GetRequiredService<LibraryRenameJob>());

    public Task<Results<Ok<LibraryRenameSummaryView>, NotFound>> LibraryRenameResultAsync(
        string runId, ICurrentPrincipalAccessor principal, CancellationToken ct)
        => RenameEndpoints.LibraryRenameResultAsync(
            runId, principal, services.GetRequiredService<RunSummaryStore>(), ct);

    public Accepted<ScanEnqueued> ScanLibraryEnqueue(
        ScanLibraryRequest? body, ICurrentPrincipalAccessor principal, IJobService jobs)
        => ScanEndpoints.ScanLibraryEnqueue(
            body, principal, QueueOver(jobs), services.GetRequiredService<LibraryScanJob>(),
            services.GetRequiredService<OptionsStore>());

    public Task<Results<Ok<ScanSummaryView>, NotFound>> ScanLibraryResultAsync(
        string runId, ICurrentPrincipalAccessor principal, CancellationToken ct)
        => ScanEndpoints.ScanLibraryResultAsync(
            runId, principal, services.GetRequiredService<RunSummaryStore>(), ct);

    public async Task<Ok<ScanRowsPage>> ScanRowsAsync(
        ScanRowsRequest? body, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        await using var request = services.CreateAsyncScope();
        return await ScanEndpoints.ScanRowsAsync(
            body, principal, request.ServiceProvider.GetRequiredService<ScanRowPager>(),
            services.GetRequiredService<OptionsStore>(), services.GetRequiredService<ILogger<RouteLookups>>(), ct);
    }

    public Results<Ok<RenamerJobStatus>, NotFound> JobStatus(
        string jobId, ICurrentPrincipalAccessor principal, IJobService jobs)
        => JobStatusEndpoints.JobStatus(jobId, principal, QueueOver(jobs));

    public Task<Ok<OrphanedRulesView>> OrphanedRulesAsync(CancellationToken ct = default)
        => DestinationRuleEndpoints.OrphanedRulesAsync(
            services.GetRequiredService<OptionsStore>(),
            services.GetRequiredService<IExtensionServiceScopeFactory>(), ct);

    private JobQueue QueueOver(IJobService jobs) => new(jobs, extension.Id, extension.Name);
}
