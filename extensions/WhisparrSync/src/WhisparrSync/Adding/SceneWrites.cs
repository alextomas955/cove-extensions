using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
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

    // Whisparr can be importing a file for the scene.
    internal bool FollowsImport { get; init; }

    // Sent only where Whisparr records a file in this folder of the scene. Null where the user asked for the
    // change with or without a file.
    internal LinkedFolder? NeedsAFileIn { get; init; }

    internal WhisparrItemType ItemType { get; init; }
}

// Unsettled is a write that is not sent yet, or that Whisparr's own refresh of the scene can still undo, and
// null where the scene is done.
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
/// An import of a file and a write both save the whole scene as they loaded it. Where they run at the same
/// time, the import undoes the write, or the write takes the file from the scene. So a write with
/// <see cref="SceneWrite.FollowsImport"/> is sent after the import.
/// </para>
/// <para>
/// Whisparr calls an import that failed completed. So a write with <see cref="SceneWrite.NeedsAFileIn"/> is
/// sent only once Whisparr records the file.
/// </para>
/// </remarks>
/// <param name="target">The Whisparr that has the items.</param>
/// <param name="itemType">What every write that is held here changes.</param>
internal sealed class SceneWrites(WhisparrTarget target, WhisparrItemType itemType = WhisparrItemType.Scene)
{
    private const int MostHeld = 100;

    private static readonly TimeSpan RunWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PressWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan BetweenRounds = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<int, HeldWrite> _held = [];

    private TimeProvider Clock => target.Instance.Clock;

    // A run then settles the ones it holds, so they do not grow with the library.
    internal bool IsFull => _held.Count >= MostHeld;

    /// <summary>
    /// Sends the write once, or not yet where it follows an import, for a run that holds the unsettled ones
    /// and settles them together.
    /// </summary>
    internal static async Task<WrittenScene> SendAsync(
        WhisparrTarget target, SceneWrite write, CancellationToken ct)
    {
        write = target.Unsettled.Begin(target.Binding.Instance, write);
        var written = default(WrittenScene);
        try
        {
            written = write.FollowsImport
                ? new WrittenScene(SceneRegistration.Registered, write)
                : await SendNewestAsync(target, write, ct).ConfigureAwait(false);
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
        return CanBeUndone(answered)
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
            if (write.FollowsImport)
            {
                var refreshes = await ReadRefreshesAsync(target, [write.SceneId], ct).ConfigureAwait(false);

                // A newer press can come during that read.
                if (!target.Unsettled.IsStillAsked(target.Binding.Instance, write))
                {
                    return RefusalKind.InstanceDidNotReportTheChange;
                }

                if (WaitsForAnImport(write, refreshes, waitIsOver: false))
                {
                    return await SettlePressAsync(target, write).ConfigureAwait(false);
                }
            }

            var answered = await AnswerToAsync(target, write, ct).ConfigureAwait(false);
            return CanBeUndone(answered)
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
        var writes = new SceneWrites(target, write.ItemType);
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
                await RoundAsync(waitIsOver: false, ct).ConfigureAwait(false);
                if (_held.Count == 0)
                {
                    return;
                }

                if (Clock.GetElapsedTime(began) >= wait)
                {
                    // The second one reads what the first one sent.
                    await RoundAsync(waitIsOver: true, ct).ConfigureAwait(false);
                    await RoundAsync(waitIsOver: true, ct).ConfigureAwait(false);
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
    //
    // Once the wait is over, a change that a refresh can still undo is better than none. A write during an
    // import is not, because Whisparr downloads a monitored scene again that lost its file.
    private async Task RoundAsync(bool waitIsOver, CancellationToken ct)
    {
        var refreshes = await ReadRefreshesAsync(target, _held.Keys, ct).ConfigureAwait(false);

        var toSend = await ThoseWithTheirFileAsync(refreshes, waitIsOver, ct).ConfigureAwait(false);
        List<SceneWrite> toRead = [];
        foreach (var write in _held.Values.Select(held => held.Write).Where(write => !LooksForItsFile(write)))
        {
            if (WaitsForAnImport(write, refreshes, waitIsOver))
            {
                continue;
            }

            (IsFree(write, refreshes, waitIsOver) && !write.IsSent ? toSend : toRead).Add(write);
        }

        var rows = await RowsAsync(toRead, ct).ConfigureAwait(false);
        foreach (var write in rows is null ? [] : toRead)
        {
            var row = rows!.GetValueOrDefault(write.RemoteId);
            if (!IsToSendAgain(write, row, refreshes))
            {
                continue;
            }

            // A refresh that undid the write can have undone the import too.
            if (await HasTheFileItNeedsAsync(write, row, ct).ConfigureAwait(false))
            {
                toSend.Add(write);
            }
            else
            {
                End(write.SceneId, SceneRegistration.Unanswered);
            }
        }

        foreach (var write in toSend)
        {
            target.Unanswered.ThrowIfStopped();
            await SendAgainAsync(write, ct).ConfigureAwait(false);
        }
    }

    // Ends each write whose scene has no file after the import, and each whose import is late.
    private async Task<List<SceneWrite>> ThoseWithTheirFileAsync(
        SceneRefreshes? refreshes, bool waitIsOver, CancellationToken ct)
    {
        var toCheck = _held.Values.Select(held => held.Write)
            .Where(write => LooksForItsFile(write)
                && (waitIsOver
                    || (IsFree(write, refreshes, waitIsOver) && !WaitsForAnImport(write, refreshes, waitIsOver))))
            .ToList();
        var rows = await RowsAsync(toCheck, ct).ConfigureAwait(false);

        List<SceneWrite> found = [];
        foreach (var write in rows is null ? [] : toCheck)
        {
            target.Unanswered.ThrowIfStopped();
            var row = rows!.GetValueOrDefault(write.RemoteId);
            if (!WaitsForAnImport(write, refreshes, waitIsOver)
                && await HasTheFileItNeedsAsync(write, row, ct).ConfigureAwait(false))
            {
                found.Add(write);
            }
            else
            {
                var isOn = row is not null && write.Setting.IsOn(row);
                End(write.SceneId, isOn ? SceneRegistration.Registered : SceneRegistration.Unanswered);
            }
        }

        return found;
    }

    private static bool LooksForItsFile(SceneWrite write) => write is { NeedsAFileIn: not null, IsSent: false };

    // Whether no refresh of its own is known to run for the scene.
    private static bool IsFree(SceneWrite write, SceneRefreshes? refreshes, bool waitIsOver)
        => waitIsOver || (refreshes is not null
            && refreshes.Own.GetValueOrDefault(write.SceneId) is not PendingCommand.Running);

    private static async Task<SceneRefreshes?> ReadRefreshesAsync(
        WhisparrTarget target, IReadOnlyCollection<int> scenes, CancellationToken ct)
        => target.Counted(await target.Instance.ReadSceneRefreshesAsync(scenes, ct).ConfigureAwait(false)).Value;

    // An import that is still queued loads the scene after the write. It can begin during the write, so the
    // write is sent before it only once the wait is over, and never where it needs the file. An unread command
    // list can hide one that runs.
    private static bool WaitsForAnImport(SceneWrite write, SceneRefreshes? refreshes, bool waitIsOver)
        => write is { FollowsImport: true, IsSent: false }
            && refreshes?.Imports.GetValueOrDefault(write.SceneId) is var import
            && import is not PendingCommand.None
            && !(waitIsOver && import is PendingCommand.Queued && write.NeedsAFileIn is null);

    // Whisparr can go on naming a file that is gone or replaced in the row. The list of the files that it
    // records then says whether it has the new one.
    private async Task<bool> HasTheFileItNeedsAsync(
        SceneWrite write, WhisparrHeldCard? row, CancellationToken ct)
    {
        if (write.NeedsAFileIn is not { } folder)
        {
            return true;
        }

        if (row is not { HasFile: true })
        {
            return false;
        }

        var here = folder.OtherNames().ToHashSet(StringComparer.Ordinal);
        return (row.FileName is { } named && here.Contains(named))
            || (target.Counted(
                    await target.Instance.ReadRecordedFilesAsync(write.SceneId, ct).ConfigureAwait(false))
                .Value is { } recorded && here.Overlaps(recorded));
    }

    // Ends a write that stands. row is null where Whisparr no longer has the scene.
    private bool IsToSendAgain(SceneWrite write, WhisparrHeldCard? row, SceneRefreshes? refreshes)
    {
        if (row is { AwaitsRefresh: true } && !IsPastTheWrite(write, row.Title, refreshes))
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
            return own is PendingCommand.Queued;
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
            await target.Instance.ReadHeldSceneCardsAsync([.. writes.Select(write => write.RemoteId)], ct, itemType)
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

        // A write that was lost shows that the refresh is over, and Whisparr runs it once.
        if (sent.Unsettled is { } unsettled && !write.IsSent)
        {
            _held[write.SceneId] = new HeldWrite(unsettled, _held[write.SceneId].Ended);
        }
        else
        {
            End(write.SceneId, sent.Registration);
        }
    }

    private static async Task<WhisparrAnswer<RegisteredScene>> AnswerToAsync(
        WhisparrTarget target, SceneWrite write, CancellationToken ct)
        => target.Counted(
            await write.Setting.SendAsync(target.Instance, write.SceneId, ct).ConfigureAwait(false));

    // An answer that was not readable does not say that the refresh is over.
    private static bool CanBeUndone(WhisparrAnswer<RegisteredScene> answered)
        => answered.Taken && answered.Value is not { AwaitsRefresh: false };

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
