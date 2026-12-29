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

    // Before the first header, Whisparr makes the whole list of a large studio, opens a file to read its
    // picture size, counts the scenes of each performer again, and lists a folder of the library.
    [Fact]
    public async Task WhatWhisparrWorksOnBeforeItAnswersIsGivenTheLongTime()
        => Assert.Equal(
            Enumerable.Repeat(WhisparrTransport.LibraryReadTimeout, 4),
            await LimitsOf(async whisparr =>
            {
                await whisparr.ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, ExampleLibrary.Studio, Ct);
                await whisparr.ReadFileAsync("/data/scene.mp4", Ct);
                await whisparr.ListPerformersAsync([1], Ct);
                await whisparr.ReadInstanceFileAsync("/data/scene.mp4", Ct);
            }));

    private static async Task<IEnumerable<TimeSpan>> LimitsOf(Func<WhisparrInstance, Task> ask)
    {
        using var whisparr = new WhisparrDouble { Answering = _ => WhisparrDouble.Json(HttpStatusCode.OK, "[]") };
        var clients = new RecordingClientFactory(whisparr);
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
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
