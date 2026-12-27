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
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Setup;

namespace WhisparrSync.Addressing;

internal static class FolderMappingEndpoints
{
    private const string Route = "/addressing/folder-mappings";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, ReadFolderMappingsAsync)
            .WithName("WhisparrSyncGetFolderMappings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPut(Route, SaveFolderMappingAsync)
            .WithName("WhisparrSyncSaveFolderMappings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();
    }

    private static async Task<Ok<FolderAgreementView>> ReadFolderMappingsAsync(
        IExtensionServiceScopeFactory scopes, CancellationToken ct)
        => TypedResults.Ok(await RunAsSystem.RunInSystemScopeAsync(
            scopes,
            services => services.GetRequiredService<LibraryPathReader>().ReadAsync(ct))
            .ConfigureAwait(false));

    // A path is stored only where the probe found the library's own sample file at its size. One
    // taken on trust would attach the wrong file to a scene, and nothing later would show it.
    private static async Task<Ok<FolderMappingSaveResult>>
        SaveFolderMappingAsync(
            FolderMappingSaveRequest request,
            WhisparrTargets targets,
            OptionsWriter options,
            LibraryRoots libraryRoots,
            FolderAddressPort addressing,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Before the library path check, so that a mapping whose path was taken out of Cove can
        // still be removed.
        if (string.IsNullOrWhiteSpace(request.InstancePath))
        {
            await StoreAsync(request.CoveRoot, mapping: null).ConfigureAwait(false);
            return TypedResults.Ok(new FolderMappingSaveResult(FolderMappingSaveOutcome.Removed, Refusal: null));
        }

        // Cove's own spelling of the root, because the sample-file read and the folder loop key on
        // it.
        if (libraryRoots.Read().FirstOrDefault(root => SameRoot(root, request.CoveRoot))
            is not { } coveRoot)
        {
            return TypedResults.Ok(new FolderMappingSaveResult(FolderMappingSaveOutcome.NotALibraryRoot, Refusal: null));
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(new FolderMappingSaveResult(FolderMappingSaveOutcome.NotConfigured, Refusal: null));
        }

        var addressed = await addressing
            .ProbeSuppliedRootAsync(target.Instance, coveRoot, request.InstancePath, ct).ConfigureAwait(false);

        if (addressed.InstancePath is not { } agreed)
        {
            return TypedResults.Ok(
                new FolderMappingSaveResult(FolderMappingSaveOutcome.Refused, addressed.Refusal));
        }

        await StoreAsync(coveRoot, agreed).ConfigureAwait(false);

        return TypedResults.Ok(new FolderMappingSaveResult(FolderMappingSaveOutcome.Stored, Refusal: null));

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
                            : [.. stored.InstanceSettings.OutboundRefusals
                                .Where(refusal => !SameRoot(refusal.Root, root))],
                    },
                },
                ct);
    }

    private static bool SameRoot(string? left, string? right)
        => string.Equals(
            PathText.NormaliseRoot(left),
            PathText.NormaliseRoot(right),
            StringComparison.Ordinal);
}
