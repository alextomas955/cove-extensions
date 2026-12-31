using WhisparrSync.Adding;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Syncing;

/// <summary>Adds one scene of the library to Whisparr, or finds it there, and gives it its file.</summary>
internal sealed class SyncedSceneRegistration(ScenePlaces places, SceneGiving giving)
{
    // A scene is added only with a place for its file. Whisparr would give it a folder of its own, and
    // download it there where it is monitored.
    internal async Task<SyncRegistration> RegisterAsync(
        AddDefaults runWide, LinkPass pass, LibrarySceneInFolder scene, bool links, CancellationToken ct)
    {
        if (!links || scene.Folder is null)
        {
            return await OwnedSceneOffer.OfferAsync(
                pass.Whisparr, runWide, scene.RemoteId, EntityPlacement.Nowhere, ct).ConfigureAwait(false);
        }

        var place = await places.FindAsync(pass, scene.RemoteId, ct).ConfigureAwait(false);
        if (place.Files.Count == 0)
        {
            pass.Tally.Add(place.Why);
            return await OwnedSceneOffer.OfferAsync(
                pass.Whisparr, runWide, scene.RemoteId, placement: null, ct).ConfigureAwait(false);
        }

        var answered = await OwnedSceneOffer.OfferAsync(
            pass.Whisparr, runWide, scene.RemoteId, place.Placement, ct).ConfigureAwait(false);
        return answered.Registration is SceneRegistration.Registered or SceneRegistration.AlreadyHeld
            ? await GiveAsync(pass, scene.RemoteId, answered, place.Files, ct).ConfigureAwait(false)
            : answered;
    }

    // A move that did not happen is a failure of the scene: Whisparr has it where none of its files are, until
    // a later sync moves it.
    private async Task<SyncRegistration> GiveAsync(
        LinkPass pass,
        string remoteId,
        SyncRegistration answered,
        IReadOnlyList<PlacedFile> files,
        CancellationToken ct)
    {
        if (answered is { Entry: null, Held: null })
        {
            var target = pass.Whisparr;
            var read = target.Counted(
                await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false));
            if (read.Value is not { } held)
            {
                return SyncRegistration.UnansweredBy(read);
            }

            answered = answered with { Held = held };
        }

        var entry = answered.Entry is { } added ? GivenTo.Added(added) : GivenTo.Held(answered.Held!);
        if (entry is null)
        {
            return answered;
        }

        var given = await giving.GiveAsync(pass, remoteId, entry, files, ct).ConfigureAwait(false);
        pass.Tally.Add(given.Counted);
        if (given.End is GivenEnd.NotMoved)
        {
            return answered with
            {
                Registration = given.Answer!.NotAnswered ? SceneRegistration.Unanswered : SceneRegistration.Refused,
                Entry = null,
                Decided = given.Answer,
            };
        }

        return answered with
        {
            Registration = (given.Moved is not null || pass.Reads.MovedTogether.Contains(entry.EntityId))
                && answered.Registration is SceneRegistration.AlreadyHeld
                ? SceneRegistration.Moved
                : answered.Registration,
            Entry = given.Moved ?? answered.Entry,
            Held = answered.Held is { } row ? row with { HasFile = given.End is GivenEnd.Recorded } : null,
            AttachedFile = given.End is GivenEnd.Attached ? given.FileName : null,
        };
    }
}
