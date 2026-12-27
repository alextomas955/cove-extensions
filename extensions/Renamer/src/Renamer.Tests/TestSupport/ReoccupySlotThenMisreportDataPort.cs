using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Planner;

namespace Renamer.Tests.TestSupport;

// Takes the old name after the save, so the rollback cannot put the file back.
internal sealed class ReoccupySlotThenMisreportDataPort(DbContext db, string slot)
    : CoveRenamerDataPort(db)
{
    public override async Task<string> ApplyAndSaveAsync(
        RenamerFileMutation mutation, CancellationToken ct = default)
    {
        string recomputed = await base.ApplyAndSaveAsync(mutation, ct);
        await File.WriteAllTextAsync(slot, "intruder bytes re-occupying the slot", ct);
        return recomputed + ".WRONG";
    }
}
