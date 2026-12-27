namespace Renamer.Tests.TestSupport;

// The name of the copy is random, so a test can learn it only from the mover's seam after the copy.
internal static class InFlightCopies
{
    public static Func<string, CancellationToken, Task> Recorder(List<string> minted) =>
        (inFlight, _) =>
        {
            minted.Add(inFlight);
            return Task.CompletedTask;
        };

    public static void AssertAllRemoved(List<string> minted, string because)
    {
        Assert.NotEmpty(minted);
        foreach (var path in minted)
        {
            Assert.False(File.Exists(path), $"{because}: {path}");
        }
    }
}
