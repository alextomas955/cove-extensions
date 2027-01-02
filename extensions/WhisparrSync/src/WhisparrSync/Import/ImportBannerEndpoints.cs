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
using WhisparrSync.Addressing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal static class ImportBannerEndpoints
{
    private const string Route = "/import/banner";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, ReadImportBannerAsync)
            .WithName("WhisparrSyncGetImportBanner")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost(Route + "/dismiss", DismissImportBannerAsync)
            .WithName("WhisparrSyncDismissImportBanner")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost(Route + "/retry", RetryImportAsync)
            .WithName("WhisparrSyncRetryImport")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);
    }

    private static async Task<Ok<ImportBannerView>> ReadImportBannerAsync(
        OptionsStore options, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var instance = stored.InstanceSettings;
        return TypedResults.Ok(ImportBannerView.From(instance.ImportRefusals, stored.RecordsContained));
    }

    // Forgets what the page showed. A refusal recorded after the page read the banner stays listed,
    // because nobody has seen it.
    private static async Task<Ok<ImportBannerView>> DismissImportBannerAsync(
        ImportBannerView shown,
        OptionsWriter options,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(shown);

        var persisted = await options.MutateAsync(
            stored => stored with
            {
                InstanceSettings = stored.InstanceSettings with
                {
                    ImportRefusals = ImportRefusalProjector.Dismiss(
                        stored.InstanceSettings.ImportRefusals, shown.Roots),
                },
                RecordsContained = Math.Max(0, stored.RecordsContained - shown.RecordsContained),
            },
            ct).ConfigureAwait(false);
        return TypedResults.Ok(
            ImportBannerView.From(persisted.InstanceSettings.ImportRefusals, persisted.RecordsContained));
    }

    // As System, like the callback and the catch-up, because the ingest's dedupe has to read the
    // whole library whatever the caller may read. The caller names a listed refusal, not a library
    // item.
    private static async Task<Ok<ImportRetryResult>> RetryImportAsync(
        ImportRetryRequest request,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
    {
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

            await ForgetFixedPathsAsync(services, ct).ConfigureAwait(false);
            var candidate = new ImportCandidate(
                delivery.Source, listed.Path, delivery.ReportedSize, delivery.RemoteId)
            {
                RecordedAt = delivery.RecordedAt,
                IsInPlace = delivery.IsInPlace,
                HeldId = listed.HeldId,
            };
            if (delivery.MovieId is { } movieId)
            {
                // Imported without its movie, the file would be a video of its own for good.
                if (await MovieInWhisparrAsync(movieId, services, ct).ConfigureAwait(false)
                    is not ({ } instance, { } movie))
                {
                    // Read again, because the list can be dismissed while Whisparr is asked.
                    return Answering(
                        ImportRetryOutcome.Refused, await options.LoadAsync(ct).ConfigureAwait(false));
                }

                candidate = candidate with { Movie = movie, Instance = instance };
            }

            var outcome = await services.GetRequiredService<ImportCore>()
                .IngestAsync(candidate, ct)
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
                ImportBannerView.From(after.InstanceSettings.ImportRefusals, after.RecordsContained));
    }

    // The user presses this after a change of the root folders or the library paths. An answer from before
    // that change would refuse the file again.
    private static async Task ForgetFixedPathsAsync(IServiceProvider services, CancellationToken ct)
    {
        if (await services.GetRequiredService<WhisparrTargets>().StoredAsync(ct).ConfigureAwait(false)
            is not { } instance)
        {
            return;
        }

        services.GetRequiredService<ReportedRootCache>().Forget(instance.Binding.Instance);
        services.GetRequiredService<FolderAgreementCache>().ForgetRefusals(instance.Binding.Instance);
    }

    // Null where Whisparr does not have the movie, or did not say.
    private static async Task<(string Instance, WhisparrMovie Movie)?> MovieInWhisparrAsync(
        string movieId, IServiceProvider services, CancellationToken ct)
    {
        if (await services.GetRequiredService<WhisparrTargets>().ClientAsync(ct).ConfigureAwait(false)
            is not { } instance)
        {
            return null;
        }

        var asked = new AskedMovie(movieId);
        var held = await instance.ReadMoviesAsync([asked], ct).ConfigureAwait(false);
        return held.Value?.GetValueOrDefault(asked) is { } found ? (instance.Binding.Instance, found.Movie) : null;
    }
}
