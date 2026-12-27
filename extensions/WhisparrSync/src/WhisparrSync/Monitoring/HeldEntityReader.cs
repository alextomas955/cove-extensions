using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>A studio or performer the instance holds, and the id the instance gives it.</summary>
internal sealed record HeldEntity(int EntityId, EntityOnInstance State);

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
        var identity = await target.IdentityOfAsync(identities, kind, coveId, ct)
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
