using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.AspNetCore.Routing;
using Renamer.Contracts;
using Renamer.Jobs;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Api;

// Drives Renamer's real minimal-API transport boundary over HTTP: MapEndpoints is mounted in an
// in-process WebApplication/TestServer. Pins what every route declares to Cove, and that a
// representative response round-trips its DTO.
public sealed class TransportSmokeTests
{
    private const string Base = TransportHost.BaseRoute;

    // Written apart from the registration on purpose. A handler does not repeat the check, so a route that
    // declares too little lets a caller in and nothing else here fails.
    [Fact]
    public async Task EveryMountedRoute_DeclaresThePermissionWrittenDownForIt()
    {
        const string anyRead = "Any of videos.read, images.read, audios.read, texts.read";
        const string anyWrite = "Any of videos.write, images.write, audios.write, texts.write";
        const string configure = "All of extensions.configure";

        await using var host = await TransportHost.BootAsync(FakePrincipalAccessor.None());

        Assert.Equal(
            new[]
            {
                $"GET /job-status/{{jobId}}: {anyRead}",
                $"GET /last-batch: {anyRead}",
                $"GET /last-library-rename/{{runId}}: {anyRead}",
                $"GET /last-scan/{{runId}}: {anyRead}",
                $"GET /library-paths: {anyRead}",
                $"GET /options: {configure}",
                $"GET /orphaned-rules: {anyRead}",
                $"POST /preview-sample: {anyRead}",
                $"POST /preview: {anyRead}",
                $"POST /renamer-library: {anyWrite}",
                $"POST /renamer: {anyWrite}",
                $"POST /scan-library: {anyRead}",
                $"POST /scan-rows: {anyRead}",
                $"POST /undo: {anyWrite}",
                $"PUT /options: {configure}",
            }.Order(StringComparer.Ordinal),
            host.Endpoints.Select(Declared).Order(StringComparer.Ordinal));
    }

    private static string Declared(RouteEndpoint route)
    {
        var method = Assert.Single(route.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods);
        var path = route.RoutePattern.RawText!.Replace(Base, "", StringComparison.Ordinal);
        var gates = route.Metadata.GetOrderedMetadata<CovePermissionRequirementMetadata>()
            .Select(gate => $"{gate.Mode} of {string.Join(", ", gate.Permissions)}");
        return $"{method} {path}: {string.Join(" and ", gates)}";
    }

    [Fact]
    public async Task LastBatch_Authorized_RoundTripsToSummary()
    {
        await using var host = await TransportHost.BootAsync(FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var resp = await host.Client.GetAsync(Base + "/last-batch");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        // Read as the raw body: the Web deserializer ignores case, and false is what a missing member
        // reads as, so a typed read would pass on a PascalCase or an empty body.
        var json = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"hasBatch\":false", json, StringComparison.Ordinal);
        Assert.Contains("\"remainingCount\":0", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"HasBatch\":", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LastScan_WritesTheCountsInCamelCase()
    {
        var principals = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);
        var store = new FakeStore();
        await store.SetAsync(
            RunSummaryStore.ScanKey,
            JsonSerializer.Serialize(
                SeededScanSummary(JobOwner.FromPrincipal(principals.Current)?.Key),
                JsonSerializerOptions.Web));

        await using var host = await TransportHost.BootAsync(principals, store);

        var resp = await host.Client.GetAsync(Base + "/last-scan/" + SmokeRunId);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        Assert.Equal(
            """{"totalFiles":1,"willChange":0,"attention":0,"noChange":1}""",
            await resp.Content.ReadAsStringAsync());
    }

    // A numeric enum is the defect the converter on the type prevents: the panel looks each value up by
    // its name.
    [Fact]
    public async Task PreviewSample_WritesItsFlagsAsCamelCaseStrings()
    {
        await using var host = await TransportHost.BootAsync(FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var resp = await host.Client.PostAsJsonAsync(
            Base + "/preview-sample", new { options = new { requiredFields = new[] { "videoCodec" } } });

        Assert.Contains(
            "\"flags\":[\"gatingSkip\"]", await resp.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private const string SmokeRunId = "smoke-run";

    // Built from the records directly rather than through the planner: these cases are about the
    // bytes on the way out.
    private static ScanSummary SeededScanSummary(string? ownerKey) => new(
        ScanSummary.CurrentSchemaVersion,
        RunId: SmokeRunId,
        OwnerKey: ownerKey,
        Kinds: [new ScanKindSummary(RenamerFileKind.Video, [new ScanStatusCount(RenamerStatus.NoOp, 1)])]);
}
