using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The one route Cove admits without a permission, so each refusal here is about what a caller who has
// not signed in can reach.
public sealed class CallbackBodyTests
{
    private const string Arrived = WhisparrDouble.RootFolder + "/arrived/scene.mp4";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    private static readonly int Cap = ImportCallbackEndpoints.MaxCallbackBodyBytes;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // At once, because the secret is read for each request and a check that let one of two through would
    // pass one at a time.
    [Theory]
    [InlineData("not-the-stored-secret")]
    [InlineData(null)]
    public async Task ASecretThatIsNotTheStoredOneIsRefusedAndTheBodyIsNotRead(string? secret)
    {
        await using var host = await StartAsync();
        var delivery = Bytes(Download(host));
        var bodies = new[] { new WatchedStream(delivery), new WatchedStream(delivery) };

        var answers = await Task.WhenAll(bodies.Select(body => host.CallbackAsync(body, secret, delivery.Length)));

        Assert.All(answers, answer => Assert.Equal(401, answer.Response.StatusCode));
        Assert.All(bodies, body => Assert.Equal(0, body.BytesRead));
        await NothingWasImportedAsync(host);
    }

    // No length is declared, so the read itself has to stop at the limit.
    [Fact]
    public async Task ABodyPastTheLimitIsRefusedWithoutBeingReadToItsEnd()
    {
        await using var host = await StartAsync();
        var body = new WatchedStream([.. Bytes(Download(host)), .. Enumerable.Repeat((byte)' ', Cap * 4)]);

        var answer = await host.CallbackAsync(body, host.CallbackSecret);

        Assert.Equal(400, answer.Response.StatusCode);
        Assert.InRange(body.BytesRead, 1, Cap + 1);
        await NothingWasImportedAsync(host);
    }

    [Fact]
    public async Task ADeclaredLengthPastTheLimitIsRefusedBeforeTheBodyIsRead()
    {
        await using var host = await StartAsync();
        var body = new WatchedStream(Bytes(Download(host)));

        var answer = await host.CallbackAsync(body, host.CallbackSecret, declaredLength: Cap + 1);

        Assert.Equal(400, answer.Response.StatusCode);
        Assert.Equal(0, body.BytesRead);
        await NothingWasImportedAsync(host);
    }

    // The JSON reader does not check the bytes inside a string, so the last one parses and only fails
    // when the string is read.
    [Theory]
    [InlineData("[]")]
    [InlineData("17")]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"eventType\":\"Do\u00ffwnload\"}")]
    public async Task ABodyThatIsNoDeliveryIsRefused(string body)
    {
        await using var host = await StartAsync();

        var answer = await host.CallbackAsync(new MemoryStream(Encoding.Latin1.GetBytes(body)), host.CallbackSecret);

        Assert.Equal(400, answer.Response.StatusCode);
    }

    // The answer is all a caller without an account gets to see.
    [Fact]
    public async Task ADeliveryImportsItsFileAndTheAnswerNamesNoPath()
    {
        await using var host = await StartAsync();
        using var answered = await host.DeliverAsync(Download(host));

        Assert.Equal(
            """{"outcome":"accepted"}""", await answered.Content.ReadAsStringAsync(Ct));
        var added = await ArrivedAsync(host);
        var identity = Assert.Single((await host.VideoAsync(added.VideoId!.Value)).RemoteIds);
        Assert.Equal(("https://stashdb.org/graphql", ExampleLibrary.OtherScene), (identity.Endpoint, identity.RemoteId));

        var connection = (await host.StoredOptionsAsync()).Connection!;
        Assert.Equal((CallbackSecretPosition.OutOfBand, Now), (connection.LastCallbackSecretPosition, connection.LastImportAtUtc));
    }

    // A webhook made by hand can carry the secret in its address.
    [Fact]
    public async Task ADeliveryWithTheSecretInItsAddressIsImportedAndNotedAsThat()
    {
        await using var host = await StartAsync();

        using var answered = await host.Http.PostAsJsonAsync(
            host.Route("callback?s=" + host.CallbackSecret), Download(host), Ct);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Single(host.Scans.Imported);
        Assert.Equal(
            CallbackSecretPosition.Address, (await host.StoredOptionsAsync()).Connection?.LastCallbackSecretPosition);
    }

    // Accepted, so Whisparr does not mark the webhook as failing. The history has the file once a server
    // is added.
    [Fact]
    public async Task ADeliveryWhileCoveHasNoMetadataServerIsAcceptedAndImportsNothing()
    {
        await using var host = await StartAsync();
        host.Configuration.Scraping.MetadataServers.Clear();

        using var answered = await host.DeliverAsync(Download(host));

        Assert.Equal(
            ImportEventOutcome.Accepted, (await answered.Content.ReadFromJsonAsync<ImportAcknowledgement>(Ct))!.Outcome);
        await NothingWasImportedAsync(host);
        Assert.Empty(await host.RefusedAsync());
    }

    // The delivery names its scene under the member of the provider Whisparr uses. The file is still the
    // reader's where Whisparr does not say which that is.
    [Fact]
    public async Task ADeliveryWhoseProviderWhisparrDoesNotNameIsImportedWithNoIdentifier()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.MetadataSource["locked"] = false;
        await host.FinishSetupAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "config/metadatasource")
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : null;

        await host.DeliverTakenAsync(Download(host));

        var added = await ArrivedAsync(host);
        Assert.Empty((await host.VideoAsync(added.VideoId!.Value)).RemoteIds);
    }

    // Whisparr sends this when a webhook is saved or tested. It proves the address and is no import.
    [Fact]
    public async Task AnEventThatIsNoImportAsksWhisparrNothing()
    {
        await using var host = await StartAsync();
        var delivery = Download(host);
        delivery["eventType"] = "Test";
        host.Whisparr.Forget();

        using var answered = await host.DeliverAsync(delivery);

        Assert.Equal(
            ImportEventOutcome.Ignored, (await answered.Content.ReadFromJsonAsync<ImportAcknowledgement>(Ct))!.Outcome);
        Assert.Empty(host.Whisparr.Requests);
        await NothingWasImportedAsync(host);
        var connection = (await host.StoredOptionsAsync()).Connection!;
        Assert.Equal(CallbackSecretPosition.OutOfBand, connection.LastCallbackSecretPosition);
        Assert.Null(connection.LastImportAtUtc);
    }

    // Accepted, so Whisparr does not mark the webhook as failing.
    [Fact]
    public async Task ADeliveryThatNamesNoPathIsAcceptedAndLoggedOnce()
    {
        await using var host = await StartAsync();
        var delivery = Download(host);
        delivery["movieFile"]!.AsObject().Remove("path");

        await host.DeliverTakenAsync(delivery);

        await NothingWasImportedAsync(host);
        Assert.Single(host.Log.Lines, line => line.Message.Contains("named no path", StringComparison.Ordinal));
    }

    // The type is the caller's own text, so a line break in it would start a line of theirs in the log.
    // Each type is logged once for as long as the process runs, so no other case may send this one.
    [Fact]
    public async Task AnEventTypeThisProductDoesNotActOnIsLoggedOnceOnOneLine()
    {
        await using var host = await StartAsync();
        var delivery = Download(host);
        delivery["eventType"] = "Grab\r\n[2099-01-01 ERR] Forged\tline";

        await host.DeliverTakenAsync(delivery);
        await host.DeliverTakenAsync(delivery);

        Assert.Equal(
            [(LogLevel.Information, "[WhisparrSync] Whisparr sent the event type Grab??[2099-01-01 ERR] Forged?line, which this product does not act on")],
            host.Log.Lines.Where(line => line.Message.Contains("sent the event type", StringComparison.Ordinal)));
    }

    private static Task<WhisparrSyncHost> StartAsync()
        => WhisparrSyncHost.StartSetUpAsync(new MovableClock(Now));

    private static JsonObject Download(WhisparrSyncHost host)
        => host.Whisparr.Downloads(ExampleLibrary.OtherScene, Arrived, Now);

    private static byte[] Bytes(JsonObject delivery) => JsonSerializer.SerializeToUtf8Bytes(delivery);

    private static async Task<LibraryFile> ArrivedAsync(WhisparrSyncHost host)
        => Assert.Single(
            await host.FilesAsync(), file => file.Path.EndsWith("/arrived/scene.mp4", StringComparison.Ordinal));

    private static async Task NothingWasImportedAsync(WhisparrSyncHost host)
        => Assert.DoesNotContain(await host.FilesAsync(), file => file.Path.Contains("/arrived/", StringComparison.Ordinal));

    // Counts what a request read of its body.
    private sealed class WatchedStream(byte[] contents) : Stream
    {
        private int _position;

        public int BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = Math.Min(buffer.Length, contents.Length - _position);
            contents.AsSpan(_position, read).CopyTo(buffer);
            _position += read;
            BytesRead += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => new(Read(buffer.Span));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
