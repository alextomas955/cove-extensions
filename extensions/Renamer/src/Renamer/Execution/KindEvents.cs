using Cove.Core.Events;

namespace Renamer.Execution;

internal static class KindEvents
{
    // The payload of the update events an undo publishes. Cove hands it on unchanged, so the automatic rename
    // can tell an undo from an edit.
    internal static readonly object RestoredByUndo = new();

    internal static EventType EventTypeFor(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Video => EventType.VideoUpdated,
        RenamerFileKind.Image => EventType.ImageUpdated,
        RenamerFileKind.Audio => EventType.AudioUpdated,
        RenamerFileKind.Text => EventType.TextUpdated,
    };

    internal static string EntityTypeName(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Video => "Video",
        RenamerFileKind.Image => "Image",
        RenamerFileKind.Audio => "Audio",
        RenamerFileKind.Text => "Text",
    };
}
