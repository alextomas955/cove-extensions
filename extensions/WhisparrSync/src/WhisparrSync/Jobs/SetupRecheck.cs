using Cove.Core.Auth;
using WhisparrSync.Connection;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Reads the setup again when a job starts.</summary>
/// <remarks>
/// A job can start long after the request the setup gate let through. With the hard-link setting
/// turned off in between, Whisparr would copy every attached file in full and the job would report
/// success. So this takes a fresh reading, never the held one.
/// </remarks>
internal sealed class SetupRecheck(SetupReadingHold hold)
{
    /// <summary>
    /// The address that was checked, for a job that searches. Throws also while downloads are paused,
    /// before anything is read for the search.
    /// </summary>
    internal async Task<string?> RequireForSearchAsync(
        CovePrincipal? caller, IJobProgress progress, CancellationToken ct)
    {
        var reading = await hold.FreshAsync(ct).ConfigureAwait(false);
        var refused = (reading.View.Ready, reading.View.DownloadsPaused) switch
        {
            (false, _) => SetupGate.NothingChangedSentence + " " + SetupGate.IncompleteSentence(reading.View),
            (true, true) => RunRefusal.SearchWhilePaused(caller),
            (true, false) => null,
        };
        return refused is null ? reading.Address : throw RunReport.NothingDone(refused, progress);
    }

    /// <summary>
    /// Why the setup keeps the job from its work, or null, and the address that was checked. The
    /// job passes the address on, so that it acts on no other Whisparr.
    /// </summary>
    internal async Task<(string? Refused, string? CheckedAddress)> ReadAsync(CancellationToken ct)
    {
        var reading = await hold.FreshAsync(ct).ConfigureAwait(false);

        return (
            reading.View.Ready ? null : SetupGate.IncompleteSentence(reading.View),
            reading.Address);
    }

    /// <summary>
    /// Why a run must not go on to link files in <paramref name="target"/>, or null. The part before
    /// can take long enough for a setting to change.
    /// </summary>
    internal async Task<string?> LinkingRefusalAsync(WhisparrTarget target, CancellationToken ct)
    {
        var (refused, checkedAddress) = await ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            return refused;
        }

        return WhisparrBinding.IsSameAddress(checkedAddress, target.Binding.BaseAddress.ToString())
            ? null
            : ConnectionChangedException.Reason;
    }

    /// <summary>
    /// The address that was checked. Throws where the setup keeps the job from its work, so Cove
    /// shows the job as failed.
    /// </summary>
    internal async Task<string?> RequireAsync(
        IJobProgress progress, CancellationToken ct, string nothingDone = SetupGate.NothingChangedSentence)
    {
        var (refused, checkedAddress) = await ReadAsync(ct).ConfigureAwait(false);
        return refused is null
            ? checkedAddress
            : throw RunReport.NothingDone(nothingDone + " " + refused, progress);
    }
}
