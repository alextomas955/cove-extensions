using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// Moving where the instance records an entity, leaving the entity files where they are.
internal sealed partial class WhisparrInstance
{
    /// <summary>
    /// Moves the scene <paramref name="entityId"/> names to <paramref name="entityFolderPath"/>
    /// under <paramref name="rootFolderPath"/>, leaving its files where they are.
    /// </summary>
    /// <remarks>
    /// A null <paramref name="entityFolderPath"/> keeps the entity's own folder name and moves it
    /// under the new root, which is where an entity registered before this product built folders
    /// for entities sits.
    /// <para>
    /// No file is moved or copied: only where the instance records the entity changes. The request
    /// carries no transfer parameter at all, so adding that parameter is the edit that could move
    /// terabytes.
    /// </para>
    /// <para>
    /// The instance rewrites its own file record to the new folder without reading it, so it reports
    /// a file at a path that is absent until the folder is read again. This member issues that
    /// re-read as part of the same call, which is why the caller has to have built the new folder and
    /// its links before it calls.
    /// </para>
    /// </remarks>
    // One read, one update, then the re-read of the new folder. The update's body is the resource
    // the read answered and names no transfer parameter, which is what leaves the files where they
    // are. For an entry that holds a file the re-read is not optional: the update rewrites the
    // scene's file record to the old file name under the new folder, which is a path nothing holds,
    // and only the re-read replaces it with what is there.
    //
    // Composed here rather than by the generated client, for the reason the scope change is: the
    // replacement is the answer itself with two members changed, and the generated resource's fixed
    // member set would drop everything it does not declare.
    public async Task<WhisparrResponse> MoveEntityFolderAsync(
        int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolderPath);

        var held = await GeneratedReadAsync(
                api => api.Api<WhisparrApi.IMovieApi>().GetMovieByIdAsync(
                    entityId.ToString(CultureInfo.InvariantCulture), ct))
            .ConfigureAwait(false);
        if (held.Outcome() is not MonitorRefusalKind.None)
        {
            return held;
        }

        // The status is read before the body because a refusal carries one too, and the
        // instance's is a JSON object. Composed from it, the update would write a member set
        // named by whatever the instance refused with.
        if (WhisparrPayloadReader.ObjectIn(held.Body) is not { } scene
            || WhisparrBodyProjector.MovedSceneFolder(scene, rootFolderPath, entityFolderPath)
                is not { } body)
        {
            // A success carrying nothing the move could be composed from arrives here. Handed back
            // unchanged it would report a move that happened while the scene is still registered
            // where none of its files sit.
            return held with { Refusal = MonitorRefusalKind.InstanceRefused };
        }

        var path = string.Create(CultureInfo.InvariantCulture, $"{ScenePath}/{entityId}");
        var moved = await ActAsync(HttpMethod.Put, path, body, ct).ConfigureAwait(false);
        if (moved.Outcome() is not MonitorRefusalKind.None)
        {
            return moved;
        }

        // An entry with no file has no record for the update to rewrite. A re-read would import the
        // second name already in the new folder, and the attach that follows every move would
        // import it again, leaving two file records for one file.
        if (WhisparrPayloadReader.Flag(scene, "hasFile") is false)
        {
            return moved;
        }

        var read = await GeneratedCommandAsync(WhisparrBodyProjector.RescanScene(entityId), ct)
            .ConfigureAwait(false);

        return read.Outcome() is not MonitorRefusalKind.None ? read : moved;
    }
}
