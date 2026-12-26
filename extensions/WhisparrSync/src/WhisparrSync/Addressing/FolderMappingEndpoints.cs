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
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>How Cove's folders and Whisparr's agree, and the folder a person names for one that does not.</summary>
internal static class FolderMappingEndpoints
{
    private const string Route = "/addressing/folder-mappings";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route,
            (ICurrentPrincipalAccessor principal, IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => ReadFolderMappingsAsync(principal, scopes, ct))
            .WithName("WhisparrSyncGetFolderMappings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPut(Route,
            (FolderMappingSaveRequest request, ICurrentPrincipalAccessor principal,
             WhisparrTargets targets, OptionsWriter options, LibraryRoots libraryRoots,
             FolderAddressPort addressing, CancellationToken ct)
                => SaveFolderMappingAsync(
                    request, principal, targets, options, libraryRoots, addressing, ct))
            .WithName("WhisparrSyncSaveFolderMappings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();
    }

    private static async Task<Results<Ok<FolderAgreementView>, ForbiddenProblem>>
        ReadFolderMappingsAsync(
            ICurrentPrincipalAccessor principal, IExtensionServiceScopeFactory scopes, CancellationToken ct)
        => RoutePermissions.MayConfigure(principal)
            ? TypedResults.Ok(await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<LibraryPathReader>().ReadAsync(ct))
                .ConfigureAwait(false))
            : new ForbiddenProblem();

    // A typed mapping is stored only where the probe found the library's own sample file at the
    // size the library holds. A path taken on trust would attach the wrong file to a scene with
    // nothing downstream to reveal it. A save that resolved also clears that root's stored
    // refusal, so the next run does not report a refusal that no longer holds.
    private static async Task<Results<Ok<FolderMappingSaveResult>, ForbiddenProblem>>
        SaveFolderMappingAsync(
            FolderMappingSaveRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            OptionsWriter options,
            LibraryRoots libraryRoots,
            FolderAddressPort addressing,
            CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        // Ahead of the library path check, so a mapping whose path was taken out of Cove can still be
        // removed.
        if (string.IsNullOrWhiteSpace(request.InstancePath))
        {
            await StoreAsync(request.CoveRoot, mapping: null).ConfigureAwait(false);
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.Removed));
        }

        // The host's own spelling of the root, not the caller's: what is stored has to key the same
        // way the sample-file read and the folder loop key it.
        if (libraryRoots.Read().FirstOrDefault(root => SameRoot(root, request.CoveRoot))
            is not { } coveRoot)
        {
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.NotALibraryRoot));
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.NotConfigured));
        }

        var addressed = await addressing
            .ProbeSuppliedRootAsync(target.Instance, coveRoot, request.InstancePath, ct).ConfigureAwait(false);

        if (addressed.InstancePath is not { } agreed)
        {
            return TypedResults.Ok(
                Answering(
                    FolderMappingSaveOutcome.Refused, addressed.Refusal, addressed.Tried));
        }

        // The spelling the probe verified rather than the one that was typed, so what is stored is
        // what the instance answered to.
        await StoreAsync(coveRoot, agreed).ConfigureAwait(false);

        return TypedResults.Ok(
            Answering(FolderMappingSaveOutcome.Stored, refusal: null, addressed.Tried));

        Task StoreAsync(string root, string? mapping)
            => options.MutateAsync(
                stored => stored with
                {
                    InstanceSettings = stored.InstanceSettings with
                    {
                        OutboundMappings = OutboundRefusalProjector.WithMapping(
                            stored.InstanceSettings.OutboundMappings,
                            root,
                            mapping),
                        OutboundRefusals = mapping is null
                            ? stored.InstanceSettings.OutboundRefusals
                            : OutboundRefusalProjector.Fold(
                                stored.InstanceSettings.OutboundRefusals,
                                refused: null,
                                [root]),
                    },
                },
                ct);

        static FolderMappingSaveResult Answering(
            FolderMappingSaveOutcome outcome,
            FolderAgreementRefusal? refusal = null,
            IReadOnlyList<string>? tried = null)
            => new(outcome, refusal, tried ?? []);
    }

    private static bool SameRoot(string? left, string? right)
        => string.Equals(
            ImportRootRefusals.NormaliseRoot(left),
            ImportRootRefusals.NormaliseRoot(right),
            StringComparison.Ordinal);
}
