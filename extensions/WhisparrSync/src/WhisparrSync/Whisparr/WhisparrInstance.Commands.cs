using System.Text.Json;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// The instance's command list, read to learn whether a catalogue read is still running.
internal sealed partial class WhisparrInstance
{
    internal const string CommandPath = "api/v5/command";

    private static readonly JsonSerializerOptions CommandRowShape = new(JsonSerializerDefaults.Web);

    // The members of a command row that are read, declared with no others so a row costs one small
    // object dropped before the next. The status is the instance's lowercase enum name.
    private sealed record CommandRow(string? Name, string? Status, CommandBody? Body);

    private sealed record CommandBody(IReadOnlyList<int>? StudioIds, IReadOnlyList<int>? PerformerIds);

    // Hand-composed and streamed rather than sent through the generated client: the generated read
    // deserializes the whole list, and the list holds one row per scene while a catalogue read runs.
    public async Task<bool?> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
    {
        var command = kind switch
        {
            WhisparrEntityKind.Studio => "RefreshStudios",
            WhisparrEntityKind.Performer => "RefreshPerformers",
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
                        response, row => Pending(row, command, kind, entityId), token),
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

    private static bool Pending(CommandRow row, string command, WhisparrEntityKind kind, int entityId)
        => string.Equals(row.Name, command, StringComparison.Ordinal)
            && (string.Equals(row.Status, "queued", StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Status, "started", StringComparison.OrdinalIgnoreCase))
            && (kind == WhisparrEntityKind.Studio ? row.Body?.StudioIds : row.Body?.PerformerIds)
                ?.Contains(entityId) == true;

    private async Task<bool?> NamesAPendingReadAsync(
        HttpResponseMessage response, Func<CommandRow, bool> pending, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            WhisparrSyncLog.CommandListReadContained(
                log, $"answered {(int)response.StatusCode}", binding.BaseAddress.Host);
            return null;
        }

        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var rows = JsonSerializer.DeserializeAsyncEnumerable<CommandRow>(
                stream, CommandRowShape, ct);

            await foreach (var row in rows.ConfigureAwait(false))
            {
                if (row is not null && pending(row))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
