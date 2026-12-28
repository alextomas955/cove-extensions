using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    internal const string CommandPath = "api/v5/command";

    /// <summary>
    /// Says that Whisparr holds the command, and nothing about a download. The value is the
    /// identifier the answer names.
    /// </summary>
    public async Task<WhisparrAnswer<int?>> ReadCommandAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        var answered = await GeneratedReadAsync(
            (WhisparrApi.CommandApi api) => api.GetCommandByIdAsync(commandId, ct), ct).ConfigureAwait(false);
        return answered.Read(CommandIdIn);
    }

    private static int? CommandIdIn(string body)
        => WhisparrPayloadReader.ObjectIn(body) is { } command ? WhisparrPayloadReader.PositiveId(command) : null;

    /// <summary>
    /// Whether Whisparr has a catalogue read queued or running for the <paramref name="kind"/>
    /// entity it numbers
    /// <paramref name="entityId"/>. Only lists the commands, and never starts a read.
    /// </summary>
    /// <remarks>
    /// A read naming every entity at once does not count. No value where the list could not be
    /// read.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind Whisparr reads a catalogue for.
    /// </exception>
    // Streamed, because the generated read holds the whole list, which has one row per scene while
    // a catalogue read runs.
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

    // The status is Whisparr's lowercase enum name.
    private static bool Pending(JsonObject row, string command, string ids, int entityId)
        => WhisparrPayloadReader.Text(row, "name") == command
            && WhisparrPayloadReader.Text(row, "status") is "queued" or "started"
            && row["body"] is JsonObject body
            && body[ids] is JsonArray named
            && named.Any(one => one is JsonValue value && value.TryGetValue<int>(out var id) && id == entityId);
}
