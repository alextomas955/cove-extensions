using WhisparrSync.Import;

namespace WhisparrSync.Tests.TestSupport;

// Every path the ingest probes is present at one size, as a file the instance really placed is. A
// case can make the probe of one path, or of every path, raise instead, or name a path that is not
// there.
internal sealed class PresentPaths(long? size = null) : IImportPathPort
{
    private readonly Dictionary<string, Exception> _raised = new(StringComparer.Ordinal);
    private Exception? _raisedForEverything;

    public HashSet<string> Absent { get; } = new(StringComparer.Ordinal);

    public void ThrowFor(string path, Exception failure) => _raised[path] = failure;

    public void ThrowForEverything(Exception failure) => _raisedForEverything = failure;

    public ProbedPath Probe(string path)
    {
        if ((_raisedForEverything ?? _raised.GetValueOrDefault(path)) is { } failure)
        {
            throw failure;
        }

        return Absent.Contains(path) ? new ProbedPath(false, null) : new ProbedPath(true, size);
    }
}
