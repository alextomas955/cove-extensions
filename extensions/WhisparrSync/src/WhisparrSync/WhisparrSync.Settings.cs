using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSettingsEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(HostConfigurationRoute,
            (ICurrentPrincipalAccessor principal) => HostConfiguration(principal))
            .WithName("WhisparrSyncGetHostConfiguration")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(ConnectionTestRoute,
            (ConnectionTestRequest request, ICurrentPrincipalAccessor principal,
             ConnectionTestRunner runner, CancellationToken ct)
                => ConnectionTestAsync(request, principal, runner, ct))
            .WithName("WhisparrSyncTestConnection")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .DropsSetupReading();

        endpoints.MapGet(SettingsRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, CredentialPort credentials,
             CancellationToken ct)
                => ReadSettingsAsync(principal, options, credentials, ct))
            .WithName("WhisparrSyncGetSettings")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPut(SettingsRoute,
            (WhisparrSyncSettingsSaveRequest request, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr, OptionsWriteGate gate, TimeProvider clock,
             WhisparrRenaming renaming, CancellationToken ct)
                => SaveSettingsAsync(request, principal, whisparr, gate, clock, renaming, ct))
            .WithName("WhisparrSyncSaveSettings")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .DropsSetupReading();

        endpoints.MapGet(ImportBannerRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, CancellationToken ct)
                => ReadImportBannerAsync(principal, options, ct))
            .WithName("WhisparrSyncGetImportBanner")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(ImportDismissRoute,
            (ImportBannerView shown, ICurrentPrincipalAccessor principal, OptionsStore options,
             OptionsWriteGate gate, CancellationToken ct)
                => DismissImportBannerAsync(shown, principal, options, gate, ct))
            .WithName("WhisparrSyncDismissImportBanner")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(ImportRetryRoute,
            (ImportRetryRequest request, ICurrentPrincipalAccessor principal,
             IServiceScopeFactory scopes, CancellationToken ct)
                => RetryImportAsync(request, principal, scopes, ct))
            .WithName("WhisparrSyncRetryImport")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapGet(FolderMappingsRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, ICoveLibraryPort library,
             CancellationToken ct)
                => ReadFolderMappingsAsync(principal, options, library, ct))
            .WithName("WhisparrSyncGetFolderMappings")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPut(FolderMappingsRoute,
            (FolderMappingSaveRequest request, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr, OptionsWriteGate gate, ICoveLibraryPort library,
             FolderAddressPort addressing, CancellationToken ct)
                => SaveFolderMappingAsync(
                    request, principal, whisparr, gate, library, addressing, ct))
            .WithName("WhisparrSyncSaveFolderMappings")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .DropsSetupReading();
    }

    internal Results<Ok<HostConfigurationView>, ForbiddenProblem> HostConfiguration(
        ICurrentPrincipalAccessor principal)
        => HasReadPermission(principal)
            ? TypedResults.Ok(new HostConfigurationView(
                ConfigurationResolved,
                LibraryRootCount,
                WorkerStartedAtUtc,
                WorkerCancelledAtUtc,
                ScanServiceResolved,
                MetadataServerServiceResolved))
            : new ForbiddenProblem();

    // A request naming neither an address nor a key tests the stored connection, which is the one
    // call allowed to record what it read: another pair may not reach the stored instance.
    // The gate is checked before the body is read, so a caller who cannot configure this extension
    // causes no outbound request and learns nothing about an address of their choosing.
    internal static async Task<Results<Ok<ConnectionTestView>, ForbiddenProblem>> ConnectionTestAsync(
        ConnectionTestRequest request,
        ICurrentPrincipalAccessor principal,
        ConnectionTestRunner runner,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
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
    internal static async Task<Results<Ok<WhisparrSyncSettingsView>, ForbiddenProblem>> ReadSettingsAsync(
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        CredentialPort credentials,
        CancellationToken ct)
        => HasConfigurePermission(principal)
            ? TypedResults.Ok(
                await ProjectSettingsAsync(
                    await options.LoadAsync(ct).ConfigureAwait(false), credentials, ct)
                    .ConfigureAwait(false))
            : new ForbiddenProblem();

    internal static async Task<Results<Ok<WhisparrSyncSettingsView>, ForbiddenProblem>> SaveSettingsAsync(
        WhisparrSyncSettingsSaveRequest request,
        ICurrentPrincipalAccessor principal,
        WhisparrAccess whisparr,
        OptionsWriteGate gate,
        TimeProvider clock,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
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
        var persisted = await gate
            .MutateAfterAsync(
                whisparr.Options,
                async (_, writeCt) =>
                {
                    // The address this save replaces, read inside the gate. It decides whether the
                    // blob's record still describes the instance it was written against, so a read
                    // taken before the gate could clear a record the save did not move.
                    addressBefore = (await whisparr.Credentials.ReadConnectionAsync(writeCt)
                        .ConfigureAwait(false))?.Address;

                    await whisparr.Credentials.ApplyAsync(
                        SettingsProjector.CredentialWriteFor(request.Connection, addressBefore),
                        SettingsProjector.AddressFor(request.Connection, addressBefore),
                        now,
                        writeCt).ConfigureAwait(false);
                },
                stored => SettingsProjector.Apply(stored, request, addressBefore, now),
                ct,
                replaceUnreadable: true)
            .ConfigureAwait(false);

        // The worker notices Renamer turning on, not a new instance under a Renamer already on.
        if (request.Connection is not null)
        {
            await renaming.SettleAsync(ct).ConfigureAwait(false);
        }

        return TypedResults.Ok(
            await ProjectSettingsAsync(persisted, whisparr.Credentials, ct).ConfigureAwait(false));
    }

    // The configure tier, which is what Cove's own bulk extension-data route already requires to
    // read these same stored values. The answer's size is the stored aggregate's, not the
    // library's.
    internal static async Task<Results<Ok<ImportBannerView>, ForbiddenProblem>> ReadImportBannerAsync(
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var instance = stored.InstanceSettings;
        return TypedResults.Ok(ImportBannerView.From(instance.ImportRefusals, stored.ImportHealth));
    }

    // Forgets what the page showed. A refusal recorded after the page read the banner stays listed,
    // because nobody has seen it. Nothing is imported or retried.
    internal static async Task<Results<Ok<ImportBannerView>, ForbiddenProblem>> DismissImportBannerAsync(
        ImportBannerView shown,
        ICurrentPrincipalAccessor principal,
        OptionsStore options,
        OptionsWriteGate gate,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(shown);

        var persisted = await gate.MutateAsync(
            options,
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
    internal static async Task<Results<Ok<ImportRetryResult>, ForbiddenProblem>> RetryImportAsync(
        ImportRetryRequest request,
        ICurrentPrincipalAccessor principal,
        IServiceScopeFactory scopes,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        return TypedResults.Ok(await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var options = services.GetRequiredService<OptionsStore>();
            var stored = await options.LoadAsync(ct).ConfigureAwait(false);
            var root = ImportRootRefusals.NormaliseRoot(request.Root);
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
                    ImportOutcome.Imported
                        or ImportOutcome.AlreadyHeld
                        or ImportOutcome.AlreadyHeldUnderTheReadersOwnName
                        => ImportRetryOutcome.InLibrary,
                    ImportOutcome.HeldForMetadataServer => ImportRetryOutcome.Held,
                    _ => ImportRetryOutcome.Refused,
                },
                await options.LoadAsync(ct).ConfigureAwait(false));
        }).ConfigureAwait(false));

        static ImportRetryResult Answering(ImportRetryOutcome outcome, WhisparrSyncOptions after)
            => new(
                outcome,
                ImportBannerView.From(after.InstanceSettings.ImportRefusals, after.ImportHealth));
    }

    // The configure tier, for the reason above. The answer's size is the stored aggregate's, not
    // the library's.
    internal static async Task<Results<Ok<FolderAgreementView>, ForbiddenProblem>>
        ReadFolderMappingsAsync(
            ICurrentPrincipalAccessor principal,
            OptionsStore options,
            ICoveLibraryPort library,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        // Only a check or a run over a root clears its refusal, and neither visits a path that is no
        // longer a library path.
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var instance = stored.InstanceSettings;
        var libraryRoots = library.ReadLibraryRoots();
        return TypedResults.Ok(
            OutboundRefusalProjector.View(
                [.. instance.OutboundRefusals.Where(
                    refusal => libraryRoots.Any(root => SameRoot(root, refusal.Root)))],
                instance.OutboundMappings));
    }

    // A typed mapping is stored only where the probe found the library's own sample file at the
    // size the library holds. A path taken on trust would attach the wrong file to a scene with
    // nothing downstream to reveal it. A save that resolved also clears that root's stored
    // refusal, so the next run does not report a refusal that no longer holds.
    internal static async Task<Results<Ok<FolderMappingSaveResult>, ForbiddenProblem>>
        SaveFolderMappingAsync(
            FolderMappingSaveRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            OptionsWriteGate gate,
            ICoveLibraryPort library,
            FolderAddressPort addressing,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);
        var options = whisparr.Options;

        // Ahead of the library path check, so a mapping whose path was taken out of Cove can still be
        // removed.
        if (string.IsNullOrWhiteSpace(request.InstancePath))
        {
            await StoreAsync(request.CoveRoot, mapping: null).ConfigureAwait(false);
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.Removed));
        }

        // The host's own spelling of the root, not the caller's: what is stored has to key the same
        // way the sample-file read and the folder loop key it.
        if (library.ReadLibraryRoots().FirstOrDefault(root => SameRoot(root, request.CoveRoot))
            is not { } coveRoot)
        {
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.NotALibraryRoot));
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(Answering(FolderMappingSaveOutcome.NotConfigured));
        }

        var aimed = new FolderAddressTarget(target.Binding, target.Instance);
        var addressed = await addressing
            .ProbeSuppliedRootAsync(aimed, coveRoot, request.InstancePath, ct).ConfigureAwait(false);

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
            => gate.MutateAsync(
                options,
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

    private static async Task<WhisparrSyncSettingsView> ProjectSettingsAsync(
        WhisparrSyncOptions stored, CredentialPort credentials, CancellationToken ct)
    {
        return SettingsProjector.ToView(
            stored, await credentials.ReadConnectionAsync(ct).ConfigureAwait(false));
    }
}
