using Cove.Plugins;

namespace Renamer.Jobs;

/// <summary>Reports a run's progress in bytes, and counts every other step as the bytes copied in its time.</summary>
/// <remarks>
/// Cove works out the time left from how fast the progress rises. A count of files or items would mislead it: one
/// file can take a thousand times longer than another, and most items of a library need no rename.
/// </remarks>
internal sealed class RunProgress(IJobProgress inner, int items)
{
    // About what a hard drive copies in the time of one step.
    private const long ItemPlanned = 64 * 1024;
    private const long FileRenamed = 4 * 1024 * 1024;

    // Files move in parallel, and Cove's progress sink is not known to be thread-safe.
    private readonly Lock _gate = new();
    private int _counted;
    private long _total;
    private long _done;

    /// <summary>One item was planned to learn what the run has to do. Files are in bytes to copy, or 0.</summary>
    /// <remarks>Reports no share, so that Cove shows no time left before the total is known.</remarks>
    public void Count(IEnumerable<long> files)
    {
        lock (_gate)
        {
            _counted++;
            // The run plans the item once more.
            _total += 2 * ItemPlanned;
            foreach (long bytes in files)
            {
                _total += WorkOf(bytes);
            }

            inner.Report(0d, $"Planning {_counted}/{items}...");
        }
    }

    // Cove shows the last message until the next one.
    public void CountingDone() => Add(_counted * ItemPlanned, "Renaming files...");

    public void Planned() => Add(ItemPlanned);

    public FileProgress StartFile(long bytesToCopy) => new(this, WorkOf(bytesToCopy));

    private static long WorkOf(long bytesToCopy) => FileRenamed + bytesToCopy;

    // Never reports 100 percent. The job's own last message does.
    private void Add(long work, string? message = null)
    {
        lock (_gate)
        {
            _done += work;
            double share = (double)_done / _total;
            if (share < 1d)
            {
                inner.Report(share, message);
            }
        }
    }

    internal sealed class FileProgress(RunProgress run, long work)
    {
        private long _left = work;

        // A copy can be more than was counted, such as one that is put back or whose size changed.
        public void Copied(long bytes)
        {
            long counted = Math.Min(bytes, _left);
            _left -= counted;
            run.Add(counted);
        }

        public void Done() => Copied(_left);
    }
}
