using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>What adding the scenes of one studio or performer is composed from.</summary>
internal sealed record AddMyScenesAim(MetadataSource Source, int EntityId, AddDefaults Defaults);

/// <summary>Reads what adding the scenes of one studio or performer is composed from.</summary>
/// <remarks>
/// Read by the route, and again when the run starts, which can be long after it. The instance can
/// change the profile and the root in between, so both read it here.
/// </remarks>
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

        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene.
        var defaults = await readDefaults().ConfigureAwait(false);
        return defaults.Value is { } composeWith
            ? new AddMyScenesAim(source, held.EntityId, composeWith)
            : defaults.Refusal;
    }
}
