using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>Reads Whisparr's own entry for a studio or performer of the library.</summary>
internal sealed class HeldEntityReader(EntityIdentityPort identities)
{
    // Identity is resolved first, so a refusal costs no outbound request. The instance-side row id is
    // read from the entity's own record rather than substituted: it exists only for an entity the
    // instance holds.
    internal async Task<Resolved<HeldEntity>> ReadAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var identity = await identities.ResolveAsync(kind, coveId, target, ct)
            .ConfigureAwait(false);

        if (identity.Value is not { } named)
        {
            return identity.Refusal;
        }

        var read = target.Counted(
            await target.Instance.ReadEntityAsync(kind, named, ct).ConfigureAwait(false));
        if (read.NotFound)
        {
            return MonitorRefusalKind.InstanceHoldsNoSuchEntity;
        }

        if (read.Value is not { } state)
        {
            return Refusal.OfRead(read);
        }

        return state.EntityId is { } entityId
            ? new HeldEntity(entityId, state)
            : MonitorRefusalKind.InstanceRefused;
    }
}
