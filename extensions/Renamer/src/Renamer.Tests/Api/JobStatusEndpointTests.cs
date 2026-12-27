using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Renamer.Contracts;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class JobStatusEndpointTests
{
    private const string OwnScanJob = "ext:com.alextomas955.renamer:scan-library";
    private const string ForeignJob = "ext:com.example.other:its-own-work";

    private static JobInfo Job(string id, string type, JobStatus status, double progress = 0.5) => new(
        Id: id,
        Type: type,
        Description: "[Renamer] Scan library",
        Status: status,
        Progress: progress,
        SubTask: "Scanning library… 3/9",
        StartedAt: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        CompletedAt: null,
        Error: null,
        EtaSeconds: 12.5);

    private static RenamerJobStatus OkView(IResult result)
        => Assert.IsType<Ok<RenamerJobStatus>>(Unwrap(result)).Value!;

    private static FakePrincipalAccessor Reader => FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);

    private static JobOwner OwnerOfReader => JobOwner.FromPrincipal(Reader.Current)!;

    [Fact]
    public void ReadPermissionAndOwnJob_ReturnsTheRunsProgress()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(Job("job-1", OwnScanJob, JobStatus.Running), OwnerOfReader);

        var view = OkView(ext.JobStatus("job-1", Reader, jobs));

        Assert.Equal("job-1", view.Id);
        Assert.Equal(RenamerJobState.Running, view.Status);
        Assert.Equal(0.5, view.Progress);
        Assert.Equal("Scanning library… 3/9", view.SubTask);
        Assert.Null(view.Error);
        Assert.Equal(12.5, view.EtaSeconds);
    }

    [Fact]
    public void JobOwnedByAnotherExtension_IsNotFound_NotForbidden()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(Job("job-2", ForeignJob, JobStatus.Running), OwnerOfReader);

        var result = ext.JobStatus("job-2", Reader, jobs);

        // Not a 403, which would confirm that the id names a real job.
        Assert.IsType<NotFound>(Unwrap(result));
    }

    [Fact]
    public void UnknownJobId_IsNotFound()
    {
        var ext = RenamerFixture.CreateWithStore();
        // With no job at all the owner check refuses first, and the id is never compared.
        var jobs = new RecordingJobService(Job("job-7", OwnScanJob, JobStatus.Running), OwnerOfReader);

        Assert.IsType<NotFound>(Unwrap(ext.JobStatus("no-such-job", Reader, jobs)));
    }

    [Fact]
    public void AJobStartedByAnotherPrincipal_IsNotFound()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(
            Job("job-4", OwnScanJob, JobStatus.Running), new JobOwner("user:999"));

        Assert.IsType<NotFound>(Unwrap(ext.JobStatus("job-4", Reader, jobs)));
    }

    [Fact]
    public void AJobWithNoOwner_IsNotFoundToACallerTheHostNames()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(Job("job-5", OwnScanJob, JobStatus.Running));

        Assert.IsType<NotFound>(Unwrap(ext.JobStatus("job-5", Reader, jobs)));
    }

    // With authentication off every caller is one System principal, for which JobOwner names no owner. A
    // lookup by owner would then refuse the only user there is.
    [Fact]
    public void WithNoOwnerAtEitherEnd_TheRunIsStillReadable()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(Job("job-6", OwnScanJob, JobStatus.Running));

        var bypass = new FakePrincipalAccessor();
        bypass.Set(new CovePrincipal
        {
            UserId = 1,
            Username = "owner",
            // The kind makes JobOwner decline, whatever the user id is.
            Kind = PrincipalKind.System,
            Roles = new HashSet<string>(),
            Permissions = new HashSet<string> { Permissions.VideosRead },
        });
        Assert.Null(JobOwner.FromPrincipal(bypass.Current));

        Assert.Equal("job-6", OkView(ext.JobStatus("job-6", bypass, jobs)).Id);
    }

    [Theory]
    [InlineData(JobStatus.Pending, RenamerJobState.Pending)]
    [InlineData(JobStatus.Running, RenamerJobState.Running)]
    [InlineData(JobStatus.Completed, RenamerJobState.Completed)]
    [InlineData(JobStatus.Failed, RenamerJobState.Failed)]
    [InlineData(JobStatus.Cancelled, RenamerJobState.Cancelled)]
    public void EveryHostStatus_MapsToItsOwnWireState(JobStatus host, RenamerJobState expected)
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService(Job("job-3", OwnScanJob, host), OwnerOfReader);

        Assert.Equal(expected, OkView(ext.JobStatus("job-3", Reader, jobs)).Status);
    }
}
