using WhisparrSync.Setup;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Reads the setup again when a job starts.</summary>
/// <remarks>
/// A job can start long after the request the setup gate let through. With the hard-link setting
/// turned off in between, Whisparr would copy every attached file in full and the job would report
/// success. So this takes a fresh reading and never the held one. The address is the one the reading
/// describes, which the job passes on so that it acts on no other instance.
/// </remarks>
internal sealed class SetupRecheck(SetupReadingHold hold)
{
    /// <summary>Why the setup keeps the job from its work, or null, and the address that was checked.</summary>
    internal async Task<(string? Refused, string? CheckedAddress)> ReadAsync(CancellationToken ct)
    {
        var reading = await hold.FreshAsync(ct).ConfigureAwait(false);

        return (
            reading.View.Ready ? null : SetupGate.IncompleteSentence(reading.View),
            reading.Address);
    }

    /// <summary>The address that was checked, for a job that a person pressed.</summary>
    /// <remarks>Throws where the setup keeps the job from its work, so Cove shows the job as failed.</remarks>
    internal async Task<string?> RequireAsync(
        IJobProgress progress, CancellationToken ct, string nothingDone = SetupGate.NothingChangedSentence)
    {
        var (refused, checkedAddress) = await ReadAsync(ct).ConfigureAwait(false);
        return refused is null
            ? checkedAddress
            : throw RunReport.NothingDone(nothingDone + " " + refused, progress);
    }
}
