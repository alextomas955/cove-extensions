using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    internal const string CommandPath = "api/v5/command";

    /// <summary>Whether Whisparr still has to end the command. No value where it did not say.</summary>
    public async Task<WhisparrAnswer<bool?>> IsCommandPendingAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        var answered = await GeneratedReadAsync(
            (WhisparrApi.CommandApi api) => api.GetCommandByIdAsync(commandId, ct), ct).ConfigureAwait(false);
        return answered.Read<bool?>(body => WhisparrPayloadReader.ObjectIn(body) is { } command
            ? WhisparrPayloadReader.Text(command, Status) is Queued or Started
            : null);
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
    /// with none is left out. A refresh of every scene at once does not count. The same for the imports of
    /// their files.
    /// </summary>
    public Task<WhisparrAnswer<SceneRefreshes>> ReadSceneRefreshesAsync(
        IReadOnlyCollection<int> sceneIds, CancellationToken ct)
        => RowsAsync(
            CommandPath,
            async rows =>
            {
                var refreshes = new Dictionary<int, PendingCommand>();
                var catalogueReads = new Dictionary<int, string?>();
                var imports = new Dictionary<int, PendingCommand>();
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (AddsScenes(row) && WhisparrPayloadReader.PositiveId(row) is { } commandId)
                    {
                        catalogueReads[commandId] = SceneRefreshedBy(row);
                    }

                    Note(row, PendingIds(row, "RefreshMovie", "movieIds"), refreshes);
                    Note(row, ScenesImportedBy(row), imports);
                }

                return new SceneRefreshes(refreshes, catalogueReads, imports);

                void Note(JsonObject row, IEnumerable<int> scenes, Dictionary<int, PendingCommand> pending)
                {
                    foreach (var sceneId in scenes.Where(sceneIds.Contains))
                    {
                        var isRunning = WhisparrPayloadReader.Text(row, Status) == Started
                            || pending.GetValueOrDefault(sceneId) is PendingCommand.Running;
                        pending[sceneId] = isRunning ? PendingCommand.Running : PendingCommand.Queued;
                    }
                }
            },
            RequestLost(CommandList),
            ct);

    /// <summary>The imports that Whisparr still has to end. Accepted without a value where it has none.</summary>
    private Task<WhisparrAnswer<PendingImports>> ReadPendingImportsAsync(CancellationToken ct)
        => RowsAsync(
            CommandPath,
            async rows =>
            {
                PendingImports? pending = null;
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (WhisparrPayloadReader.Text(row, "name") == WhisparrBodyProjector.ImportCommand
                        && WhisparrPayloadReader.Text(row, Status) is Queued or Started
                        && WhisparrPayloadReader.PositiveId(row) is { } commandId)
                    {
                        pending = new PendingImports(
                            Math.Min(pending?.First ?? commandId, commandId),
                            Math.Max(pending?.Last ?? commandId, commandId));
                    }
                }

                return pending!;
            },
            RequestLost(CommandList),
            ct);

    private Task<WhisparrAnswer<bool?>> IsReadingEveryFolderAsync(CancellationToken ct)
        => RowsAsync(
            CommandPath,
            async rows => (bool?)await rows.AnyAsync(
                    row => WhisparrPayloadReader.Text(row, Status) == Started
                        && WhisparrPayloadReader.Text(row, "name") == WhisparrBodyProjector.RescanSceneCommand
                        && row["body"] is JsonObject body
                        && body[WhisparrBodyProjector.RescanSceneIdProperty] is null,
                    ct)
                .ConfigureAwait(false),
            RequestLost(CommandList),
            ct);

    private static bool AddsScenes(JsonObject row)
        => WhisparrPayloadReader.Text(row, Status) == Started
            && WhisparrPayloadReader.Text(row, "name")
                is WhisparrBodyProjector.RefreshStudiosCommand
                    or WhisparrBodyProjector.RefreshPerformersCommand
                    or "LegacyMigrationImport";

    // A rescan imports the files it finds in the folder of the scene.
    private static IEnumerable<int> ScenesImportedBy(JsonObject row)
    {
        if (WhisparrPayloadReader.Text(row, Status) is not (Queued or Started)
            || row["body"] is not JsonObject body)
        {
            return [];
        }

        return WhisparrPayloadReader.Text(row, "name") switch
        {
            WhisparrBodyProjector.ImportCommand when body["files"] is JsonArray files =>
                files.OfType<JsonObject>().Select(file => WhisparrPayloadReader.PositiveId(file, "movieId") ?? 0),
            WhisparrBodyProjector.RescanSceneCommand =>
                [WhisparrPayloadReader.PositiveId(body, WhisparrBodyProjector.RescanSceneIdProperty) ?? 0],
            _ => [],
        };
    }

    // Whisparr's own words, which it does not translate.
    private static string? SceneRefreshedBy(JsonObject row)
        => WhisparrPayloadReader.Text(row, "message") is { } message
            && message.StartsWith(RefreshingScene, StringComparison.Ordinal)
                ? message[RefreshingScene.Length..]
                : null;

    private const string RefreshingScene = "Updating info for ";

    private const string Status = "status";

    // Whisparr's own names of the statuses.
    private const string Queued = "queued";

    private const string Started = "started";

    private static IEnumerable<int> PendingIds(JsonObject row, string command, string ids)
        => WhisparrPayloadReader.Text(row, "name") == command
            && WhisparrPayloadReader.Text(row, Status) is Queued or Started
            && row["body"] is JsonObject body
            && body[ids] is JsonArray named
                ? named.OfType<JsonValue>().Select(value => value.TryGetValue<int>(out var id) ? id : 0)
                : [];
}

/// <summary>
/// <c>Own</c> is the refresh of each scene that has a command for it. <c>CatalogueReads</c> has the commands
/// that read a studio or performer now, by their id. Such a command also refreshes the scenes that it adds,
/// one after the other, and names none of them but the one it is at. The value is the title of that one, and
/// null where the command is at something else. <c>Imports</c> is as <c>Own</c>, for the commands
/// that import a file for the scene.
/// </summary>
internal sealed record SceneRefreshes(
    IReadOnlyDictionary<int, PendingCommand> Own,
    IReadOnlyDictionary<int, string?> CatalogueReads,
    IReadOnlyDictionary<int, PendingCommand> Imports);

/// <summary>The ids of the first and the last one. Whisparr gives a later command a higher id.</summary>
internal sealed record PendingImports(int First, int Last);

internal enum PendingCommand
{
    None,
    Queued,
    Running,
}
