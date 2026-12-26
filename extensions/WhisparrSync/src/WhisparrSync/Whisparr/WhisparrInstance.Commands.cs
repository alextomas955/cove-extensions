using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// The instance's command list, read to learn whether a catalogue read is still running.
internal sealed partial class WhisparrInstance
{
    internal const string CommandPath = "api/v5/command";

    /// <summary>
    /// Whether the instance has a catalogue read queued or running for the
    /// <paramref name="kind"/> entity it numbers <paramref name="entityId"/>.
    /// </summary>
    /// <remarks>
    /// A read with no side effect: it lists the instance's commands and never posts a refresh. The
    /// list holds one row per scene while a catalogue read runs, so it is read as it arrives and each
    /// row is dropped before the next. A read naming every entity at once is not one for this
    /// entity. Null where the list did not arrive or could not be read, which claims nothing about
    /// what the instance is doing.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind the instance reads a catalogue for.
    /// </exception>
    // Hand-composed and streamed rather than sent through the generated client: the generated read
    // deserializes the whole list, and the list holds one row per scene while a catalogue read runs.
    public async Task<bool?> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
    {
        var (command, ids) = kind switch
        {
            WhisparrEntityKind.Studio => (WhisparrBodyProjector.RefreshStudiosCommand, "studioIds"),
            WhisparrEntityKind.Performer => (WhisparrBodyProjector.RefreshPerformersCommand, "performerIds"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "Whisparr reads no catalogue for this kind."),
        };

        try
        {
            return await transport
                .StreamAsync(
                    binding.BaseAddress,
                    binding.ApiKey,
                    CommandPath,
                    WhisparrTransport.RequestTimeout,
                    (response, token) => NamesAPendingReadAsync(
                        response, row => Pending(row, command, ids, entityId), token),
                    ct)
                .ConfigureAwait(false);
        }
        catch (Exception failure)
            when (failure is JsonException || OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CommandListReadContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return null;
        }
    }

    // The status is the instance's lowercase enum name.
    private static bool Pending(JsonObject row, string command, string ids, int entityId)
        => WhisparrPayloadReader.Text(row, "name") == command
            && WhisparrPayloadReader.Text(row, "status") is "queued" or "started"
            && row["body"] is JsonObject body
            && body[ids] is JsonArray named
            && named.Any(one => one is JsonValue value && value.TryGetValue<int>(out var id) && id == entityId);

    private async Task<bool?> NamesAPendingReadAsync(
        HttpResponseMessage response, Predicate<JsonObject> pending, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            WhisparrSyncLog.CommandListReadContained(
                log, $"answered {(int)response.StatusCode}", binding.BaseAddress.Host);
            return null;
        }

        var answer = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await foreach (var row in WhisparrPayloadReader.RowsIn(answer, ct).ConfigureAwait(false))
        {
            if (pending(row))
            {
                return true;
            }
        }

        return false;
    }
}
