using Cove.Core.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingContainerResolutionTests : IAsyncLifetime
{
    private DbContext _db = null!;
    private SqliteConnection _connection = null!;

    public async ValueTask InitializeAsync()
        => (_db, _connection) = await CoveContextFactory.CreateSqliteContextAsync();

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Theory]
    [InlineData(typeof(ProviderCatalogueSource))]
    [InlineData(typeof(MissingPagePlanner))]
    [InlineData(typeof(IOwnedScenePort))]
    [InlineData(typeof(ProviderEndpointPort))]
    [InlineData(typeof(ProviderPacer))]
    public void EveryCatalogueServiceResolves(Type service)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.Null(Record.Exception(() => scope.ServiceProvider.GetRequiredService(service)));
    }

    // Pacing has to hold across concurrent requests. Held per scope, each request would spend a
    // full allowance of its own.
    [Fact]
    public void ThePacerIsOneInstanceAcrossScopes()
    {
        using var provider = BuildProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.Same(
            first.ServiceProvider.GetRequiredService<ProviderPacer>(),
            second.ServiceProvider.GetRequiredService<ProviderPacer>());
    }

    // One choice per request. Transient, each reader inside a request would start the
    // source read again and two arms of one request could answer against different
    // sources. Singleton, a host reconfigured between requests would keep the source the container
    // was built with.
    [Fact]
    public void TheChoiceIsOnePerScopeAndNotSharedBetweenScopes()
    {
        using var provider = BuildProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.Same(Chosen(first), Chosen(first));
        Assert.NotSame(Chosen(first), Chosen(second));
    }

    // The choice a source answers with is the one its own scope holds, so a catalogue read in one
    // arm of a request is the catalogue the other arm reads from.
    [Fact]
    public void ASourceAnswersTheCatalogueItsOwnScopeChose()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<ProviderCatalogueSource>();

        var first = source(MetadataSource.StashDb);
        var second = source(MetadataSource.StashDb);

        Assert.Same(first, second);
    }

    private static IProviderCatalogue Chosen(IServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<ProviderCatalogueSource>()(MetadataSource.StashDb);

    // Only the services this slice takes from outside it, so the test proves the slice's own
    // registrations are complete rather than another slice's.
    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new CoveConfiguration());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IJobService>(new RecordingJobService());
        services.AddScoped<BackgroundWork>();
        services.AddScoped(_ => _db);
        services.AddScoped(_ => new OptionsStore(new FakeStore(), NullLogger.Instance));
        services.AddScoped<IEntityIdentityPort>(
            services => new EntityIdentityPort(
                services.GetRequiredService<DbContext>(),
                services.GetRequiredService<OptionsStore>()));

        services.AddMissingProviders();
        services.AddMissingDerivation();

        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
