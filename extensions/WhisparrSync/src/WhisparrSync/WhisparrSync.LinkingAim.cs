using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The one statement of the work, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private ReflectOwnedAiming AimedAt(MonitoringTarget target, IServiceProvider services)
        => new(
            AddressingThrough(target, services.GetRequiredService<FolderAddressPort>()),
            async (files, attachCt) => (await ContainedAsync(
                    () => target.Instance.AttachOwnedFilesAsync(
                        files, attachCt),
                    target,
                    _log,
                    attachCt).ConfigureAwait(false))
                is { } attached
                && attached.Outcome() == MonitorRefusalKind.None);

    private static Func<string, CancellationToken, Task<AddressedFolder>> AddressingThrough(
        MonitoringTarget target, FolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (folder, addressCt) => addressing.AddressAsync(aimed, folder, addressCt);
    }
}
