using System.Text.Json.Serialization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>The job id an enqueue answered with.</summary>
public sealed record JobEnqueued(string JobId);

/// <summary>Where one of this extension's own runs has got to.</summary>
/// <remarks>
/// Declared here rather than reusing the host's own state, because this is a wire type and its
/// spelling is part of this extension's contract.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum BulkJobState
{
    /// <summary>Queued, not yet started.</summary>
    Pending,

    /// <summary>Started and not yet finished.</summary>
    Running,

    /// <summary>Finished, having had its turn at every selected entity.</summary>
    Completed,

    /// <summary>Stopped on an error the host named.</summary>
    Failed,

    /// <summary>Stopped because it was cancelled, host shutdown included.</summary>
    Cancelled,
}

/// <summary>One read of a bulk run's progress, served by this extension rather than by the host.</summary>
/// <remarks>
/// This extension serves it so that a poller reads it through a generated type and client, and so that
/// a job of another extension is not found. It carries only what a poller reads, and never the host's
/// <c>Type</c> or <c>Description</c>: those name the owning extension, and a caller that cannot be told
/// a foreign job exists must not be handed its identity either.
/// <para>
/// The three entity counts are applied, refused by the instance, and passed over for a reason of this
/// product's own. A run that links files or monitors scenes after its own work counts that step as one
/// more, refused where it left something undone. A run that only links files, or that adds the
/// library's scenes of one studio or performer, reports a refused count alone, and only where it left
/// something undone.
/// </para>
/// <para>
/// A run that counts entities is <c>Failed</c>, not <c>Completed</c>, where every one of them failed. A
/// run that only links files completes with its refused count, even where it linked none. A
/// <c>Failed</c> or <c>Cancelled</c> run counts only the entities it finished, so its counts can be
/// null or zero. <c>Summary</c> then says what happened, or <c>Error</c> where there is no summary.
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
    /// <summary>Projects a host <see cref="JobInfo"/> onto this contract.</summary>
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

    // A status added to the host's enum throws here rather than reaching a poller as a value it was
    // never told about.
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
