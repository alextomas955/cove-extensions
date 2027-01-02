using Cove.Core.Interfaces;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ResearchAfterScan;

public sealed partial class ResearchAfterScan : FullExtensionBase
{
    private IJobService? _jobs;
    private string? _runId;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ResearchRun>();
    }

    /// <summary>Starts a run for the videos without a match, unless one is active.</summary>
    /// <remarks>
    /// Cove calls this inside its exclusive scan job. The run waits for a Generate job, which starts only
    /// after the scan job has ended, so waiting for the run here would block Cove's job queue for good.
    /// </remarks>
    public override async Task ScanAsync(ScanContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        _jobs = services.GetRequiredService<IJobService>();
        if (_runId is not null && _jobs.GetJob(_runId)?.Status is JobStatus.Pending or JobStatus.Running)
        {
            return;
        }

        // Without a server, Research stores "no candidates" for every video, and no later run would take them.
        var run = services.GetRequiredService<ResearchRun>();
        if (run.MetadataServers().Count == 0)
        {
            var logger = services.GetRequiredService<ILogger<ResearchAfterScan>>();
            LogNoMetadataServer(logger);
            return;
        }

        if (await run.NewestVideoAsync(ct) is { } newest)
        {
            _runId = _jobs.Enqueue(
                $"ext:{Id}:research",
                $"[{Name}] Research unmatched videos",
                (progress, stopping) => run.RunAsync(newest, progress, stopping),
                exclusive: false);
        }
    }

    public override Task ShutdownAsync(CancellationToken ct = default)
    {
        if (_runId is not null)
        {
            _jobs?.Cancel(_runId);
        }

        return base.ShutdownAsync(ct);
    }

    [LoggerMessage(
        EventId = 3100, Level = LogLevel.Information,
        Message = "[ResearchAfterScan] Research did not start, because Cove has no metadata server")]
    private static partial void LogNoMetadataServer(ILogger logger);
}
