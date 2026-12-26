using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The identity a verb names the entity by, in the target's source. A target whose source was not
    // read answers why, which every verb already reports.
    private static async Task<Resolved<string>> IdentityOfAsync(
        EntityIdentityPort identities,
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
        => target.Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : target.SourceRefusal;
}
