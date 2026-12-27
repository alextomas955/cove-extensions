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

// Cancels the run during the first save. The save itself does not see the cancel.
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
