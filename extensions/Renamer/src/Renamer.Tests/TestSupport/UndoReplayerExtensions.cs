using Renamer.Execution;

namespace Renamer.Tests.TestSupport;

public static class UndoReplayerExtensions
{
    // Leaves every row in the journal.
    public static Task<UndoReplayer.UndoRunResult> RevertAsync(
        this UndoReplayer replayer, RevertBatch batch, CancellationToken ct = default)
        => replayer.RevertAsync(batch, _ => Task.CompletedTask, ct);
}
