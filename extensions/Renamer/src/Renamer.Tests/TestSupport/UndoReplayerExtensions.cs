using Renamer.Execution;

namespace Renamer.Tests.TestSupport;

public static class UndoReplayerExtensions
{
    // Replays without retiring a row, for a case whose subject is the files.
    public static Task<UndoReplayer.UndoRunResult> RevertAsync(
        this UndoReplayer replayer, RevertBatch batch, CancellationToken ct = default)
        => replayer.RevertAsync(batch, _ => Task.CompletedTask, ct);
}
