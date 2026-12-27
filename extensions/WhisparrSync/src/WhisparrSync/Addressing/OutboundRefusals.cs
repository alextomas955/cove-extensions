using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

/// <summary>Stores the library paths that Whisparr has no known path for.</summary>
/// <remarks>The settings page asks for the path of a library path that is stored here.</remarks>
internal sealed class OutboundRefusals(IExtensionServiceScopeFactory scopes)
{
    // refused is every library path that a root folder of the instance needs, and agreed every one whose
    // place on the instance is known. One that an add or a job needed stays until it is among those.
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

    // Adds refusals only: what is no longer needed is cleared by the next setup reading. Written outside
    // the run's own cancellation and in a scope of its own, because what a run established about a root
    // holds whether or not the run finished.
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
