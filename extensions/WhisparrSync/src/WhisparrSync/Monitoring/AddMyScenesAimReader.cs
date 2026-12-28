using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal sealed record AddMyScenesAim(MetadataSource Source, int EntityId, AddDefaults Defaults);

/// <summary>
/// Reads what adding the scenes of one studio or performer is composed from. The route reads it,
/// and the run reads it again, because Whisparr's profile and root can change in between.
/// </summary>
internal sealed class AddMyScenesAimReader(
    HeldEntityReader entities, AddDefaultsResolver adds, IExtensionServiceScopeFactory scopes)
{
    internal Task<Resolved<AddMyScenesAim>> ForRequestAsync(
        MonitoredEntity entity, WhisparrTarget target, CancellationToken ct)
        => ReadAsync(
            entity, target, () => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, ct), ct);

    internal Task<Resolved<AddMyScenesAim>> ForRunAsync(
        MonitoredEntity entity, WhisparrTarget target, CancellationToken ct)
        => ReadAsync(entity, target, () => adds.ForEntityInRunAsync(target, entity, ct), ct);

    private async Task<Resolved<AddMyScenesAim>> ReadAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        Func<Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return target.SourceRefusal;
        }

        var reading = await entities.ReadAsync(entity.Kind, entity.CoveId, target, ct).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return reading.Refusal;
        }

        // Composed once for the run, because composing counts files in the library.
        var defaults = await readDefaults().ConfigureAwait(false);
        return defaults.Value is { } composeWith
            ? new AddMyScenesAim(source, held.EntityId, composeWith)
            : defaults.Refusal;
    }
}
