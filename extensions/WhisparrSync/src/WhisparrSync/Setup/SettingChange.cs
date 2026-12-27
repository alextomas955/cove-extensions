using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>One change to the settings of an instance, and the read that says whether it stands.</summary>
internal sealed class SettingChange
{
    private readonly Func<WhisparrInstance, CancellationToken, Task<WhisparrAnswer>> _send;

    private readonly Func<WhisparrInstance, CancellationToken, Task<WhisparrAnswer<bool?>>> _stands;

    private SettingChange(
        Func<WhisparrInstance, CancellationToken, Task<WhisparrAnswer>> send,
        Func<WhisparrInstance, CancellationToken, Task<WhisparrAnswer<bool?>>> stands)
    {
        _send = send;
        _stands = stands;
    }

    public static SettingChange Renaming(RenamingFlags members, bool enabled)
        => new(
            (instance, ct) => instance.SetRenamingAsync(members, enabled, ct),
            async (instance, ct) =>
                (await instance.ReadNamingSettingsAsync(ct).ConfigureAwait(false)).Read(
                    bool? (now) => (!members.Movies || now?.Movies == enabled)
                        && (!members.Scenes || now?.Scenes == enabled)));

    public static SettingChange MediaManagement(SetupSetting setting, bool enabled)
        => new(
            (instance, ct) => instance.SetMediaManagementAsync(setting, enabled, ct),
            async (instance, ct) =>
                (await instance.ReadMediaManagementAsync(ct).ConfigureAwait(false)).Read(
                    bool? (now) =>
                    {
                        var stated = setting is SetupSetting.RenameFolders ? now.RenamesFolders : now.LinksIntoPlace;
                        return stated is null ? null : stated == enabled;
                    }));

    /// <summary>Sends the change and reads it back. Logs one line where it did not land.</summary>
    /// <remarks>
    /// An instance that drops the connection may still have taken the change, so that answers
    /// <see cref="SettingChangeOutcome.NotAnswered"/>, and so does one that drops it on the read
    /// back. An accepted change whose read back does not state the setting answers
    /// <see cref="SettingChangeOutcome.Done"/>.
    /// <para>
    /// Each write sends a whole resource it read just before, so two at once can undo each other. The
    /// background worker and any number of requests make them, and <paramref name="gate"/> puts them
    /// one after another.
    /// </para>
    /// </remarks>
    public Task<SettingChangeOutcome> ApplyAsync(
        SerialGate<SettingChange> gate,
        WhisparrInstance instance,
        SetupReadingHold setup,
        ILogger log,
        CancellationToken ct)
        => gate.RunAsync(this, (change, token) => change.ApplyAloneAsync(instance, setup, log, token), ct);

    private async Task<SettingChangeOutcome> ApplyAloneAsync(
        WhisparrInstance instance, SetupReadingHold setup, ILogger log, CancellationToken ct)
    {
        try
        {
            var answer = await _send(instance, ct).ConfigureAwait(false);
            if (!answer.Taken)
            {
                return NotTaken(answer);
            }

            var standing = await _stands(instance, ct).ConfigureAwait(false);
            if (standing.Outcome is WhisparrOutcome.NoAnswer)
            {
                return NotTaken(standing);
            }

            if (standing.Value is false)
            {
                NotChanged("accepted the change and kept its settings");
                return SettingChangeOutcome.Refused;
            }

            return SettingChangeOutcome.Done;
        }
        finally
        {
            setup.Drop();
        }

        SettingChangeOutcome NotTaken(WhisparrAnswer answer)
        {
            // The request that brought no answer has its own line already.
            if (answer.StatusCode is { } status)
            {
                NotChanged($"answered {status}");
            }

            return answer.NotAnswered ? SettingChangeOutcome.NotAnswered : SettingChangeOutcome.Refused;
        }

        void NotChanged(string reason)
            => WhisparrSyncLog.SettingNotChanged(log, instance.Binding.BaseAddress.Host, reason);
    }
}
