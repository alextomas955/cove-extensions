using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Monitoring;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The one statement of the work, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private static ReflectOwnedAiming AimedAt(MonitoringTarget target, IServiceProvider services)
        => new(
            AddressingThrough(target, services.GetRequiredService<FolderAddressPort>()),
            async (files, attachCt) => target.Counted(
                await target.Instance.AttachOwnedFilesAsync(files, attachCt).ConfigureAwait(false)),
            async (entityId, readCt) => target.Counted(
                await target.Instance.ReadRecordedFilesAsync(entityId, readCt).ConfigureAwait(false)));

    private static Func<string, CancellationToken, Task<AddressedFolder>> AddressingThrough(
        MonitoringTarget target, FolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (folder, addressCt) => addressing.AddressAsync(aimed, folder, addressCt);
    }
}
