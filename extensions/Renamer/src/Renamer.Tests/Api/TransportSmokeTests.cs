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
        const string paths = "All of files.read";

        await using var host = await TransportHost.BootAsync(FakePrincipalAccessor.None());

        Assert.Equal(
            new[]
            {
                $"GET /job-status/{{jobId}}: {anyRead}",
                $"GET /last-batch: {anyRead}",
                $"GET /last-library-rename/{{runId}}: {anyRead}",
                $"GET /last-scan/{{runId}}: {anyRead}",
                $"GET /library-paths: {anyRead} and {paths}",
                $"GET /options: {configure} and {paths}",
                $"GET /orphaned-rules: {anyRead}",
                $"POST /preview-sample: {anyRead}",
                $"POST /preview: {anyRead} and {paths}",
                $"POST /renamer-library: {anyWrite}",
                $"POST /renamer: {anyWrite}",
                $"POST /scan-library: {anyRead} and {paths}",
                $"POST /scan-rows: {anyRead} and {paths}",
                $"POST /undo: {anyWrite} and {paths}",
                $"PUT /options: {configure} and {paths}",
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

        // The raw text. The Web deserializer ignores case and reads a missing member as false.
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

    private static ScanSummary SeededScanSummary(string? ownerKey) => new(
        ScanSummary.CurrentSchemaVersion,
        RunId: SmokeRunId,
        OwnerKey: ownerKey,
        Kinds: [new ScanKindSummary(RenamerFileKind.Video, [new ScanStatusCount(RenamerStatus.NoOp, 1)])]);
}
