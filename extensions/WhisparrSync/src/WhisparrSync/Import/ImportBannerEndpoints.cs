using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

/// <summary>The files that were not imported: what they are, their dismissal and another try at one.</summary>
internal static class ImportBannerEndpoints
{
    private const string Route = "/import/banner";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route,
            (ICurrentPrincipalAccessor principal, OptionsStore options, CancellationToken ct)
                => ReadImportBannerAsync(principal, options, ct))
            .WithName("WhisparrSyncGetImportBanner")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost(Route + "/dismiss",
            (ImportBannerView shown, ICurrentPrincipalAccessor principal, OptionsWriter options,
             CancellationToken ct)
                => DismissImportBannerAsync(shown, principal, options, ct))
            .WithName("WhisparrSyncDismissImportBanner")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost(Route + "/retry",
            (ImportRetryRequest request, ICurrentPrincipalAccessor principal,
             IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => RetryImportAsync(request, principal, scopes, ct))
            .WithName("WhisparrSyncRetryImport")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);
    }

    // The configure tier, which is what Cove's own bulk extension-data route already requires to
    // read these same stored values. The answer's size is the stored aggregate's, not the
    // library's.
    private static async Task<Results<Ok<ImportBannerView>, ForbiddenProblem>> ReadImportBannerAsync(
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var instance = stored.InstanceSettings;
        return TypedResults.Ok(ImportBannerView.From(instance.ImportRefusals, stored.ImportHealth));
    }

    // Forgets what the page showed. A refusal recorded after the page read the banner stays listed,
    // because nobody has seen it. Nothing is imported or retried.
    private static async Task<Results<Ok<ImportBannerView>, ForbiddenProblem>> DismissImportBannerAsync(
        ImportBannerView shown,
        ICurrentPrincipalAccessor principal,
        OptionsWriter options,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(shown);

        var persisted = await options.MutateAsync(
            stored => stored with
            {
                InstanceSettings = stored.InstanceSettings with
                {
                    ImportRefusals = ImportRefusalProjector.Dismiss(
                        stored.InstanceSettings.ImportRefusals, shown.Roots),
                },
                ImportHealth = stored.ImportHealth.RecordsContained > shown.RecordsContained
                    ? stored.ImportHealth with
                    {
                        RecordsContained = stored.ImportHealth.RecordsContained - shown.RecordsContained,
                    }
                    : new ImportHealthAggregate(),
            },
            ct).ConfigureAwait(false);
        return TypedResults.Ok(
            ImportBannerView.From(persisted.InstanceSettings.ImportRefusals, persisted.ImportHealth));
    }

    // Runs the stored delivery through the same ingest the callback and the catch-up use, as System
    // like they do: the caller names a listed refusal, not a library item, and the ingest's dedupe
    // has to read the whole library whatever the caller may read.
    private static async Task<Results<Ok<ImportRetryResult>, ForbiddenProblem>> RetryImportAsync(
        ImportRetryRequest request,
        ICurrentPrincipalAccessor principal,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        return TypedResults.Ok(await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var options = services.GetRequiredService<OptionsStore>();
            var stored = await options.LoadAsync(ct).ConfigureAwait(false);
            var root = PathText.NormaliseRoot(request.Root);
            var listed = stored.InstanceSettings.ImportRefusals
                .FirstOrDefault(line => line.Root == root)
                ?.NewestPaths.FirstOrDefault(entry => entry.Path == request.Path);
            if (listed is not { Delivery: { } delivery })
            {
                return Answering(ImportRetryOutcome.NotRetryable, stored);
            }

            var outcome = await services.GetRequiredService<ImportCore>()
                .IngestAsync(
                    new ImportCandidate(
                        delivery.Source, listed.Path, delivery.ReportedSize, delivery.RemoteId)
                    {
                        FollowsANewerRefusal = true,
                    },
                    ct)
                .ConfigureAwait(false);

            return Answering(
                outcome switch
                {
                    ImportOutcome.InLibrary => ImportRetryOutcome.InLibrary,
                    ImportOutcome.HeldForMetadataServer => ImportRetryOutcome.Held,
                    ImportOutcome.RootFoldersNotRead or ImportOutcome.Refused or ImportOutcome.Failed
                        => ImportRetryOutcome.Refused,
                    _ => throw new UnreachableException(),
                },
                await options.LoadAsync(ct).ConfigureAwait(false));
        }).ConfigureAwait(false));

        static ImportRetryResult Answering(ImportRetryOutcome outcome, WhisparrSyncOptions after)
            => new(
                outcome,
                ImportBannerView.From(after.InstanceSettings.ImportRefusals, after.ImportHealth));
    }
}
