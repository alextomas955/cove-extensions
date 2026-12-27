using Renamer.Execution;

namespace Renamer;

public sealed partial class Renamer
{
    // Cove calls InitializeAsync before it reports an event.
    private AutoRenamer AutoRenamer
        => _autoRenamer ?? throw new InvalidOperationException("The extension is not initialized.");

    // The base constructor calls this, before InitializeAsync has run.
    protected override void DefineEventHandlers()
    {
        OnUpdated("video", (evt, ct) => AutoRenamer.UpdatedAsync(RenamerFileKind.Video, evt.EntityId, ct));
        OnUpdated("image", (evt, ct) => AutoRenamer.UpdatedAsync(RenamerFileKind.Image, evt.EntityId, ct));
    }
}
