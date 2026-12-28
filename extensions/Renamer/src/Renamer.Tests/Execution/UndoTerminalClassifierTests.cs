using Renamer.Execution;

namespace Renamer.Tests.Execution;

public sealed class UndoTerminalClassifierTests
{
    [Fact]
    public void ExactlyOneReasonIsTerminal_AndItIsTheFileLeavingTheLibrary()
    {
        // A wrong "final" deletes the user's only record of the old path. A wrong "retry" costs one row that the
        // retention window removes.
        var terminal = Enum.GetValues<UndoStopReason>().Where(UndoTerminalClassifier.IsTerminal);

        Assert.Equal([UndoStopReason.FileNoLongerInLibrary], terminal);
    }
}
