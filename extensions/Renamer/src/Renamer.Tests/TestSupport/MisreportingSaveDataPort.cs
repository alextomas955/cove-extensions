using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Planner;

namespace Renamer.Tests.TestSupport;

// Commits the first save and reports a path the file is not at. Later saves report the truth.
internal sealed class MisreportingSaveDataPort(DbContext db) : CoveRenamerDataPort(db)
{
    private int _saves;

    public override async Task<string> ApplyAndSaveAsync(
        RenamerFileMutation mutation, CancellationToken ct = default)
    {
        string recomputed = await base.ApplyAndSaveAsync(mutation, ct);
        return ++_saves == 1 ? recomputed + ".WRONG" : recomputed;
    }
}
