using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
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

    // Records refusals only: a root that agreed is cleared by the next setup reading. Written outside
    // the run's own cancellation, because what a run established about a root holds whether or not
    // the run finished.
    private static async Task RecordRootReadingsAsync(
        IExtensionServiceScopeFactory scopes,
        IReadOnlyList<FolderAddressRefusal>? refused)
    {
        if (refused is not { Count: > 0 })
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;

        await OutboundRefusalProjector.RecordAsync(
            services.GetRequiredService<OptionsWriting>(),
            refused,
            addressed: null,
            CancellationToken.None).ConfigureAwait(false);
    }
}
