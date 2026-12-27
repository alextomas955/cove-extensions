using Cove.Core.Events;

namespace Renamer.Execution;

// How a renamed entity's kind is announced to the rest of Cove: the event the bus carries, and the
// entity-type name that travels with it. One mapping serves the rename and the undo path, so a rename
// and its undo cannot announce different kinds.
internal static class KindEvents
{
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
