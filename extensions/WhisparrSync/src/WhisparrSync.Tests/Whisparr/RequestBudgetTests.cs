using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// How long a request waits is read from the client it was sent through, because to wait it out would
// take minutes.
public sealed class RequestBudgetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // With the long limit it would wait minutes on a Whisparr that had already stopped answering.
    [Fact]
    public async Task ReadingOneStudioWaitsTheShortTime()
        => Assert.Equal(
            [WhisparrTransport.RequestTimeout],
            await LimitsOf(whisparr => whisparr.ReadEntityAsync(WhisparrEntityKind.Studio, ExampleLibrary.Studio, Ct)));

    // Whisparr sends the first header of a large studio's list only once it has made all of it.
    [Fact]
    public async Task ReadingTheScenesOfAStudioWaitsTheLongTime()
        => Assert.Equal(
            [WhisparrTransport.LibraryReadTimeout],
            await LimitsOf(whisparr => whisparr.ReadEntityCatalogueAsync(
                WhisparrEntityKind.Studio, ExampleLibrary.Studio, Ct)));

    private static async Task<IEnumerable<TimeSpan>> LimitsOf(Func<WhisparrInstance, Task> ask)
    {
        using var whisparr = new WhisparrDouble { Answering = _ => WhisparrDouble.Json(HttpStatusCode.OK, "[]") };
        var clients = new RecordingClientFactory(whisparr);
        var services = new ServiceCollection();
        WhisparrTransport.Register(services);
        services.Replace(ServiceDescriptor.Singleton<IHttpClientFactory>(clients));
        await using var shipped = services.BuildServiceProvider();

        await ask(new WhisparrInstance(
            new WhisparrBinding(new Uri(WhisparrDouble.Address), WhisparrDouble.ApiKey),
            shipped.GetRequiredService<WhisparrTransport>(),
            NullLogger.Instance));

        return clients.Made.Select(client => client.Timeout);
    }

    private sealed class RecordingClientFactory(HttpMessageHandler network) : IHttpClientFactory
    {
        public List<HttpClient> Made { get; } = [];

        public HttpClient CreateClient(string name)
        {
            var client = new HttpClient(network, disposeHandler: false);
            Made.Add(client);
            return client;
        }
    }
}
