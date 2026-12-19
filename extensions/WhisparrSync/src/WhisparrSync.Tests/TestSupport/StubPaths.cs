using WhisparrSync.Import;

namespace WhisparrSync.Tests.TestSupport;

// A path is present at the size a case arranged for it, and absent otherwise.
internal sealed class StubPaths : IImportPathPort
{
    public Dictionary<string, long> Present { get; } = [];

    public int Probes { get; private set; }

    public ProbedPath Probe(string path)
    {
        Probes++;
        return Present.TryGetValue(path, out var size)
            ? new ProbedPath(true, size)
            : new ProbedPath(false, null);
    }
}
