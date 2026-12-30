using System.Globalization;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    /// <summary>
    /// Moves the scene <paramref name="entityId"/> names to <paramref name="entityFolderPath"/>, or
    /// to its own folder name under <paramref name="rootFolderPath"/> where that is null. Its files
    /// stay where they are.
    /// </summary>
    /// <remarks>
    /// Never add a transfer parameter to the request: with one, Whisparr moves the files.
    /// <para>
    /// Build the new folder and its links before the call. Whisparr rewrites its file record to the
    /// new folder without reading it, and this call then makes it read the folder.
    /// </para>
    /// </remarks>
    // The re-read is not optional for an entry that holds a file: the update rewrites its record to
    // the old file name under the new folder, where nothing is, and only the re-read corrects it.
    //
    // Hand-composed, because the generated resource would drop every member it does not declare.
    public async Task<WhisparrAnswer<RegisteredScene>> MoveSceneFolderAsync(
        int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolderPath);

        var held = await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.GetMovieByIdAsync(
                    entityId.ToString(CultureInfo.InvariantCulture), ct),
                ct)
            .ConfigureAwait(false);
        if (held.Outcome is not WhisparrOutcome.Accepted)
        {
            return held.Read(RegisteredScene.In);
        }

        if (WhisparrPayloadReader.ObjectIn(held.Value) is not { } scene
            || MovedSceneFolder.SceneAt(scene, rootFolderPath, entityFolderPath) is not { } body)
        {
            // Handed back as it is, this answer would report a move that did not happen.
            return new WhisparrAnswer<RegisteredScene>(WhisparrOutcome.Refused, held.StatusCode, null);
        }

        var path = string.Create(CultureInfo.InvariantCulture, $"{ScenePath}/{entityId}");
        var answered = await ActAsync(HttpMethod.Put, path, body, Entities, ct).ConfigureAwait(false);
        var moved = answered.Read(RegisteredScene.In);
        if (!moved.Taken)
        {
            return moved with { Refusal = RefusalText.In(answered.Value) };
        }

        // An entry with no file has no record to correct. A re-read would import the link already
        // in the new folder, and the import that follows every move would then add it again,
        // leaving two records for one file.
        if (WhisparrPayloadReader.Flag(scene, "hasFile") is false)
        {
            return moved;
        }

        var read = await GeneratedCommandAsync(WhisparrBodyProjector.RescanScene(entityId), ct)
            .ConfigureAwait(false);

        return read.Taken ? moved : new WhisparrAnswer<RegisteredScene>(read.Outcome, read.StatusCode, null);
    }
}
