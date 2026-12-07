using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Import;

// This is the one route Cove admits without a permission, so every assertion here is about what a
// caller who has not authenticated can reach. A path that reaches no call on the recording core
// reached the ingest not at all.
public sealed class CallbackBodyTests
{
    private const string StoredSecret = "the-stored-secret";

    [Theory]
    [InlineData("not-the-stored-secret")]
    [InlineData(null)]
    public async Task ASecretThatIsNotTheStoredOneIsRefusedWithoutTheBodyBeingRead(string? secret)
    {
        var core = new RecordingImportCore();
        var body = new WatchedStream(Captured());

        var answered = await CallbackAsync(Request(body, secret), core);

        Assert.Equal(401, StatusOf(answered));
        Assert.Equal(0, body.BytesRead);
        Assert.False(body.WasRead, "the request body was read before the secret was compared");
        Assert.Empty(core.Ingested);
    }

    // Concurrently rather than in sequence: the secret is read per request through a shared scope
    // factory, and a check that admitted one of two racing callers would pass a sequential test
    // unchanged.
    [Fact]
    public async Task TwoConcurrentWrongSecretDeliveriesAreBothRefusedAndNeitherReachesTheIngest()
    {
        var core = new RecordingImportCore();
        await using var services = Container(core);

        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var bodies = new[] { new WatchedStream(Captured()), new WatchedStream(Captured()) };
        var answers = await Task.WhenAll(bodies.Select(async body =>
            (IResult)await global::WhisparrSync.WhisparrSync.CallbackAsync(
                Request(body, secret: "not-the-stored-secret"), scopes, NullLogger.Instance, TestCt)));

        Assert.All(answers, answered => Assert.Equal(401, StatusOf(answered)));
        Assert.All(bodies, body => Assert.False(body.WasRead));
        Assert.Empty(core.Ingested);
    }

    // The bound is asserted on how much was read, not on the answer: a handler that read the whole
    // stream and then measured it would answer the same and have already paid the cost this cap exists
    // to avoid.
    [Fact]
    public async Task ABodyPastTheCapIsRefusedWithoutBeingMaterialised()
    {
        var core = new RecordingImportCore();
        var cap = global::WhisparrSync.WhisparrSync.MaxCallbackBodyBytes;
        var oversized = new byte[cap * 4];
        Array.Fill(oversized, (byte)' ');
        var body = new WatchedStream(oversized);

        // No declared length, so the cap has to be enforced by the read itself rather than by a
        // header a caller controls.
        var answered = await CallbackAsync(Request(body, StoredSecret, declareLength: false), core);

        Assert.Equal(400, StatusOf(answered));
        Assert.True(
            body.BytesRead <= cap + 1,
            $"{body.BytesRead} bytes were read against a cap of {cap}");
        Assert.Empty(core.Ingested);
    }

    [Fact]
    public async Task ADeclaredLengthPastTheCapIsRefusedBeforeTheStreamIsTouched()
    {
        var core = new RecordingImportCore();
        var body = new WatchedStream(Captured());
        var request = Request(body, StoredSecret);
        request.Request.ContentLength = global::WhisparrSync.WhisparrSync.MaxCallbackBodyBytes + 1;

        var answered = await CallbackAsync(request, core);

        Assert.Equal(400, StatusOf(answered));
        Assert.False(body.WasRead);
        Assert.Empty(core.Ingested);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"a string\"")]
    [InlineData("17")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task ABodyThatIsNotAJsonObjectIsRefused(string body)
    {
        var core = new RecordingImportCore();

        var answered = await CallbackAsync(
            Request(new WatchedStream(Encoding.UTF8.GetBytes(body)), StoredSecret), core);

        Assert.Equal(400, StatusOf(answered));
        Assert.Empty(core.Ingested);
    }

    // The positive control for every refusal above: without it each 401 and 400 could equally mean the
    // handler refuses everything. The answer is asserted to disclose nothing about the filesystem.
    [Fact]
    public async Task AnAuthenticatedImportDeliveryReachesTheIngestAndTheAnswerNamesNoPath()
    {
        var core = new RecordingImportCore();

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret), core);

        Assert.Equal(200, StatusOf(answered));
        var acknowledgement = ValueOf<ImportAcknowledgement>(answered);
        Assert.Equal(ImportEventOutcome.Accepted, acknowledgement.Outcome);
        Assert.Equal(CallbackSecretPosition.OutOfBand, acknowledgement.SecretPosition);

        var ingested = Assert.Single(core.Ingested);
        Assert.Equal(MetadataSource.StashDb, ingested.Source);
        Assert.Equal("ddad979c-1e3f-4df1-9581-5c2c94923ffe", ingested.RemoteId);
        Assert.Equal(2000000, ingested.ReportedSize);
    }

    [Fact]
    public async Task AnEventTypeThisProductDoesNotActOnReachesNoIngest()
    {
        var core = new RecordingImportCore();
        var body = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(Captured()).Replace("\"Download\"", "\"Grab\"", StringComparison.Ordinal));

        var answered = await CallbackAsync(Request(new WatchedStream(body), StoredSecret), core);

        Assert.Equal(200, StatusOf(answered));
        Assert.Equal(ImportEventOutcome.Ignored, ValueOf<ImportAcknowledgement>(answered).Outcome);
        Assert.Empty(core.Ingested);
    }

    [Fact]
    public async Task ADeliveryRecordsItsSecretPositionOnTheStoredConnection()
    {
        var core = new RecordingImportCore();
        var options = await SeededAsync(storeConnection: true);

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret), core, options);

        Assert.Equal(200, StatusOf(answered));
        var stored = await options.LoadAsync(TestCt);
        Assert.Equal(CallbackSecretPosition.OutOfBand, stored.Connection?.LastCallbackSecretPosition);
    }

    // There is nothing to record a position on and no instance to ask for its source, and refusing
    // the delivery over either would drop an import for the sake of a reading the settings page only
    // shows. The file is still registered, with no identifier to match on.
    [Fact]
    public async Task ADeliveryWithNoStoredConnectionRecordsNothingAndIsStillIngested()
    {
        var core = new RecordingImportCore();
        var options = await SeededAsync(storeConnection: false);

        var answered = await CallbackAsync(
            Request(new WatchedStream(Captured()), StoredSecret),
            core,
            options,
            new RecordingCredentialPort());

        Assert.Equal(200, StatusOf(answered));
        var ingested = Assert.Single(core.Ingested);
        Assert.Null(ingested.Source);
        Assert.Null(ingested.RemoteId);

        var stored = await options.LoadAsync(TestCt);
        Assert.Null(stored.Connection);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static byte[] Captured()
        => Encoding.UTF8.GetBytes(ProbeFixtures.Read("whisparr-v5-5.0.0.320-download-delivery.json"));

    private static async Task<OptionsStore> SeededAsync(bool storeConnection)
    {
        var options = new OptionsStore(new FakeStore());
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = storeConnection ? new WhisparrSyncConnection() : null,
            },
            TestCt);

        return options;
    }

    private static async Task<IResult> CallbackAsync(
        HttpContext http,
        RecordingImportCore core,
        OptionsStore? options = null,
        RecordingCredentialPort? credentials = null)
    {
        await using var services = Container(core, options, credentials);
        return await global::WhisparrSync.WhisparrSync.CallbackAsync(
            http, services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, TestCt);
    }

    // The instance answers which source it reads once per delivery, so each container is handed a
    // client queued for one read.
    private static ServiceProvider Container(
        RecordingImportCore core,
        OptionsStore? options = null,
        RecordingCredentialPort? credentials = null)
        => new ServiceCollection()
            .AddScoped<ICallbackSecretPort>(_ => new StoredSecretPort())
            .AddScoped(_ => options ?? new OptionsStore(new FakeStore()))
            .AddScoped(services => new WhisparrAccess(
                services.GetRequiredService<OptionsStore>(),
                credentials ?? new RecordingCredentialPort().Holding("http://whisparr:6969", TestWhisparrClient.ApiKey),
                new FixedInstanceFactory(new RecordingWhisparrClient().ReadingStashDb()),
                NullLogger.Instance)
            {
                Sources = new MetadataSourcePort(NullLogger.Instance),
            })
            .AddSingleton<OptionsWriteGate>()
            .AddScoped<IImportCore>(_ => core)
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
            http.Request.Headers[CallbackSecret.CustomHeaderName] = secret;
        }

        return http;
    }

    private static int StatusOf(IResult result)
        => Assert.IsAssignableFrom<IStatusCodeHttpResult>(Unwrap(result)).StatusCode ?? 0;

    private static T ValueOf<T>(IResult result)
        => Assert.IsType<T>(Assert.IsAssignableFrom<IValueHttpResult>(Unwrap(result)).Value);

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

    private sealed class StoredSecretPort : ICallbackSecretPort
    {
        public Task<string?> ReadAsync(CancellationToken ct) => Task.FromResult<string?>(StoredSecret);

        public Task<string> EnsureAsync(DateTimeOffset nowUtc, CancellationToken ct)
            => Task.FromResult(StoredSecret);
    }

    // The arguments are recorded rather than a count: a count answers whether the ingest ran, and the
    // question a refusal has to answer is what it would have been asked to do.
    private sealed class RecordingImportCore : IImportCore
    {
        public List<ImportCandidate> Ingested { get; } = [];

        public Task<ImportOutcome> IngestAsync(ImportCandidate candidate, CancellationToken ct)
        {
            Ingested.Add(candidate);
            return Task.FromResult(ImportOutcome.Imported);
        }
    }
}
