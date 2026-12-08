using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The one statement of the work, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private ReflectOwnedAiming AimedAt(MonitoringTarget target, IServiceProvider services)
        => new(
            AddressingThrough(target, services.GetRequiredService<FolderAddressPort>()),
            async (folder, readCt) => (await ContainedAsync(
                    () => target.Instance.ListImportableFilesAsync(
                        folder, readCt),
                    target,
                    _log,
                    readCt).ConfigureAwait(false))
                is { } parsed && MonitoringProjector.Accepted(parsed) == MonitorRefusalKind.None
                    ? ImportableListing.Listed(parsed.Body)
                    : ImportableListing.Refused,
            async (files, attachCt) => (await ContainedAsync(
                    () => target.Instance.AttachOwnedFilesAsync(
                        files, attachCt),
                    target,
                    _log,
                    attachCt).ConfigureAwait(false))
                is { } attached
                && MonitoringProjector.Accepted(attached) == MonitorRefusalKind.None);

    private static Func<string, CancellationToken, Task<AddressedFolder>> AddressingThrough(
        MonitoringTarget target, FolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (folder, addressCt) => addressing.AddressAsync(aimed, folder, addressCt);
    }

    // Read on the route and again when the run starts. The two are minutes apart, and the pair
    // decides whether every matched file is linked, duplicated in full, or renamed out of the
    // folder it was linked into.
    private async Task<ReflectOwnedDecision> ReflectOwnedDecisionAsync(
        MonitoringTarget target, CancellationToken ct)
    {
        var linking = await ContainedAsync(
            () => target.Instance.ReadHardlinkSettingAsync(ct),
            target,
            _log,
            ct).ConfigureAwait(false);

        if (!ReflectOwnedPlanner.NeedsTheNamingReading(linking?.Body))
        {
            return ReflectOwnedPlanner.Decide(linking?.Body, null);
        }

        var naming = await ContainedAsync(
            () => target.Instance.ReadNamingSettingsAsync(ct),
            target,
            _log,
            ct).ConfigureAwait(false);

        return ReflectOwnedPlanner.Decide(linking?.Body, naming?.Body);
    }
}
