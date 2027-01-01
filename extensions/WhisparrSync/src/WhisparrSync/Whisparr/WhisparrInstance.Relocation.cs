using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Paths;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    private const int ReadsOfARescan = 300;

    private const int ReadsOfTheImports = 30;

    private static readonly TimeSpan BetweenReadsOfARescan = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan BetweenReadsOfALongCommand = TimeSpan.FromSeconds(1);

    // One that did not end in time is behind other work of Whisparr, and so are those after it. An import waits
    // for work that a rescan does not wait for.
    private bool _rescansEndInTime = true;

    private bool _importsEndInTime = true;

    /// <summary>
    /// Moves the scene <paramref name="entityId"/> names to <paramref name="entityFolderPath"/>, or
    /// to its own folder name under <paramref name="rootFolderPath"/> where that is null. Its files
    /// stay where they are.
    /// </summary>
    /// <remarks>
    /// Never add a transfer parameter to the request: with one, Whisparr moves the files.
    /// </remarks>
    // The re-read is not optional for an entry that holds a file: the update rewrites its record to
    // the old file name under the new folder, where nothing is, and only the re-read corrects it.
    //
    // Hand-composed, because the generated resource would drop every member it does not declare.
    public async Task<WhisparrAnswer<RegisteredScene>> MoveSceneFolderAsync(
        int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct)
    {
        var (moved, hasFile) = await PutSceneFolderAsync(entityId, rootFolderPath, entityFolderPath, ct)
            .ConfigureAwait(false);

        // An entry with no file has no record to correct. A re-read would import a file already in the
        // new folder, and the import that follows every move would then add it again, leaving two records
        // for one file.
        if (!moved.Taken || !hasFile)
        {
            return moved;
        }

        var read = await RescanSceneAsync(entityId, ct).ConfigureAwait(false);
        return read.Value is null
            ? new WhisparrAnswer<RegisteredScene>(read.Outcome, read.StatusCode, null)
            : moved;
    }

    /// <summary>
    /// Has the scene <paramref name="entityId"/> names record no file any more. The files stay where they are.
    /// </summary>
    /// <remarks>
    /// Whisparr's delete of a record also deletes the file at the path that the record names. That path follows
    /// the folder of the scene, so the scene first gets <paramref name="emptyFolderPath"/>, a folder that is not
    /// there. A record that names a file elsewhere is never deleted.
    /// </remarks>
    // A rescan would drop the record too. But Whisparr then remembers the file for weeks, and gives it back to
    // the scene, folder and all, when a read of its folder finds that no other scene records it.
    public async Task<WhisparrAnswer> LeaveFilesAsync(
        int entityId, string rootFolderPath, string emptyFolderPath, CancellationToken ct)
    {
        var (moved, _) = await PutSceneFolderAsync(entityId, rootFolderPath, emptyFolderPath, ct)
            .ConfigureAwait(false);
        if (!moved.Taken)
        {
            return moved;
        }

        var recorded = await ReadFileRecordsAsync(entityId, FileRecordsIn, ct).ConfigureAwait(false);
        if (recorded.Value is not { } files)
        {
            return recorded;
        }

        foreach (var (fileId, path) in files)
        {
            if (path is null || !PathText.IsAtOrBelow(path, emptyFolderPath))
            {
                return new WhisparrAnswer(WhisparrOutcome.Refused, recorded.StatusCode);
            }

            var deleted = await GeneratedSendAsync(
                (WhisparrApi.MovieFileApi api) => api.DeleteMoviefileByIdAsync(fileId, ct), ct).ConfigureAwait(false);
            if (!deleted.Taken)
            {
                return deleted;
            }
        }

        return moved;
    }

    private static IReadOnlyList<(int Id, string? Path)>? FileRecordsIn(string body)
        => WhisparrPayloadReader.ArrayIn(body) is { } rows
            ? [.. rows.OfType<JsonObject>()
                .Select(row => (WhisparrPayloadReader.PositiveId(row) ?? 0, WhisparrPayloadReader.Text(row, "path")))]
            : null;

    /// <summary>
    /// The move alone. Where the scene has a file, Whisparr goes on naming its old file name in the new folder
    /// until it reads the folder.
    /// </summary>
    internal async Task<(WhisparrAnswer<RegisteredScene> Moved, bool HasFile)> PutSceneFolderAsync(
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
            return (held.Read(RegisteredScene.In), false);
        }

        if (WhisparrPayloadReader.ObjectIn(held.Value) is not { } scene
            || MovedSceneFolder.SceneAt(scene, rootFolderPath, entityFolderPath) is not { } body)
        {
            // Handed back as it is, this answer would report a move that did not happen.
            return (new WhisparrAnswer<RegisteredScene>(WhisparrOutcome.Refused, held.StatusCode, null), false);
        }

        var path = string.Create(CultureInfo.InvariantCulture, $"{ScenePath}/{entityId}");
        var answered = await ActAsync(HttpMethod.Put, path, body, Entities, ct).ConfigureAwait(false);
        var moved = answered.Read(RegisteredScene.In);
        return (
            moved.Taken ? moved : moved with { Refusal = RefusalText.In(answered.Value) },
            WhisparrPayloadReader.Flag(scene, "hasFile") is not false);
    }

    // Whisparr runs a rescan and an import at the same time. Each of them would then record the file, and
    // the scene would have two records of it. The wait is long, because a folder can hold the files of a
    // whole studio, and Whisparr reads each new one of them.
    private async Task RescanEndsAsync(int commandId, CancellationToken ct)
    {
        for (var read = 0; _rescansEndInTime && read < ReadsOfARescan; read++)
        {
            if ((await IsCommandPendingAsync(commandId, ct).ConfigureAwait(false)).Value is not true)
            {
                return;
            }

            await Task.Delay(BetweenReadsOfARescan, Clock, ct).ConfigureAwait(false);
        }

        _rescansEndInTime = false;
    }

    /// <summary>
    /// Waits for the imports that Whisparr still has to end now, and not for those it gets meanwhile. The value is
    /// false where they were not seen to end.
    /// </summary>
    /// <param name="mostReads">Null waits without a limit.</param>
    /// <param name="ct">Stops the wait.</param>
    // By the list. Whisparr goes on answering that a command is queued after the user cancelled it.
    internal async Task<WhisparrAnswer<bool?>> ImportsEndAsync(int? mostReads, CancellationToken ct)
    {
        const int mostFailedReads = 3;
        int? last = null;
        var failed = 0;
        var read = 0;
        while (true)
        {
            var pending = await ReadPendingImportsAsync(ct).ConfigureAwait(false);
            last ??= pending.Value?.Last;
            failed = pending.Outcome is WhisparrOutcome.Accepted ? 0 : failed + 1;
            var haveEnded = failed == 0 && (pending.Value is not { } left || left.First > last);
            if (haveEnded || failed == mostFailedReads || ++read == mostReads)
            {
                return new WhisparrAnswer<bool?>(pending.Outcome, pending.StatusCode, haveEnded);
            }

            await Task.Delay(BetweenReadsOfALongCommand, Clock, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Has Whisparr read the folder of one scene again, and waits a while for it to end. Whisparr then
    /// drops its record of each file that is not there. The value is the id of the command.
    /// </summary>
    // An import for another scene counts too, because the two can share the folder.
    public async Task<WhisparrAnswer<int?>> RescanSceneAsync(int entityId, CancellationToken ct)
    {
        // After one that took too long, a look at the list tells when Whisparr is past it.
        _importsEndInTime = (await ImportsEndAsync(_importsEndInTime ? ReadsOfTheImports : 1, ct)
            .ConfigureAwait(false)).Value is true;

        var accepted = (await GeneratedCommandAsync(WhisparrBodyProjector.RescanScene(entityId), ct)
            .ConfigureAwait(false)).Read(CommandIdIn);
        if (accepted.Value is { } commandId)
        {
            await RescanEndsAsync(commandId, ct).ConfigureAwait(false);
        }

        return accepted;
    }

    /// <summary>
    /// Has Whisparr read the folders of all its scenes and movies again, and waits for that to end. The value is
    /// false where it was not seen to end, because Whisparr can still be reading them.
    /// </summary>
    internal async Task<WhisparrAnswer<bool?>> RescanEveryFolderAsync(CancellationToken ct)
    {
        // Whisparr starts no second read beside one that runs, and answers that one. It can be older than the
        // moves, and past their folders.
        if ((await IsReadingEveryFolderAsync(ct).ConfigureAwait(false)).Value is not false
            && await ReadAsync().ConfigureAwait(false) is { Value: false } older)
        {
            return older;
        }

        return await ReadAsync().ConfigureAwait(false);

        async Task<WhisparrAnswer<bool?>> ReadAsync()
        {
            var accepted = (await GeneratedCommandAsync(WhisparrBodyProjector.RescanEverything(), ct)
                .ConfigureAwait(false)).Read(CommandIdIn);
            bool? hasEnded = accepted.Value is { } commandId
                ? await EndsAsync(commandId, ct).ConfigureAwait(false)
                : null;
            return new WhisparrAnswer<bool?>(accepted.Outcome, accepted.StatusCode, hasEnded);
        }
    }

    // Without a limit, because every scene after it depends on the result. False where Whisparr stopped
    // answering.
    private async Task<bool> EndsAsync(int commandId, CancellationToken ct)
    {
        const int mostFailedReads = 3;
        for (var failed = 0; failed < mostFailedReads;)
        {
            var pending = (await IsCommandPendingAsync(commandId, ct).ConfigureAwait(false)).Value;
            if (pending is false)
            {
                return true;
            }

            failed = pending is null ? failed + 1 : 0;
            await Task.Delay(BetweenReadsOfALongCommand, Clock, ct).ConfigureAwait(false);
        }

        return false;
    }
}
