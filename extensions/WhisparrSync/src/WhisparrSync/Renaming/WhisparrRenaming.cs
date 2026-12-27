using System.Diagnostics;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Renaming;

/// <summary>
/// Keeps Whisparr from renaming files while the Renamer extension is active, and turns its file
/// naming back on when a person asks.
/// </summary>
/// <remarks>
/// Which settings were turned off is recorded before Whisparr is asked, so a request that is cut
/// short cannot leave a change in Whisparr that nothing states. Nothing here turns a setting back
/// on by itself.
/// </remarks>
internal sealed class WhisparrRenaming(
    WhisparrTargets targets,
    RenamerPresence renamer,
    OptionsWriter options,
    SerialGate<SettingChange> changes,
    SetupReadingHold setup,
    TimeProvider clock,
    ILogger<WhisparrRenaming> log)
{
    /// <summary>
    /// Turns off every Whisparr setting that renames files where Renamer is active, or forgets a
    /// record the person has made moot by turning the naming on again.
    /// </summary>
    /// <remarks>
    /// Called from the background worker and from requests that already need the right to configure
    /// this extension, never from a read. Each change that Whisparr refuses or does not answer is
    /// contained with one log line. The setup check then warns about the naming, and fails on the
    /// folder setting.
    /// </remarks>
    /// <returns>True where Whisparr took a change, so a setup reading taken before it is out of date.</returns>
    public async Task<bool> SettleAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return false;
        }

        var active = renamer.IsActive();
        var recorded = await RecordedAsync(instance, ct).ConfigureAwait(false);
        if (!active && recorded is null)
        {
            return false;
        }

        var changed = false;
        var naming = await instance.ReadNamingSettingsAsync(ct).ConfigureAwait(false);
        if (naming.Value is not { } flags)
        {
            NotRead(instance, naming, "the naming settings could not be read");
        }
        else if (!active)
        {
            await RecordAsync(
                instance,
                current => (current is null ? null : current with { Folders = false })
                    ?.StillOff(flags, foldersOn: false),
                ct).ConfigureAwait(false);
        }
        else if (flags.Any)
        {
            changed = await TurnOffAsync(
                instance,
                SettingChange.Renaming(flags, enabled: false),
                before => before with
                {
                    Movies = before.Movies || flags.Movies,
                    Scenes = before.Scenes || flags.Scenes,
                },
                ct).ConfigureAwait(false);
        }

        // An instance that is down is asked for one setting and not for both.
        return active && naming.Outcome is not WhisparrOutcome.NoAnswer
            ? await TurnFolderRenameOffAsync(instance, ct).ConfigureAwait(false) || changed
            : changed;
    }

    private async Task<bool> TurnFolderRenameOffAsync(
        WhisparrInstance instance, CancellationToken ct)
    {
        var mediaManagement = await instance.ReadMediaManagementAsync(ct).ConfigureAwait(false);
        if (mediaManagement.Value?.RenamesFolders is not { } renamesFolders)
        {
            NotRead(instance, mediaManagement, "the media management settings could not be read");
            return false;
        }

        return renamesFolders && await TurnOffAsync(
            instance,
            SettingChange.MediaManagement(SetupSetting.RenameFolders, enabled: false),
            before => before with { Folders = true },
            ct).ConfigureAwait(false);
    }

    // A request that brought no answer has its own line already.
    private void NotRead(WhisparrInstance instance, WhisparrAnswer answer, string reason)
    {
        if (answer.Outcome is not WhisparrOutcome.NoAnswer)
        {
            WhisparrSyncLog.SettingNotChanged(log, instance.Binding.BaseAddress.Host, reason);
        }
    }

    /// <summary>Records that the person has seen which settings were turned off.</summary>
    /// <remarks>
    /// The record stays whatever Renamer's state is. The page can show a state from before Renamer
    /// was turned off, and the record is what the offer to turn the settings back on is made from.
    /// </remarks>
    public async Task<RenamingActionResult> AcknowledgeAsync(CancellationToken ct)
        => await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? Answering(
                RenamingActionOutcome.Done,
                await RecordAsync(
                    instance,
                    current => current is null ? null : current with { Acknowledged = true },
                    ct).ConfigureAwait(false))
            : Answering(RenamingActionOutcome.NotAnswered, null);

    /// <summary>Drops the record, so the settings stay off and are not offered again.</summary>
    /// <remarks>Refused while Renamer is active, when nothing else would say why they are off.</remarks>
    public async Task<RenamingActionResult> LeaveOffAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return Answering(RenamingActionOutcome.NotAnswered, null);
        }

        var recorded = await RecordedAsync(instance, ct).ConfigureAwait(false);
        if (renamer.IsActive())
        {
            return Answering(RenamingActionOutcome.RenamerActive, recorded);
        }

        return recorded is null
            ? Answering(RenamingActionOutcome.NothingTurnedOff, null)
            : Answering(
                RenamingActionOutcome.Done,
                await RecordAsync(instance, _ => null, ct).ConfigureAwait(false));
    }

    /// <summary>Turns on exactly the naming settings that were turned off, and drops the record.</summary>
    /// <remarks>Refused while Renamer is active, because the next pass would turn them off again.</remarks>
    public async Task<RenamingActionResult> TurnBackOnAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return Answering(RenamingActionOutcome.NotAnswered, null);
        }

        var recorded = await RecordedAsync(instance, ct).ConfigureAwait(false);
        if (renamer.IsActive())
        {
            return Answering(RenamingActionOutcome.RenamerActive, recorded);
        }

        if (recorded is not { Flags.Any: true })
        {
            return Answering(RenamingActionOutcome.NothingTurnedOff, recorded);
        }

        // Renamer can become active while Whisparr answers. The settings are then turned off again, and
        // the record is what says so.
        return await SettingChange.Renaming(recorded.Flags, enabled: true)
                .ApplyAsync(changes, instance, setup, log, ct).ConfigureAwait(false) switch
        {
            SettingChangeOutcome.Done => Answering(
                RenamingActionOutcome.Done,
                await RecordAsync(instance, current => renamer.IsActive() ? current : null, ct)
                    .ConfigureAwait(false)),
            SettingChangeOutcome.Refused => Answering(RenamingActionOutcome.Refused, recorded),
            SettingChangeOutcome.NotAnswered => Answering(RenamingActionOutcome.NotAnswered, recorded),
            _ => throw new UnreachableException(),
        };
    }

    private async Task<bool> TurnOffAsync(
        WhisparrInstance instance,
        SettingChange change,
        Func<RenamingTurnedOff, RenamingTurnedOff> naming,
        CancellationToken ct)
    {
        var before = await RecordedAsync(instance, ct).ConfigureAwait(false);
        var record = naming(before ?? new RenamingTurnedOff()) with { Acknowledged = false };

        // Nothing is sent where the record did not land: a save moved the address, or the stored
        // options could not be read, and the change would then be one nothing states.
        if (await RecordAsync(instance, _ => record, ct).ConfigureAwait(false) != record)
        {
            return false;
        }

        switch (await change.ApplyAsync(changes, instance, setup, log, ct).ConfigureAwait(false))
        {
            case SettingChangeOutcome.Done:
                WhisparrSyncLog.RenamingTurnedOff(log, instance.Binding.BaseAddress.Host);
                return true;

            // Only a refusal Whisparr stated says the settings are as they were. Without an answer
            // the write may have been taken, so the record stands.
            case SettingChangeOutcome.Refused:
                await RecordAsync(instance, _ => before, ct).ConfigureAwait(false);
                return false;

            case SettingChangeOutcome.NotAnswered:
                return false;

            default:
                throw new UnreachableException();
        }
    }

    private Task<RenamingTurnedOff?> RecordedAsync(WhisparrInstance instance, CancellationToken ct)
        => RecordAsync(instance, current => current, ct);

    // Answers the record that stands for the bound instance after the fold, and null where a save
    // has moved the address: the record then belongs to an instance nothing here can reach.
    private async Task<RenamingTurnedOff?> RecordAsync(
        WhisparrInstance instance,
        Func<RenamingTurnedOff?, RenamingTurnedOff?> fold,
        CancellationToken ct)
    {
        var bound = false;
        var persisted = await options.MutateCheckingAddressAsync(
            instance.Binding.BaseAddress.ToString(),
            (stored, stillThere) =>
            {
                bound = stillThere;
                var current = stored.Connection?.RenamingTurnedOff;
                var next = stillThere ? fold(current) : current;
                return next == current
                    ? stored
                    : stored with
                    {
                        Connection = stored.ConnectionOrNew(clock.GetUtcNow()) with { RenamingTurnedOff = next },
                    };
            },
            ct).ConfigureAwait(false);
        return bound ? persisted.Connection?.RenamingTurnedOff : null;
    }

    private RenamingActionResult Answering(RenamingActionOutcome outcome, RenamingTurnedOff? recorded)
        => new(outcome, WhisparrRenamingView.From(renamer.IsActive(), recorded, naming: null, foldersOn: false));
}
