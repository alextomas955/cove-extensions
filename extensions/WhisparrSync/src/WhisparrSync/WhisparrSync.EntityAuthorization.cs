using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Read rather than write: what a scoped account is refused here is an entity Cove hides from it,
    // and read is the permission that decides whether it is hidden.
    private static string ReadPermissionOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => Permissions.StudiosRead,
        WhisparrEntityKind.Performer => Permissions.PerformersRead,
        WhisparrEntityKind.Tag => Permissions.TagsRead,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    private static string CoveKindOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => EntityKinds.Studio,
        WhisparrEntityKind.Performer => EntityKinds.Performer,
        WhisparrEntityKind.Tag => EntityKinds.Tag,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    // A route that reads its entity in the request is already narrowed by Cove's per-caller row
    // filter. One that hands the entity to a read as System is not, so it asks here first.
    private static async Task<bool> CallerMayReadAsync(
        IAuthorizationService authz,
        ICurrentPrincipalAccessor principal,
        WhisparrEntityKind kind,
        int coveId,
        CancellationToken ct)
        => (await EntityAuthorization.AllowedOnlyAsync(
                authz, principal.Current, CoveKindOf(kind), ReadPermissionOf(kind), [coveId], ct)
            .ConfigureAwait(false)).Count == 1;
}
