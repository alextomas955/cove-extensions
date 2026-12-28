using Cove.Core.Interfaces;

namespace WhisparrSync.Tests.TestSupport;

// Disposed is kept beside Outcome because Cove removes a completed unit's state only on disposal,
// so a run that disposes none leaves an entry per entity in Cove's memory.
public sealed record ReportedUnit(
    string UnitId,
    JobUnitOutcome? Outcome,
    string? Message = null,
    bool Disposed = false);

internal sealed class RecordingJobProgress : IJobProgress
{
    public List<ReportedUnit> Units { get; } = [];

    public List<(double Fraction, string? SubTask)> Reports { get; } = [];

    // A list, because Cove refuses a second declaration and one made after the first unit starts.
    public List<int> DeclaredUnitCounts { get; } = [];

    // Cove keeps the summary on the job, and writes the unit line over the last report.
    public List<string> Summaries { get; } = [];

    // Cove writes its own count of the units over the summary each time a unit starts or completes.
    public bool SummaryWasOverwritten { get; private set; }

    public void Report(double progress, string? subTask = null) => Reports.Add((progress, subTask));

    public void SetSummary(string summary)
    {
        Summaries.Add(summary);
        SummaryWasOverwritten = false;
    }

    public void DeclareUnitCount(int totalUnits) => DeclaredUnitCounts.Add(totalUnits);

    // Cove keeps a unit that was not completed, and goes on with it where it is started again.
    public IJobUnit StartUnit(string unitId, string? label = null)
    {
        var open = Units.FindIndex(one => one.UnitId == unitId && one.Outcome is null);

        // Cove shows the units of a job against the count it declared, such as 5 of 4.
        Assert.True(
            open >= 0 || DeclaredUnitCounts is not [.., var declared] || Units.Count < declared,
            $"The unit {unitId} is more than the job declared.");
        SummaryWasOverwritten = Summaries.Count > 0;
        var unit = new RecordedUnit();
        if (open < 0)
        {
            Units.Add(new ReportedUnit(unitId, null));
        }

        var index = open < 0 ? Units.Count - 1 : open;
        unit.OnComplete = (outcome, message) =>
            Units[index] = Units[index] with { Outcome = outcome, Message = message };
        unit.OnDispose = () => Units[index] = Units[index] with { Disposed = true };
        return unit;
    }

    private sealed class RecordedUnit : IJobUnit
    {
        public JobUnitOutcome? Outcome { get; private set; }

        public Action<JobUnitOutcome, string?>? OnComplete { get; set; }

        public Action? OnDispose { get; set; }

        public void Report(double progress, string? message = null)
        {
        }

        public void Complete(JobUnitOutcome outcome, string? message = null)
        {
            if (Outcome is not null)
            {
                return;
            }

            Outcome = outcome;
            OnComplete?.Invoke(outcome, message);
        }

        public void Dispose() => OnDispose?.Invoke();
    }
}
