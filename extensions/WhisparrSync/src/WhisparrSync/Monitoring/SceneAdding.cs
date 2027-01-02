using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Refusals;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

/// <summary>
/// Adds the scenes of studios or performers that Whisparr lacks, unmonitored. It keeps what the line
/// of the run says, so each run has its own.
/// </summary>
internal sealed class SceneAdding(
    LibrarySceneIdentityPort library, HeldEntityReader entities, AddDefaultsResolver adds)
{
    // The entities of the run, less those it passed over.
    private readonly List<int> _entities = [];

    // Those whose scenes were offered. A later one that shares a scene with them leaves it out.
    private readonly List<int> _offered = [];

    private readonly List<Refusal> _notAddedBecause = [];

    private int _withoutAnId;

    internal RegistrationTally Scenes { get; } = new();

    // Null where the metadata source of Whisparr was not read. Nothing is added then.
    internal SceneSyncProgress? Progress { get; private set; }

    internal async Task CountAsync(
        WhisparrEntityKind kind,
        int[] coveIds,
        WhisparrTarget target,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return;
        }

        _entities.AddRange(coveIds);
        Progress = new SceneSyncProgress(
            progress, await library.CountScenesAsync(source, kind, coveIds, besides: [], ct).ConfigureAwait(false))
        {
            OfSeveral = coveIds.Length > 1,
        };
        Progress.Report();
    }

    /// <summary>
    /// Why the entity was passed over, or none. None is also answered where Whisparr has the entity and
    /// no add could be composed for it, because its files can still be linked.
    /// </summary>
    // Each identifier is offered, counted and dropped, so nothing grows with the entity. The
    // catalogue refresh follows the loop, because an added scene becomes visible only once one has
    // run. It is sent even where every scene was held.
    internal async Task<Refusal> AddAsync(MonitoredEntity entity, WhisparrTarget target, CancellationToken ct)
    {
        Progress?.Report();
        var read = await entities.ReadAsync(entity.Kind, entity.CoveId, target, ct).ConfigureAwait(false);
        if ((read.Value, target.Source) is not ({ } held, { } source))
        {
            await PassOverAsync(entity, target, ct).ConfigureAwait(false);
            return read.Refusal;
        }

        // Composed once for the entity, because composing counts files in the library.
        var defaults = await adds.ForEntityInRunAsync(target, entity, ct).ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            if (!_notAddedBecause.Contains(defaults.Refusal))
            {
                _notAddedBecause.Add(defaults.Refusal);
            }

            return RefusalKind.None;
        }

        int[] earlier = [.. _offered];
        _offered.Add(entity.CoveId);
        var registrar = new SceneRegistrar(target);
        var offered = false;
        await foreach (var scene in library.SceneIdentitiesByFolder(source, [], entity, ct, earlier)
            .ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            target.Unanswered.ThrowIfStopped();
            offered = true;
            Scenes.Record((await registrar
                .AddOwnedAsync(scene.RemoteId, composeWith, folder: null, ct).ConfigureAwait(false)).Registration);
            Progress?.Added(fileFollows: scene.Folder is not null);
        }

        if (offered)
        {
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(entity.Kind, held.EntityId, ct).ConfigureAwait(false));
        }

        return RefusalKind.None;
    }

    /// <summary>Counts the videos that could not be added, because they have no ID from the source.</summary>
    internal async Task CountWithoutAnIdAsync(WhisparrEntityKind kind, WhisparrTarget target, CancellationToken ct)
    {
        if (target.Source is { } source && _entities.Count > 0)
        {
            _withoutAnId = (await library.CountWithoutSourceIdAsync(source, kind, [.. _entities], ct)
                .ConfigureAwait(false)).Count;
        }
    }

    internal SyncSummary SummaryOf(RunEnding ending, BulkLinking linking, MetadataSource? source)
    {
        var skipped = new SkippedReasons();
        skipped.Note(RefusalKind.NoIdentityInThisNamespace, _withoutAnId);
        skipped.Note(RefusalKind.SceneIsExcluded, Scenes[SceneRegistration.Excluded]);
        return new SyncSummary(
            ending is RunEnding.Reached ? linking.Ending : ending,
            Scenes[SceneRegistration.Registered],
            linking.Summary ?? new LinkRun())
        {
            Skipped = (_withoutAnId + Scenes[SceneRegistration.Excluded], skipped.Words(source)),
            Refused = Scenes[SceneRegistration.Refused],
            NotConfirmed = Scenes[SceneRegistration.Unanswered],
            NotAddedBecause = _notAddedBecause,
            NotLinkedBecause = linking.NotLinkedBecause,
        };
    }

    // A scene that another entity of the run has too stays in the count.
    private async Task PassOverAsync(MonitoredEntity entity, WhisparrTarget target, CancellationToken ct)
    {
        _entities.Remove(entity.CoveId);
        if (target.Source is { } source)
        {
            Progress?.Without(await library
                .CountScenesAsync(source, entity.Kind, [entity.CoveId], [.. _entities], ct).ConfigureAwait(false));
        }
    }
}
