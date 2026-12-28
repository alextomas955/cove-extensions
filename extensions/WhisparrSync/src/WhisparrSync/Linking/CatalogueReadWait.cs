using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

internal sealed class CatalogueReadWait(HeldEntityReader entities, InstanceCatalogueCache cache, TimeProvider clock)
{
    // How often Whisparr's command list is read.
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    // Whisparr makes an entity's scene entries by reading its catalogue, which an add starts and
    // which takes a while on a large entity. A run started before that ends finds no entry for some
    // scenes. A command list that cannot be read ends the wait.
    internal async Task RunAsync(
        WhisparrTarget target, MonitoredEntity entity, IJobProgress progress, CancellationToken ct)
    {
        var reading = await entities.ReadAsync(entity.Kind, entity.CoveId, target, ct).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return;
        }

        while ((await target.Instance.IsCatalogueReadPendingAsync(entity.Kind, held.EntityId, ct)
            .ConfigureAwait(false)).Value is true)
        {
            progress.Report(0d, entity.Kind is WhisparrEntityKind.Performer
                ? "Waiting for Whisparr to finish reading this performer's scene list."
                : "Waiting for Whisparr to finish reading this studio's scene list.");
            await Task.Delay(Poll, clock, ct).ConfigureAwait(false);
        }

        // What is held can predate the scenes Whisparr has just read in, and a run that marks the
        // listed scenes would leave those out.
        cache.Forget();
    }
}
