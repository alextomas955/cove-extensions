using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>What Cove sets on a scene in Whisparr: the monitored flag or the quality profile.</summary>
internal readonly record struct SceneSetting
{
    private readonly bool _monitored;

    private readonly int? _qualityProfileId;

    private SceneSetting(bool monitored, int? qualityProfileId)
        => (_monitored, _qualityProfileId) = (monitored, qualityProfileId);

    internal static SceneSetting Monitored(bool monitored) => new(monitored, null);

    internal static SceneSetting QualityProfile(int id) => new(false, id);

    internal bool IsMonitoredFlag => _qualityProfileId is null;

    internal bool IsOn(WhisparrHeldCard row)
        => _qualityProfileId is { } id ? row.QualityProfileId == id : row.Monitored == _monitored;

    internal Task<WhisparrAnswer<RegisteredScene>> SendAsync(
        WhisparrInstance instance, int sceneId, CancellationToken ct)
        => _qualityProfileId is { } id
            ? instance.SetSceneQualityProfileAsync(sceneId, id, ct)
            : instance.SetSceneMonitoredAsync(sceneId, _monitored, ct);
}

/// <param name="SceneId">Whisparr's own id of the scene.</param>
/// <param name="RemoteId">Its id in the metadata source.</param>
internal sealed record SceneWrite(int SceneId, string RemoteId, SceneSetting Setting)
{
    // The same for every copy of this write.
    internal Guid Id { get; } = Guid.NewGuid();

    internal bool IsSent { get; init; }

    // Whisparr was asked to import a file for the scene just before.
    internal bool FollowsImport { get; init; }
}

// Unsettled is a write that Whisparr's own refresh of the scene or an import can still undo, and null where
// the scene is done.
internal readonly record struct WrittenScene(SceneRegistration Registration, SceneWrite? Unsettled = null)
{
    public static implicit operator WrittenScene(SceneRegistration registration) => new(registration);
}

/// <summary>
/// Changes scenes that Whisparr can be refreshing. Whisparr refreshes each new scene once by itself, also
/// the ones that it adds while it reads a studio or performer. Where that changes the scene's folder, it
/// saves the whole scene as it was when the refresh began, so a change made during the refresh is lost, and
/// no answer says so.
/// </summary>
/// <remarks>
/// Whisparr keeps the add options on a scene until that refresh is over, and its answer to a write shows
/// them. A write to a scene without them stands. For the others the command list says when a refresh that
/// was running at the write is over, and the scene is read again after that.
/// <para>
/// An import of a file also saves the whole scene, as it was when the import began. The add options do not
/// say so, so <see cref="SceneWrite.FollowsImport"/> does.
/// </para>
/// </remarks>
internal sealed class SceneWrites(WhisparrTarget target)
{
    private const int MostHeld = 100;

    private static readonly TimeSpan RunWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PressWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan BetweenRounds = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<int, HeldWrite> _held = [];

    private TimeProvider Clock => target.Instance.Clock;

    // A run then settles the ones it holds, so they do not grow with the library.
    internal bool IsFull => _held.Count >= MostHeld;

    /// <summary>Sends the write once, for a run that holds the unsettled ones and settles them together.</summary>
    internal static async Task<WrittenScene> SendAsync(
        WhisparrTarget target, SceneWrite write, CancellationToken ct)
    {
        write = target.Unsettled.Begin(target.Binding.Instance, write);
        var written = default(WrittenScene);
        try
        {
            written = await SendNewestAsync(target, write, ct).ConfigureAwait(false);
            return written;
        }
        finally
        {
            if (written.Unsettled is null)
            {
                target.Unsettled.End(target.Binding.Instance, write);
            }
        }
    }

    private static async Task<WrittenScene> SendNewestAsync(
        WhisparrTarget target, SceneWrite write, CancellationToken ct)
    {
        var answered = await AnswerToAsync(target, write, ct).ConfigureAwait(false);
        return CanBeUndone(write, answered)
            ? new WrittenScene(SceneRegistration.Registered, write with { IsSent = true })
            : SceneRegistrar.Classify(answered);
    }

    /// <summary>
    /// Sends the write of one press and settles it. <see cref="RefusalKind.InstanceDidNotReportTheChange"/>
    /// is a change that is perhaps lost.
    /// </summary>
    internal static async Task<Refusal> PressAsync(WhisparrTarget target, SceneWrite write, CancellationToken ct)
    {
        write = target.Unsettled.Begin(target.Binding.Instance, write);
        try
        {
            var answered = await AnswerToAsync(target, write, ct).ConfigureAwait(false);
            return CanBeUndone(write, answered)
                ? await SettlePressAsync(target, write with { IsSent = true }).ConfigureAwait(false)
                : Refusal.OfWrite(answered);
        }
        finally
        {
            target.Unsettled.End(target.Binding.Instance, write);
        }
    }

    // The user can leave the page during the wait, and a change that is lost then stays lost.
    internal static async Task<Refusal> SettlePressAsync(WhisparrTarget target, SceneWrite write)
    {
        var settled = SceneRegistration.Unanswered;
        var writes = new SceneWrites(target);
        writes.Hold(write, ended => settled = ended);
        var began = writes.Clock.GetTimestamp();
        var wait = target.PressWaitLeft < PressWait ? target.PressWaitLeft : PressWait;
        try
        {
            await writes.SettleAsync(wait, CancellationToken.None).ConfigureAwait(false);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            // Settled as not answered.
        }

        target.PressWaitLeft -= writes.Clock.GetElapsedTime(began);
        if (settled is SceneRegistration.Registered)
        {
            return RefusalKind.None;
        }

        return settled is SceneRegistration.Refused
            ? RefusalKind.InstanceRefused
            : RefusalKind.InstanceDidNotReportTheChange;
    }

    /// <param name="ended">
    /// Told once how it ended. <see cref="SceneRegistration.Unanswered"/> is a change that is perhaps not
    /// made.
    /// </param>
    // Two videos of the library can be the same scene.
    internal void Hold(SceneWrite write, Action<SceneRegistration> ended)
    {
        if (!write.IsSent)
        {
            write = target.Unsettled.Begin(target.Binding.Instance, write);
        }

        if (_held.TryGetValue(write.SceneId, out var same))
        {
            target.Unsettled.End(target.Binding.Instance, same.Write);
            ended = same.Ended + ended;
        }

        _held[write.SceneId] = new HeldWrite(write, ended);
    }

    internal Task SettleAsync(CancellationToken ct) => SettleAsync(RunWait, ct);

    private async Task SettleAsync(TimeSpan wait, CancellationToken ct)
    {
        try
        {
            var began = Clock.GetTimestamp();
            while (_held.Count > 0)
            {
                target.Unanswered.ThrowIfStopped();
                await RoundAsync(ct).ConfigureAwait(false);
                if (_held.Count == 0)
                {
                    return;
                }

                if (Clock.GetElapsedTime(began) >= wait)
                {
                    await SendTheRestAsync(ct).ConfigureAwait(false);
                    return;
                }

                await Task.Delay(BetweenRounds, Clock, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (var sceneId in _held.Keys.ToList())
            {
                End(sceneId, SceneRegistration.Unanswered);
            }
        }
    }

    // The command list is read before the scenes, so a scene shows what a refresh that the list says is over
    // saved. A refresh that begins after a write loads it.
    private async Task RoundAsync(CancellationToken ct)
    {
        var refreshes = target.Counted(
            await target.Instance.ReadSceneRefreshesAsync(_held.Keys, ct).ConfigureAwait(false)).Value;

        List<SceneWrite> toSend = [];
        List<SceneWrite> toRead = [];
        foreach (var write in _held.Values.Select(held => held.Write))
        {
            var isFree = refreshes is not null
                && refreshes.Own.GetValueOrDefault(write.SceneId) is not SceneRefresh.Running;
            (isFree && !write.IsSent ? toSend : toRead).Add(write);
        }

        var rows = await RowsAsync(toRead, ct).ConfigureAwait(false);
        foreach (var write in rows is null ? [] : toRead)
        {
            if (IsToSendAgain(write, rows!.GetValueOrDefault(write.RemoteId), refreshes))
            {
                toSend.Add(write);
            }
        }

        foreach (var write in toSend)
        {
            target.Unanswered.ThrowIfStopped();
            await SendAgainAsync(write, ct).ConfigureAwait(false);
        }
    }

    // Ends a write that stands. row is null where Whisparr no longer has the scene.
    private bool IsToSendAgain(SceneWrite write, WhisparrHeldCard? row, SceneRefreshes? refreshes)
    {
        if (row is { AwaitsRefresh: true } && !IsPastTheWrite(write, row.Title, refreshes))
        {
            return false;
        }

        // An import that is still queued loads the scene after the write.
        if (row is not null && write.FollowsImport && refreshes?.Importing.Contains(write.SceneId) is not false)
        {
            return false;
        }

        if (row is not null && !write.Setting.IsOn(row))
        {
            return true;
        }

        End(write.SceneId, row is null ? SceneRegistration.Unanswered : SceneRegistration.Registered);
        return false;
    }

    // Whether a refresh that was running at the write is over. A read of a studio or performer refreshes its
    // scenes one after the other and names each just after it loaded it. So it has to be seen at two scenes
    // since the write, and the second is not this one.
    private bool IsPastTheWrite(SceneWrite write, string? title, SceneRefreshes? refreshes)
    {
        if (refreshes is null || !write.IsSent)
        {
            return false;
        }

        if (refreshes.Own.TryGetValue(write.SceneId, out var own))
        {
            return own is SceneRefresh.Queued;
        }

        var held = _held[write.SceneId];
        var first = held.FirstReads ?? refreshes.CatalogueReads;
        _held[write.SceneId] = held with { FirstReads = first };
        return refreshes.CatalogueReads.All(read => !first.TryGetValue(read.Key, out var firstTitle)
            || (read.Value is { } now && now != firstTitle && now != title));
    }

    private async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> RowsAsync(
        List<SceneWrite> writes, CancellationToken ct)
        => target.Counted(
            await target.Instance.ReadHeldSceneCardsAsync([.. writes.Select(write => write.RemoteId)], ct)
                .ConfigureAwait(false)).Value;

    private async Task SendAgainAsync(SceneWrite write, CancellationToken ct)
    {
        // A newer press or run asked for something else, and that is what the user wants now.
        if (!target.Unsettled.IsStillAsked(target.Binding.Instance, write))
        {
            End(write.SceneId, SceneRegistration.Unanswered);
            return;
        }

        var sent = await SendNewestAsync(target, write, ct).ConfigureAwait(false);

        // A write that was lost shows that the refresh is over, and Whisparr runs it once. An import can
        // come after the refresh and undo the second write too.
        if (sent.Unsettled is { } unsettled && (!write.IsSent || write.FollowsImport))
        {
            _held[write.SceneId] = new HeldWrite(unsettled, _held[write.SceneId].Ended);
        }
        else
        {
            End(write.SceneId, sent.Registration);
        }
    }

    // A change that can still be lost is better than none.
    private async Task SendTheRestAsync(CancellationToken ct)
    {
        foreach (var write in _held.Values.Select(held => held.Write).Where(write => !write.IsSent).ToList())
        {
            target.Unanswered.ThrowIfStopped();
            await SendAgainAsync(write, ct).ConfigureAwait(false);
        }
    }

    private static async Task<WhisparrAnswer<RegisteredScene>> AnswerToAsync(
        WhisparrTarget target, SceneWrite write, CancellationToken ct)
        => target.Counted(
            await write.Setting.SendAsync(target.Instance, write.SceneId, ct).ConfigureAwait(false));

    // An answer that was not readable does not say that the refresh is over.
    private static bool CanBeUndone(SceneWrite write, WhisparrAnswer<RegisteredScene> answered)
        => answered.Taken && (write.FollowsImport || answered.Value is not { AwaitsRefresh: false });

    private void End(int sceneId, SceneRegistration registration)
    {
        if (_held.Remove(sceneId, out var held))
        {
            target.Unsettled.End(target.Binding.Instance, held.Write);
            held.Ended(registration);
        }
    }

    // FirstReads is what the first command list after the write said of the reads of a studio or performer.
    private sealed record HeldWrite(
        SceneWrite Write,
        Action<SceneRegistration> Ended,
        IReadOnlyDictionary<int, string?>? FirstReads = null);
}
