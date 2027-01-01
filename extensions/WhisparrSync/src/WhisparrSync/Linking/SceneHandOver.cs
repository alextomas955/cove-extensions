using WhisparrSync.Contracts;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Unread</c> is null where Whisparr's answers settled the scene, a refusal included. Otherwise it names
/// what a later try may get past: the library path where the missing answer was about that path, which every
/// scene in it shares, and else the scene's ID. <c>Taken</c> is whether Whisparr has the file now or accepted
/// it. <c>Imports</c> is whether it only accepted it, and the import can still fail.
/// </summary>
internal readonly record struct HandedOver(string? Unread, bool Taken, bool Imports = false);

/// <summary>
/// Gives the files of one scene to its entry in Whisparr. A scene Whisparr does not have is never added, so
/// a scope that left it out stays in force. The file goes to the entry by Whisparr's own number for it, never
/// by what Whisparr reads out of a file name.
/// </summary>
internal sealed class SceneHandOver(ScenePlaces places, SceneGiving giving, ScenesMovedTogether together)
{
    /// <param name="pass">The run.</param>
    /// <param name="scenes">Reads the scenes, by their IDs in the metadata source. Can be asked twice.</param>
    /// <param name="ct">Stops the run.</param>
    /// <returns>Whether there was a scene.</returns>
    internal async Task<bool> HandOverEachAsync(
        LinkPass pass, Func<IAsyncEnumerable<string>> scenes, CancellationToken ct)
    {
        var anyScene = false;
        var areMoved = false;
        await foreach (var remoteId in scenes().WithCancellation(ct).ConfigureAwait(false))
        {
            anyScene = true;
            pass.Whisparr.Unanswered.ThrowIfStopped();
            areMoved = areMoved || await together.RunWhereManyAsync(pass, scenes, ct).ConfigureAwait(false);
            await HandOverAsync(pass, remoteId, ct).ConfigureAwait(false);
        }

        return anyScene;
    }

    internal async Task<HandedOver> HandOverAsync(LinkPass pass, string remoteId, CancellationToken ct)
    {
        var target = pass.Whisparr;
        if (target.Counted(await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false))
            .Value is not { } held)
        {
            pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
            return new HandedOver(remoteId, Taken: false);
        }

        if (held.State is WhisparrEntityState.NotAdded)
        {
            pass.Tally.Add(new LinkRun { ScenesWithoutAnEntry = 1 });
            return default;
        }

        if (GivenTo.Held(held) is not { Folder: not null } entry)
        {
            pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
            return default;
        }

        var place = await places.FindAsync(pass, remoteId, ct).ConfigureAwait(false);
        if (place.Files.Count == 0)
        {
            pass.Tally.Add(place.Why);
            return new HandedOver(place.Unread, Taken: false);
        }

        var given = await giving.GiveAsync(pass, remoteId, entry, place.Files, ct).ConfigureAwait(false);
        pass.Tally.Add(given.CountedFrom(entry.Folder));
        if (given.End is GivenEnd.NotMoved)
        {
            pass.Tally.Add(given.Answer!.NotAnswered
                ? new LinkRun { ScenesNotConfirmed = 1 }
                : new LinkRun { ScenesRefused = 1 });
        }

        // A file that was not compared can be the one that Whisparr has.
        return new HandedOver(
            given.End is GivenEnd.NotCompared || given.Answer is { NotAnswered: true } ? remoteId : null,
            given.IsTaken,
            Imports: given.End is GivenEnd.Attached);
    }
}
