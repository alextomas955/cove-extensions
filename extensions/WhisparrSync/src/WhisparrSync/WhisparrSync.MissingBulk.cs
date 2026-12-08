using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingBulkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(MissingBulkMonitorRoute,
            ([AsParameters] EntityRoute route, MissingBulkRequest request,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueMissingBulkMonitorAsync(
                    route, request, principal, authz, work, whisparr, ct))
            .WithName("WhisparrSyncMonitorMissingSelection")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // Answers the run id immediately. A selection is a page of scenes and each one is a request to a
    // third party, so waiting for the run would hold the browser open for its whole length.
    internal async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingBulkMonitorAsync(
            EntityRoute route,
            MissingBulkRequest request,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            BackgroundWork work,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        // Bounded to one page of scenes: a longer body is one no page of this surface can produce,
        // and the run's cost grows with what it carries.
        if (!TryReadEntity(route, out var entityKind)
            || request is not { ProviderSceneIds.Count: > 0 }
            || request.ProviderSceneIds.Count > MissingPerPage
            || !request.ProviderSceneIds.All(IsBoundedSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, entityKind, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        return TypedResults.Ok(
            new MissingBulkEnqueued(
                EnqueueMissingBulk(
                    work, entityKind, coveId, request.ProviderSceneIds, request.Verb),
                MissingRefusalKind.None));
    }

    // One job for the whole selection: a job per scene would put a page of rows in the host's job
    // list for one gesture. Exclusive because one scene can be reached from two entities, a video
    // carrying a studio and its performers at once, so overlapping runs would offer it twice.
    private string EnqueueMissingBulk(
        BackgroundWork work,
        WhisparrEntityKind kind,
        int coveId,
        IReadOnlyList<string> providerSceneIds,
        MissingBulkVerb verb)
    {
        var (jobs, scopes) = work;

        var parameters = MissingBulkJob.Encode(kind, coveId, providerSceneIds, verb);

        return jobs.Enqueue(
            OwnJobTypePrefix + MissingBulkJob.JobId,
            $"[{Name}] {(verb == MissingBulkVerb.Monitor ? "Monitor" : "Unmonitor")} "
                + $"selected scenes, one {kind}",
            (progress, ct) => RunMissingBulkAsync(parameters, scopes, progress, ct),
            exclusive: true);
    }

    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to mark. A run the instance refused
    // outright throws for the same reason, behind the cancellation so a stop stays a stop.
    private async Task RunMissingBulkAsync(
        IReadOnlyDictionary<string, string> parameters,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var batch = MissingBulkJob.Decode(parameters);
        MissingBulkRun run;
        try
        {
            run = await MissingBulkJob
                .RunAsync(
                    batch,
                    scopes,
                    (services, runCt) => ComposeSceneMarkAsync(
                        batch.Kind, batch.CoveId, batch.Verb, services, runCt),
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it and the
            // reader sees their own gesture do nothing. A run that threw may have written first.
            ForgetHeldCatalogue(scopes);
        }

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task.
        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.Report(1d, summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.EverythingRefused)
        {
            throw new InvalidOperationException(summary);
        }
    }

    private static void ForgetHeldCatalogue(IServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<InstanceCatalogueCache>().Forget();
    }

    // Which marker one marking run uses, whether its scenes came from a selection or from a whole
    // catalogue. Marking is a flip of the row the instance already holds wherever its catalogue names
    // one. The add carries the scenes it names none of, and only a monitoring run carries it: a
    // scene the instance holds no row for was never asked for, so an unmonitoring run leaves it
    // alone.
    private async Task<Func<string, CancellationToken, Task<WhisparrResponse?>>?>
        ComposeSceneMarkAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MissingBulkVerb verb,
            IServiceProvider services,
            CancellationToken runCt)
    {
        if (await ResolveTargetAsync(
                services.GetRequiredService<WhisparrAccess>(),
                runCt).ConfigureAwait(false) is not { } target)
        {
            return null;
        }

        var add = verb == MissingBulkVerb.Monitor
                ? Offering(
                    await ComposeSceneAddAsync(owningKind, owningId, target, services, runCt)
                        .ConfigureAwait(false))
                : null;

        return await ComposeSceneFlipAsync(
                owningKind, owningId, verb, target, services, add, runCt)
                .ConfigureAwait(false)
            ?? add;
    }

    // The marker for a run that flips flags on rows the instance already holds. The rows come from
    // the entity's own catalogue as the instance holds it when the run starts, not from the copy the
    // page was drawn from. It is read once for the whole run and kept by provider id, so the run
    // costs one catalogue read plus one write per scene rather than a read per scene.
    //
    // A scene the rows name none for goes to whereNoRow, and is passed over where the caller has
    // nothing to hand it. Null answers that no flip could be composed at all, which leaves the
    // caller's own marker as the run's.
    private async Task<Func<string, CancellationToken, Task<WhisparrResponse?>>?>
        ComposeSceneFlipAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MissingBulkVerb verb,
            MonitoringTarget target,
            IServiceProvider services,
            Func<string, CancellationToken, Task<WhisparrResponse?>>? whereNoRow,
            CancellationToken runCt)
    {
        // A run over no one entity has no catalogue to read the instance's own row ids from.
        if (owningKind is not { } owning || target.Source is not { } source)
        {
            return null;
        }

        var identity = await services.GetRequiredService<IEntityIdentityPort>()
            .ResolveAsync(owning, owningId, source, runCt).ConfigureAwait(false);
        if (identity.ForeignId is not { Length: > 0 } foreignId)
        {
            return null;
        }

        var catalogue = await InstanceCatalogueCache
            .ReadUnheldAsync(target.Instance, owning, foreignId, _log, runCt)
            .ConfigureAwait(false);
        if (catalogue.Scenes is not { } scenes)
        {
            return null;
        }

        var rows = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var scene in scenes)
        {
            if (scene.InstanceSceneId > 0)
            {
                rows[scene.ProviderSceneId] = scene.InstanceSceneId;
            }
        }

        var monitored = verb == MissingBulkVerb.Monitor;
        return (providerSceneId, markCt) => rows.TryGetValue(providerSceneId, out var rowId)
            ? ContainedAsync(
                () => target.Instance.SetSceneMonitoredAsync(
                    rowId, monitored, markCt),
                target,
                _log,
                markCt)

            // A scene the catalogue named no row for is one the instance holds nothing to flip, and
            // the rest of the selection is still worth marking.
            : whereNoRow?.Invoke(providerSceneId, markCt)
                ?? Task.FromResult<WhisparrResponse?>(null);
    }

    // A caller with one root for the whole run offers every scene against it.
    private static Func<string, CancellationToken, Task<WhisparrResponse?>>? Offering(
        Func<string, EntityPlacement, CancellationToken, Task<WhisparrResponse?>>? add)
        => add is null
            ? null
            : (providerSceneId, ct) => add(providerSceneId, EntityPlacement.Nowhere, ct);

    private async Task<Func<string, EntityPlacement, CancellationToken, Task<WhisparrResponse?>>?>
        ComposeSceneAddAsync(
            WhisparrEntityKind? owningKind,
            int owningId,
            MonitoringTarget target,
            IServiceProvider services,
            CancellationToken runCt)
    {
        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene in a page.
        //
        // A pass naming no owning entity keeps the run-wide root: the library-wide scene pass offers
        // every scene the library holds, and there is no one entity to derive a root from.
        var defaults = await ReadAddDefaultsAsync(
                target,
                _log,
                owningKind is { } owning
                    ? EntityRootIn(services, target, FilesOfEntity(owning, owningId))
                    : null,
                runCt)
            .ConfigureAwait(false);
        if (defaults?.Defaults is not { } composeWith)
        {
            return null;
        }

        // The root and the folder travel per call rather than being fixed for the run: a library
        // spread over several volumes needs each scene registered on the one holding its own files,
        // because a hard link cannot cross a filesystem and the import copies the bytes instead,
        // and the folder is one entity's own.
        return (providerSceneId, placement, markCt) => ContainedAsync(
            () => target.Instance.AddSceneAsync(providerSceneId, At(composeWith, placement), markCt),
            target,
            _log,
            markCt);
    }

    // A member the placement left unsettled keeps the run-wide value, so a scene nothing settled a
    // root or a folder for registers exactly as it did before either existed.
    private static AddDefaults At(AddDefaults runWide, EntityPlacement placement)
        => runWide with
        {
            RootFolderPath = placement.RootFolderPath ?? runWide.RootFolderPath,
            EntityFolderPath = placement.EntityFolderPath,
        };
}
