using Cove.Plugins;
using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cove calls InitializeAsync before it reports a scan or an event.
    private AddedFilesLinkQueue AddedFiles
        => _addedFiles ?? throw new InvalidOperationException("The extension is not initialized.");

    private DeletedFilesQueue DeletedFiles
        => _deletedFiles ?? throw new InvalidOperationException("The extension is not initialized.");

    private ChangedIdsQueue ChangedIds
        => _changedIds ?? throw new InvalidOperationException("The extension is not initialized.");

    /// <summary>
    /// Cove calls this inside its own scan job, after the scan has saved what it found, and logs a
    /// throw as this extension failing. The job is exclusive, so it starts once the scan has ended.
    /// </summary>
    public override async Task ScanAsync(ScanContext context, CancellationToken ct = default)
    {
        await DeletedFiles.ScanEndedAsync(ct).ConfigureAwait(false);
        await ChangedIds.ScanEndedAsync(ct).ConfigureAwait(false);
        await AddedFiles.ScanEndedAsync(ct).ConfigureAwait(false);
    }

    protected override void DefineEventHandlers()
    {
        OnUpdated("video", async (updated, ct) =>
        {
            await DeletedFiles.VideoSavedAsync(updated.EntityId, ct).ConfigureAwait(false);
            await ChangedIds.VideoSavedAsync(updated.EntityId, ct).ConfigureAwait(false);
            await AddedFiles.VideoSavedAsync(updated.EntityId, ct).ConfigureAwait(false);
        });
        OnDeleted("video", (deleted, ct) => DeletedFiles.VideoDeletedAsync(deleted.EntityId, ct));
    }
}
