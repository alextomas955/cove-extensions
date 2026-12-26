using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// Every answer read here was composed by a third party, so an unparseable body, an empty one and
// a body naming no numeric identifier each return null instead of throwing.
//
// Confirmation is identifier equality and nothing else. The status a just-posted command reports
// is not read: which value that is on a given build is unmeasured.
internal static class CommandProjector
{
    internal static int? IdIn(WhisparrResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Outcome() is MonitorRefusalKind.None
            && WhisparrPayloadReader.ObjectIn(answer.Body) is { } command
                ? WhisparrPayloadReader.PositiveId(command)
                : null;
    }

    // Confirms only that the instance holds the command. It says nothing about progress and
    // nothing about anything having been downloaded.
    internal static bool Confirmed(WhisparrResponse? held, int commandId)
        => held is not null && IdIn(held) == commandId;
}
