using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Pausing;

/// <summary>
/// Stops the downloads that Whisparr starts by itself, and starts them again as they were. It changes
/// settings of all of Whisparr, and no scene, studio or performer.
/// </summary>
/// <remarks>
/// What a resume needs is stored before Whisparr is asked, so a request that is cut short cannot leave
/// a change in Whisparr that nothing can undo. A pause and a resume that ran at once could drop that
/// record while the settings go off, so <paramref name="presses"/> puts them one after another.
/// </remarks>
internal sealed class DownloadsPause(
    WhisparrTargets targets,
    OptionsWriter options,
    SerialGate<DownloadsPause> presses,
    SerialGate<SettingChange> changes,
    SetupReadingHold setup,
    TimeProvider clock,
    ILogger<DownloadsPause> log)
{
    public async Task<DownloadsPauseView> ReadAsync(CancellationToken ct)
        => await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? await ViewAsync(await SettingsAsync(instance, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            : await NotConnectedAsync(ct).ConfigureAwait(false);

    /// <summary>
    /// Turns off what is on, and nothing where all is off. Another press finishes a pause that Whisparr
    /// took only in part.
    /// </summary>
    public Task<DownloadsPauseResult> PauseAsync(CancellationToken ct)
        => presses.RunAsync(this, (pause, token) => pause.PauseAloneAsync(token), ct);

    /// <summary>
    /// Turns on again what a pause turned off. The record is dropped only once Whisparr's settings show
    /// all of it, so another press finishes a resume that Whisparr took only in part.
    /// </summary>
    public Task<DownloadsPauseResult> ResumeAsync(CancellationToken ct)
        => presses.RunAsync(this, (pause, token) => pause.ResumeAloneAsync(token), ct);

    private async Task<DownloadsPauseResult> PauseAloneAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return new DownloadsPauseResult(
                DownloadsPauseOutcome.NotAnswered, await NotConnectedAsync(ct).ConfigureAwait(false));
        }

        var before = await SettingsAsync(instance, ct).ConfigureAwait(false);
        if (before.Value is not { } now)
        {
            return await AnsweringAsync(NotTaken(before), before, ct).ConfigureAwait(false);
        }

        if (now.AllOff)
        {
            return await AnsweringAsync(DownloadsPauseOutcome.Done, before, ct).ConfigureAwait(false);
        }

        DownloadsTurnedOff? earlier = null;
        var stored = await RecordAsync(
            instance,
            current =>
            {
                earlier = current;
                return Recording(current, now);
            },
            ct).ConfigureAwait(false);
        if (stored is null)
        {
            return await AnsweringAsync(DownloadsPauseOutcome.NotStored, before, ct)
                .ConfigureAwait(false);
        }

        // No caller's token from here on: a browser that leaves the page would stop the pause half way.
        List<SettingChangeOutcome> sent = [];
        if (now.Searching is { Count: > 0 } searching)
        {
            sent.Add(await SendAsync(
                SettingChange.AutomaticSearch([.. searching.Select(indexer => indexer.Id)], enabled: false),
                instance).ConfigureAwait(false));
        }

        if (now.RssSyncInterval > 0)
        {
            sent.Add(await SendAsync(SettingChange.RssSyncInterval(0), instance).ConfigureAwait(false));
        }

        // Only a refusal that Whisparr stated says that the settings are as they were.
        if (sent.TrueForAll(outcome => outcome is SettingChangeOutcome.Refused))
        {
            await RecordAsync(instance, _ => earlier, CancellationToken.None).ConfigureAwait(false);
        }

        var after = await SettingsAsync(instance, CancellationToken.None).ConfigureAwait(false);
        return await AnsweringAsync(
            OutcomeOf(after.Value is { AllOff: true }, sent, after), after, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task<DownloadsPauseResult> ResumeAloneAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return new DownloadsPauseResult(
                DownloadsPauseOutcome.NotAnswered, await NotConnectedAsync(ct).ConfigureAwait(false));
        }

        var recorded = await RecordAsync(instance, current => current, ct).ConfigureAwait(false);
        var before = await SettingsAsync(instance, ct).ConfigureAwait(false);
        if (recorded is null)
        {
            return await AnsweringAsync(DownloadsPauseOutcome.NothingPaused, before, ct)
                .ConfigureAwait(false);
        }

        if (before.Value is not { } now)
        {
            return await AnsweringAsync(NotTaken(before), before, ct).ConfigureAwait(false);
        }

        // An interval that is not zero, and a search that is on, are the user's own choice since the
        // pause.
        List<SettingChangeOutcome> sent = [];
        if (now.LacksInterval(recorded))
        {
            sent.Add(await SendAsync(SettingChange.RssSyncInterval(recorded.RssSyncInterval), instance)
                .ConfigureAwait(false));
        }

        if (now.LacksSearchOf(recorded) is { Count: > 0 } silent)
        {
            sent.Add(await SendAsync(SettingChange.AutomaticSearch(silent, enabled: true), instance)
                .ConfigureAwait(false));
        }

        var after = await SettingsAsync(instance, CancellationToken.None).ConfigureAwait(false);
        var isBack = after.Value is { } read && !read.LacksInterval(recorded) && read.LacksSearchOf(recorded) is [];
        if (isBack)
        {
            await RecordAsync(instance, _ => null, CancellationToken.None).ConfigureAwait(false);
        }

        return await AnsweringAsync(OutcomeOf(isBack, sent, after), after, CancellationToken.None)
            .ConfigureAwait(false);
    }

    // A zero never replaces a stored interval, because it can be the one that an earlier press set. An
    // indexer that is gone from Whisparr is left out, so the list stays as short as Whisparr's own.
    private DownloadsTurnedOff Recording(DownloadsTurnedOff? current, DownloadSettings now)
        => new()
        {
            PausedAtUtc = current?.PausedAtUtc ?? clock.GetUtcNow(),
            RssSyncInterval = now.RssSyncInterval > 0 ? now.RssSyncInterval : current?.RssSyncInterval ?? 0,
            IndexerIds =
            [
                .. now.Indexers
                    .Where(indexer => indexer.SearchesByItself || current?.IndexerIds.Contains(indexer.Id) is true)
                    .Select(indexer => indexer.Id),
            ],
        };

    // What is stored afterwards. Null also where nothing was stored: the address has moved, so the
    // record would belong to another Whisparr, or the stored options cannot be read.
    //
    // The record holds a list, and two records with equal lists are not equal. So do not compare the
    // answer with what was asked for.
    private async Task<DownloadsTurnedOff?> RecordAsync(
        WhisparrInstance instance,
        Func<DownloadsTurnedOff?, DownloadsTurnedOff?> fold,
        CancellationToken ct)
    {
        var bound = false;
        var persisted = await options.MutateCheckingAddressAsync(
            instance.Binding.BaseAddress.ToString(),
            (stored, stillThere) =>
            {
                bound = stillThere;
                return stillThere
                    ? stored with
                    {
                        Connection = stored.ConnectionOrNew(clock.GetUtcNow()) with
                        {
                            DownloadsTurnedOff = fold(stored.Connection?.DownloadsTurnedOff),
                        },
                    }
                    : stored;
            },
            ct).ConfigureAwait(false);
        return bound ? persisted.Connection?.DownloadsTurnedOff : null;
    }

    private Task<SettingChangeOutcome> SendAsync(SettingChange change, WhisparrInstance instance)
        => change.ApplyAsync(changes, instance, setup, log, CancellationToken.None);

    // A Whisparr that is down is asked for the interval and not for the indexers.
    private static async Task<WhisparrAnswer<DownloadSettings>> SettingsAsync(
        WhisparrInstance instance, CancellationToken ct)
    {
        var interval = await instance.ReadRssSyncIntervalAsync(ct).ConfigureAwait(false);
        return interval.Value is { } minutes
            ? (await instance.ReadIndexersAsync(ct).ConfigureAwait(false))
                .Read(indexers => new DownloadSettings(minutes, indexers))
            : new WhisparrAnswer<DownloadSettings>(interval.Outcome, interval.StatusCode, null);
    }

    private static DownloadsPauseOutcome OutcomeOf(
        bool isShown, List<SettingChangeOutcome> sent, WhisparrAnswer after)
        => (isShown, sent.Contains(SettingChangeOutcome.NotAnswered) || after.NotAnswered) switch
        {
            (true, _) => DownloadsPauseOutcome.Done,
            (_, true) => DownloadsPauseOutcome.NotAnswered,
            _ => DownloadsPauseOutcome.Refused,
        };

    private static DownloadsPauseOutcome NotTaken(WhisparrAnswer answer)
        => answer.NotAnswered ? DownloadsPauseOutcome.NotAnswered : DownloadsPauseOutcome.Refused;

    private async Task<DownloadsPauseResult> AnsweringAsync(
        DownloadsPauseOutcome outcome, WhisparrAnswer<DownloadSettings> read, CancellationToken ct)
        => new(outcome, await ViewAsync(read, ct).ConfigureAwait(false));

    private async Task<DownloadsPauseView> ViewAsync(
        WhisparrAnswer<DownloadSettings> read, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var pausedAt = stored.Connection?.DownloadsTurnedOff?.PausedAtUtc;
        if (read.Value is not { } now)
        {
            return new DownloadsPauseView(
                DownloadsPauseState.NotRead, pausedAt, null, null, null, Refusal.OfUnusableRead(read));
        }

        return new DownloadsPauseView(
            (pausedAt is not null, now.AllOff) switch
            {
                (true, true) => DownloadsPauseState.Paused,
                (true, false) => DownloadsPauseState.PartlyPaused,
                (false, _) when now.Indexers.Count == 0 => DownloadsPauseState.NoIndexers,
                (false, true) => DownloadsPauseState.OffInWhisparr,
                (false, false) => DownloadsPauseState.Running,
            },
            pausedAt,
            now.RssSyncInterval > 0,
            now.Searching.Count > 0,
            now.HasProwlarrIndexer,
            RefusalKind.None);
    }

    // The pause is still stored after the key was cleared.
    private async Task<DownloadsPauseView> NotConnectedAsync(CancellationToken ct)
        => new(
            DownloadsPauseState.NotRead,
            (await options.LoadAsync(ct).ConfigureAwait(false)).Connection?.DownloadsTurnedOff?.PausedAtUtc,
            null, null, null, RefusalKind.NotConfigured);

    // Every indexer Whisparr has now, and not only the recorded ones: one that was added or turned on
    // since the pause searches too.
    private sealed record DownloadSettings(int RssSyncInterval, IReadOnlyList<WhisparrIndexer> Indexers)
    {
        internal IReadOnlyList<WhisparrIndexer> Searching { get; } =
            [.. Indexers.Where(indexer => indexer.SearchesByItself)];

        // Prowlarr adds this to the name of each indexer that it puts into Whisparr.
        internal bool HasProwlarrIndexer
            => Indexers.Any(indexer => indexer.Name.EndsWith("(Prowlarr)", StringComparison.Ordinal));

        internal bool AllOff => RssSyncInterval == 0 && Searching.Count == 0;

        internal bool LacksInterval(DownloadsTurnedOff recorded)
            => RssSyncInterval == 0 && recorded.RssSyncInterval > 0;

        // One id that Whisparr no longer has would fail the whole write.
        internal IReadOnlyList<int> LacksSearchOf(DownloadsTurnedOff recorded)
            => [.. Indexers
                .Where(indexer => !indexer.SearchesByItself && recorded.IndexerIds.Contains(indexer.Id))
                .Select(indexer => indexer.Id)];
    }
}
