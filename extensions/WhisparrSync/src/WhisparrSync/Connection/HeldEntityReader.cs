using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// <c>EntityId</c> is Whisparr's own row id, which only an entity Whisparr holds has.
/// </summary>
internal sealed record HeldEntity(string ForeignId, int EntityId, EntityOnInstance State);

internal sealed class HeldEntityReader(EntityIdentityPort identities)
{
    // Identity is resolved first, so a refusal costs no request.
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
            return RefusalKind.InstanceHoldsNoSuchEntity;
        }

        if (read.Value is not { } state)
        {
            return Refusal.OfRead(read);
        }

        return state.EntityId is { } entityId
            ? new HeldEntity(named, entityId, state)
            : RefusalKind.InstanceRefused;
    }
}
