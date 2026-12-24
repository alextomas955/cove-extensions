using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Import;

// This is the one route Cove admits without a permission, so every assertion here is about what a
// caller who has not authenticated can reach. The ingest is the real one, so a path that hands the
// recording library nothing registered nothing.
public sealed class CallbackBodyTests : IDisposable
{
    private const string StoredSecret = "the-stored-secret";

    private const string DeliveredPath =
        "/data/lib2/moved-scene/2013-06-10 - La Pequena Fugitiva.mp4";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new ExtensionTables().HoldingSecret(StoredSecret);

    public void Dispose() => _tables.Dispose();

    [Theory]
    [InlineData("not-the-stored-secret")]
    [InlineData(null)]
    public async Task ASecretThatIsNotTheStoredOneIsRefusedWithoutTheBodyBeingRead(string? secret)
    {
        var library = Library();
        var body = new WatchedStream(Captured());

        var answered = await CallbackAsync(Request(body, secret), library);

        Assert.Equal(401, StatusOf(answered));
        Assert.Equal(0, body.BytesRead);
        Assert.False(body.WasRead, "the request body was read before the secret was compared");
        Assert.Empty(library.Imported);
    }

    // Concurrently rather than in sequence: the secret is read per request through a shared scope
    // factory, and a check that admitted one of two racing callers would pass a sequential test
    // unchanged.
    [Fact]
    public async Task TwoConcurrentWrongSecretDeliveriesAreBothRefusedAndNeitherReachesTheIngest()
    {
        var library = Library();
        await using var services = Container(library);

        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var bodies = new[] { new WatchedStream(Captured()), new WatchedStream(Captured()) };
        var answers = await Task.WhenAll(bodies.Select(async body =>
            (IResult)await global::WhisparrSync.WhisparrSync.CallbackAsync(
                Request(body, secret: "not-the-stored-secret"), scopes, NullLogger.Instance, TestCt)));

        Assert.All(answers, answered => Assert.Equal(401, StatusOf(answered)));
        Assert.All(bodies, body => Assert.False(body.WasRead));
        Assert.Empty(library.Imported);
    }

    // The bound is asserted on how much was read, not on the answer: a handler that read the whole
    // stream and then measured it would answer the same and have already paid the cost this cap exists
    // to avoid.
    [Fact]
    public async Task ABodyPastTheCapIsRefusedWithoutBeingMaterialised()
    {
        var library = Library();
        var cap = global::WhisparrSync.WhisparrSync.MaxCallbackBodyBytes;
        var oversized = new byte[cap * 4];
        Array.Fill(oversized, (byte)' ');
        var body = new WatchedStream(oversized);

        // No declared length, so the cap has to be enforced by the read itself rather than by a
        // header a caller controls.
        var answered = await CallbackAsync(Request(body, StoredSecret, declareLength: false), library);

        Assert.Equal(400, StatusOf(answered));
        Assert.True(
            body.BytesRead <= cap + 1,
            $"{body.BytesRead} bytes were read against a cap of {cap}");
        Assert.Empty(library.Imported);
    }

    [Fact]
    public async Task ADeclaredLengthPastTheCapIsRefusedBeforeTheStreamIsTouched()
    {
        var library = Library();
        var body = new WatchedStream(Captured());
        var request = Request(body, StoredSecret);
        request.Request.ContentLength = global::WhisparrSync.WhisparrSync.MaxCallbackBodyBytes + 1;

        var answered = await CallbackAsync(request, library);

        Assert.Equal(400, StatusOf(answered));
        Assert.False(body.WasRead);
        Assert.Empty(library.Imported);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"a string\"")]
    [InlineData("17")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task ABodyThatIsNotAJsonObjectIsRefused(string body)
    {
        var library = Library();

        var answered = await CallbackAsync(
            Request(new WatchedStream(Encoding.UTF8.GetBytes(body)), StoredSecret), library);

        Assert.Equal(400, StatusOf(answered));
        Assert.Empty(library.Imported);
    }

    // The JSON reader does not check the bytes inside a string, so an invalid sequence there parses
    // and only fails when the string is read.
    [Fact]
    public async Task ABodyThatIsNotValidUtf8IsRefused()
    {
        var library = Library();
        byte[] body = [.. "{\"eventType\":\"Do"u8, 0xFF, .. "wnload\"}"u8];

        var answered = await CallbackAsync(Request(new WatchedStream(body), StoredSecret), library);

        Assert.Equal(400, StatusOf(answered));
        Assert.Empty(library.Imported);
    }

    // The positive control for every refusal above: without it each 401 and 400 could equally mean the
    // handler refuses everything. The answer is asserted to disclose nothing about the filesystem.
    [Fact]
    public async Task AnAuthenticatedImportDeliveryReachesTheIngestAndTheAnswerNamesNoPath()
    {
        var library = Library();

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret), library);

        Assert.Equal(200, StatusOf(answered));
        var acknowledgement = ValueOf<ImportAcknowledgement>(answered);
        Assert.Equal(ImportEventOutcome.Accepted, acknowledgement.Outcome);
        Assert.Equal(CallbackSecretPosition.OutOfBand, acknowledgement.SecretPosition);

        Assert.Equal((DeliveredPath, (int?)null), Assert.Single(library.Imported));
        Assert.Equal(
            (1, "https://stashdb.org/graphql", "ddad979c-1e3f-4df1-9581-5c2c94923ffe"),
            Assert.Single(library.Stamped));
    }

    // Answered as accepted so Whisparr does not mark the notification failing. The webhook never
    // moves the backstop's mark, so the pass after the server is added takes the file in from
    // history.
    [Fact]
    public async Task ADeliveryWhileCoveHasNoMetadataServerIsAcceptedAndImportsNothing()
    {
        var library = Library();
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret),
            library,
            options,
            providers: new ProviderEndpointPort(null));

        Assert.Equal(ImportEventOutcome.Accepted, ValueOf<ImportAcknowledgement>(answered).Outcome);
        Assert.Empty(library.Imported);
        Assert.Empty(library.Stamped);
        Assert.Empty((await options.LoadAsync(TestCt)).InstanceSettings.ImportRefusals);
    }

    [Fact]
    public async Task AnEventTypeThisProductDoesNotActOnReachesNeitherTheIngestNorTheInstance()
    {
        var library = Library();
        var instance = new RecordingWhisparrClient().ReadingStashDb();
        var body = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(Captured()).Replace("\"Download\"", "\"Grab\"", StringComparison.Ordinal));

        var answered = await CallbackAsync(
            Request(new WatchedStream(body), StoredSecret), library, instance: instance);

        Assert.Equal(200, StatusOf(answered));
        Assert.Equal(ImportEventOutcome.Ignored, ValueOf<ImportAcknowledgement>(answered).Outcome);
        Assert.Empty(library.Imported);
        Assert.Empty(instance.Verbs);
    }

    // The event type is caller-chosen, so a line break in it would start a line of the caller's own
    // in the host's log.
    [Fact]
    public async Task AnIgnoredEventTypeIsLoggedOnOneLine()
    {
        var log = new CapturingLogger<CallbackBodyTests>();
        var body = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(Captured()).Replace(
                "\"Download\"",
                "\"Grab\\r\\n[2099-01-01 00:00:00.000 +00:00 ERR] Forged\\tline\"",
                StringComparison.Ordinal));

        var answered = await CallbackAsync(
            Request(new WatchedStream(body), StoredSecret), Library(), log: log);

        Assert.Equal(ImportEventOutcome.Ignored, ValueOf<ImportAcknowledgement>(answered).Outcome);
        Assert.Equal(
            "[WhisparrSync] Whisparr sent the event type Grab??[2099-01-01 00:00:00.000 +00:00 ERR] Forged?line, which this product does not act on",
            Assert.Single(log.Entries).Message);
    }

    [Fact]
    public async Task AnImportDeliveryRecordsItsSecretPositionAndArrivalTimeOnTheStoredConnection()
    {
        var library = Library();
        var options = await SeededAsync(storeConnection: true);

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret), library, options);

        Assert.Equal(200, StatusOf(answered));
        var stored = await options.LoadAsync(TestCt);
        Assert.Equal(CallbackSecretPosition.OutOfBand, stored.Connection?.LastCallbackSecretPosition);
        Assert.Equal(Now, stored.Connection?.LastImportAtUtc);
    }

    [Fact]
    public async Task ADeliveryCarryingItsSecretInTheAddressIsIngestedAndRecordedAsSuch()
    {
        var library = Library();
        var options = await SeededAsync(storeConnection: true);
        var request = Request(new WatchedStream(Captured()), secret: null);
        request.Request.QueryString = new QueryString($"?s={StoredSecret}");

        var answered = await CallbackAsync(request, library, options);

        Assert.Equal(200, StatusOf(answered));
        Assert.Equal(
            CallbackSecretPosition.Address, ValueOf<ImportAcknowledgement>(answered).SecretPosition);
        Assert.Single(library.Imported);
        var stored = await options.LoadAsync(TestCt);
        Assert.Equal(CallbackSecretPosition.Address, stored.Connection?.LastCallbackSecretPosition);
    }

    // Whisparr sends this when a Webhook connection is saved or its Test button is pressed. It proves
    // the address works and is not an import.
    [Fact]
    public async Task WhisparrsTestDeliveryRecordsItsSecretPositionAndNoImportTime()
    {
        var library = Library();
        var options = await SeededAsync(storeConnection: true);
        var body = Encoding.UTF8.GetBytes(
            """
            {"eventType":"Test","instanceName":"Whisparr","applicationUrl":"",
             "movie":{"id":1,"title":"Test Title","year":1970,"folderPath":"C:\\testpath",
                      "itemType":"Scene"},
             "remoteMovie":{"tmdbId":1234,"imdbId":"5678","title":"Test title","year":1970}}
            """);

        var answered = await CallbackAsync(Request(new WatchedStream(body), StoredSecret), library, options);

        Assert.Equal(ImportEventOutcome.Ignored, ValueOf<ImportAcknowledgement>(answered).Outcome);
        var stored = await options.LoadAsync(TestCt);
        Assert.Equal(CallbackSecretPosition.OutOfBand, stored.Connection?.LastCallbackSecretPosition);
        Assert.Null(stored.Connection?.LastImportAtUtc);
    }

    // There is nothing to record a position on and no instance to ask for its source, and refusing
    // the delivery over either would drop an import for the sake of a reading the settings page only
    // shows. The file is still registered, with no identifier to match on.
    [Fact]
    public async Task ADeliveryWithNoStoredConnectionRecordsNothingAndIsStillIngested()
    {
        var library = Library();
        var options = await SeededAsync(storeConnection: false);

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret),
            library,
            options,
            _tables.Credentials);

        Assert.Equal(200, StatusOf(answered));
        Assert.Equal((DeliveredPath, (int?)null), Assert.Single(library.Imported));
        Assert.Empty(library.Stamped);

        var stored = await options.LoadAsync(TestCt);
        Assert.Null(stored.Connection);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static byte[] Captured()
        => Encoding.UTF8.GetBytes(ProbeFixtures.Read("whisparr-v5-5.0.0.320-download-delivery.json"));

    private static async Task<OptionsStore> SeededAsync(bool storeConnection)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = storeConnection ? new WhisparrSyncConnection() : null,
            },
            TestCt);

        return options;
    }

    private async Task<IResult> CallbackAsync(
        HttpContext http,
        RecordingLibrary library,
        OptionsStore? options = null,
        CredentialPort? credentials = null,
        ProviderEndpointPort? providers = null,
        ILogger? log = null,
        RecordingWhisparrClient? instance = null)
    {
        await using var services = Container(library, options, credentials, providers, instance);
        return await global::WhisparrSync.WhisparrSync.CallbackAsync(
            http, services.GetRequiredService<IServiceScopeFactory>(), log ?? NullLogger.Instance, TestCt);
    }

    // The delivered file is present at the size the delivery reports, under a root the instance and
    // the library spell alike.
    private static RecordingLibrary Library() => new(reached: true, ["/data"]);

    // The instance answers which source it reads once per delivery, so each container is handed a
    // client queued for one read.
    private ServiceProvider Container(
        RecordingLibrary library,
        OptionsStore? options = null,
        CredentialPort? credentials = null,
        ProviderEndpointPort? providers = null,
        RecordingWhisparrClient? instance = null)
        => new ServiceCollection()
            .AddScoped(_ => _tables.Secrets)
            .AddScoped(_ => options ?? new OptionsStore(new FakeStore(), NullLogger.Instance))
            .AddScoped(services => new WhisparrAccess(
                services.GetRequiredService<OptionsStore>(),
                credentials ?? ExtensionTables.HoldingTheTestInstance(),
                TestWhisparrClient.SourceOf(
                    instance ?? new RecordingWhisparrClient().ReadingStashDb()),
                new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
                SetupHolds.HoldingNothing(),
                NullLogger.Instance))
            .AddSingleton(new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance))
            .AddSingleton<TimeProvider>(new FixedClock(Now))
            .AddScoped(services => new ImportCore(
                InstanceRoots.Of("/data"),
                library,
                new ImportFilesystem(new PresentPaths(2000000), new InMemoryTreeLinks()),
                new OptionsWriting(
                    services.GetRequiredService<OptionsStore>(),
                    services.GetRequiredService<OptionsWriteGate>()),
                ImportCores.FollowingUp(new FollowUpScanCoalescer(TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance)),
                providers ?? TestProviderCatalogues.EverySource(),
                NullLogger.Instance))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    private static DefaultHttpContext Request(
        Stream body,
        string? secret,
        bool declareLength = true)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = HttpMethods.Post;
        http.Request.ContentType = "application/json";
        http.Request.Body = body;
        if (declareLength && body.CanSeek)
        {
            http.Request.ContentLength = body.Length;
        }

        if (secret is not null)
        {
            http.Request.Headers[NotificationPort.SecretHeaderName] = secret;
        }

        return http;
    }

    // The ordering assertion cannot be made on the handler's answer: a handler that read the body and
    // then compared the secret answers a wrong secret exactly as this one does.
    private sealed class WatchedStream(byte[] contents) : Stream
    {
        private int _position;

        public int BytesRead { get; private set; }

        public bool WasRead => BytesRead > 0;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => contents.Length;

        public override long Position
        {
            get => _position;
            set => _position = (int)value;
        }

        // Written out rather than derived from MemoryStream, which routes its span read back
        // through Read(byte[], int, int) on a derived type. One read then counted twice, and a
        // bound asserted on that number would have been reading its own arithmetic.
        public override int Read(byte[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = Math.Min(buffer.Length, contents.Length - _position);
            contents.AsSpan(_position, read).CopyTo(buffer);
            _position += read;
            BytesRead += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default)
            => new(Read(buffer.Span));

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
