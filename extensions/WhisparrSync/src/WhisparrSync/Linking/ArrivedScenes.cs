using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Linking;

// The scenes whose file the library has just taken, until their performers are listed in Whisparr.
// Held in memory only, and emptied after every page of a backstop walk, so it does not grow with the
// history the walk reads. A backstop pass notes again every scene from its mark on, so a batch that a
// restart or an unanswered request lost is tried again.
internal sealed class ArrivedScenes(IExtensionServiceScopeFactory scopes, ILogger<ArrivedScenes> log)
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);

    public void Note(string remoteId)
    {
        lock (_gate)
        {
            _pending.Add(remoteId);
        }
    }

    // Listed in a scope of its own, so its save commits nothing an import left unsaved. Every failure
    // ends here, because a backstop walk that raised would not store how far it read. False where
    // Whisparr did not answer.
    public async Task<bool> ListPerformersAsync(CancellationToken ct)
    {
        var answered = true;
        string[] batch;
        lock (_gate)
        {
            batch = [.. _pending];
            _pending.Clear();
        }

        if (batch.Length > 0)
        {
            await Containment.RunAsync(
                    () => RunAsSystem.RunInSystemScopeAsync(
                        scopes,
                        async services => answered = await services.GetRequiredService<PerformerLister>()
                            .ListForScenesAsync(batch, ct).ConfigureAwait(false)),
                    WhisparrSyncLog.ScenePerformersFaulted,
                    log,
                    ct)
                .ConfigureAwait(false);
        }

        return answered;
    }
}
