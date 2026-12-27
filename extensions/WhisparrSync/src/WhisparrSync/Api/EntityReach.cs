using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

internal static class EntityReach
{
    // Read, because that is the permission that decides whether Cove hides the entity from an
    // account.
    internal static string ReadPermissionOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => Permissions.StudiosRead,
        WhisparrEntityKind.Performer => Permissions.PerformersRead,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    internal static string CoveKindOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => EntityKinds.Studio,
        WhisparrEntityKind.Performer => EntityKinds.Performer,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    // Cove's per-caller row filter narrows a read made as the caller. A route that reads the entity
    // as System has no such filter, so it asks here first.
    internal static async Task<bool> CallerMayReadAsync(
        IAuthorizationService authz,
        ICurrentPrincipalAccessor principal,
        WhisparrEntityKind kind,
        int coveId,
        CancellationToken ct)
        => (await EntityAuthorization.AllowedOnlyAsync(
                authz, principal.Current, CoveKindOf(kind), ReadPermissionOf(kind), [coveId], ct)
            .ConfigureAwait(false)).Count == 1;
}
