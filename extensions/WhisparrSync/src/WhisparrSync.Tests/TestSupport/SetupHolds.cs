using WhisparrSync.Setup;

namespace WhisparrSync.Tests.TestSupport;

// A hold that has taken no reading, so it says no instance is unreachable. A reading asked of it
// throws rather than answering one the case did not state.
internal static class SetupHolds
{
    public static SetupReadingHold HoldingNothing()
        => new(
            (_, _) => throw new InvalidOperationException(
                "Unexpected setup reading. Configure one explicitly."),
            TimeProvider.System);
}
