using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Renamer.Contracts;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class UnsupportedEntityTypeTests
{
    private const string Unsupported = "gallery";

    [Fact]
    public async Task PreviewAsync_AKindThisExtensionDoesNotRename_RefusesWithTheKindCode()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var ext = RenamerFixture.CreateWithStore();
        var principal = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);

        var result = await ext.PreviewAsync(
            new RenamerRequest(Unsupported, [1]), db, principal, default);

        var bad = Assert.IsType<BadRequestProblem>(Unwrap(result));
        Assert.Equal("UNSUPPORTED_ENTITY_TYPE", bad.Problem.Code);
    }

    [Fact]
    public async Task RenamerEnqueue_AKindThisExtensionDoesNotRename_RefusesAndDoesNotEnqueue()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService();
        var principal = FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite);

        var result = await ext.RenamerEnqueue(
            new RenamerRequest(Unsupported, [1]), principal, jobs,
            new RecordingAuthorizationService(), default);

        var bad = Assert.IsType<BadRequestProblem>(Unwrap(result));
        Assert.Equal("UNSUPPORTED_ENTITY_TYPE", bad.Problem.Code);
        Assert.Empty(jobs.Enqueued);
    }
}
