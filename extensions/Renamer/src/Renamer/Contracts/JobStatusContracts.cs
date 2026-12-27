using System.Text.Json.Serialization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;

namespace Renamer.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamerJobState
{
    Pending,

    Running,

    Completed,

    Failed,

    /// <summary>Also when Cove shut down.</summary>
    Cancelled,
}

/// <remarks>
/// <c>Progress</c> runs from 0 to 1. <c>EtaSeconds</c> is null until Cove has an estimate. Cove's
/// <c>Type</c> and <c>Description</c> are left out, because they name the extension.
/// </remarks>
public sealed record RenamerJobStatus(
    string Id,
    RenamerJobState Status,
    double Progress,
    string? SubTask,
    string? Error,
    double? EtaSeconds)
{
    public static RenamerJobStatus From(JobInfo job) => new(
        job.Id,
        StateFor(job.Status),
        job.Progress,
        job.SubTask,
        job.Error,
        job.EtaSeconds);

    // No discard arm, so a status that Cove adds fails the build. The settings page reads an unknown status as
    // still running and would wait forever.
    private static RenamerJobState StateFor(JobStatus status) => status switch
    {
        JobStatus.Pending => RenamerJobState.Pending,
        JobStatus.Running => RenamerJobState.Running,
        JobStatus.Completed => RenamerJobState.Completed,
        JobStatus.Failed => RenamerJobState.Failed,
        JobStatus.Cancelled => RenamerJobState.Cancelled,
    };
}
