using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>
/// One scene, by its ID in the metadata source, on the Whisparr it is asked about.
/// </summary>
internal sealed record SceneVerbTarget(WhisparrTarget Target, string RemoteId)
{
    // A movie can be unmonitored and excluded as a scene is, by its foreign ID. Every other member is for a
    // scene alone.
    internal WhisparrItemType ItemType { get; init; }

    // Null where the read established nothing, which is not Whisparr reporting that it holds no
    // entry.
    internal async Task<SceneOnInstance?> ReadRowAsync(CancellationToken ct)
        => Target.Counted(
            await Target.Instance.ReadSceneByRemoteIdAsync(RemoteId, ct)
                .ConfigureAwait(false)).Value;

    internal async Task<WhisparrAnswer<SceneExclusionLookup>> FindExclusionAsync(CancellationToken ct)
        => Target.CountedWhereRead(
            await Target.Instance.FindSceneExclusionAsync(RemoteId, ct).ConfigureAwait(false));

    // An add, a monitor and a search are refused on an excluded scene, because Whisparr would take
    // each of them. A selection passes the list it read once for the whole run. A list that did not
    // arrive whole refuses too, since it cannot say the scene is not excluded.
    internal async Task<RefusalKind> ExclusionRefusalAsync(
        WhisparrAnswer<IReadOnlySet<string>>? selection, CancellationToken ct)
    {
        var excluded = selection is null
            ? IsNamed((await FindExclusionAsync(ct).ConfigureAwait(false)).Value)
            : selection.Value?.Contains(RemoteId);

        return excluded switch
        {
            null => RefusalKind.DidNotReachWhisparr,
            true => RefusalKind.SceneIsExcluded,
            false => RefusalKind.None,
        };

        static bool? IsNamed(SceneExclusionLookup? listed) => listed is null ? null : listed.ExclusionId is not null;
    }

    /// <param name="instanceId">Whisparr's own id of the scene's row.</param>
    /// <param name="followsImport">For a press on one scene. A run over many scenes would wait at each.</param>
    internal async Task<Refusal> SetMonitoredAsync(
        int? instanceId, bool monitored, bool followsImport, CancellationToken ct)
        => instanceId is { } sceneId
            ? await SceneWrites.PressAsync(
                Target,
                new SceneWrite(sceneId, RemoteId, SceneSetting.Monitored(monitored))
                {
                    FollowsImport = followsImport,
                    ItemType = ItemType,
                },
                ct).ConfigureAwait(false)
            : RefusalKind.InstanceRefused;

    /// <summary>For a scene that already is so. An older change that Whisparr lost is then not sent again.</summary>
    /// <param name="begunBefore">What <see cref="UnsettledSceneWrites.Begun"/> was before the scene was
    /// read.</param>
    internal void KeepAs(int? instanceId, bool monitored, long begunBefore)
    {
        if (instanceId is { } sceneId)
        {
            Target.Unsettled.Withdraw(
                Target.Binding.Instance, sceneId, SceneSetting.Monitored(monitored), begunBefore);
        }
    }

    /// <summary>
    /// Answers <see cref="RefusalKind.SceneIsAlreadyInThatState"/> where Whisparr does not monitor the
    /// scene or does not have it. Held is null where Whisparr does not have it, or did not say.
    /// </summary>
    // The scene is read here and not once for a run, because a sync can monitor it while the run is at
    // another scene.
    internal async Task<(Refusal Refusal, WhisparrHeldCard? Held)> UnmonitorAsync(CancellationToken ct)
    {
        var begunBefore = Target.Unsettled.Begun;
        if (await SceneReader.ReadHeldAsync([RemoteId], Target, ct, ItemType).ConfigureAwait(false) is not { } read)
        {
            return (RefusalKind.DidNotReachWhisparr, null);
        }

        var held = read.GetValueOrDefault(RemoteId);
        if (held is { Monitored: not false })
        {
            return (await SetMonitoredAsync(held.InstanceId, monitored: false, followsImport: false, ct)
                .ConfigureAwait(false), held);
        }

        KeepAs(held?.InstanceId, monitored: false, begunBefore);
        return (RefusalKind.SceneIsAlreadyInThatState, held);
    }

    /// <summary>
    /// Unmonitors the scene, then puts it on Whisparr's exclusion list. Answers <see
    /// cref="RefusalKind.SceneIsAlreadyExcluded"/> where both were so already.
    /// </summary>
    /// <param name="title">Names the entry in Whisparr's list. A blank one takes the title Whisparr
    /// has for the scene.</param>
    // Whisparr downloads a monitored scene even while it is on the exclusion list, so the scene is
    // unmonitored as well. An entry that a date gate made does not keep the scene from being added,
    // so it is turned into the user's own.
    internal async Task<Refusal> ExcludeAsync(string? title, CancellationToken ct)
    {
        // An answer here does not start the count of lost requests again. A run whose scene reads are lost
        // would then never stop.
        if ((await Target.Instance.FindSceneExclusionAsync(RemoteId, ct).ConfigureAwait(false)).Value
            is not { } listed)
        {
            Target.Unanswered.NotAnswered();
            return RefusalKind.DidNotReachWhisparr;
        }

        // Unmonitored first: a failure after it leaves a scene that downloads nothing by itself and
        // still offers Exclude, where an excluded scene offers no way to unmonitor it.
        var (unmonitored, held) = await UnmonitorAsync(ct).ConfigureAwait(false);
        if (unmonitored.Kind is not (RefusalKind.None or RefusalKind.SceneIsAlreadyInThatState))
        {
            return unmonitored;
        }

        if (listed.ByAPerson)
        {
            return unmonitored.Kind is RefusalKind.None ? RefusalKind.None : RefusalKind.SceneIsAlreadyExcluded;
        }

        var named = string.IsNullOrWhiteSpace(title) ? held?.Title : title;
        return Refusal.OfWrite(Target.Counted(
            await (listed.ExclusionId is { } exclusionId
                ? Target.Instance.TakeOverSceneExclusionAsync(exclusionId, RemoteId, named, ItemType, ct)
                : Target.Instance.AddSceneExclusionAsync(RemoteId, named, ItemType, ct)).ConfigureAwait(false)));
    }

    /// <summary>
    /// Leaves the scene unmonitored. Answers <see cref="RefusalKind.SceneIsNotExcluded"/> where the
    /// list does not name it.
    /// </summary>
    // The exclusion is addressed by its row's own identifier, so the list is read first.
    internal async Task<Refusal> RemoveExclusionAsync(CancellationToken ct)
    {
        if ((await FindExclusionAsync(ct).ConfigureAwait(false)).Value is not { } listed)
        {
            return RefusalKind.DidNotReachWhisparr;
        }

        return listed.ExclusionId is { } exclusionId
            ? Refusal.OfWrite(Target.Counted(
                await Target.Instance.RemoveSceneExclusionAsync(exclusionId, ct).ConfigureAwait(false)))
            : RefusalKind.SceneIsNotExcluded;
    }
}
