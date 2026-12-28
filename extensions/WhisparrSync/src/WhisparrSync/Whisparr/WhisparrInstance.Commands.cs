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
                    if (PendingIds(row, command, ids).Contains(entityId))
                    {
                        return (bool?)true;
                    }
                }

                return false;
            },
            RequestLost(CommandList),
            ct);
    }

    /// <summary>
    /// The refresh that Whisparr has queued or running for each of <paramref name="sceneIds"/>. A scene
    /// with none is left out. A refresh of every scene at once does not count.
    /// </summary>
    public Task<WhisparrAnswer<SceneRefreshes>> ReadSceneRefreshesAsync(
        IReadOnlyCollection<int> sceneIds, CancellationToken ct)
        => RowsAsync(
            CommandPath,
            async rows =>
            {
                var refreshes = new Dictionary<int, SceneRefresh>();
                var catalogueReads = new Dictionary<int, string?>();
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (AddsScenes(row) && WhisparrPayloadReader.PositiveId(row) is { } commandId)
                    {
                        catalogueReads[commandId] = SceneRefreshedBy(row);
                    }

                    foreach (var sceneId in PendingIds(row, "RefreshMovie", "movieIds").Where(sceneIds.Contains))
                    {
                        var isRunning = WhisparrPayloadReader.Text(row, "status") == Started
                            || refreshes.GetValueOrDefault(sceneId) is SceneRefresh.Running;
                        refreshes[sceneId] = isRunning ? SceneRefresh.Running : SceneRefresh.Queued;
                    }
                }

                return new SceneRefreshes(refreshes, catalogueReads);
            },
            RequestLost(CommandList),
            ct);

    private static bool AddsScenes(JsonObject row)
        => WhisparrPayloadReader.Text(row, "status") == Started
            && WhisparrPayloadReader.Text(row, "name")
                is WhisparrBodyProjector.RefreshStudiosCommand
                    or WhisparrBodyProjector.RefreshPerformersCommand
                    or "LegacyMigrationImport";

    // Whisparr's own words, which it does not translate.
    private static string? SceneRefreshedBy(JsonObject row)
        => WhisparrPayloadReader.Text(row, "message") is { } message
            && message.StartsWith(RefreshingScene, StringComparison.Ordinal)
                ? message[RefreshingScene.Length..]
                : null;

    private const string RefreshingScene = "Updating info for ";

    // Whisparr's own names of the statuses.
    private const string Queued = "queued";

    private const string Started = "started";

    private static IEnumerable<int> PendingIds(JsonObject row, string command, string ids)
        => WhisparrPayloadReader.Text(row, "name") == command
            && WhisparrPayloadReader.Text(row, "status") is Queued or Started
            && row["body"] is JsonObject body
            && body[ids] is JsonArray named
                ? named.OfType<JsonValue>().Select(value => value.TryGetValue<int>(out var id) ? id : 0)
                : [];
}

/// <summary>
/// <c>Own</c> is the refresh of each scene that has a command for it. <c>CatalogueReads</c> has the commands
/// that read a studio or performer now, by their id. Such a command also refreshes the scenes that it adds,
/// one after the other, and names none of them but the one it is at. The value is the title of that one, and
/// null where the command is at something else.
/// </summary>
internal sealed record SceneRefreshes(
    IReadOnlyDictionary<int, SceneRefresh> Own, IReadOnlyDictionary<int, string?> CatalogueReads);

internal enum SceneRefresh
{
    None,
    Queued,
    Running,
}
