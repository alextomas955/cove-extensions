using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

/// <summary>Counts what a library sync would add to Whisparr.</summary>
internal sealed class SyncCount(WhisparrTargets targets, IServiceProvider services)
{
    // A count or a run that cannot tell which source the library's identifiers are compared in
    // ends rather than reading every scene as unidentified.
    private const string SourceNotRead = "Nothing was compared. " + RunRefusal.SourceNotRead;

    // Null where no instance is connected any more.
    internal async Task<SyncPreviewView?> CountAsync(CancellationToken ct)
        => await AimAsync(ct).ConfigureAwait(false) is { } aimed
            ? await SyncPreviewJob.RunAsync(services, aimed, ct).ConfigureAwait(false)
            : null;

    private async Task<SyncPreviewAiming?> AimAsync(CancellationToken ct)
    {
        var target = await targets
            .ResolveConnectedAsync(ct)
            .ConfigureAwait(false);

        if (target is null)
        {
            return null;
        }

        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(SourceNotRead);
        }

        return new SyncPreviewAiming(
            target.Binding.Instance,
            source,
            IdentityEndpoint.StandardFor(source),
            target.Instance.ReadHeldSceneCardsAsync);
    }
}
