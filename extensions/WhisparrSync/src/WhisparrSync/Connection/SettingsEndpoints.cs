using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;

namespace WhisparrSync.Connection;

/// <summary>The stored settings and the test of the connection.</summary>
internal static class SettingsEndpoints
{
    private const string SettingsRoute = "/settings";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/connection/test",
            (ConnectionTestRequest request, ICurrentPrincipalAccessor principal,
             ConnectionTestRunner runner, CancellationToken ct)
                => ConnectionTestAsync(request, principal, runner, ct))
            .WithName("WhisparrSyncTestConnection")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();

        endpoints.MapGet(SettingsRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, CredentialPort credentials,
             CancellationToken ct)
                => ReadSettingsAsync(principal, options, credentials, ct))
            .WithName("WhisparrSyncGetSettings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPut(SettingsRoute,
            (WhisparrSyncSettingsSaveRequest request, ICurrentPrincipalAccessor principal,
             CredentialPort credentials, OptionsWriter options, TimeProvider clock,
             WhisparrRenaming renaming, CancellationToken ct)
                => SaveSettingsAsync(request, principal, credentials, options, clock, renaming, ct))
            .WithName("WhisparrSyncSaveSettings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();
    }

    // A request naming neither an address nor a key tests the stored connection, which is the one
    // call allowed to record what it read: another pair may not reach the stored instance.
    // The gate is checked before the body is read, so a caller who cannot configure this extension
    // causes no outbound request and learns nothing about an address of their choosing.
    private static async Task<Results<Ok<ConnectionTestView>, ForbiddenProblem>> ConnectionTestAsync(
        ConnectionTestRequest request,
        ICurrentPrincipalAccessor principal,
        ConnectionTestRunner runner,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrWhiteSpace(request.Address) || !string.IsNullOrWhiteSpace(request.ApiKey))
        {
            return TypedResults.Ok(
                await runner.TestTransientAsync(request.Address, request.ApiKey, ct).ConfigureAwait(false));
        }

        return TypedResults.Ok(await runner.TestStoredAsync(ct).ConfigureAwait(false));
    }

    // The answer cannot carry an API key: the view has no member that could hold one, and only a
    // key's presence is read.
    private static async Task<Results<Ok<WhisparrSyncSettingsView>, ForbiddenProblem>> ReadSettingsAsync(
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        CredentialPort credentials,
        CancellationToken ct)
        => RoutePermissions.MayConfigure(principal)
            ? TypedResults.Ok(
                await ProjectSettingsAsync(
                    await options.LoadAsync(ct).ConfigureAwait(false), credentials, ct)
                    .ConfigureAwait(false))
            : new ForbiddenProblem();

    private static async Task<Results<Ok<WhisparrSyncSettingsSaveResult>, ForbiddenProblem>> SaveSettingsAsync(
        WhisparrSyncSettingsSaveRequest request,
        ICurrentPrincipalAccessor principal,
        CredentialPort credentials,
        OptionsWriter options,
        TimeProvider clock,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        // The address is written with the key, in one row, before the options blob. An outbound
        // request is built from that row alone, so a reader running during this save sees one whole
        // pair or the other and never the new key beside the instance the old address named. The
        // blob that follows carries the same address for the page to read.
        //
        // The row and the blob move under one hold of the options gate, and the address is read off
        // the load taken inside it. Written outside, two saves could interleave and leave the row
        // naming one instance while the blob described another.
        var now = clock.GetUtcNow();
        string? addressBefore = null;
        var persisted = await options
            .MutateAfterAsync(
                async (_, writeCt) =>
                {
                    // The address this save replaces, read inside the gate. It decides whether the
                    // blob's record still describes the instance it was written against, so a read
                    // taken before the gate could clear a record the save did not move.
                    addressBefore = (await credentials.ReadConnectionAsync(writeCt)
                        .ConfigureAwait(false))?.Address;

                    await credentials.ApplyAsync(
                        SettingsProjector.CredentialWriteFor(request.Connection, addressBefore),
                        SettingsProjector.AddressFor(request.Connection, addressBefore),
                        now,
                        writeCt).ConfigureAwait(false);
                },
                stored => SettingsProjector.Apply(stored, request, addressBefore, now),
                replaceUnreadable: true,
                ct)
            .ConfigureAwait(false);

        // The worker notices Renamer turning on, not a new instance under a Renamer already on.
        if (request.Connection is not null)
        {
            await renaming.SettleAsync(ct).ConfigureAwait(false);
        }

        return TypedResults.Ok(
            new WhisparrSyncSettingsSaveResult(
                await ProjectSettingsAsync(persisted, credentials, ct).ConfigureAwait(false),
                SettingsProjector.ChoosesFromAnotherWhisparr(request, addressBefore)));
    }

    private static async Task<WhisparrSyncSettingsView> ProjectSettingsAsync(
        WhisparrSyncOptions stored, CredentialPort credentials, CancellationToken ct)
    {
        return SettingsProjector.ToView(
            stored, await credentials.ReadConnectionAsync(ct).ConfigureAwait(false));
    }
}
