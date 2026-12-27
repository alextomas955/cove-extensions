using System.Data.Common;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Data;
using Cove.Extensions.Shared.Testing;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ResearchAfterScan.Tests.TestSupport;

/// <summary>The extension in Cove's own extension container, over a real Cove database.</summary>
internal sealed class CoveHost : IAsyncDisposable
{
    public const string RunType = "ext:com.alextomas955.researchafterscan:research";

    private static readonly JsonSerializerOptions ManifestJson = new() { PropertyNameCaseInsensitive = true };

    // The database is discarded when its last connection closes.
    private readonly SqliteConnection _keptOpen = Open();
    private readonly DbContextOptions<CoveContext> _database;
    private readonly ServiceProvider _cove;
    private readonly ExtensionServiceOverlay _overlay;
    private int _files;

    public CoveHost()
    {
        _database = Use(new DbContextOptionsBuilder<CoveContext>(), _keptOpen).Options;
        using (var db = NewContext())
        {
            db.Database.EnsureCreated();
        }

        Generate = new Generate(Jobs, NewContext);
        Research = new Research(Jobs, NewContext);

        ((IManifestAware)Extension).ApplyManifest(JsonSerializer.Deserialize<ExtensionManifestFile>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "extension.json")), ManifestJson)!);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<CoveContext>(options => Use(options, _keptOpen).AddInterceptors(new ReadsAsSystem()));
        services.AddScoped<DbContext>(scope => scope.GetRequiredService<CoveContext>());
        services.AddSingleton<ICurrentPrincipalAccessor, CurrentPrincipalAccessor>();
        services.AddSingleton(Configuration);
        services.AddSingleton<IJobService>(Jobs);
        services.AddSingleton<IGenerateService>(Generate);
        services.AddSingleton<IIdentifyService>(Research);
        _cove = services.BuildServiceProvider();
        _overlay = new ExtensionServiceOverlay(_cove, [.. services], null);
        _overlay.TryBuildProvider(
            Extension.Id,
            new WithoutWaits(Extension),
            new ExtensionContext
            {
                Configuration = new ConfigurationBuilder().Build(),
                DataDirectory = string.Empty,
                CoveVersion = string.Empty,
            },
            (_, failure) => throw new InvalidOperationException("The container was not built.", failure));
    }

    public global::ResearchAfterScan.ResearchAfterScan Extension { get; } = new();

    public RunningJobService Jobs { get; } = new();

    public Generate Generate { get; }

    public Research Research { get; }

    public CoveConfiguration Configuration { get; } = new()
    {
        Scraping = { MetadataServers = [new MetadataServerInstance { Endpoint = "https://example.org/graphql" }] },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromMinutes(1));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), limit.Token);
        }
    }

    /// <summary>Runs a scan to its end. The extension is called inside the exclusive scan job.</summary>
    /// <remarks>The scan carries an anonymous caller, to whom Cove shows no video.</remarks>
    public async Task ScanAsync()
    {
        var scan = Jobs.Enqueue("scan", "Scanning library", async (_, ct) =>
        {
            using var scope = _overlay.CreateScope(Extension.Id);
            scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>().Set(CovePrincipal.Anonymous());
            await Extension.ScanAsync(new ScanContext([], new NoProgress(), scope.ServiceProvider), ct);
        });
        await WaitUntilAsync(() => Jobs.GetJob(scan)!.Status is not (JobStatus.Pending or JobStatus.Running));
        Assert.Null(Jobs.GetJob(scan)!.Error);
    }

    /// <summary>Waits for the newest run to end.</summary>
    public async Task<JobInfo> RunEndAsync()
    {
        await WaitUntilAsync(() => Run.Info.Status != JobStatus.Running);
        return Run.Info;
    }

    public RunningJobService.Job Run => Jobs.OfType(RunType)[^1];

    /// <summary>Adds videos that a run takes, each after <paramref name="change"/>, and answers their ids.</summary>
    public async Task<List<int>> AddVideosAsync(int count, Action<Video>? change = null)
    {
        await using var db = NewContext();
        var folder = await db.Set<Folder>().FirstOrDefaultAsync(Ct) ?? new Folder { Path = "/library" };
        var videos = Enumerable.Range(0, count).Select(_ => new Video
        {
            Files =
            [
                new VideoFile
                {
                    Basename = $"{++_files}.mp4",
                    ParentFolder = folder,
                    Fingerprints = [new FileFingerprint { Type = "phash", Value = "a hash" }],
                },
            ],
        }).ToList();
        foreach (var video in videos)
        {
            change?.Invoke(video);
        }

        db.AddRange(videos);
        await db.SaveChangesAsync(Ct);
        return [.. videos.Select(video => video.Id).Order()];
    }

    public async Task<int> AddVideoAsync(Action<Video>? change = null) => (await AddVideosAsync(1, change))[0];

    public async Task<int> AddResearchedVideoAsync(string outcome)
    {
        var id = await AddVideoAsync();
        await using var db = NewContext();
        db.Add(new VideoMatchResult { VideoId = id, Outcome = outcome });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    public async ValueTask DisposeAsync()
    {
        if (Jobs.OfType(RunType).Count > 0)
        {
            Jobs.Cancel(Run.Info.Id);
            await WaitUntilAsync(() => Run.Info.Status != JobStatus.Running);
        }

        await _cove.DisposeAsync();
        await _keptOpen.DisposeAsync();
    }

    // No principal reads through it, so a case sees every stored row.
    private CoveContext NewContext() => new(_database);

    private static SqliteConnection Open()
    {
        var connection = CoveContextFactory.CreateConnection(
            $"Data Source=research-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
        connection.Open();
        return connection;
    }

    private static TBuilder Use<TBuilder>(TBuilder options, SqliteConnection database)
        where TBuilder : DbContextOptionsBuilder
    {
        options.UseSqlite(
            CoveContextFactory.CreateConnection(database.ConnectionString), contextOwnsConnection: true);
        return options;
    }

    private sealed class WithoutWaits(global::ResearchAfterScan.ResearchAfterScan shipped) : FullExtensionBase
    {
        public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
        {
            shipped.ConfigureServices(services, context);
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new ShortWaits()));
        }
    }

    // Cove adds its permission filters to the queries only on PostgreSQL, so here a read refuses instead.
    private sealed class ReadsAsSystem : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal(PrincipalKind.System, new CurrentPrincipalAccessor().Current?.Kind);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class ShortWaits : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
    }

    private sealed class NoProgress : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
        }
    }
}
