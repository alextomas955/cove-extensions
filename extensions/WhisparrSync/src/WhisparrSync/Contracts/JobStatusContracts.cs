using System.Text.Json.Serialization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

public sealed record JobEnqueued(string JobId);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum BulkJobState
{
    Pending,

    Running,

    Completed,

    Failed,

    /// <summary>Cancelled, a shutdown of Cove included.</summary>
    Cancelled,
}

/// <summary>
/// Progress of one run of this extension. A job of another extension is answered as not found, so
/// this carries neither <c>Type</c> nor <c>Description</c>.
/// </summary>
/// <remarks>
/// The counts are applied, refused by Whisparr, and passed over by this extension. A run that links
/// files or monitors scenes after its own work counts that step as one more, refused where it left
/// something undone. A run that looks for its scenes in the library counts that as one more too,
/// passed over where it left a scene unchecked. A run that only links files, or that adds the library's scenes of one studio
/// or performer, reports only a refused count, and only where it left something undone.
/// <para>
/// A run that counts entities is <c>Failed</c> where every one of them failed. A run that only
/// links files is <c>Completed</c> even where it linked none. A <c>Failed</c> or <c>Cancelled</c>
/// run counts only the entities it finished, so its counts can be null or zero. <c>Summary</c> then
/// says what happened, or <c>Error</c> where there is no summary.
/// </para>
/// </remarks>
public sealed record BulkJobStatus(
    BulkJobState Status,
    string? Error,
    string? Summary,
    int? EntitiesApplied,
    int? EntitiesRefused,
    int? EntitiesPassedOver)
{
    public static BulkJobStatus From(JobInfo job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new BulkJobStatus(
            StateFor(job.Status),
            job.Error,
            job.Summary,
            job.UnitsSucceeded,
            job.UnitsFailed,
            job.UnitsSkipped);
    }

    // A status that Cove adds throws here, because a poller would not know it.
    private static BulkJobState StateFor(JobStatus status) => status switch
    {
        JobStatus.Pending => BulkJobState.Pending,
        JobStatus.Running => BulkJobState.Running,
        JobStatus.Completed => BulkJobState.Completed,
        JobStatus.Failed => BulkJobState.Failed,
        JobStatus.Cancelled => BulkJobState.Cancelled,
        _ => throw new ArgumentOutOfRangeException(
            nameof(status), status, "The host reports a job status this product has no wire state for."),
    };
}
