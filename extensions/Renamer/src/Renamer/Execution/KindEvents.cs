using Cove.Core.Events;

namespace Renamer.Execution;

internal static class KindEvents
{
    // The payloads of the update events that a rename and an undo publish. Cove hands them on unchanged, so the
    // automatic rename can tell both from an edit.
    internal static readonly object Renamed = new();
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
