using System.Collections.Concurrent;
using Renamer.Planner;

namespace Renamer.Execution;

// A rename job, an auto-rename and an undo can run at once, and a copy to another drive takes minutes. Each takes
// this before the last read of the record and keeps it until the new path is saved, because the old file can stay on
// disk after a move. Without it, two of them would each copy the file under a name of its own.
internal sealed class FileClaim : IDisposable
{
    internal const string Refused = "the file is in use: another rename is moving it";

    private static readonly ConcurrentDictionary<string, byte> Claimed = new(PathOps.PathComparer);

    private readonly List<string> _paths = [];

    // Null when another rename has one of the paths.
    internal static FileClaim? TryTake(params string[] paths)
    {
        var claim = new FileClaim();
        foreach (var path in paths.Distinct(PathOps.PathComparer))
        {
            if (!Claimed.TryAdd(path, 0))
            {
                claim.Dispose();
                return null;
            }

            claim._paths.Add(path);
        }

        return claim;
    }

    public void Dispose()
    {
        foreach (var path in _paths)
        {
            Claimed.TryRemove(path, out _);
        }
    }
}
