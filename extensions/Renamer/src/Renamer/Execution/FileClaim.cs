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

    private readonly string _path;

    private FileClaim(string path) => _path = path;

    // Null when another rename has the file.
    internal static FileClaim? TryTake(string path) => Claimed.TryAdd(path, 0) ? new FileClaim(path) : null;

    public void Dispose() => Claimed.TryRemove(_path, out _);
}
