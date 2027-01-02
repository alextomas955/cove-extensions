using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Syncing;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Unread</c> is null where Whisparr's answers settled the scene, a refusal included. Otherwise it names
/// what a later try may get past: the library path where the missing answer was about that path, which every
/// scene in it shares, and else the scene's ID. <c>Taken</c> is whether Whisparr has the file now or accepted
/// it. <c>Imports</c> is whether it only accepted it, and the import can still fail.
/// </summary>
internal readonly record struct HandedOver(string? Unread, bool Taken, bool Imports = false);

/// <summary>
/// Gives the files of one scene to its entry in Whisparr. A scene Whisparr does not have is added only where
/// <see cref="LinkPass.Adding"/> is set, so for every other run a scope that left it out stays in force. The
/// file goes to the entry by Whisparr's own number for it, never by what Whisparr reads out of a file name.
/// </summary>
internal sealed class SceneHandOver(
    ScenePlaces places, SceneGiving giving, ScenesMovedTogether together, ILogger<SceneHandOver> log)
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

        var isMissing = held.State is WhisparrEntityState.NotAdded;
        if (isMissing && pass.Adding is null)
        {
            pass.Tally.Add(new LinkRun { ScenesWithoutAnEntry = 1 });
            return default;
        }

        var entry = isMissing ? null : GivenTo.Held(held);
        if (!isMissing && entry is not { Folder: not null })
        {
            pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
            return default;
        }

        var place = await places.FindAsync(pass, remoteId, ct).ConfigureAwait(false);
        if (place.Files.Count == 0)
        {
            pass.Tally.Add(place.Why);
            return new HandedOver(UnreadOf(place, entry, remoteId), Taken: false);
        }

        (entry, var unread) = entry is null
            ? await AddAsync(pass, remoteId, place, ct).ConfigureAwait(false)
            : (entry, null);
        if (entry is null)
        {
            return new HandedOver(unread, Taken: false);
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

    // Another job takes the file from the scene that its video had before, and adds nothing. So the run that adds
    // scenes comes back to this one.
    private static string? UnreadOf(ScenePlace place, GivenTo? entry, string remoteId)
        => entry is null && place.Why.FilesOfOldScenes > 0 ? remoteId : place.Unread;

    // Called with a place for the file. Without one, Whisparr would give the scene a folder of its own. The
    // entry is null where the scene gets no file, and Unread is then set where a later try can add it.
    private async Task<(GivenTo? Entry, string? Unread)> AddAsync(
        LinkPass pass, string remoteId, ScenePlace place, CancellationToken ct)
    {
        var file = place.Files[0];
        var answered = await new SceneRegistrar(pass.Whisparr).AddOwnedAsync(
                remoteId, pass.Adding! with { RootFolderPath = file.RootFolderPath }, file.Folder, ct)
            .ConfigureAwait(false);
        if (answered is { Registration: SceneRegistration.Registered, Entry: { } added })
        {
            pass.Tally.Add(new LinkRun { ScenesAdded = 1 });
            return (GivenTo.Added(added), null);
        }

        if (answered.Registration is SceneRegistration.Excluded)
        {
            pass.Tally.Add(new LinkRun { ScenesLeftExcluded = 1 });
            return (null, null);
        }

        if (answered is { Registration: SceneRegistration.Refused, Decided.NotAnswered: false })
        {
            pass.Tally.Add(new LinkRun { ScenesRefused = 1 });
            LogRefused(pass.Tally.Total.ScenesRefused, remoteId, file.VideoId, answered.Decided);
            return (null, null);
        }

        // Also a scene that Whisparr has now but did not name. The next try finds it there.
        pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
        return (null, remoteId);
    }

    private void LogRefused(int refused, string remoteId, int videoId, WhisparrAnswer why)
    {
        if (refused <= SyncLibraryWalk.MaxScenesNamed)
        {
            WhisparrSyncLog.NewSceneRefused(log, remoteId, videoId, RefusalText.Of(why));
        }
        else if (refused == SyncLibraryWalk.MaxScenesNamed + 1)
        {
            WhisparrSyncLog.FurtherScenesOnlyCounted(log, SyncLibraryWalk.MaxScenesNamed);
        }
    }
}
