using Cove.Core.Auth;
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

internal static class SettingsEndpoints
{
    private const string SettingsRoute = "/settings";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/connection/test", ConnectionTestAsync)
            .WithName("WhisparrSyncTestConnection")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();

        endpoints.MapGet(SettingsRoute, ReadSettingsAsync)
            .WithName("WhisparrSyncGetSettings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPut(SettingsRoute, SaveSettingsAsync)
            .WithName("WhisparrSyncSaveSettings")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();
    }

    // A request with neither an address nor a key tests the stored connection, which is the only
    // test that may record what it read.
    private static async Task<Ok<ConnectionTestView>> ConnectionTestAsync(
        ConnectionTestRequest request,
        ConnectionTestRunner runner,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrWhiteSpace(request.Address) || !string.IsNullOrWhiteSpace(request.ApiKey))
        {
            return TypedResults.Ok(
                await runner.TestTransientAsync(request.Address, request.ApiKey, ct).ConfigureAwait(false));
        }

        return TypedResults.Ok(await runner.TestStoredAsync(ct).ConfigureAwait(false));
    }

    private static async Task<Ok<WhisparrSyncSettingsView>> ReadSettingsAsync(
        OptionsStore options,
        CredentialPort credentials,
        CancellationToken ct)
        => TypedResults.Ok(
            await ProjectSettingsAsync(
                await options.LoadAsync(ct).ConfigureAwait(false), credentials, ct)
                .ConfigureAwait(false));

    private static async Task<Ok<WhisparrSyncSettingsSaveResult>> SaveSettingsAsync(
        WhisparrSyncSettingsSaveRequest request,
        CredentialPort credentials,
        OptionsWriter options,
        TimeProvider clock,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The address is written with the key, in one row and before the options blob. A request is
        // built from that row alone, so it never sends the new key to the old address.
        //
        // The row and the blob are written under one hold of the options gate. Without it, two
        // saves could leave the row naming one Whisparr and the blob describing another.
        var now = clock.GetUtcNow();
        string? addressBefore = null;
        var persisted = await options
            .MutateAfterAsync(
                async (_, writeCt) =>
                {
                    // Read inside the gate. A read before it could clear a record that this save
                    // did not move.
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

        // The worker notices Renamer turning on, not a new Whisparr under a Renamer already on.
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
