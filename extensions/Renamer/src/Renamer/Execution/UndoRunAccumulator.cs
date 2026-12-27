using Renamer.Contracts;

namespace Renamer.Execution;

// Adds up the pages of an undo. Only a sample of the entries is kept, so the answer does not grow with the
// number of files.
public sealed class UndoRunAccumulator
{
    // Limits what the answer describes, not what an undo restores.
    public const int MaxSampleEntries = 20;

    private readonly List<UndoEntryError> _failedSample = [];
    private readonly List<UndoEntryError> _skippedSample = [];
    private readonly List<UndoEntryWarning> _warningSample = [];

    private int _undone;
    private int _failedCount;
    private int _skippedCount;
    private int _warningCount;

    public void Add(UndoReplayer.UndoRunResult run)
    {
        ArgumentNullException.ThrowIfNull(run);

        _undone += run.Undone;

        _failedCount += run.Failed.Count;
        SampleStops(_failedSample, run.Failed);

        _skippedCount += run.Skipped.Count;
        SampleStops(_skippedSample, run.Skipped);

        _warningCount += run.Warnings.Count;
        for (int i = 0; i < run.Warnings.Count && _warningSample.Count < MaxSampleEntries; i++)
        {
            _warningSample.Add(new UndoEntryWarning(run.Warnings[i].FileId, run.Warnings[i].Detail));
        }
    }

    public UndoResult ToResult() => new(
        _undone,
        _failedCount,
        [.. _failedSample],
        _skippedCount,
        [.. _skippedSample],
        _warningCount,
        [.. _warningSample]);

    private static void SampleStops(
        List<UndoEntryError> sample, IReadOnlyList<UndoReplayer.UndoFailure> stopped)
    {
        for (int i = 0; i < stopped.Count && sample.Count < MaxSampleEntries; i++)
        {
            sample.Add(new UndoEntryError(
                stopped[i].FileId, stopped[i].OldPath, stopped[i].NewPath, stopped[i].Reason));
        }
    }
}
