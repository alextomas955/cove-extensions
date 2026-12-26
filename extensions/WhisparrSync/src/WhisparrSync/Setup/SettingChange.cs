using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>One change to the settings of an instance, and the read that says whether it stands.</summary>
internal sealed class SettingChange
{
    private readonly Func<WhisparrInstance, CancellationToken, Task<WhisparrResponse>> _send;

    // Null where the settings could not be read back.
    private readonly Func<WhisparrInstance, CancellationToken, Task<bool?>> _stands;

    private SettingChange(
        Func<WhisparrInstance, CancellationToken, Task<WhisparrResponse>> send,
        Func<WhisparrInstance, CancellationToken, Task<bool?>> stands)
    {
        _send = send;
        _stands = stands;
    }

    public static SettingChange Renaming(RenamingFlags members, bool enabled)
        => new(
            (instance, ct) => instance.SetRenamingAsync(members, enabled, ct),
            async (instance, ct) => RenamingFlags.In(
                (await instance.ReadNamingSettingsAsync(ct).ConfigureAwait(false)).Body) is { } read
                    ? (!members.Movies || read.Movies == enabled)
                        && (!members.Scenes || read.Scenes == enabled)
                    : null);

    public static SettingChange MediaManagement(string member, bool enabled)
        => new(
            (instance, ct) => instance.SetMediaManagementAsync(member, enabled, ct),
            async (instance, ct) => WhisparrPayloadReader.ObjectIn(
                (await instance.ReadMediaManagementAsync(ct).ConfigureAwait(false)).Body) is { } read
                && WhisparrPayloadReader.Flag(read, member) is { } now
                    ? now == enabled
                    : null);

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
        SerialGate<SettingChange> gate, WhisparrAccess whisparr, WhisparrBinding binding, CancellationToken ct)
        => gate.RunAsync(this, (change, token) => change.ApplyAloneAsync(whisparr, binding, token), ct);

    private async Task<SettingChangeOutcome> ApplyAloneAsync(
        WhisparrAccess whisparr, WhisparrBinding binding, CancellationToken ct)
    {
        var instance = whisparr.Instances(binding);
        try
        {
            var answer = await _send(instance, ct).ConfigureAwait(false);
            if (answer.Outcome() is not MonitorRefusalKind.None)
            {
                NotChanged($"answered {answer.StatusCode}");
                return WhisparrResponse.NotAnswered(answer)
                    ? SettingChangeOutcome.NotAnswered
                    : SettingChangeOutcome.Refused;
            }

            if (await _stands(instance, ct).ConfigureAwait(false) is false)
            {
                NotChanged("accepted the change and kept its settings");
                return SettingChangeOutcome.Refused;
            }

            return SettingChangeOutcome.Done;
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            NotChanged(WhisparrSyncLog.Classify(failure));
            return SettingChangeOutcome.NotAnswered;
        }
        finally
        {
            whisparr.Setup.Drop();
        }

        void NotChanged(string reason)
            => WhisparrSyncLog.SettingNotChanged(whisparr.Log, binding.BaseAddress.Host, reason);
    }
}
