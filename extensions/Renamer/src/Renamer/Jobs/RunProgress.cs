using Cove.Plugins;

namespace Renamer.Jobs;

/// <summary>Reports a run's progress in bytes, and counts every other step as the bytes copied in its time.</summary>
/// <remarks>
/// Cove works out the time left from how fast the progress rises. A count of files or items would mislead it: one
/// file can take a thousand times longer than another, and most items of a library need no rename.
/// </remarks>
internal sealed class RunProgress(IJobProgress inner)
{
    // About what a hard drive copies in the time of one step.
    private const long ItemPlanned = 64 * 1024;
    private const long FileRenamed = 4 * 1024 * 1024;

    // The check after a copy mostly reads from the system's cache, much faster than a drive. It counts for more
    // than that takes, because a file too large for the cache is read from the drive.
    private const int CheckedPerCopied = 4;

    // Files move in parallel, and Cove's progress sink is not known to be thread-safe.
    private readonly Lock _gate = new();
    private int _counted;
    private long _total;
    private long _done;

    // The part of the total that was not counted before the run.
    private long _found;

    /// <summary>One item was planned to learn what the run has to do. Files are in bytes to copy, or 0.</summary>
    /// <remarks>Reports no share, so that Cove shows no time left before the total is known.</remarks>
    public void Count(IEnumerable<long> files)
    {
        lock (_gate)
        {
            _counted++;
            _total += ItemPlanned;
            foreach (long bytes in files)
            {
                _total += WorkOf(bytes);
            }

            inner.Report(0d, $"Checked {_counted} item{(_counted == 1 ? "" : "s")} so far");
        }
    }

    /// <summary>The work counted so far, without the counting itself.</summary>
    public long Counted
    {
        get
        {
            lock (_gate)
            {
                return _total;
            }
        }
    }

    public void CountingDone()
    {
        lock (_gate)
        {
            _total += _counted * ItemPlanned;
            Add(_counted * ItemPlanned);
        }
    }

    /// <summary>
    /// The run is past everything that <see cref="Counted"/> held at this value, also what it left out.
    /// </summary>
    public void Passed(long counted)
    {
        lock (_gate)
        {
            Add(Math.Max(0, counted + (_counted * ItemPlanned) + _found - _done));
        }
    }

    public void Planned() => Add(ItemPlanned);

    /// <summary>A chunk was planned to run. Files are in bytes to copy, or 0.</summary>
    /// <param name="planned">Every file that was to be renamed.</param>
    /// <param name="acting">Those that are not refused.</param>
    public void Selected(IEnumerable<long> planned, IEnumerable<long> acting)
    {
        long toDo = acting.Sum(WorkOf);
        lock (_gate)
        {
            _done += planned.Sum(WorkOf) - toDo;
            // The library can have more to rename than when it was counted.
            Found(Math.Max(0, toDo - (_total - _done)));
        }
    }

    public FileProgress StartFile(long bytesToCopy) => new(this, WorkOf(bytesToCopy) - FileRenamed);

    private static long WorkOf(long bytesToCopy) => FileRenamed + bytesToCopy + (bytesToCopy / CheckedPerCopied);

    private void Found(long work)
    {
        _total += work;
        _found += work;
    }

    // Never reports 100 percent. The job's own last message does.
    private void Add(long work)
    {
        lock (_gate)
        {
            _done += work;
            double share = (double)_done / _total;
            if (share < 1d)
            {
                inner.Report(share);
            }
        }
    }

    internal sealed class FileProgress(RunProgress run, long copyWork)
    {
        private long _left = copyWork;

        // More can be copied than was counted: a sidecar file, or a file that is put back. It is found work, so
        // that the progress still rises and nobody takes the run for a stopped one.
        public void Copied(long bytes)
        {
            long counted = Math.Min(bytes, _left);
            _left -= counted;
            lock (run._gate)
            {
                run.Found(bytes - counted);
                run.Add(bytes);
            }
        }

        public void Checked(long bytes) => Copied(bytes / CheckedPerCopied);

        public void Done() => run.Add(_left + FileRenamed);
    }
}
