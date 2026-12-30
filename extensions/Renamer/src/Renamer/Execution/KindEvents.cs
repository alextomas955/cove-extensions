using Cove.Core.Events;

namespace Renamer.Execution;

internal static class KindEvents
{
    // Payloads of update events that the automatic rename must not take for an edit. Cove hands them on unchanged.
    // The first is for its own rename, and for a job that has more files of the item to move.
    internal static readonly object NotAnEdit = new();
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
