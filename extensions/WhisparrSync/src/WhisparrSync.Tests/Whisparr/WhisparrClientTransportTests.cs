using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.Invariants;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// What every request to Whisparr is held to: how often it is sent, where a redirect may take it, and
// how much of an answer is read. Most requests go through the generated client. The queue, the lists
// that are read as they arrive and a few writes are put together by hand, so a rule is driven through
// both. The last cases open a real socket, because what they measure is the framework's own answer.
public sealed class WhisparrClientTransportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("scene/1", "movie")]
    [InlineData("entity/studio/1/missing", "studio/" + ExampleLibrary.Studio + "/works")]
    public async Task AReadThatGotNoAnswerIsSentASecondTime(string below, string route)
    {
        await using var host = await StartAsync(held: true);
        var lost = false;
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (lost || !sent.Is(HttpMethod.Get, route))
            {
                return null;
            }

            lost = true;
            return WhisparrDouble.Lost();
        };

        var view = await host.GetAsync<JsonNode>(below);

        Assert.Equal("none", view["refusal"]!.GetValue<string>());
        Assert.Equal(2, host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, route)));
    }

    [Fact]
    public async Task AReadThatWasRefusedIsNotSentAgain()
    {
        await using var host = await StartAsync(held: true);
        AnswerWith(host, "movie", () => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        await host.GetAsync<SceneDetailView>("scene/1");

        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "movie"));
    }

    // Whisparr did what it was asked and the answer was lost on the way. Sent again, an add is made
    // twice and a search downloads twice.
    [Theory]
    [InlineData(false, "scene/1/add", "POST movie")]
    [InlineData(false, "entity/studio/1/missing/track", "POST studio")]
    [InlineData(false, "entity/performer/1/missing/track", "POST performer")]
    [InlineData(true, "entity/studio/1/unmonitor", "PUT studio/editor")]
    [InlineData(true, "scene/1/unmonitor", "PATCH movie/4")]
    [InlineData(true, "scene/1/exclude", "POST exclusions")]
    [InlineData(true, "scene/1/search", "POST command")]
    [InlineData(true, "entity/studio/1/search-all-monitored", "POST command")]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.NoAutoRetriedGrab)]
    public async Task AWriteWhoseAnswerWasLostIsNotSentAgain(bool held, string below, string write)
    {
        await using var host = await StartAsync(held);
        host.Whisparr.AnsweringAfter = sent => sent.ToString() == write
            ? WhisparrDouble.Lost()
            : null;

        // The add of a studio or performer needs the way. The other routes do not read it.
        using var answered = await host.Http.PostAsJsonAsync(host.Route(below), new { mode = "trackOnly" }, Ct);

        Assert.Single(host.Whisparr.Requests, sent => sent.ToString() == write);
    }

    [Theory]
    [InlineData("movie", HttpStatusCode.MovedPermanently)]
    [InlineData("movie", HttpStatusCode.TemporaryRedirect)]
    [InlineData("queue", HttpStatusCode.TemporaryRedirect)]
    public async Task TheKeyIsNotSentToAnotherHostAnAnswerNames(string route, HttpStatusCode status)
    {
        await using var host = await StartAsync(held: true);
        AnswerWith(host, route, () => Redirect(status, "http://elsewhere:6969/api/v5/" + route));

        await host.GetAsync<SceneDetailView>("scene/1");

        Assert.All(host.Whisparr.Requests, sent => Assert.Equal("whisparr", sent.Address.Host));
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, route));
    }

    // A proxy in front of Whisparr asks for the encrypted address this way.
    [Fact]
    public async Task AReadSentToTheEncryptedAddressOfTheSameHostIsFollowed()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Answering = sent => sent.Route == "movie" && sent.Address.Scheme == Uri.UriSchemeHttp
            ? Redirect(HttpStatusCode.MovedPermanently, "https://whisparr" + sent.Address.PathAndQuery)
            : null;

        Assert.Equal(WhisparrEntityState.Monitored, (await host.GetAsync<SceneDetailView>("scene/1")).State);
    }

    // Whisparr answers an address that leaves out its URL base this way.
    [Fact]
    public async Task AWriteSentToTheUrlBaseOfTheSameWhisparrKeepsItsMethodAndBody()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.Answering = sent => sent switch
        {
            { Address.AbsolutePath: "/whisparr/api/v5/notification/1" }
                => WhisparrDouble.Json(HttpStatusCode.Accepted, sent.Body!),
            _ when sent.Is(HttpMethod.Put, "notification/1")
                => Redirect(HttpStatusCode.TemporaryRedirect, "/whisparr/api/v5/notification/1"),
            _ => null,
        };

        await host.PostAsync<CallbackView>("callback/register");

        var sent = host.Whisparr.Writes.TakeLast(2).ToList();
        Assert.Equal("PUT /whisparr/api/v5/notification/1", sent[1].ToString());
        Assert.Equal(sent[0].Body, sent[1].Body);
    }

    // The answer would arrive whole a second time as well, so it is not asked for again.
    [Fact]
    public async Task AnAnswerPastTheLimitIsSaidToBeTooLargeAndIsAskedForOnce()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Studios[0]["overview"] = new string('o', (int)WhisparrTransport.MaxResponseBytes);

        var view = await host.GetAsync<EntityMonitoringView>("entity/studio/1/monitoring");

        Assert.Equal((MonitorRefusalKind.AnswerTooLargeToRead, null), (view.Refusal, view.Present));
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "studio/" + ExampleLibrary.Studio));
        Assert.Single(
            host.Log.Lines,
            line => line.Message.Contains("whisparr was larger than", StringComparison.Ordinal));
    }

    // Shortened to the limit, the answer would no longer be JSON. Here it is whole, so read past the
    // limit it would show the download.
    [Fact]
    public async Task TheLimitHoldsForARequestPutTogetherByHandToo()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.Queue.Add(Downloading(host));
        Assert.NotNull((await host.GetAsync<SceneDetailView>("scene/1")).Download);

        host.Whisparr.Queue[0]!["title"] = new string('t', (int)WhisparrTransport.MaxResponseBytes);

        Assert.Null((await host.GetAsync<SceneDetailView>("scene/1")).Download);
    }

    // Left in place, the mark is not JSON, and the answer would read as one that says nothing. The name
    // is not ASCII, so its bytes and its characters are not as many.
    [Fact]
    public async Task AnAnswerWithAByteOrderMarkIsReadWholeWithoutIt()
    {
        await using var host = await StartAsync(held: true);
        host.Whisparr.QualityProfiles[0]!["name"] = "Mélodie";
        host.Whisparr.Queue.Add(Downloading(host));
        var queue = new JsonObject { ["records"] = host.Whisparr.Queue.DeepClone() };
        host.Whisparr.Answering = sent => sent.ToString() switch
        {
            "GET qualityprofile" => Marked(host.Whisparr.QualityProfiles),
            "GET queue" => Marked(queue),
            _ => null,
        };

        var view = await host.GetAsync<SceneDetailView>("scene/1");

        Assert.Equal("Mélodie", view.QualityProfileName);
        Assert.Equal(SceneDownloadStage.Downloading, view.Download?.Stage);

        static HttpResponseMessage Marked(JsonNode body) => new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(body.ToJsonString())]),
        };
    }

    // The framework throws where such an answer is read as text.
    [Theory]
    [InlineData("movie")]
    [InlineData("queue")]
    public async Task AnAnswerInAnUnknownCharacterSetSaysNothingAndIsLogged(string route)
    {
        await using var host = await StartAsync(held: true);
        AnswerWith(host, route, () => WhisparrDouble.InAnUnknownCharacterSet());

        var view = await host.GetAsync<SceneDetailView>("scene/1");

        Assert.Equal(
            route == "movie" ? SceneRefusalKind.DidNotReachWhisparr : SceneRefusalKind.None, view.Refusal);
        Assert.Contains(
            host.Log.Lines,
            line => line.Message.Contains("character set", StringComparison.Ordinal)
                && line.Message.Contains("whisparr", StringComparison.Ordinal));
    }

    // Whisparr took the add, whatever can be read of what it said about it.
    [Fact]
    public async Task AWriteAnsweredInAnUnknownCharacterSetIsStillAWriteThatWasTaken()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.AnsweringAfter = sent => sent.Is(HttpMethod.Post, "movie")
            ? WhisparrDouble.InAnUnknownCharacterSet(HttpStatusCode.Created)
            : null;

        var said = await host.PostAsync<JsonNode>("scene/1/add");

        Assert.Equal("none", said["refusal"]!.GetValue<string>());
        Assert.Single(host.Whisparr.Scenes);
    }

    // Every request goes through the same few clients of the container. An address or a key one of them
    // held on to would send the next request to the wrong Whisparr.
    [Fact]
    public async Task EachRequestGoesToItsOwnAddressWithItsOwnKeyOverOneConnectionPool()
    {
        using var whisparr = new WhisparrDouble { Answering = _ => WhisparrDouble.Json(HttpStatusCode.OK, "{}") };
        var pools = 0;
        await using var shipped = Shipped(() =>
        {
            pools++;
            return whisparr;
        });
        var transport = shipped.GetRequiredService<WhisparrTransport>();
        (string, string)[] asked = [("one", "a"), ("two", "b"), ("one", "c"), ("one", "a")];

        foreach (var (host, key) in asked)
        {
            await transport.ReadStatusAsync(new WhisparrBinding(new Uri($"http://{host}:6969"), key), Ct);
        }

        Assert.Equal(asked, whisparr.Requests.Select(sent => (sent.Address.Host, sent.ApiKey!)));
        Assert.Equal(1, pools);
    }

    [Fact]
    public async Task APortNothingListensOnIsUnreachable()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = $"http://{listener.LocalEndpoint}";
        listener.Stop();
        await using var shipped = Shipped();

        var view = await new ConnectionTester(
                shipped.GetRequiredService<WhisparrTransport>(), NullLogger<ConnectionTester>.Instance)
            .TestAsync(address, WhisparrDouble.ApiKey, Ct);

        Assert.Equal(ConnectionFailureKind.Unreachable, view.Kind);
    }

    // Followed by the framework, a 301 turns the POST into a GET, and the list the GET is answered with
    // is a success.
    [Fact]
    public async Task AWriteAnsweredWithAMoveIsRefusedRatherThanReportedAsDone()
    {
        await using var server = new OneAnswerServer(
            "HTTP/1.1 301 Moved Permanently\r\nLocation: /whisparr/api/v5/notification\r\n"
                + "Content-Length: 0\r\nConnection: close\r\n\r\n");
        await using var shipped = Shipped();

        var answered = await PostAsync(shipped, server.Address, WhisparrTransport.RequestTimeout);

        Assert.Equal((301, MonitorRefusalKind.InstanceRefused), (answered.StatusCode, answered.Outcome()));
    }

    // Behind a reverse proxy Whisparr is served below a path, which a person types with or without the
    // last slash. The generated client puts its addresses together itself.
    [Theory]
    [InlineData("http://proxy/whisparr")]
    [InlineData("http://proxy/whisparr/")]
    public async Task EachRequestGoesBelowTheUrlBaseOfWhisparr(string address)
    {
        using var whisparr = new WhisparrDouble { Answering = _ => WhisparrDouble.Json(HttpStatusCode.OK, "{}") };
        await using var shipped = Shipped(() => whisparr);

        await shipped.GetRequiredService<WhisparrTransport>()
            .ReadStatusAsync(new WhisparrBinding(new Uri(address), WhisparrDouble.ApiKey), Ct);
        await PostAsync(shipped, new Uri(address), WhisparrTransport.RequestTimeout);

        Assert.Equal(
            ["/whisparr/api/v5/system/status", "/whisparr/api/v5/notification"],
            whisparr.Requests.Select(sent => sent.Address.AbsolutePath));
    }

    [Fact]
    public async Task ABodyThatEndsBeforeItsDeclaredLengthIsAFailureThatIsContained()
    {
        await using var server = new OneAnswerServer(
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100000\r\n\r\n[{\"id\":1}]");
        await using var shipped = Shipped();

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => shipped.GetRequiredService<WhisparrTransport>()
            .ReadStatusAsync(new WhisparrBinding(server.Address, WhisparrDouble.ApiKey), Ct));

        Assert.IsAssignableFrom<IOException>(failure.InnerException);
        Assert.True(OutboundFailure.Contained(failure, Ct));
    }

    // The cause tells this limit from the caller's own token.
    [Fact]
    public async Task ABodyThatStallsAfterItsHeadersIsGivenUpOnInTheTimeOfItsRequest()
    {
        await using var server = new OneAnswerServer(
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100000\r\n\r\n", keepOpen: true);
        await using var shipped = Shipped();

        var failure = await Assert.ThrowsAsync<TaskCanceledException>(
            () => PostAsync(shipped, server.Address, TimeSpan.FromMilliseconds(100))
                .WaitAsync(WhisparrSyncHost.Budget, Ct));

        Assert.IsType<TimeoutException>(failure.InnerException);
    }

    // The client's own limit ends with the headers of an answer that is read as it arrives.
    [Fact]
    public async Task AListThatStallsAfterItsHeadersIsGivenUpOnInTheTimeOfItsRequest()
    {
        await using var server = new OneAnswerServer(
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100000\r\n\r\n[", keepOpen: true);
        await using var shipped = Shipped();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => shipped.GetRequiredService<WhisparrTransport>()
                .StreamAsync(
                    new WhisparrBinding(server.Address, WhisparrDouble.ApiKey),
                    "api/v5/command",
                    TimeSpan.FromMilliseconds(100),
                    static (answer, ct) => answer.Content.ReadAsStringAsync(ct),
                    Ct)
                .WaitAsync(WhisparrSyncHost.Budget, Ct));
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool held)
    {
        var host = await ExampleLibrary.StartAsync(held);
        host.Whisparr.Forget();
        return host;
    }

    private static void AnswerWith(WhisparrSyncHost host, string route, Func<HttpResponseMessage> answer)
        => host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route) ? answer() : null;

    private static HttpResponseMessage Redirect(HttpStatusCode status, string location)
    {
        var answer = new HttpResponseMessage(status) { Content = new StringContent("") };
        answer.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        return answer;
    }

    private static JsonObject Downloading(WhisparrSyncHost host) => new()
    {
        ["movieId"] = host.Whisparr.Scenes[0]["id"]!.DeepClone(),
        ["status"] = "downloading",
        ["size"] = 1000,
        ["sizeleft"] = 550,
    };

    // The limits and the handler a user's requests go through, down to the socket where no network is named.
    private static ServiceProvider Shipped(Func<HttpMessageHandler>? network = null)
    {
        var services = new ServiceCollection();
        WhisparrTransport.Register(services);
        if (network is not null)
        {
            services.AddHttpClient(WhisparrTransport.BoundedClient).ConfigurePrimaryHttpMessageHandler(network);
        }

        return services.BuildServiceProvider();
    }

    private static Task<WhisparrResponse> PostAsync(IServiceProvider shipped, Uri address, TimeSpan budget)
        => shipped.GetRequiredService<WhisparrTransport>().SendAsync(
            new WhisparrBinding(address, WhisparrDouble.ApiKey),
            HttpMethod.Post,
            "api/v5/notification",
            new JsonObject(),
            budget,
            Ct);

    // Gives each connection the same bytes, and closes it after them unless it is kept open.
    private sealed class OneAnswerServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _ended = new();
        private readonly Task _served;

        public OneAnswerServer(string answer, bool keepOpen = false)
        {
            _listener.Start();
            Address = new Uri($"http://{_listener.LocalEndpoint}");
            _served = ServeAsync(Encoding.ASCII.GetBytes(answer), keepOpen);
        }

        public Uri Address { get; }

        public async ValueTask DisposeAsync()
        {
            await _ended.CancelAsync();
            await _served.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _listener.Stop();
            _ended.Dispose();
        }

        private async Task ServeAsync(byte[] answer, bool keepOpen)
        {
            while (!_ended.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_ended.Token);
                await using var stream = client.GetStream();
                _ = await stream.ReadAsync(new byte[8192], _ended.Token);
                await stream.WriteAsync(answer, _ended.Token);
                if (keepOpen)
                {
                    await Task.Delay(Timeout.Infinite, _ended.Token);
                }
            }
        }
    }
}
