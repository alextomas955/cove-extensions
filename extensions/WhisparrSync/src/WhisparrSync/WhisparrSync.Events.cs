using Cove.Plugins;
using WhisparrSync.Linking;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cove calls InitializeAsync before it reports a scan or an event.
    private AddedFilesLinkQueue AddedFiles
        => _addedFiles ?? throw new InvalidOperationException("The extension is not initialized.");

    /// <summary>Starts the job that links the files this scan added, where that setting is on.</summary>
    /// <remarks>
    /// Cove calls this inside its own scan job, after the scan has saved what it found, and logs a throw as
    /// this extension failing. Nothing here reaches Whisparr. The job is exclusive, so it starts once the
    /// scan has ended.
    /// </remarks>
    public override Task ScanAsync(ScanContext context, CancellationToken ct = default)
        => AddedFiles.ScanEndedAsync(ct);

    protected override void DefineEventHandlers()
        => OnUpdated("video", (updated, ct) => AddedFiles.VideoSavedAsync(updated.EntityId, ct));
}
