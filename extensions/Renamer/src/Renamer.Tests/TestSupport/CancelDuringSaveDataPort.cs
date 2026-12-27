using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Planner;

namespace Renamer.Tests.TestSupport;

public enum SaveEnd
{
    Commits,
    Refused,
    CommitsAnotherPath,
}

// Cancels the run while the first save is in flight, after the disk move. The save itself does not see
// the cancel, so what is under test is only the work that follows it.
internal sealed class CancelDuringSaveDataPort(DbContext db, CancellationTokenSource run, SaveEnd end)
    : CoveRenamerDataPort(db)
{
    private bool _cancelled;

    public override async Task<string> ApplyAndSaveAsync(
        RenamerFileMutation mutation, CancellationToken ct = default)
    {
        if (_cancelled)
        {
            return await base.ApplyAndSaveAsync(mutation, ct);
        }

        _cancelled = true;
        await run.CancelAsync();
        if (end == SaveEnd.Refused)
        {
            throw new InvalidOperationException("forced save failure");
        }

        string recomputed = await base.ApplyAndSaveAsync(mutation, CancellationToken.None);
        return end == SaveEnd.CommitsAnotherPath ? recomputed + ".WRONG" : recomputed;
    }
}
