using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The instance's commands: one read back by its id, and the list, read to learn whether a catalogue
// read is still running.
internal sealed partial class WhisparrInstance
{
    internal const string CommandPath = "api/v5/command";

    /// <summary>Reads the command <paramref name="commandId"/> names back off the instance.</summary>
    /// <remarks>
    /// Establishes that the instance holds the command and nothing about anything being downloaded.
    /// The identifier comes off the answer to the post rather than from a caller. The value is the
    /// identifier the answer names. The status a command just posted reports is not read: which value
    /// that is on a given build is not measured.
    /// </remarks>
    public async Task<WhisparrAnswer<int?>> ReadCommandAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        var answered = await GeneratedReadAsync(
            (WhisparrApi.CommandApi api) => api.GetCommandByIdAsync(commandId, ct), ct).ConfigureAwait(false);
        return answered.Read(CommandIdIn);
    }

    // Null where the answer names no command, which is the instance naming nothing that could be asked
    // about afterwards.
    private static int? CommandIdIn(string body)
        => WhisparrPayloadReader.ObjectIn(body) is { } command ? WhisparrPayloadReader.PositiveId(command) : null;

    /// <summary>
    /// Whether the instance has a catalogue read queued or running for the
    /// <paramref name="kind"/> entity it numbers <paramref name="entityId"/>.
    /// </summary>
    /// <remarks>
    /// A read with no side effect: it lists the instance's commands and never posts a refresh. The
    /// list holds one row per scene while a catalogue read runs, so it is read as it arrives and each
    /// row is dropped before the next. A read naming every entity at once is not one for this
    /// entity. No value where the list did not arrive or could not be read, which claims nothing
    /// about what the instance is doing.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind the instance reads a catalogue for.
    /// </exception>
    // Hand-composed and streamed rather than sent through the generated client: the generated read
    // deserializes the whole list, and the list holds one row per scene while a catalogue read runs.
    public Task<WhisparrAnswer<bool?>> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
    {
        var (command, ids) = kind switch
        {
            WhisparrEntityKind.Studio => (WhisparrBodyProjector.RefreshStudiosCommand, "studioIds"),
            WhisparrEntityKind.Performer => (WhisparrBodyProjector.RefreshPerformersCommand, "performerIds"),
            _ => throw NoRouteFor(kind),
        };

        return RowsAsync(
            CommandPath,
            async rows =>
            {
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (Pending(row, command, ids, entityId))
                    {
                        return (bool?)true;
                    }
                }

                return false;
            },
            RequestLost(CommandList),
            ct);
    }

    // The status is the instance's lowercase enum name.
    private static bool Pending(JsonObject row, string command, string ids, int entityId)
        => WhisparrPayloadReader.Text(row, "name") == command
            && WhisparrPayloadReader.Text(row, "status") is "queued" or "started"
            && row["body"] is JsonObject body
            && body[ids] is JsonArray named
            && named.Any(one => one is JsonValue value && value.TryGetValue<int>(out var id) && id == entityId);
}
