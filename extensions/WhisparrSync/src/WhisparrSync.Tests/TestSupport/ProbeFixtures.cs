namespace WhisparrSync.Tests.TestSupport;

// Each document is recorded from the service or the build its file name states, and says itself
// where something was taken out. Use them as inputs only: an expectation computed from one would
// agree with it whatever it said.
internal static class ProbeFixtures
{
    internal static string Read(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, fileName);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"{fileName} is not next to the test assembly ({path}). It reaches the test output "
                    + "through this project's TestSupport/Fixtures copy rule, so that copy has been dropped.");
        }

        return File.ReadAllText(path);
    }
}
