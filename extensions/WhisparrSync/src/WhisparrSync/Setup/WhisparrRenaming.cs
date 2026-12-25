using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>
/// Keeps Whisparr's own file naming off while the Renamer extension is active, and turns it back on
/// when a person asks.
/// </summary>
/// <remarks>
/// Which settings were turned off is recorded before Whisparr is asked, so a request that is cut
/// short cannot leave a change in Whisparr that nothing states. Nothing here turns a setting back
/// on by itself.
/// </remarks>
internal sealed class WhisparrRenaming(
    WhisparrAccess whisparr, RenamerPresence renamer, OptionsWriteGate gate)
{
    /// <summary>
    /// Turns Whisparr's naming off where Renamer is active, or forgets a record the person has made
    /// moot by turning the naming on again.
    /// </summary>
    /// <remarks>
    /// Called from the background worker and from requests that already need the right to configure
    /// this extension, never from a read. A Whisparr that refuses or does not answer is contained
    /// with one log line, and the setup check then warns.
    /// </remarks>
    /// <returns>True where Whisparr took a change, so a setup reading taken before it is out of date.</returns>
    public async Task<bool> SettleAsync(CancellationToken ct)
    {
        if (await BindingAsync(ct).ConfigureAwait(false) is not { } binding)
        {
            return false;
        }

        var active = renamer.IsActive() is true;
        var recorded = await RecordedAsync(binding, ct).ConfigureAwait(false);
        if (!active && recorded is null)
        {
            return false;
        }

        try
        {
            var naming = await whisparr.Instances(binding).ReadNamingSettingsAsync(ct)
                .ConfigureAwait(false);
            if (RenamingFlags.In(naming.Body) is not { } flags)
            {
                NotChanged(binding, "the naming settings could not be read");
            }
            else if (!active)
            {
                await RecordAsync(binding, current => current?.StillOff(flags), ct)
                    .ConfigureAwait(false);
            }
            else if (flags.Any)
            {
                return await TurnOffAsync(binding, flags, recorded, ct).ConfigureAwait(false);
            }
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            NotChanged(binding, WhisparrSyncLog.Classify(failure));
        }

        return false;
    }

    /// <summary>Records that the person has seen which settings were turned off.</summary>
    /// <remarks>
    /// The record stays whatever Renamer's state is. The page can show a state from before Renamer
    /// was turned off, and the record is what the offer to turn the settings back on is made from.
    /// </remarks>
    public async Task<RenamingActionResult> AcknowledgeAsync(CancellationToken ct)
        => await BindingAsync(ct).ConfigureAwait(false) is { } binding
            ? Answering(
                RenamingActionOutcome.Done,
                await RecordAsync(
                    binding,
                    current => current is null ? null : current with { Acknowledged = true },
                    ct).ConfigureAwait(false))
            : Answering(RenamingActionOutcome.NotAnswered, null);

    /// <summary>Drops the record, so the settings stay off and are not offered again.</summary>
    /// <remarks>Refused while Renamer is active, when nothing else would say why they are off.</remarks>
    public async Task<RenamingActionResult> LeaveOffAsync(CancellationToken ct)
    {
        if (await BindingAsync(ct).ConfigureAwait(false) is not { } binding)
        {
            return Answering(RenamingActionOutcome.NotAnswered, null);
        }

        var recorded = await RecordedAsync(binding, ct).ConfigureAwait(false);
        if (renamer.IsActive() is true)
        {
            return Answering(RenamingActionOutcome.RenamerActive, recorded);
        }

        return recorded is null
            ? Answering(RenamingActionOutcome.NothingTurnedOff, null)
            : Answering(
                RenamingActionOutcome.Done,
                await RecordAsync(binding, _ => null, ct).ConfigureAwait(false));
    }

    /// <summary>Turns on exactly the settings that were turned off, and drops the record.</summary>
    /// <remarks>Refused while Renamer is active, because the next pass would turn them off again.</remarks>
    public async Task<RenamingActionResult> TurnBackOnAsync(CancellationToken ct)
    {
        if (await BindingAsync(ct).ConfigureAwait(false) is not { } binding)
        {
            return Answering(RenamingActionOutcome.NotAnswered, null);
        }

        var recorded = await RecordedAsync(binding, ct).ConfigureAwait(false);
        if (renamer.IsActive() is true)
        {
            return Answering(RenamingActionOutcome.RenamerActive, recorded);
        }

        if (recorded is null)
        {
            return Answering(RenamingActionOutcome.NothingTurnedOff, null);
        }

        try
        {
            var outcome = await WriteAsync(binding, recorded.Flags, enabled: true, ct)
                .ConfigureAwait(false);
            return Answering(
                outcome,
                outcome is RenamingActionOutcome.Done
                    ? await RecordAsync(binding, _ => null, ct).ConfigureAwait(false)
                    : recorded);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            NotChanged(binding, WhisparrSyncLog.Classify(failure));
            return Answering(RenamingActionOutcome.NotAnswered, recorded);
        }
    }

    private async Task<bool> TurnOffAsync(
        WhisparrBinding binding, RenamingFlags on, RenamingTurnedOff? before, CancellationToken ct)
    {
        var record = new RenamingTurnedOff
        {
            Movies = on.Movies || before is { Movies: true },
            Scenes = on.Scenes || before is { Scenes: true },
        };

        // Nothing is sent where the record did not land: a save moved the address, or the stored
        // options could not be read, and the change would then be one nothing states.
        if (await RecordAsync(binding, _ => record, ct).ConfigureAwait(false) != record)
        {
            return false;
        }

        switch (await WriteAsync(binding, on, enabled: false, ct).ConfigureAwait(false))
        {
            case RenamingActionOutcome.Done:
                WhisparrSyncLog.RenamingTurnedOff(whisparr.Log, binding.BaseAddress.Host);
                return true;

            // Only a refusal Whisparr stated says the settings are as they were. Without an answer
            // the write may have been taken, so the record stands.
            case RenamingActionOutcome.Refused:
                await RecordAsync(binding, _ => before, ct).ConfigureAwait(false);
                return false;

            default:
                return false;
        }
    }

    // Reads back rather than trusting the answer, and logs why where the settings did not change. An
    // unreadable second answer leaves the accepted write standing.
    private async Task<RenamingActionOutcome> WriteAsync(
        WhisparrBinding binding, RenamingFlags members, bool enabled, CancellationToken ct)
    {
        var instance = whisparr.Instances(binding);
        try
        {
            var answer = await instance.SetRenamingAsync(members, enabled, ct).ConfigureAwait(false);
            if (answer.Outcome() is not MonitorRefusalKind.None)
            {
                NotChanged(binding, $"answered {answer.StatusCode}");
                return WhisparrResponse.NotAnswered(answer)
                    ? RenamingActionOutcome.NotAnswered
                    : RenamingActionOutcome.Refused;
            }

            var after = RenamingFlags.In(
                (await instance.ReadNamingSettingsAsync(ct).ConfigureAwait(false)).Body);
            if (after is { } read
                && ((members.Movies && read.Movies != enabled) || (members.Scenes && read.Scenes != enabled)))
            {
                NotChanged(binding, "accepted the change and kept its settings");
                return RenamingActionOutcome.Refused;
            }

            return RenamingActionOutcome.Done;
        }
        finally
        {
            whisparr.Setup.Drop();
        }
    }

    private Task<WhisparrBinding?> BindingAsync(CancellationToken ct)
        => OutboundPair.BindingAsync(whisparr.Credentials, ct);

    private Task<RenamingTurnedOff?> RecordedAsync(WhisparrBinding binding, CancellationToken ct)
        => RecordAsync(binding, current => current, ct);

    // Answers the record that stands for the bound instance after the fold, and null where a save
    // has moved the address: the record then belongs to an instance nothing here can reach.
    private async Task<RenamingTurnedOff?> RecordAsync(
        WhisparrBinding binding,
        Func<RenamingTurnedOff?, RenamingTurnedOff?> fold,
        CancellationToken ct)
    {
        var bound = false;
        var persisted = await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            whisparr.Options,
            whisparr.Credentials,
            binding.BaseAddress.ToString(),
            (stored, stillThere) =>
            {
                bound = stillThere;
                var current = stored.Connection?.RenamingTurnedOff;
                var next = stillThere ? fold(current) : current;
                return next == current
                    ? stored
                    : stored with
                    {
                        Connection = (stored.Connection ?? new WhisparrSyncConnection())
                            with
                        { RenamingTurnedOff = next },
                    };
            },
            ct).ConfigureAwait(false);
        return bound ? persisted.Connection?.RenamingTurnedOff : null;
    }

    private void NotChanged(WhisparrBinding binding, string reason)
        => WhisparrSyncLog.RenamingNotChanged(whisparr.Log, binding.BaseAddress.Host, reason);

    private RenamingActionResult Answering(RenamingActionOutcome outcome, RenamingTurnedOff? recorded)
        => new(outcome, WhisparrRenamingView.From(renamer.IsActive(), recorded, naming: null));
}
