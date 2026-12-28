using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

/// <summary>
/// Stores the library paths that Whisparr has no known path for, for which the settings page then
/// asks the user.
/// </summary>
internal sealed class OutboundRefusals(IExtensionServiceScopeFactory scopes)
{
    // refused is every library path that a Whisparr root folder needs, and agreed every one whose
    // place in Whisparr is known. One that an add or a job needed stays until it is among those.
    internal static Task ReplaceAsync(
        OptionsWriter options,
        IReadOnlyList<FolderAddressRefusal> refused,
        IReadOnlyList<string> agreed,
        CancellationToken ct)
    {
        var known = agreed.Select(PathText.NormaliseRoot).ToHashSet();
        return options.MutateAsync(
            stored => With(
                stored,
                OutboundRefusalProjector.Fold(
                    [.. stored.InstanceSettings.OutboundRefusals
                        .Where(entry => entry.NeededByARun && !known.Contains(entry.Root))],
                    refused,
                    byARun: false)),
            ct);
    }

    // Only adds: the next setup reading clears what is no longer needed. Written in a scope of its
    // own and outside the run's cancellation, because what a run found out about a root holds
    // whether or not the run finished.
    internal async Task RecordAsync(IReadOnlyList<FolderAddressRefusal> refused)
    {
        if (refused.Count == 0)
        {
            return;
        }

        using var scope = scopes.CreateScope();

        await scope.ServiceProvider.GetRequiredService<OptionsWriter>().MutateAsync(
            stored => With(
                stored,
                OutboundRefusalProjector.Fold(stored.InstanceSettings.OutboundRefusals, refused, byARun: true)),
            CancellationToken.None).ConfigureAwait(false);
    }

    private static WhisparrSyncOptions With(WhisparrSyncOptions stored, List<OutboundRootRefusal> refusals)
        => stored with { InstanceSettings = stored.InstanceSettings with { OutboundRefusals = refusals } };
}
